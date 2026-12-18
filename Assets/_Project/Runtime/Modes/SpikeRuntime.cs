using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using FpsTraining.MatchUI;
using FpsTraining.Stage5;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>
    /// Stage-3 device runtime: bodies and senses around the pure
    /// SpikeController. MatchMode drives BeforeTick/AfterTick around the
    /// one match tick; this component's Update only presents (model,
    /// light, pooled effects, flash). Slot ownership is the
    /// InventoryController (patch v2 item 4): 1/2/3/4/Q/wheel are
    /// requests it always honours, switching cancels a channel instead
    /// of the input being eaten, and ReleaseLocks is the one door that
    /// clears weapon/movement/channel locks. Planting holds 4 once
    /// the device is out, and the fire button too unless the setting
    /// says 4-only (PlantInputLogic); a 4 press with the device out
    /// only arms the swap-back, which fires on release if that press
    /// never planted (SpikeKeyHoldTracker), so tap-4 swaps back and
    /// hold-4 plants. Defuse
    /// holds F (configurable to hold-4), G drops the item in hand
    /// including the device, H still drops a carried device, and any
    /// open panel refuses a channel, so a channel can never run
    /// behind a menu. Fire and selection locks are decoupled: the
    /// device locks fire only, never switching.
    /// </summary>
    public sealed class SpikeRuntime : MonoBehaviour
    {
        public MatchMode Mode { get; private set; }
        public SpikeConfig Config { get; private set; }
        public SpikeController Controller { get; private set; }
        public readonly SpikeBotBehavior Bots = new SpikeBotBehavior();
        /// <summary>Derived from the inventory, never stored twice:
        /// the device is out exactly when slot 4 is current.</summary>
        public bool HumanEquipped { get { return _inventory.SpikeEquipped; } }
        public InventoryController Inventory { get { return _inventory; } }
        public bool DrillMode { get; private set; }
        public bool UsingStub { get { return Mode != null && Mode.Match != null && !(Mode.Match.Spike is SpikeController); } }
        public int ExplosionKills { get; private set; }
        public float LastExplosionFrameMs { get; private set; }
        /// <summary>Real-window probe only: submits the same held-key
        /// intention a human key would, through the real predicates.</summary>
        public System.Action ProbeTick;

        private SpikeAudio _audio;
        private GameObject _world, _firstPerson;
        private Light _beepLight, _flashLight;
        // Lazy: MaterialPropertyBlock may not be created in a
        // MonoBehaviour constructor (stage5 real-machine find).
        private MaterialPropertyBlock _block;
        private Renderer _worldRenderer;
        private float _pulse, _equipAt = -10f, _dropAt = -10f, _boomAt = -10f;
        private Vector3 _boomAt3;
        private ParticleSystem[] _particles;
        private GameObject _shockwave;
        private Image _flash;
        private LineRenderer _coreRing, _outerRing;
        private bool _rings;
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private bool _built;
        private int _lockGeneration = -1;
        private readonly InventoryController _inventory =
            new InventoryController();
        /// <summary>Slot-4 press/hold resolution (tap swaps back on
        /// release, hold plants). Fed once per selection tick.</summary>
        private readonly SpikeKeyHoldTracker _spikeKey =
            new SpikeKeyHoldTracker();
        /// <summary>Probe/debug: a 4 press is armed and will swap
        /// back on release unless it plants first.</summary>
        public bool SpikeKeyTogglePending
        {
            get { return _spikeKey.TogglePending; }
        }

        /// <summary>The plant hold exactly as the HUD must say it:
        /// the slot key always, plus the fire button when the
        /// setting allows it. One builder for FillHud, the drill
        /// banner and MatchHud5's objective prompt, so the prompt
        /// can never promise a key the channel logic ignores
        /// (the b21 bug: objective said hold-4, logic wanted fire).</summary>
        public string PlantKeyLabel()
        {
            string slot = KeyBindings.Display(
                KeyBindings.For(BindableAction.SlotSpike));
            return PlantInputLogic.FirePlants(_inventory.Config.PlantInput)
                ? MouseBindings.Display(MouseBindings.Fire) + " / " + slot
                : slot;
        }

        public void Bind(MatchMode mode, SpikeConfig config)
        {
            Mode = mode;
            Config = config != null ? config : SpikeConfig.CreateDefault();
            Config.ShowNumericCountdown =
                PlayerPrefs.GetInt("spike.numeric", Config.ShowNumericCountdown ? 1 : 0) == 1;
            Config.EventPrompts =
                PlayerPrefs.GetInt("spike.prompts", Config.EventPrompts ? 1 : 0) == 1;
            Bots.Bind(this);
            _inventory.ApplyConfig(InventorySettings.Load());
            _inventory.EquipSecondsFor = slot =>
                slot == InventorySlot.Spike
                    ? Config.EquipSeconds
                    : Mode != null && Mode.Weapons != null
                        ? Mode.Weapons.EquipSecondsForSlot((int)slot)
                        : 0f;
            EnsureBuilt();
            _audio.Volume = Config.DeviceVolume;
            _audio.Occlusion = Config.SoundOcclusion;
        }

        /// <summary>A fresh controller per match, events wired once.</summary>
        public SpikeController CreateController(int ticksPerSecond)
        {
            Controller = new SpikeController(Config, ticksPerSecond);
            Controller.ChannelStarted += OnChannelStarted;
            Controller.Planted += OnPlanted;
            Controller.Defused += OnDefused;
            Controller.Detonated += OnDetonated;
            Controller.Beeped += OnBeep;
            Controller.DroppedAt += at => { _dropAt = Time.time; if (!Mode.SuppressPresentation) _audio.Drop(at);
                Mode.Ai.EmitSound(at, 16f, ContactSource.AudioSpike, (int)Mode.Match.AttackingTeam, true); };
            Controller.PickedUp += id =>
            {
                MatchActorRuntime a = Mode.ActorById(id);
                if (a != null) { if (!Mode.SuppressPresentation) _audio.Pickup(Mode.ActorPosition(a));
                    Mode.Ai.EmitSound(Mode.ActorPosition(a), 14f, ContactSource.AudioSpike, (int)a.State.Team, true); }
            };
            DrillMode = false; ExplosionKills = 0;
            _inventory.OnRoundReset(false, true, false, Time.time);
            Bots.ResetRound();
            return Controller;
        }

        public void OnRoundSetup()
        {
            _spikeKey.Cancel();
            Bots.ResetRound();
            ReleaseLocks("round reset");
            PlayerState human = Mode != null ? Mode.Human : null;
            InventoryResult reset = _inventory.OnRoundReset(
                human != null && human.Primary != null,
                human != null && human.Sidearm != null,
                Controller != null && Controller.CarrierPlayerId == 0,
                Time.time);
            ApplyInventoryResult(reset);
            if (_world != null) _world.SetActive(false);
            if (_firstPerson != null) _firstPerson.SetActive(false);
            if (_shockwave != null) _shockwave.SetActive(false);
            if (_particles != null)
                for (int i = 0; i < _particles.Length; i++)
                    _particles[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_flash != null) _flash.color = new Color(1f, 1f, 1f, 0f);
            if (Mode != null && Mode.Weapons != null) Mode.Weapons.SetViewmodelVisible(true);
        }

        public void Cleanup()
        {
            OnRoundSetup();
            DrillMode = false;
        }

        /// <summary>The one lock-release door (patch v2 item 4):
        /// inventory weapon/movement/channel locks, the device
        /// channel itself and the motor lock all clear together, and
        /// fire/selection focus is recomputed from the slot now in
        /// hand. Cancel, leaving a zone, switching, death, round
        /// reset, pickup and drop all pass through here or through
        /// ApplyInventoryResult's cancel path. Idempotent.</summary>
        public void ReleaseLocks(string reason)
        {
            _inventory.ReleaseLocks(Time.time);
            if (Controller != null && !UsingStub)
                Controller.CancelChannelOf(0);
            if (Mode != null && Mode.Motor != null)
                Mode.Motor.MovementLock = MovementLock.None;
            if (Mode != null && Mode.Weapons != null)
                Mode.Weapons.SetViewmodelVisible(!HumanEquipped);
            if (Mode != null)
                Mode.RefreshInputFocus();
        }

        /// <summary>Settings UI saved new inventory options: reload
        /// them into the live controller.</summary>
        public void RefreshInventoryConfig()
        {
            _spikeKey.Cancel();
            _inventory.ApplyConfig(InventorySettings.Load());
        }

        /// <summary>Execute an inventory decision: cancel the channel
        /// it superseded, draw the weapon slot it chose (the device
        /// slot only hides the gun - WeaponController keeps the last
        /// weapon raised underneath), drop buffered fire intent when
        /// leaving the device, and recompute input focus.</summary>
        public void ApplyInventoryResult(InventoryResult result)
        {
            if (result.CancelChannel)
            {
                if (Controller != null && !UsingStub)
                    Controller.CancelChannelOf(0);
                if (Mode != null && Mode.Motor != null)
                    Mode.Motor.MovementLock = MovementLock.None;
            }
            if (result.Changed && Mode != null && Mode.Weapons != null)
            {
                if (result.To == InventorySlot.Spike)
                {
                    _equipAt = Time.time;
                    Mode.Weapons.ExitAim();
                    Mode.Weapons.SetViewmodelVisible(false);
                    if (Mode.Input != null)
                        Mode.Input.ClearFireIntent();
                }
                else
                {
                    Mode.Weapons.EquipLoadoutSlot((int)result.To);
                    Mode.Weapons.SetViewmodelVisible(true);
                    if (result.From == InventorySlot.Spike &&
                        Mode.Input != null)
                        Mode.Input.ClearFireIntent();
                }
            }
            if ((result.Changed || result.CancelChannel) && Mode != null)
                Mode.RefreshInputFocus();
        }

        /// <summary>Mirror match-layer occupancy into the inventory
        /// and repair the hand if the held item vanished (planted,
        /// refunded, carrier changed).</summary>
        private void SyncInventory()
        {
            if (Mode == null)
                return;
            PlayerState human = Mode.Human;
            if (human == null)
                return;
            InventoryResult sync = _inventory.SyncOccupancy(
                human.Primary != null, human.Sidearm != null,
                !UsingStub && Controller != null &&
                    Controller.CarrierPlayerId == 0,
                Time.time);
            ApplyInventoryResult(sync);
        }

        /// <summary>MatchMode bought and drew a weapon slot.</summary>
        public void NotifyExternalEquip(int weaponSlot)
        {
            SyncInventory();
            ApplyInventoryResult(_inventory.ForceCurrent(
                (InventorySlot)weaponSlot, Time.time));
        }

        /// <summary>MatchMode picked a weapon up. Manual F draws it;
        /// auto-pickup into an empty slot only draws when the knife
        /// was in hand (autoEquip false keeps the current gun out).</summary>
        public void NotifyWeaponPickup(int weaponSlot,
            bool autoEquip = true)
        {
            ApplyInventoryResult(_inventory.OnPickup(
                (InventorySlot)weaponSlot, Time.time, autoEquip));
            SyncInventory();
        }

        public void NotifyHumanDeath()
        {
            _spikeKey.Cancel();
            // Model falls back to the best weapon; a corpse draws
            // nothing, so only the channel/lock half is executed.
            _inventory.OnDeath(Time.time);
            ReleaseLocks("death");
        }

        /// <summary>F would both pick up and defuse: defuse wins.
        /// True only when the defuse key really is the pickup key
        /// (hold-interact mode) and a defuse could start here.</summary>
        public bool DefusePriorityActive()
        {
            if (UsingStub || Controller == null ||
                _inventory.Config.DefuseInput != DefuseInputMode.HoldInteract ||
                Controller.Phase != SpikePhase.Planted)
                return false;
            PlayerState human = Mode.Human;
            return human != null && human.Alive &&
                   human.Side == MatchSide.Defense &&
                   Vector3.Distance(Mode.Motor.SimulationPosition,
                       Controller.DevicePosition) <=
                       Config.DefuseRadiusMetres;
        }

        // ---- spatial facts -------------------------------------------------

        public bool SiteAt(Vector3 world, out int site)
        {
            site = -1;
            if (Mode.Map == null) return false;
            for (int i = 0; i < Mode.Map.PlantZones.Count; i++)
                if (Mode.Map.PlantZones[i].ContainsWorld(world + Vector3.up * 0.6f) ||
                    Mode.Map.PlantZones[i].ContainsWorld(world + Vector3.up * 0.1f))
                {
                    site = (int)Mode.Map.PlantZones[i].Site;
                    return true;
                }
            return false;
        }

        public Vector3 GroundSnap(Vector3 at)
        {
            Vector3 snapped;
            return TryGround(at, out snapped) ? snapped : at;
        }

        public bool TryGround(Vector3 at, out Vector3 ground)
        {
            ground = at;
            int n = Physics.RaycastNonAlloc(at + Vector3.up * 2.5f, Vector3.down,
                _hits, 12f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                if (_hits[i].collider.GetComponentInParent<MatchActorTag>() != null)
                    continue;
                if (_hits[i].distance < best)
                {
                    best = _hits[i].distance;
                    ground = _hits[i].point;
                    found = true;
                }
            }
            return found;
        }

        public bool PlantSpotFor(int round, Vector3 from, out Vector3 spot)
        {
            // Seeded-by-round site, nearest spot of that site: bots vary
            // by round without pretending to read the defence.
            spot = from;
            if (Mode.Map == null) return false;
            MapRegion want = round % 2 == 0 ? MapRegion.SiteB : MapRegion.SiteA;
            float best = float.MaxValue; bool found = false;
            for (int i = 0; i < Mode.Map.Nodes.Count; i++)
            {
                TacticalNode node = Mode.Map.Nodes[i];
                if (node.Type != TacticalNodeType.PlantSpot || node.Region != want)
                    continue;
                float d = Vector3.Distance(from, node.transform.position);
                if (d < best) { best = d; spot = node.transform.position; found = true; }
            }
            return found;
        }

        public bool DefuseSpotNear(Vector3 device, out Vector3 spot)
        {
            spot = device;
            if (Mode.Map == null) return false;
            float best = float.MaxValue; bool found = false;
            for (int i = 0; i < Mode.Map.Nodes.Count; i++)
            {
                TacticalNode node = Mode.Map.Nodes[i];
                if (node.Type != TacticalNodeType.DefuseSpot) continue;
                float d = Vector3.Distance(device, node.transform.position);
                if (d < best) { best = d; spot = node.transform.position; found = true; }
            }
            return found;
        }

        public Vector3 PlantSpotOfSite(int site)
        {
            MapRegion want = site == 0 ? MapRegion.SiteA : MapRegion.SiteB;
            for (int i = 0; i < Mode.Map.Nodes.Count; i++)
                if (Mode.Map.Nodes[i].Type == TacticalNodeType.PlantSpot &&
                    Mode.Map.Nodes[i].Region == want && !Mode.Map.Nodes[i].Hidden)
                    return Mode.Map.Nodes[i].transform.position;
            return Mode.Map.ToWorld(Vector3.zero);
        }

        // ---- fixed tick ------------------------------------------------------

        public void BeforeTick()
        {
            MatchStateMachine match = Mode.Match;
            if (match == null || Controller == null) return;
            if (UsingStub)
            {
                // Debug stub: no device logic, but slot selection
                // must keep working and queues must not go stale.
                if (!match.Settings.BotOnlyMatch &&
                    match.Phase != MatchPhase.Halftime &&
                    match.Phase != MatchPhase.MatchEnd)
                    HumanSelection();
                else
                    DrainSelectionQueues();
                return;
            }
            if (match.Phase != MatchPhase.RoundLive)
            {
                // Buy and round-end still switch slots (they always
                // could); halftime/match-end drain selection so a
                // press made there cannot switch a weapon later.
                if ((match.Phase == MatchPhase.BuyPhase ||
                     match.Phase == MatchPhase.RoundEnd) &&
                    !match.Settings.BotOnlyMatch)
                    HumanSelection();
                else
                {
                    DrainSelectionQueues();
                    if (_inventory.Channel != InventoryChannel.None)
                        ReleaseLocks("phase change");
                }
                return;
            }
            Bots.Enabled = !DrillMode && !Mode.TacticalEnabled; // stage 4 owns bots; no double movement
            if (!match.Settings.BotOnlyMatch) HumanInput();
            else DrainSelectionQueues();
            if (ProbeTick != null) ProbeTick();
            Bots.Tick();
            Pickups();
        }

        private void DrainSelectionQueues()
        {
            // A press armed before a panel/phase change must not
            // swap weapons when the key happens to come up later.
            _spikeKey.Cancel();
            InputSampler input = Mode.Input;
            if (input == null)
                return;
            input.ConsumeSlot();
            input.ConsumeScrollSteps();
            input.TryConsumeSpikeSlotPress();
            input.TryConsumePreviousWeapon();
            input.TryConsumeCycleSidearm();
        }

        /// <summary>Slot requests only, shared by buy and live
        /// phases. Every queued press is consumed and answered in a
        /// fixed order; none is dropped because a lock is held -
        /// switching is what cancels locks. V keeps its old match
        /// meaning: with the device out it steps back to the gun.
        /// The slot-4 press is the one exception to answering on
        /// the press tick (b21): with the device already out it
        /// arms SpikeKeyHoldTracker instead of toggling at once,
        /// so holding the key can plant; the swap-back then fires
        /// on release if the press never planted. Any other
        /// selection input supersedes an armed press.</summary>
        private void HumanSelection()
        {
            PlayerState human = Mode.Human;
            InputSampler input = Mode.Input;
            if (human == null || !human.Alive || Mode.PanelsOpen)
            {
                // Opus P1-4: an armed slot-4 press must not survive
                // a panel/death - its release would swap weapons
                // the player never asked for.
                _spikeKey.Cancel();
                DrainSelectionQueues();
                if (_inventory.Channel != InventoryChannel.None)
                    ReleaseLocks(human == null || !human.Alive
                        ? "death" : "panel open");
                return;
            }
            SyncInventory();
            float now = Time.time;
            int slot = input.ConsumeSlot();
            if (slot >= 0)
            {
                _spikeKey.Cancel();
                ApplyInventoryResult(_inventory.RequestSlot(
                    (InventorySlot)slot, now));
            }
            if (input.TryConsumeSpikeSlotPress() &&
                _spikeKey.OnPress(HumanEquipped,
                    _inventory.Config.ToggleSpikeReturnsToPrevious, now))
                ApplyInventoryResult(_inventory.RequestSlot(
                    InventorySlot.Spike, now));
            if (input.TryConsumePreviousWeapon())
            {
                _spikeKey.Cancel();
                ApplyInventoryResult(_inventory.RequestPrevious(now));
            }
            if (input.TryConsumeCycleSidearm() && HumanEquipped)
            {
                _spikeKey.Cancel();
                ApplyInventoryResult(_inventory.RequestPrevious(now));
            }
            int steps = input.ConsumeScrollSteps();
            if (steps != 0)
            {
                _spikeKey.Cancel();
                ApplyInventoryResult(_inventory.RequestCycle(steps, now));
            }
            // Release judgement last, with the channel state carried
            // into this tick: a release that ends a plant channel
            // must stay on the device, and a tap (press queued,
            // key already up) swaps back on this same tick.
            if (_spikeKey.OnTick(input.SpikeKeyHeld, HumanEquipped,
                    _inventory.Channel == InventoryChannel.Plant, now))
                ApplyInventoryResult(_inventory.RequestSlot(
                    InventorySlot.Spike, now));
        }

        private void HumanInput()
        {
            PlayerState human = Mode.Human;
            InputSampler input = Mode.Input;
            HumanSelection();
            if (human == null || !human.Alive || Mode.PanelsOpen)
                return;
            if (input.DropSpikePressedThisFrame &&
                Controller.CarrierPlayerId == 0)
            {
                TryDropSpikeItem();
                return;
            }
            // Channel submission. Plant: device out + hold (slot key
            // always, fire too unless the setting is 4-only) + in
            // zone + grounded + equip finished. Defuse: planted + defence +
            // configured hold (F by default). Releasing the hold or
            // leaving the zone/radius releases every lock at once
            // instead of waiting for a missing submission to cancel.
            Vector3 pos = Mode.Motor.SimulationPosition;
            bool defuseHeld =
                _inventory.Config.DefuseInput == DefuseInputMode.HoldInteract
                    ? input.InteractKeyHeld
                    : input.SpikeKeyHeld;
            bool plantHeld = PlantInputLogic.PlantHeld(
                _inventory.Config.PlantInput,
                input.FireHeld, input.SpikeKeyHeld);
            if (Controller.Phase == SpikePhase.Planted &&
                human.Side == MatchSide.Defense && defuseHeld)
            {
                float distance = Vector3.Distance(pos,
                    Controller.DevicePosition);
                if (distance > Config.DefuseRadiusMetres)
                {
                    if (_inventory.Channel == InventoryChannel.Defuse)
                        ReleaseLocks("left defuse radius");
                }
                else if (_inventory.Channel == InventoryChannel.Defuse ||
                         _inventory.BeginChannel(
                             InventoryChannel.Defuse, Time.time))
                {
                    if (!Controller.SubmitDefuse(0, true, true, distance) &&
                        _inventory.Channel == InventoryChannel.Defuse &&
                        Controller.ActiveChannel != SpikeChannel.Defuse)
                        ReleaseLocks("defuse refused");
                }
            }
            else if (HumanEquipped && Controller.CarrierPlayerId == 0 &&
                     plantHeld)
            {
                int site;
                bool inZone = SiteAt(pos, out site);
                if (!inZone || !Mode.Motor.IsGrounded)
                {
                    if (_inventory.Channel == InventoryChannel.Plant)
                        ReleaseLocks("left plant zone");
                }
                else if (_inventory.Channel == InventoryChannel.Plant ||
                         _inventory.BeginChannel(
                             InventoryChannel.Plant, Time.time))
                {
                    // BeginChannel refuses during the equip raise, so
                    // a hold already down (4 and/or fire) plants the
                    // moment the device is up, never before.
                    Controller.SubmitPlant(0, true, site, GroundSnap(pos),
                        Mode.Match.RoundClockTicksRemaining);
                }
            }
            else if (_inventory.Channel != InventoryChannel.None)
            {
                ReleaseLocks("channel input released");
            }
        }

        /// <summary>Drop the carried device in the world (G with the
        /// device out, or H while carrying). Locks release, the best
        /// weapon comes up, and the voluntary-drop grace in
        /// SpikeController keeps the dropper from auto-picking it
        /// straight back up.</summary>
        public bool TryDropSpikeItem()
        {
            if (UsingStub || Controller == null ||
                Controller.CarrierPlayerId != 0)
                return false;
            _spikeKey.Cancel();
            Vector3 at = GroundSnap(Mode.Motor.SimulationPosition +
                Quaternion.Euler(0f, Mode.Look.YawDegrees, 0f) *
                Vector3.forward * 0.7f);
            if (!Controller.VoluntaryDrop(0, at))
                return false;
            ApplyInventoryResult(_inventory.OnDrop(
                InventorySlot.Spike, Time.time));
            SyncInventory();
            return true;
        }

        private void Pickups()
        {
            if (Controller.Phase != SpikePhase.Dropped || !Controller.HasPosition)
                return;
            // Fallen out of the world: back to attacker spawn.
            Vector3 local = Mode.Map.ToLocal(Controller.DevicePosition);
            Vector3 ground;
            if (local.y < Config.FallReturnLocalY ||
                !TryGround(Controller.DevicePosition, out ground))
            {
                Vector3 home = Mode.Map.SpikeSpawn != null
                    ? Mode.Map.SpikeSpawn.transform.position
                    : Mode.Map.ToWorld(Vector3.zero);
                Controller.ReturnDroppedTo(GroundSnap(home));
                return;
            }
            if (!Config.AutoPickup) return;
            for (int i = 0; i < Mode.Actors.Count; i++)
            {
                MatchActorRuntime a = Mode.Actors[i];
                // b19 player setting: auto-pickup off means the
                // HUMAN must press F; bots keep auto-picking. The
                // voluntary-drop grace inside SpikeController is
                // unchanged either way.
                if (a.Id == 0 && !_inventory.Config.AutoPickup)
                    continue;
                // Defence never picks the device up (isAttacker), and
                // the voluntary dropper is held off by the grace in
                // SpikeController; both rules live there, not here.
                if (Controller.TryPickup(a.Id,
                        a.State.Side == MatchSide.Attack, a.State.Alive,
                        Vector3.Distance(Mode.ActorPosition(a),
                            Controller.DevicePosition)))
                {
                    if (a.Id == 0)
                        ApplyInventoryResult(_inventory.OnPickup(
                            InventorySlot.Spike, Time.time, false));
                    break;
                }
            }
        }

        public bool TryManualPickup()
        {
            if (Controller == null || UsingStub || Mode.Human == null) return false;
            // Manual pickup bypasses the voluntary-drop grace by
            // design (a deliberate F), never the side rule.
            bool picked = Controller.TryPickup(0,
                Mode.Human.Side == MatchSide.Attack, Mode.Human.Alive,
                Vector3.Distance(Mode.Motor.SimulationPosition,
                    Controller.DevicePosition), true);
            if (picked)
                ApplyInventoryResult(_inventory.OnPickup(
                    InventorySlot.Spike, Time.time, false));
            return picked;
        }

        public void AfterTick()
        {
            if (Controller == null || Mode.Match == null) return;
            bool humanChannel = !UsingStub &&
                Controller.ActiveChannel != SpikeChannel.None &&
                Controller.ChannelPlayerId == 0 &&
                Mode.Match.Phase == MatchPhase.RoundLive;
            // Sole writer of the player motor lock in Runtime (verified
            // 2026-12-16); registration carries the channel generation so
            // a stale cleanup cannot release a newer channel's lock.
            _lockGeneration = humanChannel ? Controller.Generation : -1;
            Mode.Motor.MovementLock = _lockGeneration >= 0
                ? MovementLock.All : MovementLock.None;
            // Keep the inventory channel lock in step with the real
            // channel (probe submissions included), and release it
            // the tick the real one ends for any reason.
            if (humanChannel && _inventory.Channel == InventoryChannel.None)
                _inventory.BeginChannel(
                    Controller.ActiveChannel == SpikeChannel.Plant
                        ? InventoryChannel.Plant
                        : InventoryChannel.Defuse, Time.time);
            else if (!humanChannel &&
                     _inventory.Channel != InventoryChannel.None &&
                     Mode.Match.Phase == MatchPhase.RoundLive)
                ReleaseLocks("channel ended");
            // Equip lock: normal release when the raise finishes,
            // Tick's deadline+grace as the stuck-lock fallback.
            if (HumanEquipped)
            {
                if (Time.time - _equipAt >= Config.EquipSeconds)
                    _inventory.NotifyEquipComplete();
            }
            else if (Mode.Weapons != null && !Mode.Weapons.IsEquipping)
                _inventory.NotifyEquipComplete();
            if (_inventory.Tick(Time.time))
                Mode.RefreshInputFocus();
            SyncInventory();
            Bots.ApplyAlerts();
        }

        // ---- controller events ----------------------------------------------

        private void OnChannelStarted(SpikeChannel kind, int playerId, bool resumed)
        {
            MatchActorRuntime a = Mode.ActorById(playerId);
            Vector3 at = kind == SpikeChannel.Defuse ? Controller.DevicePosition
                : a != null ? Mode.ActorPosition(a) : Controller.DevicePosition;
            if (!Mode.SuppressPresentation)
            {
                if (kind == SpikeChannel.Plant) _audio.PlantCue(at, Config.ChannelSoundRadiusMetres);
                else _audio.DefuseCue(at, Config.ChannelSoundRadiusMetres, resumed);
            }
            if (Mode.TacticalEnabled)
                Mode.Ai.EmitSound(at, Config.ChannelSoundRadiusMetres,
                    kind == SpikeChannel.Plant ? ContactSource.AudioSpike
                        : ContactSource.AudioDefuse,
                    a != null ? (int)a.State.Team : -1, true);
            else Bots.Alert(at, Config.ChannelSoundRadiusMetres);
        }

        private void OnPlanted(int site, int playerId)
        {
            if (!Mode.SuppressPresentation) _audio.Planted(Controller.DevicePosition, 80f);
            if (!Mode.TacticalEnabled) Bots.Alert(Controller.DevicePosition, Config.ChannelSoundRadiusMetres);
            ReleaseLocks("planted");
            SyncInventory();
            if (Config.EventPrompts)
                Mode.ShowBanner("爆能器已安装 · " + (site == 0 ? "A" : "B") + " 点",
                    "回合计时冻结 · " + Config.DetonationSeconds.ToString("0") + " 秒爆炸");
            Mode.RefreshUiNow();
        }

        private void OnDefused(int playerId)
        {
            if (!Mode.SuppressPresentation) _audio.Defused(Controller.DevicePosition, 80f);
            if (Config.EventPrompts) Mode.ShowBanner("爆能器已拆除", "");
        }

        private void OnBeep(int tier)
        {
            _pulse = 1f;
            if (!Mode.SuppressPresentation) _audio.Beep(Controller.DevicePosition, Config.BeepSoundRadiusMetres, tier);
            // Planted position is public; a beep alerts but is never an
            // enemy contact (it would point at the device, not a person).
            if (Mode.TacticalEnabled)
                Mode.Ai.EmitSound(Controller.DevicePosition,
                    Config.BeepSoundRadiusMetres, ContactSource.AudioSpike, -1, false);
            else Bots.Alert(Controller.DevicePosition, Config.BeepSoundRadiusMetres);
        }

        /// <summary>Synchronous inside the detonation tick, before the
        /// state machine adjudicates: core lethal, linear falloff,
        /// optional wall blocking, killer -1 with weapon "Spike" so the
        /// feed says 爆能器 and no personal kill is credited. Deaths do
        /// count (project decision, public KDA treatment unverified).</summary>
        private void OnDetonated()
        {
            float start = Time.realtimeSinceStartup;
            _boomAt = Time.time;
            _boomAt3 = Controller.DevicePosition;
            if (!Mode.SuppressPresentation) _audio.Explosion(_boomAt3, 120f);
            ExplosionKills = 0;
            for (int i = 0; i < Mode.Actors.Count; i++)
            {
                MatchActorRuntime a = Mode.Actors[i];
                if (!a.State.Alive) continue;
                Vector3 at = Mode.ActorPosition(a);
                float distance = Vector3.Distance(at, _boomAt3);
                int damage = Controller.DamageAt(distance);
                if (damage <= 0) continue;
                if (Config.ExplosionBlockedByWalls &&
                    Physics.Linecast(_boomAt3 + Vector3.up * 0.5f,
                        at + Vector3.up * 1f, ~0, QueryTriggerInteraction.Ignore))
                    continue;
                ActorDamageResult r = Mode.ApplyActorDamage(new ActorDamageRequest
                {
                    AttackerId = -1, VictimId = a.Id, WeaponId = "Spike",
                    RawDamage = damage, Zone = HitZone.Body,
                    Distance = distance, Tick = Mode.Match.CurrentTick,
                    Point = at, Source = BulletSource.Direct
                });
                if (r.Killed) ExplosionKills++;
            }
            if (!Mode.SuppressPresentation) PlayExplosionEffects();
            LastExplosionFrameMs = (Time.realtimeSinceStartup - start) * 1000f;
            if (Config.EventPrompts) Mode.ShowBanner("爆能器爆炸", "");
        }

        // ---- HUD data --------------------------------------------------------

        public void FillHud(MatchHudData d)
        {
            MatchStateMachine match = Mode.Match;
            if (match == null) return;
            if (UsingStub)
            {
                d.DeviceLine = "爆能器（SpikeStub 调试桩）";
                return;
            }
            SpikeController s = Controller;
            PlayerState human = Mode.Human;
            d.DeviceLine = "";
            d.SpikeCarrier = s.CarrierPlayerId == 0;
            d.SpikeEquipped = HumanEquipped;
            if (s.Phase == SpikePhase.Planted)
            {
                float left = s.TicksRemaining / (float)s.TicksPerSecond;
                d.DeviceLine = "◆ 爆能器 " + (s.PlantedSite == 0 ? "A" : "B") + " 点" +
                    (Config.ShowNumericCountdown ? " · " + left.ToString("0.0") + "s"
                        : " · " + new string('●', s.BeepTier + 1));
                if (!Config.ShowNumericCountdown) d.Clock = "◆";
                d.SpikeMapVisible = true;
                d.SpikeKillRadius = true;
            }
            else if (s.Phase == SpikePhase.Dropped)
            {
                d.DeviceLine = human.Side == MatchSide.Attack ? "◆ 爆能器已掉落" : "";
                d.SpikeMapVisible = human.Side == MatchSide.Attack;
            }
            else if (s.CarrierPlayerId == 0)
                d.DeviceLine = HumanEquipped ? "◆ 爆能器（已装备）"
                    : "◆ 爆能器 · " + KeyBindings.Display(KeyBindings.For(BindableAction.SlotSpike)) +
                      " 装备 · " + KeyBindings.Display(KeyBindings.For(BindableAction.DropWeapon)) + " 丢弃";
            else if (s.CarrierPlayerId > 0)
            {
                PlayerState c = match.PlayerById(s.CarrierPlayerId);
                d.DeviceLine = c != null && c.Team == human.Team
                    ? "◆ 携带者 " + c.DisplayName : "";
                d.SpikeMapVisible = c != null && c.Team == human.Team;
                if (d.SpikeMapVisible)
                {
                    MatchActorRuntime a = Mode.ActorById(s.CarrierPlayerId);
                    if (a != null) SetMap(d, Mode.ActorPosition(a));
                }
            }
            if (d.SpikeMapVisible && s.HasPosition &&
                (s.IsPlanted || s.Phase == SpikePhase.Dropped))
                SetMap(d, s.DevicePosition);
            // Channel bar: own channel, or the saved defuse checkpoint.
            if (s.ActiveChannel != SpikeChannel.None && s.ChannelPlayerId == 0)
            {
                d.ChannelVisible = true;
                d.ChannelFraction = s.ChannelFraction;
                d.ChannelLabel = s.ActiveChannel == SpikeChannel.Plant ? "安装中" : "拆除中";
                d.ChannelCheckpoint = s.ActiveChannel == SpikeChannel.Defuse
                    ? s.CheckpointTicks / (float)s.DefuseTicks : -1f;
            }
            else if (s.Phase == SpikePhase.Planted && s.DefuseSavedTicks > 0 &&
                     human.Side == MatchSide.Defense)
            {
                d.ChannelVisible = true;
                d.ChannelFraction = s.ChannelFraction;
                d.ChannelLabel = "已拆除一半（检查点）";
                d.ChannelCheckpoint = s.CheckpointTicks / (float)s.DefuseTicks;
            }
            if (Config.EventPrompts && human.Alive &&
                match.Phase == MatchPhase.RoundLive)
            {
                Vector3 pos = Mode.Motor.SimulationPosition;
                string plantKey = PlantKeyLabel();
                string defuseKey =
                    _inventory.Config.DefuseInput == DefuseInputMode.HoldInteract
                        ? "F"
                        : KeyBindings.Display(KeyBindings.For(BindableAction.SlotSpike));
                if (s.Phase == SpikePhase.Planted && human.Side == MatchSide.Defense &&
                    Vector3.Distance(pos, s.DevicePosition) <= Config.DefuseRadiusMetres)
                    d.Prompt = "按住 " + defuseKey + " 拆除";
                else if (HumanEquipped)
                {
                    int site;
                    d.Prompt = SiteAt(pos, out site)
                        ? (match.RoundClockTicksRemaining >= s.MinPlantRoundTicks
                            ? "按住 " + plantKey + " 安装"
                            : "剩余时间不足，无法开始安装")
                        : "到 A / B 安装区安装";
                }
                else if (s.Phase == SpikePhase.Dropped &&
                         (!Config.AutoPickup ||
                          !_inventory.Config.AutoPickup) &&
                         human.Side == MatchSide.Attack &&
                         Vector3.Distance(pos, s.DevicePosition) <= Config.PickupRadiusMetres)
                    d.Prompt = "F 拾取爆能器";
            }
            if (HumanEquipped) { d.WeaponName = "爆能器"; d.AmmoLine = "4 槽"; }
            // else: WeaponName/AmmoLine stay the gun's, which is back
            // in hand the tick the inventory leaves slot 4.
        }

        private void SetMap(MatchHudData d, Vector3 world)
        {
            Vector2 n = Mode.Map.WorldToMapNormalized(world);
            d.SpikeMapX = Mathf.Clamp01(n.x);
            d.SpikeMapY = Mathf.Clamp01(n.y);
            Rect b = Mode.Map.MapBounds;
            d.SpikeCoreMapRadius = Config.CoreRadiusMetres / b.width;
            d.SpikeOuterMapRadius = Config.OuterRadiusMetres / b.width;
        }

        public string DebugText()
        {
            if (UsingStub) return "爆能器: SpikeStub（调试切换可换回真实）";
            SpikeController s = Controller;
            InventoryDebugSnapshot inv =
                _inventory.GetDebugSnapshot(Time.time);
            return "爆能器 " + s.Phase + " carrier=" + s.CarrierPlayerId +
                " site=" + s.PlantedSite + " pos=" + s.DevicePosition.ToString("0.0") +
                "\n频道 " + s.ActiveChannel + " " + s.ChannelTicks +
                " 检查点存档 " + s.DefuseSavedTicks + "/" + s.CheckpointTicks +
                " 倒计时 " + (s.TicksRemaining / (float)s.TicksPerSecond).ToString("0.00") +
                "s 滴滴档 " + s.BeepTier + " 共 " + s.BeepCount +
                "\n背包 当前=" + inv.Current + " 上一=" + inv.Previous +
                " 槽[主" + (inv.HasPrimary ? "●" : "○") +
                " 副" + (inv.HasSidearm ? "●" : "○") +
                " 刀" + (inv.HasKnife ? "●" : "○") +
                " 爆" + (inv.HasSpike ? "●" : "○") + "]" +
                " 锁[装备" + (inv.EquipLocked ? "●" : "○") +
                " 移动" + (inv.MovementLocked ? "●" : "○") +
                " 武器" + (inv.WeaponLocked ? "●" : "○") + "]" +
                " 频道=" + inv.Channel +
                " 最近输入=" + inv.LastInput + "@" +
                inv.LastInputAt.ToString("0.00") +
                " 4键待切回=" + (_spikeKey.TogglePending ? "●" : "○") +
                " 本次按压已安装=" +
                (_spikeKey.PlantChannelSeen ? "●" : "○") +
                "\nBot: " + Bots.LastAction + (DrillMode ? " · 演练模式" : "");
        }

        // ---- debug / drill ---------------------------------------------------

        public bool DebugVerb(string verb)
        {
            MatchStateMachine match = Mode.Match;
            if (match == null) return false;
            switch (verb)
            {
                case "spike-plant-a": return DebugPlant(0);
                case "spike-plant-b": return DebugPlant(1);
                case "spike-give":
                    if (UsingStub || Controller.IsPlanted) return true;
                    Controller.SetCarrier(0);
                    for (int i = 0; i < match.Players.Count; i++)
                        match.Players[i].HasDevice = match.Players[i].PlayerId == 0;
                    return true;
                case "spike-teleport":
                    Mode.Motor.Teleport(GroundSnap(PlantSpotOfSite(0)) + Vector3.up * 0.05f);
                    return true;
                case "spike-to-device":
                    if (Controller.HasPosition)
                        Mode.Motor.Teleport(GroundSnap(Controller.DevicePosition +
                            Vector3.forward * 1.2f) + Vector3.up * 0.05f);
                    return true;
                case "spike-rings": _rings = !_rings; return true;
                case "spike-stub":
                    if (UsingStub) match.ReplaceSpike(Controller);
                    else match.ReplaceSpike(new SpikeStub());
                    return true;
                case "spike-numeric":
                    Config.ShowNumericCountdown = !Config.ShowNumericCountdown;
                    PlayerPrefs.SetInt("spike.numeric", Config.ShowNumericCountdown ? 1 : 0);
                    PlayerPrefs.Save();
                    return true;
                case "spike-prompts":
                    Config.EventPrompts = !Config.EventPrompts;
                    PlayerPrefs.SetInt("spike.prompts", Config.EventPrompts ? 1 : 0);
                    PlayerPrefs.Save();
                    return true;
                case "spike-drill": StartDrill(); return true;
            }
            return false;
        }

        public bool DebugPlant(int site)
        {
            if (!UsingStub)
                Controller.SetDevicePosition(GroundSnap(PlantSpotOfSite(site)));
            Mode.Match.DebugPlant(site, 0);
            return true;
        }

        /// <summary>Dockyard drill: live round, device in the human's
        /// hands at A, bot device behaviour off. Practice, labelled.</summary>
        public void StartDrill()
        {
            MatchStateMachine match = Mode.Match;
            if (match.Phase == MatchPhase.BuyPhase) match.EndPhaseNow();
            if (match.Phase != MatchPhase.RoundLive || UsingStub) return;
            DrillMode = true;
            if (!Controller.IsPlanted)
            {
                Controller.SetCarrier(0);
                for (int i = 0; i < match.Players.Count; i++)
                    match.Players[i].HasDevice = match.Players[i].PlayerId == 0;
                Mode.Motor.Teleport(GroundSnap(PlantSpotOfSite(0)) + Vector3.up * 0.05f);
                SyncInventory();
                ApplyInventoryResult(_inventory.ForceCurrent(
                    InventorySlot.Spike, Time.time));
            }
            Mode.ShowBanner("爆能器演练",
                "按住 " + PlantKeyLabel() +
                " 安装 · F8 可一键拆/炸/传送");
        }

        public bool ProbeSubmitPlant()
        {
            int site;
            Vector3 pos = Mode.Motor.SimulationPosition;
            return Controller.SubmitPlant(0, SiteAt(pos, out site) && Mode.Motor.IsGrounded, site,
                GroundSnap(pos), Mode.Match.RoundClockTicksRemaining);
        }

        public bool ProbeSubmitDefuse()
        {
            return Controller.SubmitDefuse(0,
                Mode.Human.Side == MatchSide.Defense, Mode.Human.Alive,
                Vector3.Distance(Mode.Motor.SimulationPosition,
                    Controller.DevicePosition));
        }

        public void ForceEquipForProbe()
        {
            _spikeKey.Cancel();
            ApplyInventoryResult(_inventory.ForceCurrent(
                InventorySlot.Spike, Time.time - 1f));
            _equipAt = Time.time - 1f;
            _inventory.NotifyEquipComplete();
        }

        // ---- presentation ------------------------------------------------------

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;
            _audio = new SpikeAudio(transform);
            _world = SpikeArt.BuildDevice("Spike World");
            _worldRenderer = _world.GetComponent<Renderer>();
            _world.SetActive(false);
            GameObject lightGo = new GameObject("Spike Beep Light");
            lightGo.transform.SetParent(_world.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            _beepLight = lightGo.AddComponent<Light>();
            _beepLight.type = LightType.Point;
            _beepLight.range = 9f; _beepLight.intensity = 0f;
            GameObject flashGo = new GameObject("Spike Flash Light");
            flashGo.transform.SetParent(transform, false);
            _flashLight = flashGo.AddComponent<Light>();
            _flashLight.type = LightType.Point;
            _flashLight.range = 60f; _flashLight.intensity = 0f;
            _flashLight.color = new Color(1f, 0.75f, 0.45f);
            _shockwave = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _shockwave.name = "Spike Shockwave";
            Destroy(_shockwave.GetComponent<Collider>());
            Material shock = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            shock.SetColor("_BaseColor", new Color(1f, 0.55f, 0.2f, 0.35f));
            shock.SetFloat("_Surface", 1f);
            shock.renderQueue = 3000;
            _shockwave.GetComponent<Renderer>().sharedMaterial = shock;
            _shockwave.SetActive(false);
            _particles = new[]
            {
                MakeParticles("Spike Fireball", new Color(1f, 0.45f, 0.1f), 90, 14f, 1.6f, 0.9f),
                MakeParticles("Spike Smoke", new Color(0.25f, 0.25f, 0.28f), 60, 6f, 2.4f, 2.2f),
                MakeParticles("Spike Debris", new Color(1f, 0.8f, 0.35f), 120, 22f, 0.12f, 1.4f)
            };
            _coreRing = MakeRing("Spike Core Ring", new Color(1f, 0.2f, 0.1f));
            _outerRing = MakeRing("Spike Outer Ring", new Color(1f, 0.7f, 0.2f));
            GameObject canvasGo = new GameObject("Spike Flash Canvas");
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;
            GameObject imageGo = new GameObject("Flash");
            imageGo.transform.SetParent(canvasGo.transform, false);
            _flash = imageGo.AddComponent<Image>();
            _flash.color = new Color(1f, 1f, 1f, 0f);
            _flash.raycastTarget = false;
            RectTransform rect = _flash.rectTransform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
        }

        private ParticleSystem MakeParticles(string name, Color color, int count,
            float speed, float size, float life)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false; main.loop = false;
            main.startLifetime = life; main.startSpeed = speed;
            main.startSize = size; main.startColor = color;
            main.maxParticles = 300; main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.6f;
            ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
            // Sprites/Default: real alpha + vertex colour (URP unlit at
            // runtime stayed opaque squares in the capture probe).
            r.material = new Material(Shader.Find("Sprites/Default"));
            r.material.mainTexture = SoftDot();
            r.material.color = color;
            r.material.renderQueue = 3000;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            go.name = name + " x" + count;
            return ps;
        }

        private static Texture2D _softDot;
        private static Texture2D SoftDot()
        {
            if (_softDot != null) return _softDot;
            _softDot = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 31.5f;
                _softDot.SetPixel(x, y, new Color(1f, 1f, 1f,
                    Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
            }
            _softDot.Apply();
            return _softDot;
        }

        private LineRenderer MakeRing(string name, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.loop = true; line.positionCount = 64;
            line.startWidth = 0.12f; line.endWidth = 0.12f;
            line.material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            line.material.SetColor("_BaseColor", color);
            line.useWorldSpace = true;
            go.SetActive(false);
            return line;
        }

        private void PlayExplosionEffects()
        {
            int quality = Mathf.Clamp(Config.EffectQuality, 0, 2);
            int[] counts = { 90, 60, 120 };
            for (int i = 0; i < _particles.Length; i++)
            {
                _particles[i].transform.position = _boomAt3 + Vector3.up * 0.6f;
                _particles[i].Emit(counts[i] * (quality + 1) / 3);
            }
            _shockwave.transform.position = _boomAt3 + Vector3.up * 0.6f;
            _shockwave.SetActive(true);
            _flashLight.transform.position = _boomAt3 + Vector3.up * 2f;
        }

        private void EnsureFirstPerson()
        {
            if (_firstPerson != null || Mode.Weapons.ViewmodelParent == null) return;
            _firstPerson = SpikeArt.BuildDevice("Spike First Person");
            Transform parent = Mode.Weapons.ViewmodelParent;
            _firstPerson.transform.SetParent(parent, false);
            int layer = parent.gameObject.layer;
            Transform[] all = _firstPerson.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++) all[i].gameObject.layer = layer;
            _firstPerson.transform.localScale = Vector3.one * 0.34f;
            _firstPerson.SetActive(false);
        }

        private void Update()
        {
            if (Mode == null || Mode.Match == null || Controller == null || !_built || Mode.SuppressPresentation)
                return;
            SpikeController s = Controller;
            bool stub = UsingStub;
            EnsureFirstPerson();
            _pulse = Mathf.Max(0f, _pulse - Time.deltaTime * 5f);
            // First person: equip raise, plant lower, shared glove arms stay.
            bool fp = !stub && HumanEquipped && Mode.Human != null && Mode.Human.Alive;
            if (_firstPerson != null)
            {
                _firstPerson.SetActive(fp);
                if (fp)
                {
                    // Presentation only. Fire/selection locks are
                    // MatchMode.UpdateFocus's single write, derived
                    // from the inventory slot - writing FireInputEnabled
                    // here every frame was half of the original bug.
                    Mode.Weapons.SetViewmodelVisible(false);
                    float raise = Mathf.Clamp01((Time.time - _equipAt) /
                        Mathf.Max(0.05f, Config.EquipSeconds));
                    float lower = s.ActiveChannel == SpikeChannel.Plant &&
                                  s.ChannelPlayerId == 0 ? s.ChannelFraction : 0f;
                    _firstPerson.transform.localPosition = new Vector3(
                        0.14f, -0.30f + raise * 0.07f - lower * 0.07f, 0.52f);
                    _firstPerson.transform.localRotation =
                        Quaternion.Euler(6f + lower * 20f, -18f, 0f);
                }
            }
            // World model: back-carry for bots, dropped fall, planted.
            bool show = false;
            if (!stub)
            {
                if (s.IsPlanted || s.Phase == SpikePhase.Dropped)
                {
                    show = s.HasPosition && s.Phase != SpikePhase.Exploded;
                    float fall = s.Phase == SpikePhase.Dropped
                        ? Mathf.Max(0f, 0.55f - (Time.time - _dropAt) * 2.2f) : 0f;
                    _world.transform.position = s.DevicePosition + Vector3.up * fall;
                    _world.transform.rotation = Quaternion.identity;
                    _world.transform.localScale = Vector3.one;
                }
                else if (s.CarrierPlayerId > 0)
                {
                    MatchActorRuntime a = Mode.ActorById(s.CarrierPlayerId);
                    if (a != null && a.State.Alive)
                    {
                        show = true;
                        float yaw = a.Root.transform.eulerAngles.y;
                        Vector3 back = Quaternion.Euler(0f, yaw, 0f) * Vector3.back;
                        _world.transform.position = Mode.ActorPosition(a) +
                            back * 0.30f + Vector3.up * 0.92f;
                        _world.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                        _world.transform.localScale = Vector3.one * 0.78f;
                    }
                }
            }
            _world.SetActive(show);
            // Beep light: amber to red, pulse on the beep tick.
            if (s.Phase == SpikePhase.Planted)
            {
                float f = s.DetonationTicks > 0
                    ? s.PlantedElapsedTicks / (float)s.DetonationTicks : 0f;
                Color c = Color.Lerp(new Color(1f, 0.65f, 0.15f),
                    new Color(1f, 0.08f, 0.04f), f);
                _beepLight.color = c;
                _beepLight.intensity = 0.6f + _pulse * 3.2f;
                (_block ??= new MaterialPropertyBlock()).SetColor("_EmissionColor", c * (0.15f + _pulse * 0.85f));
                _worldRenderer.SetPropertyBlock(_block);
            }
            else _beepLight.intensity = 0f;
            // b19: no visual channel pose hack. A channelling bot
            // crouches through its motor (capsule + hitboxes via
            // SyncBodyScale); root scale/tilt stay honest.
            // Debug radius rings.
            bool rings = _rings && s.HasPosition && !stub;
            _coreRing.gameObject.SetActive(rings);
            _outerRing.gameObject.SetActive(rings);
            if (rings)
            {
                DrawRing(_coreRing, s.DevicePosition, Config.CoreRadiusMetres);
                DrawRing(_outerRing, s.DevicePosition, Config.OuterRadiusMetres);
            }
            // Explosion presentation: shockwave, flash, shake.
            float boom = Time.time - _boomAt;
            if (boom < 1.4f)
            {
                float radius = Mathf.Lerp(1f, Config.OuterRadiusMetres,
                    Mathf.Clamp01(boom / 0.55f));
                _shockwave.transform.localScale = Vector3.one * radius * 2f;
                // Accessibility (stage 5): reduced flashes keep a dim
                // light and no screen flash; reduced shake is no shake.
                Stage5Settings s5 = Stage5App.Settings;
                bool reduceFlashes = s5 != null && s5.ReduceFlashes;
                bool reduceShake = s5 != null && s5.ReduceScreenShake;
                _flashLight.intensity = Mathf.Max(0f, 6f * (1f - boom / 0.8f)) *
                    (reduceFlashes ? 0.25f : 1f);
                float near = Mode.Human != null
                    ? Mathf.Clamp01(1f - Vector3.Distance(
                        Mode.Motor.SimulationPosition, _boomAt3) / 45f) : 0f;
                _flash.color = new Color(1f, 0.95f, 0.88f, reduceFlashes
                    ? 0f
                    : Mathf.Max(0f, (1f - boom / 0.7f)) * 0.42f * near);
                Camera cam = Mode.Look.Camera;
                if (cam != null)
                {
                    float amp = reduceShake ? 0f : 0.05f * near * Mathf.Max(0f, 1f - boom / 1.1f);
                    cam.transform.localPosition = new Vector3(
                        Mathf.Sin(Time.time * 71f) * amp,
                        Mathf.Cos(Time.time * 83f) * amp, 0f);
                }
            }
            else
            {
                if (_shockwave.activeSelf) _shockwave.SetActive(false);
                _flashLight.intensity = 0f;
                if (_flash.color.a > 0f) _flash.color = new Color(1f, 1f, 1f, 0f);
                Camera cam = Mode.Look != null ? Mode.Look.Camera : null;
                if (cam != null && Mode.Human != null && Mode.Human.Alive)
                    cam.transform.localPosition = Vector3.zero;
            }
        }

        private static void DrawRing(LineRenderer line, Vector3 centre, float radius)
        {
            for (int i = 0; i < line.positionCount; i++)
            {
                float a = i * Mathf.PI * 2f / line.positionCount;
                line.SetPosition(i, centre + new Vector3(
                    Mathf.Sin(a) * radius, 0.25f, Mathf.Cos(a) * radius));
            }
        }
    }
}
