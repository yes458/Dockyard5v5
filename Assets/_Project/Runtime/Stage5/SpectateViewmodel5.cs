using System;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// The pure half of the first-person spectate viewmodel: given the
    /// spectated team-mate's weapon state this frame, what the cloned
    /// viewmodel rig should do. No Unity objects, no actor references -
    /// the driver (SpectateViewmodelDriver5) feeds it only the filtered
    /// team-mate target SpectateFilter5 handed out, so an enemy's
    /// weapon, reload or aim can never reach this code. EditMode tests
    /// and the fairness probe assert the mapping directly.
    ///
    /// Honest limits, from the data that exists: BotCombatState exposes
    /// Reloading as a bool and no equip/reload remaining time, and this
    /// task does not edit bot code. So attaching to a team-mate already
    /// mid-reload starts the reload pose from its first frame and the
    /// falling edge ends it on time (phase approximate, end exact);
    /// attaching shows the gun already raised (equip 0.01 s), while a
    /// weapon switch observed live on the same team-mate plays the full
    /// EquipTime, which is when the bot itself may fire again. A shot
    /// counter delta is one kick/swing however many shots landed
    /// between frames - presentation never replays stale flashes.
    /// </summary>
    public struct SpectateWeaponCatalogueEntry5
    {
        public string WeaponId;
        public bool IsMelee;
        public bool CanAim;
        public float EquipSeconds;
        public float ReloadSeconds;
        public float BoltSeconds;
        public float AdsZoom;
        public float ViewmodelKick;
    }

    public struct SpectateViewmodelCommand5
    {
        /// <summary>Show this catalogue index, -1 = no known weapon:
        /// hide the gun rather than leave a stale one in hand.</summary>
        public int WeaponIndex;
        /// <summary>Target or weapon changed: (re)raise the weapon.</summary>
        public bool Attach;
        public float EquipSeconds;
        public bool StartReload;
        public float ReloadSeconds;
        public bool ReloadEmpty;
        public bool CancelReload;
        /// <summary>One presentation kick/swing this frame.</summary>
        public bool Fired;
        public bool StartBolt;
        public float BoltSeconds;
        /// <summary>ADS travel 0..1, the bot's own AimAmount.</summary>
        public float AimBlend;
        /// <summary>World camera magnification for that aim amount.
        /// Scoped weapons keep the gun at its ADS pose (no scope
        /// overlay is driven for spectate) and zoom the world.</summary>
        public float Magnification;
        /// <summary>Team-mate is planting: device in hand, gun away.</summary>
        public bool ShowSpike;
        public float SpikeLower;
        /// <summary>Device raise seconds (SpikeConfig.EquipSeconds),
        /// set by the driver caller; 0 = default estimate.</summary>
        public float SpikeRaiseSeconds;
    }

    public sealed class SpectateViewmodelLogic5
    {
        private readonly SpectateWeaponCatalogueEntry5[] _catalogue;
        private int _targetId = -1;
        private string _weaponId = "";
        private bool _reloading;
        private int _shotsFired;
        private bool _hasBaseline;

        public SpectateViewmodelLogic5(
            SpectateWeaponCatalogueEntry5[] catalogue)
        {
            _catalogue = catalogue ?? new SpectateWeaponCatalogueEntry5[0];
        }

        public int IndexOf(string weaponId)
        {
            if (string.IsNullOrEmpty(weaponId)) return -1;
            for (int i = 0; i < _catalogue.Length; i++)
                if (_catalogue[i].WeaponId == weaponId) return i;
            return -1;
        }

        /// <summary>Forget every baseline: the next Step is an attach,
        /// never a fire/reload edge invented from stale counters.</summary>
        public void Reset()
        {
            _targetId = -1;
            _weaponId = "";
            _reloading = false;
            _shotsFired = 0;
            _hasBaseline = false;
        }

        public SpectateViewmodelCommand5 Step(int targetId, string weaponId,
            bool reloading, int ammo, int shotsFired, float aimAmount,
            bool planting, float channelFraction)
        {
            SpectateViewmodelCommand5 command =
                new SpectateViewmodelCommand5();
            int index = IndexOf(weaponId);
            command.WeaponIndex = index;
            bool known = index >= 0;
            SpectateWeaponCatalogueEntry5 entry = known
                ? _catalogue[index]
                : new SpectateWeaponCatalogueEntry5();

            bool targetChanged = !_hasBaseline || targetId != _targetId;
            bool weaponChanged = !targetChanged &&
                                 (weaponId ?? "") != _weaponId;
            if (targetChanged || weaponChanged)
            {
                command.Attach = known;
                // Attaching to a team-mate: the gun is already out, do
                // not replay a draw nobody made. A switch watched live
                // on the same team-mate plays the real equip time.
                command.EquipSeconds = weaponChanged
                    ? Mathf.Max(0.01f, entry.EquipSeconds) : 0.01f;
                if (known && reloading && !entry.IsMelee)
                {
                    command.StartReload = true;
                    command.ReloadSeconds =
                        Mathf.Max(0.01f, entry.ReloadSeconds);
                    command.ReloadEmpty = ammo <= 0;
                }
                // Baselines reset on every attach: the new target's
                // shot counter and reload state are its own, and a
                // counter that went backwards (round reset) is a new
                // baseline, never a burst of phantom shots.
                _shotsFired = shotsFired;
                _reloading = reloading;
            }
            else
            {
                if (known && reloading && !_reloading && !entry.IsMelee)
                {
                    command.StartReload = true;
                    command.ReloadSeconds =
                        Mathf.Max(0.01f, entry.ReloadSeconds);
                    command.ReloadEmpty = ammo <= 0;
                }
                else if (!reloading && _reloading)
                {
                    command.CancelReload = true;
                }
                _reloading = reloading;

                if (shotsFired > _shotsFired && known && !planting)
                {
                    command.Fired = true;
                    if (entry.BoltSeconds > 0f && !entry.IsMelee)
                    {
                        command.StartBolt = true;
                        command.BoltSeconds = entry.BoltSeconds;
                    }
                }
                _shotsFired = shotsFired;
            }

            _targetId = targetId;
            _weaponId = weaponId ?? "";
            _hasBaseline = true;

            float aim = known && entry.CanAim && !planting
                ? Mathf.Clamp01(aimAmount) : 0f;
            command.AimBlend = aim;
            float zoom = known ? Mathf.Max(1f, entry.AdsZoom) : 1f;
            command.Magnification = 1f + (zoom - 1f) * aim;
            command.ShowSpike = planting;
            command.SpikeLower = planting
                ? Mathf.Clamp01(channelFraction) : 0f;
            return command;
        }
    }

    /// <summary>
    /// The scene half: a cloned copy of the human viewmodel rig (the
    /// original weapon roots with their baked glove hands, cloned by
    /// WeaponViewmodels.CloneForSpectate under the same overlay
    /// camera), driven only from the spectated team-mate's state. The
    /// human rig's root is hidden while this shows and restored
    /// exactly as found; the human rig's own state is never written,
    /// so respawn needs no repair. The spike device is the same
    /// original SpikeArt mesh the human first-person device uses.
    /// </summary>
    public sealed class SpectateViewmodelDriver5
    {
        private Transform _humanRoot;
        private bool _humanRootWasActive = true;
        private bool _humanRootSaved;
        private WeaponViewmodels _rig;
        private GameObject _spikeDevice;
        private float _spikeShownAt = -1f;
        private bool _gunHidden;
        private bool _shown;
        private int _shownWeaponIndex = -1;

        public bool IsShown { get { return _shown; } }
        /// <summary>For probes/screenshots: catalogue index of the
        /// gun actually visible, -1 while planting (device shown),
        /// unknown weapon, or hidden. The rig's ActiveIndex alone
        /// would report the previous gun through a plant.</summary>
        public int ShownWeaponIndex
        {
            get { return _shown ? _shownWeaponIndex : -1; }
        }
        public bool SpikeShown
        {
            get { return _spikeDevice != null && _spikeDevice.activeSelf; }
        }

        /// <summary>Build the clone once, from the human rig. Returns
        /// false (and shows nothing) if there is no rig to clone - a
        /// missing viewmodel must degrade to the old no-gun spectate,
        /// never to the human's gun standing in for the bot's.</summary>
        public bool EnsureBuilt(WeaponViewmodels humanRig)
        {
            if (_rig != null) return true;
            if (humanRig == null) return false;
            _humanRoot = humanRig.transform.Find("ViewmodelRoot");
            _rig = humanRig.CloneForSpectate();
            if (_rig == null) return false;
            _rig.gameObject.SetActive(false);
            return true;
        }

        /// <summary>Show and drive one frame of the team-mate's hands.
        /// Call from Spectate5.LateUpdate, after the camera is placed,
        /// so the pose applied is this frame's state, not last frame's.</summary>
        public void Show(SpectateViewmodelCommand5 command, bool isKnife,
            float viewmodelKick, float speed, bool crouching,
            Vector2 lookDeltaCounts, float dt)
        {
            if (_rig == null) return;
            if (!_shown)
            {
                _shown = true;
                if (_humanRoot != null && !_humanRootSaved)
                {
                    _humanRootWasActive = _humanRoot.gameObject.activeSelf;
                    _humanRootSaved = true;
                }
                if (_humanRoot != null)
                    _humanRoot.gameObject.SetActive(false);
                _rig.gameObject.SetActive(true);
            }

            if (command.Attach && command.WeaponIndex >= 0)
            {
                _rig.SetActiveWeapon(command.WeaponIndex,
                    command.EquipSeconds, isKnife);
                _gunHidden = false;
            }
            if (command.StartReload)
                _rig.StartReload(command.ReloadSeconds,
                    command.ReloadEmpty);
            else if (command.CancelReload)
                _rig.CancelReload();
            if (command.Fired)
            {
                if (isKnife) _rig.SwingKnife(false);
                else _rig.Kick(Mathf.Max(0.01f, viewmodelKick));
                if (command.StartBolt)
                    _rig.StartBolt(command.BoltSeconds);
            }

            bool hideGun = command.ShowSpike || command.WeaponIndex < 0;
            _shownWeaponIndex = hideGun ? -1 : command.WeaponIndex;
            if (hideGun != _gunHidden)
            {
                _gunHidden = hideGun;
                _rig.SetGunVisible(!hideGun);
            }
            ShowSpikeDevice(command.ShowSpike, command.SpikeLower,
                command.SpikeRaiseSeconds);

            _rig.SetExternalState(command.AimBlend, speed, crouching,
                lookDeltaCounts);
            if (dt > 0f) _rig.StepExternal(dt);
        }

        /// <summary>Hide the clone and put the human rig back exactly
        /// as it was found. Safe to call when never shown.</summary>
        public void Hide()
        {
            _shown = false;
            _shownWeaponIndex = -1;
            _gunHidden = false;
            _spikeShownAt = -1f;
            if (_spikeDevice != null) _spikeDevice.SetActive(false);
            if (_rig != null) _rig.gameObject.SetActive(false);
            if (_humanRoot != null && _humanRootSaved)
                _humanRoot.gameObject.SetActive(_humanRootWasActive);
            _humanRootSaved = false;
        }

        private void ShowSpikeDevice(bool show, float lower,
            float raiseSeconds)
        {
            if (!show)
            {
                _spikeShownAt = -1f;
                if (_spikeDevice != null) _spikeDevice.SetActive(false);
                return;
            }
            if (_spikeDevice == null)
            {
                // Same original device mesh and first-person pose as
                // SpikeRuntime's human device; parented to the overlay
                // camera beside the cloned rig, on the viewmodel
                // layer, so the world camera never sees it.
                _spikeDevice = SpikeArt.BuildDevice(
                    "Spectate Spike First Person");
                Transform parent = _rig.transform.parent;
                _spikeDevice.transform.SetParent(parent, false);
                int layer = _humanRoot != null
                    ? _humanRoot.gameObject.layer
                    : _rig.gameObject.layer;
                Transform[] all =
                    _spikeDevice.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                    all[i].gameObject.layer = layer;
                _spikeDevice.transform.localScale =
                    Vector3.one * 0.34f;
            }
            if (_spikeShownAt < 0f) _spikeShownAt = Time.time;
            _spikeDevice.SetActive(true);
            float raise = Mathf.Clamp01((Time.time - _spikeShownAt) /
                Mathf.Max(0.05f, raiseSeconds > 0f ? raiseSeconds : 0.35f));
            _spikeDevice.transform.localPosition = new Vector3(
                0.14f, -0.30f + raise * 0.07f - lower * 0.07f, 0.52f);
            _spikeDevice.transform.localRotation =
                Quaternion.Euler(6f + lower * 20f, -18f, 0f);
        }
    }
}
