using System;
using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Spectate, first person only (task B, 2026-12-17). There is no
    /// third-person entry, toggle or setting any more: while a
    /// team-mate lives the camera sits at that team-mate's eye and
    /// follows their real aim, left/right to switch, and the cloned
    /// viewmodel rig (SpectateViewmodel5) shows their hands and
    /// weapon - knife, pistol, rifle and the planting device alike -
    /// with ADS travel, reload, equip, bolt and fire presentation
    /// synced from the bot's own combat state. When the whole team
    /// is dead the camera freezes at the last first-person view the
    /// team actually had (the watched team-mate's eye at their
    /// death, or the human's death view if nobody was left to
    /// watch): no killer camera, no corpse camera, no viewmodel.
    /// A killer first-person view would show an enemy's hands,
    /// weapon and aim, which is enemy information; it is gone, not
    /// merely defaulted off.
    ///
    /// The data half (SpectateFilter5) is the fairness surface: the
    /// only candidates it will ever hand out are living team-mates,
    /// and the only panel it will ever fill is a team-mate's. No
    /// enemy name, health, weapon, ammunition or position exists in
    /// its output type on any path, which is what the EditMode test
    /// and a probe can actually prove. The viewmodel driver is fed
    /// only from that filtered target. The minimap keeps its own
    /// gate (MapVisibility); spectating changes nothing it may show.
    ///
    /// Scoped weapons (Operator): the gun stays at its ADS pose and
    /// the world camera zooms by the bot's AimAmount. The human
    /// scope overlay is driven by the human's own IsScoped and is
    /// not borrowed here; hiding the gun with no overlay would
    /// leave an empty screen claiming to be a scope.
    /// </summary>
    public sealed class SpectateActorInfo5
    {
        public int Id = -1;
        public int Team;
        public bool Alive;
        public bool IsHuman;
        public string DisplayName = "";
        public int Health;
        public int Armor;
        public string WeaponId = "";
        /// <summary>-1 for a melee weapon or an unknown magazine.</summary>
        public int Ammo = -1;
        public int Reserve = -1;
        public bool Reloading;
    }

    public enum SpectateMode5
    {
        None = 0,
        Teammate = 1
        // FixedKiller (2) and FixedLastTeammate (3) retired with
        // third-person spectate: whole-team-dead is None plus the
        // frozen death view in Spectate5, never an enemy anchor.
    }

    public sealed class SpectateChoice5
    {
        public SpectateMode5 Mode = SpectateMode5.None;
        /// <summary>The living team-mate being watched, or -1.</summary>
        public int TargetId = -1;
        /// <summary>Living team-mates only, on every path.</summary>
        public readonly List<int> Candidates = new List<int>();
        /// <summary>A team-mate's panel, or null. Never an enemy's.</summary>
        public SpectateActorInfo5 Panel;
    }

    public static class SpectateFilter5
    {
        public static SpectateChoice5 Choose(List<SpectateActorInfo5> actors,
            int humanId, int humanTeam, int requestedId)
        {
            SpectateChoice5 choice = new SpectateChoice5();
            if (actors == null) return choice;
            SpectateActorInfo5 requested = null;
            SpectateActorInfo5 first = null;
            for (int i = 0; i < actors.Count; i++)
            {
                SpectateActorInfo5 actor = actors[i];
                if (actor == null) continue;
                if (!actor.Alive || actor.Team != humanTeam ||
                    actor.Id == humanId)
                    continue;
                choice.Candidates.Add(actor.Id);
                if (first == null) first = actor;
                if (actor.Id == requestedId) requested = actor;
            }
            if (first != null)
            {
                SpectateActorInfo5 target = requested ?? first;
                choice.Mode = SpectateMode5.Teammate;
                choice.TargetId = target.Id;
                choice.Panel = target;
            }
            return choice;
        }

        /// <summary>Next candidate in either direction, wrapping. An
        /// unknown current id starts from the first candidate.</summary>
        public static int Cycle(List<int> candidates, int currentId, int direction)
        {
            if (candidates == null || candidates.Count == 0) return -1;
            int index = candidates.IndexOf(currentId);
            if (index < 0) return candidates[0];
            int next = (index + (direction < 0 ? -1 : 1)) % candidates.Count;
            if (next < 0) next += candidates.Count;
            return candidates[next];
        }
    }

    /// <summary>
    /// The camera, panel and viewmodel driver. Runs after MatchMode
    /// (execution order 60), so it has the last word on the camera
    /// every frame it is active, and steps the cloned viewmodel rig
    /// synchronously in LateUpdate so hands, weapon and camera all
    /// show the same frame's bot state.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class Spectate5 : MonoBehaviour
    {
        private MatchMode _mode;
        private SpectateChoice5 _choice = new SpectateChoice5();
        private int _requestedId = -1;
        private bool _active;
        private bool _choiceDirty = true;

        private float _originalNearClip = -1f;
        private Camera _overlayCamera;
        private bool _overlaySearched;
        private bool _overlayWasEnabled = true;
        private bool _cameraSaved;

        private readonly SpectateViewmodelDriver5 _viewmodel =
            new SpectateViewmodelDriver5();
        private SpectateViewmodelLogic5 _viewmodelLogic;
        private SpectateWeaponCatalogueEntry5[] _catalogue;
        private float _nextViewmodelRetry;
        private bool _viewmodelWarned;

        // Previous frame of the watched team-mate, for presentation
        // speed/sway only. Reset on every target change so a switch
        // never reads as a sprint or a mouse flick.
        private int _prevTargetId = -1;
        private Vector3 _prevPosition;
        private float _prevAimYaw;
        private float _prevAimPitch;

        // Whole-team-dead frozen view: the last eye position/rotation
        // the team legitimately had, captured once on entering the
        // no-team-mate state and never re-read from any actor.
        private bool _fixedCaptured;
        private Vector3 _fixedPosition;
        private Quaternion _fixedRotation = Quaternion.identity;
        private Vector3 _lastEyePosition;
        private Quaternion _lastEyeRotation = Quaternion.identity;
        private bool _hasLastEye;

        private MatchActorRuntime _hiddenActor;
        private Renderer[] _hiddenRenderers;
        private bool[] _hiddenWasEnabled;

        private GameObject _root;
        private Text _title;
        private Text _line;
        private Text _hint;
        private string _panelStamp = "";
        private float _nextPanelCheck;

        public bool IsSpectating { get { return _active; } }
        public int CurrentTargetId { get { return _choice.TargetId; } }
        public SpectateMode5 CurrentMode { get { return _choice.Mode; } }
        /// <summary>First person is the only spectate view. Kept as a
        /// property so probes assert the policy, not a setting.</summary>
        public SpectateViewMode ViewMode
        {
            get { return SpectateViewMode.FirstPerson; }
        }
        /// <summary>The filtered choice, for probes: candidates and
        /// panel are the fairness surface, exactly as drawn.</summary>
        public SpectateChoice5 Choice { get { return _choice; } }
        /// <summary>Catalogue index of the weapon in the spectated
        /// team-mate's hands, -1 when none is shown. For probes.</summary>
        public int ShownWeaponIndex
        {
            get { return _viewmodel.ShownWeaponIndex; }
        }
        public bool SpikeDeviceShown
        {
            get { return _viewmodel.SpikeShown; }
        }

        public void Bind(MatchMode mode, Stage5Settings settings)
        {
            _mode = mode;
            _choiceDirty = true;
        }

        public void SetSettings(Stage5Settings settings)
        {
            // No spectate setting remains to seed: first person only,
            // whatever an old save stored in DefaultSpectateView
            // (Stage5Settings.Normalize forces it to FirstPerson).
        }

        /// <summary>A new match or a new round: forget the request,
        /// the camera memory and every viewmodel baseline.</summary>
        public void ResetForRound()
        {
            _requestedId = -1;
            _choiceDirty = true;
            _prevTargetId = -1;
            _fixedCaptured = false;
            _hasLastEye = false;
            if (_viewmodelLogic != null) _viewmodelLogic.Reset();
            StopSpectating(true);
        }

        public void NotifyDeath(KillFeedEntry entry)
        {
            if (entry == null || _mode == null || _mode.Match == null) return;
            PlayerState human = _mode.Human;
            if (human != null && entry.VictimId == human.PlayerId)
                _requestedId = -1;
            // The killer's id is deliberately not stored: there is no
            // killer camera for it to feed.
            _choiceDirty = true;
        }

        private bool ShouldSpectate
        {
            get
            {
                if (_mode == null || !_mode.IsActive || _mode.Match == null ||
                    _mode.ManualDrive || _mode.SuppressPresentation)
                    return false;
                PlayerState human = _mode.Human;
                if (human == null || !human.IsHuman || human.Alive)
                    return false;
                MatchPhase phase = _mode.Match.Phase;
                return phase == MatchPhase.RoundLive ||
                       phase == MatchPhase.RoundEnd;
            }
        }

        private void Update()
        {
            if (!ShouldSpectate)
            {
                if (_active) StopSpectating(true);
                return;
            }
            _active = true;
            // A target who died between events (or a choice never
            // built) is the only per-frame question; the filtered
            // list itself is rebuilt on deaths, rounds and switches,
            // not per frame.
            if (!_choiceDirty && _choice.Mode == SpectateMode5.Teammate)
            {
                MatchActorRuntime target = _mode.ActorById(_choice.TargetId);
                if (target == null || target.State == null ||
                    !target.State.Alive)
                    _choiceDirty = true;
            }
            if (_choiceDirty) RebuildChoice();

            InputSampler input = _mode.Input;
            if (input != null && _choice.Mode == SpectateMode5.Teammate)
            {
                if (input.SpectatePreviousPressedThisFrame) Cycle(-1);
                else if (input.SpectateNextPressedThisFrame) Cycle(1);
            }
            // No view toggle key: first person is the only view.

            if (Time.unscaledTime >= _nextPanelCheck)
            {
                _nextPanelCheck = Time.unscaledTime + 0.1f;
                RefreshPanel();
            }
        }

        private void Cycle(int direction)
        {
            int next = SpectateFilter5.Cycle(_choice.Candidates,
                _choice.TargetId, direction);
            if (next < 0 || next == _choice.TargetId) return;
            _requestedId = next;
            RebuildChoice();
        }

        private void RebuildChoice()
        {
            _choiceDirty = false;
            PlayerState human = _mode.Human;
            List<SpectateActorInfo5> infos = new List<SpectateActorInfo5>();
            List<MatchActorRuntime> actors = _mode.Actors;
            for (int i = 0; i < actors.Count; i++)
            {
                MatchActorRuntime actor = actors[i];
                if (actor == null || actor.State == null) continue;
                // Enemy rows enter the filter as identity and
                // liveness only: their health, weapon and ammunition
                // are not even copied, so no later code can leak what
                // was never read.
                bool teamMate = human != null &&
                                actor.State.Team == human.Team;
                SpectateActorInfo5 info = new SpectateActorInfo5
                {
                    Id = actor.State.PlayerId,
                    Team = (int)actor.State.Team,
                    Alive = actor.State.Alive,
                    IsHuman = actor.State.IsHuman
                };
                if (teamMate) FillTeamMate(info, actor);
                infos.Add(info);
            }
            _choice = SpectateFilter5.Choose(infos,
                human != null ? human.PlayerId : -1,
                human != null ? (int)human.Team : 0,
                _requestedId);
            _panelStamp = "";
            RefreshPanel();
        }

        private static void FillTeamMate(SpectateActorInfo5 info,
            MatchActorRuntime actor)
        {
            PlayerState state = actor.State;
            info.DisplayName = state.DisplayName ?? "";
            info.Health = state.Health;
            info.Armor = state.ArmorValue;
            // Combat.Weapon is the gun that fires/reloads; the panel
            // and the viewmodel must name the same one.
            info.WeaponId = actor.Combat != null &&
                            actor.Combat.Weapon != null
                ? actor.Combat.Weapon.WeaponId
                : !string.IsNullOrEmpty(actor.EquippedId)
                    ? actor.EquippedId : state.BestWeaponId;
            if (actor.Combat != null && actor.Combat.Weapon != null &&
                !actor.Combat.Weapon.IsMelee)
            {
                info.Ammo = actor.Combat.Ammo;
                info.Reserve = actor.Combat.Reserve;
                info.Reloading = actor.Combat.Reloading;
            }
        }

        // ---- camera + viewmodel ----------------------------------------------

        private void LateUpdate()
        {
            if (!_active || !ShouldSpectate) return;
            Camera camera = _mode.Look != null ? _mode.Look.Camera : null;
            if (camera == null) return;
            if (!_cameraSaved)
            {
                _cameraSaved = true;
                _originalNearClip = camera.nearClipPlane;
                FindOverlayCamera(camera);
                _overlayWasEnabled = _overlayCamera == null ||
                                     _overlayCamera.enabled;
            }
            camera.nearClipPlane = Mathf.Min(_originalNearClip, 0.08f);

            MatchActorRuntime actor = _choice.Mode == SpectateMode5.Teammate
                ? _mode.ActorById(_choice.TargetId) : null;
            if (actor != null && actor.State != null && actor.State.Alive &&
                _mode.Human != null &&
                actor.State.Team == _mode.Human.Team)
            {
                _fixedCaptured = false;
                HideBody(actor);
                PlaceFirstPerson(camera, actor);
                DriveViewmodel(actor);
            }
            else
            {
                // Whole team dead (or the target vanished this frame):
                // frozen death view, no body hidden, no hands, no
                // weapon, overlay off so the dead human's own gun
                // cannot stand in for anybody's.
                RestoreHiddenBody();
                _viewmodel.Hide();
                if (_viewmodelLogic != null) _viewmodelLogic.Reset();
                _prevTargetId = -1;
                if (_overlayCamera != null) _overlayCamera.enabled = false;
                _mode.Look.ApplySpectateMagnification(1f);
                if (!_fixedCaptured)
                {
                    _fixedCaptured = true;
                    if (_hasLastEye)
                    {
                        _fixedPosition = _lastEyePosition;
                        _fixedRotation = _lastEyeRotation;
                    }
                    else
                    {
                        _fixedPosition = camera.transform.position;
                        _fixedRotation = camera.transform.rotation;
                    }
                }
                camera.transform.position = _fixedPosition;
                camera.transform.rotation = _fixedRotation;
            }
        }

        private void PlaceFirstPerson(Camera camera, MatchActorRuntime actor)
        {
            BotConfig config = _mode.BotConfiguration;
            float eye = actor.Crouching
                ? (config != null ? config.CrouchEyeHeight : 1.1f)
                : (config != null ? config.EyeHeight : 1.62f);
            camera.transform.position =
                _mode.ActorPosition(actor) + Vector3.up * eye;
            // Bot pitch is positive up (BotLogic.DirectionOf); Unity
            // Euler pitch is positive down. No smoothing: first
            // person that lags the bot's real aim would misreport
            // the shot.
            float yaw = actor.Combat != null
                ? actor.Combat.AimYaw : _mode.ActorYaw(actor);
            float pitch = actor.Combat != null ? actor.Combat.AimPitch : 0f;
            camera.transform.rotation = Quaternion.Euler(-pitch, yaw, 0f);
            _lastEyePosition = camera.transform.position;
            _lastEyeRotation = camera.transform.rotation;
            _hasLastEye = true;
        }

        private void DriveViewmodel(MatchActorRuntime actor)
        {
            if (!EnsureViewmodel())
            {
                // No rig to clone: degrade to no gun at all (overlay
                // off), never the human's gun as a stand-in.
                if (_overlayCamera != null) _overlayCamera.enabled = false;
                _mode.Look.ApplySpectateMagnification(1f);
                return;
            }
            if (_overlayCamera != null) _overlayCamera.enabled = true;

            BotCombatState combat = actor.Combat;
            string weaponId = combat != null && combat.Weapon != null
                ? combat.Weapon.WeaponId
                : actor.EquippedId ?? "";

            bool planting = false;
            float channelFraction = 0f;
            SpikeRuntime spike = _mode.Spike;
            if (spike != null && !spike.UsingStub &&
                spike.Controller != null &&
                spike.Controller.ActiveChannel == SpikeChannel.Plant &&
                spike.Controller.ChannelPlayerId == actor.Id)
            {
                planting = true;
                channelFraction = spike.Controller.ChannelFraction;
            }

            float dt = GameState.IsPaused ? 0f : Time.deltaTime;
            Vector3 position = _mode.ActorPosition(actor);
            float aimYaw = combat != null ? combat.AimYaw : 0f;
            float aimPitch = combat != null ? combat.AimPitch : 0f;
            float speed = 0f;
            Vector2 lookDelta = Vector2.zero;
            if (_prevTargetId == actor.Id && dt > 0.0001f)
            {
                Vector3 delta = position - _prevPosition;
                delta.y = 0f;
                speed = Mathf.Clamp(delta.magnitude / dt, 0f, 8f);
                // Aim travel as mouse counts at the 0.07 deg/count
                // convention, clamped so a snap turn sways the gun
                // hard but never off the screen.
                lookDelta = new Vector2(
                    Mathf.Clamp(Mathf.DeltaAngle(_prevAimYaw, aimYaw) /
                                0.07f, -140f, 140f),
                    Mathf.Clamp((aimPitch - _prevAimPitch) / 0.07f,
                        -140f, 140f));
            }
            _prevTargetId = actor.Id;
            _prevPosition = position;
            _prevAimYaw = aimYaw;
            _prevAimPitch = aimPitch;

            SpectateViewmodelCommand5 command = _viewmodelLogic.Step(
                actor.Id, weaponId,
                combat != null && combat.Reloading,
                combat != null ? combat.Ammo : -1,
                combat != null ? combat.ShotsFired : 0,
                combat != null ? combat.AimAmount : 0f,
                planting, channelFraction);
            if (spike != null && spike.Config != null)
                command.SpikeRaiseSeconds = spike.Config.EquipSeconds;
            bool isKnife = command.WeaponIndex >= 0 &&
                           _catalogue[command.WeaponIndex].IsMelee;
            float kick = command.WeaponIndex >= 0
                ? _catalogue[command.WeaponIndex].ViewmodelKick : 1f;
            _viewmodel.Show(command, isKnife, kick, speed,
                actor.Crouching, lookDelta, dt);
            _mode.Look.ApplySpectateMagnification(command.Magnification);
        }

        private bool EnsureViewmodel()
        {
            if (_viewmodelLogic != null) return true;
            // A transient miss (rig not wired yet) must not latch
            // hands off for the whole match; retry, throttled so a
            // genuinely broken scene does not churn clones per frame.
            if (Time.unscaledTime < _nextViewmodelRetry) return false;
            _nextViewmodelRetry = Time.unscaledTime + 2f;
            WeaponController weapons = _mode.Weapons;
            WeaponViewmodels humanRig = weapons != null &&
                                        weapons.ViewmodelParent != null
                ? weapons.ViewmodelParent.GetComponent<WeaponViewmodels>()
                : null;
            if (humanRig == null || weapons.AllWeapons == null ||
                !_viewmodel.EnsureBuilt(humanRig))
            {
                if (!_viewmodelWarned)
                {
                    _viewmodelWarned = true;
                    Debug.LogWarning("[Spectate5] No viewmodel rig to " +
                        "clone; spectating without hands/weapon.");
                }
                return false;
            }
            WeaponData[] all = weapons.AllWeapons;
            _catalogue = new SpectateWeaponCatalogueEntry5[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                WeaponData w = all[i];
                _catalogue[i] = new SpectateWeaponCatalogueEntry5
                {
                    WeaponId = w != null ? w.WeaponId : "",
                    IsMelee = w != null && w.IsMelee,
                    CanAim = WeaponData.CanAimDownSights(w),
                    EquipSeconds = w != null ? w.EquipTime : 0.01f,
                    ReloadSeconds = w != null ? w.ReloadTime : 0.01f,
                    BoltSeconds = w != null ? w.BoltTime : 0f,
                    AdsZoom = w != null ? w.AdsZoom : 1f,
                    ViewmodelKick = w != null ? w.ViewmodelKick : 1f
                };
            }
            // Catalogue order is the rig's root order: both come from
            // the same MatchWeapons array the builder wired.
            _viewmodelLogic = new SpectateViewmodelLogic5(_catalogue);
            return true;
        }

        private void HideBody(MatchActorRuntime actor)
        {
            if (_hiddenActor == actor) return;
            RestoreHiddenBody();
            if (actor == null || actor.Root == null) return;
            _hiddenActor = actor;
            _hiddenRenderers =
                actor.Root.GetComponentsInChildren<Renderer>(true);
            _hiddenWasEnabled = new bool[_hiddenRenderers.Length];
            for (int i = 0; i < _hiddenRenderers.Length; i++)
            {
                _hiddenWasEnabled[i] = _hiddenRenderers[i].enabled;
                _hiddenRenderers[i].enabled = false;
            }
            // Renderers only: colliders, the tag and the simulation
            // body stay exactly as they were, so watching a bot can
            // never make it bulletproof. The world weapon mount is a
            // child of the root and hides with the body; the cloned
            // viewmodel is what the spectator sees in hand.
        }

        private void RestoreHiddenBody()
        {
            if (_hiddenRenderers != null)
                for (int i = 0; i < _hiddenRenderers.Length; i++)
                    if (_hiddenRenderers[i] != null)
                        _hiddenRenderers[i].enabled = _hiddenWasEnabled[i];
            _hiddenActor = null;
            _hiddenRenderers = null;
            _hiddenWasEnabled = null;
        }

        private void FindOverlayCamera(Camera camera)
        {
            if (_overlaySearched) return;
            _overlaySearched = true;
            Camera[] children =
                camera.GetComponentsInChildren<Camera>(true);
            for (int i = 0; i < children.Length; i++)
                if (children[i] != camera) _overlayCamera = children[i];
        }

        private void StopSpectating(bool restoreCamera)
        {
            _active = false;
            RestoreHiddenBody();
            _viewmodel.Hide();
            if (_viewmodelLogic != null) _viewmodelLogic.Reset();
            _prevTargetId = -1;
            _fixedCaptured = false;
            _hasLastEye = false;
            if (_root != null) _root.SetActive(false);
            _panelStamp = "";
            if (!restoreCamera)
                return;
            // Each restore is independent: a missing main camera must
            // not skip the overlay/FOV restore, or OnDisable during a
            // scene teardown leaves the human viewmodel hidden.
            if (_overlayCamera != null && _cameraSaved)
                _overlayCamera.enabled = _overlayWasEnabled;
            if (_mode != null && _mode.Look != null)
            {
                _mode.Look.InvalidateFovCache();
                Camera camera = _mode.Look.Camera;
                if (camera != null)
                {
                    if (_cameraSaved && _originalNearClip > 0f)
                        camera.nearClipPlane = _originalNearClip;
                    // The same restore MatchMode's private
                    // RestoreCamera does at round setup; doing it
                    // here too means a cleanup that never reaches
                    // setup cannot leave the menu camera inside a
                    // bot. The human viewmodel root was restored by
                    // the driver exactly as found.
                    camera.transform.localPosition = Vector3.zero;
                    camera.transform.localRotation = Quaternion.identity;
                }
            }
            _cameraSaved = false;
        }

        private void OnDisable()
        {
            StopSpectating(true);
        }

        // ---- panel ------------------------------------------------------------

        private void EnsurePanel()
        {
            if (_root != null) return;
            GameObject canvas = Ui5.Canvas("Spectate5 Canvas", transform);
            Image panel = Ui5.Image("Spectate5 Panel", canvas.transform,
                Ui5.Panel, new Vector2(0f, -430f), new Vector2(760f, 150f));
            panel.raycastTarget = false;
            _root = panel.gameObject;
            _title = Ui5.RawText("Title", panel.transform, "", 30,
                TextAnchor.MiddleCenter, new Vector2(0f, 42f),
                new Vector2(720f, 44f));
            _line = Ui5.RawText("Line", panel.transform, "", 24,
                TextAnchor.MiddleCenter, new Vector2(0f, -2f),
                new Vector2(720f, 40f));
            _hint = Ui5.RawText("Hint", panel.transform, "", 18,
                TextAnchor.MiddleCenter, new Vector2(0f, -48f),
                new Vector2(720f, 32f));
            _hint.color = Ui5.Muted;
            _root.SetActive(false);
        }

        private void RefreshPanel()
        {
            if (!_active && _choice.Mode == SpectateMode5.None) return;
            EnsurePanel();
            // Live team-mate numbers, re-read into the filtered
            // panel; the choice itself (who may be shown) does not
            // change here.
            if (_choice.Mode == SpectateMode5.Teammate &&
                _choice.Panel != null)
            {
                MatchActorRuntime actor = _mode.ActorById(_choice.TargetId);
                if (actor != null && actor.State != null &&
                    _mode.Human != null &&
                    actor.State.Team == _mode.Human.Team)
                    FillTeamMate(_choice.Panel, actor);
            }
            SpectateActorInfo5 p = _choice.Panel;
            string stamp = (int)_choice.Mode + "|" + _choice.TargetId + "|" +
                           Localization.CurrentLanguage +
                           (p == null ? "" : "|" + p.Health + "|" + p.Armor +
                            "|" + p.WeaponId + "|" + p.Ammo + "|" +
                            p.Reserve + "|" + p.Reloading + "|" +
                            p.DisplayName);
            _root.SetActive(_active);
            if (stamp == _panelStamp) return;
            _panelStamp = stamp;
            if (_choice.Mode == SpectateMode5.Teammate && p != null)
            {
                _title.text = Localization.Format("spectate.watching",
                    p.DisplayName);
                string ammo = p.Ammo >= 0
                    ? p.Ammo + " / " + Mathf.Max(0, p.Reserve) : "—";
                _line.text = Localization.Get("hud.health") + " " + p.Health +
                             "    " + Localization.Get("hud.armor") + " " +
                             p.Armor + "    " +
                             DisplayNames.WeaponName(p.WeaponId) + "    " +
                             ammo +
                             (p.Reloading
                                 ? "    " + Localization.Get("hud.reloading")
                                 : "");
                _hint.text = Localization.Format("spectate.hint", "←/→") +
                             "    " +
                             Localization.Get("spectate.first_person");
            }
            else
            {
                // Whole team dead: frozen death view, and the words
                // say only that nobody is left. No killer name, no
                // enemy health, no enemy weapon.
                _title.text = Localization.Get("spectate.title");
                _line.text = Localization.Get("spectate.no_teammates");
                _hint.text = "";
            }
        }
    }
}
