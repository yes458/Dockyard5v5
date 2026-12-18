using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// All six weapons on the 128 Hz tick: slots, equip/reload/bolt timers,
    /// ADS and the Operator scope, hitscan fire and knife swings.
    /// Gunfire traces through PenetrationSolver (wallbang): the
    /// shared hitscan loop every shooter uses, preallocated buffers
    /// and a collider cache, no LINQ, no strings, no per-shot
    /// allocation. The knife keeps its sphere cast, closest hit
    /// only - a wall stops a swing.
    ///
    /// Loadout: slot 1 primary, slot 2 sidearm, slot 3 knife. B cycles the
    /// primary (Vandal, Phantom, Operator) and V the sidearm (Ghost,
    /// Sheriff) and equips it immediately, so every weapon is reachable the
    /// moment the range opens; the wheel steps through slots. Ammunition,
    /// fire cadence and the bolt timer are per weapon, so switching away
    /// and back finds the magazine exactly as it was left. All of that
    /// state - equip, reload, inspect, bolt lockout, cadence, magazines
    /// - lives in WeaponActionStateMachine and nowhere else; this class
    /// feeds it the tick and the player's intent and presents what
    /// changed. The rules that matter here: selection runs before the
    /// timers, so a switch beats a reload completing on the same tick
    /// and never refills; an empty magazine reloads by itself (the
    /// Operator after its bolt, an empty gun switched back to once its
    /// equip finishes); inspect is ended by fire, a swing, a reload or
    /// a switch; and the switch takes the new weapon's EquipTime whole
    /// - a holster pose is presentation inside that time, never seconds
    /// added in front of it.
    ///
    /// A match (2026-12-16) appends a seventh asset, the starting
    /// pistol, and applies an explicit loadout instead: bought slots,
    /// no B / V cycle, a finite reserve the reload really spends. The
    /// six keep their indices, the pistol is in no range list, and
    /// training without a loadout is the game above, unchanged.
    ///
    /// Accuracy is SpreadModel: (base + the speed-ratio movement error,
    /// read off the motor's actual speed with no timer of its own +
    /// per-shot spray) times posture, drawn from a seeded RNG so a spray
    /// is repeatable - area-uniform while moving, centre-biased once
    /// accurate. Recoil is RecoilModel, the stage-3 pattern steps
    /// kicking the real view (vertical step scaled by a grounded run, a
    /// small seeded offset past the deterministic opening), landed after
    /// the shot that earned it; a shot is
    /// built recoil view first, then the cone, then the raycast, so
    /// pulling down genuinely compensates and nothing touches the mouse.
    /// This class is the only thing that ticks recoil and the movement
    /// error, in every FixedUpdate, so their time is simulation time at
    /// any frame rate.
    ///
    /// Aiming follows the player's setting, click or hold, for ADS and the
    /// Operator scope alike. Every forced exit (switch, reload, bolt,
    /// knife, pause, menu, death, mode reset, countdown, changing the
    /// setting itself) goes through ExitAim or the CanAim gate in
    /// UpdateAim, and a forced exit while the button is still down blocks
    /// hold-aim until it is released, so no state can leak back in.
    /// </summary>
    public sealed class WeaponController : MonoBehaviour
    {
        [SerializeField] private WeaponData[] _weapons;
        [SerializeField] private InputSampler _input;
        [SerializeField] private FirstPersonCamera _look;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private EffectsPool _effects;
        [SerializeField] private WeaponViewmodels _viewmodels;
        [SerializeField] private GameSettings _settings;

        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private int[] _primaryIndices;
        private int[] _sidearmIndices;
        private int _knifeIndex;
        private WeaponData[] _rangeWeapons;
        // A match loadout, when one is applied: explicit slot indices
        // into _weapons (the six plus the starting pistol appended), the
        // primary allowed to be absent. Null state is the training range
        // exactly as it was - B / V cycle the six, the reserve is
        // infinite - and nothing here is read until SetMatchLoadout.
        private bool _matchLoadout;
        private int _loadoutPrimary = -1;
        private int _loadoutSidearm = -1;
        private bool _cycleInputEnabled = true;
        private bool _selectionInputEnabled = true;
        private bool _fireInputEnabled = true;
        // Patch v2 item 4: in a match the InventoryController owns
        // slot selection (four slots, spike included) and this
        // controller only executes the equip it is handed. While
        // driven, HandleSelection consumes nothing - the old path
        // consumed and dropped 1/2/3/wheel whenever selection was
        // disabled, which is exactly how the device slot ate them.
        private bool _inventoryDriven;
        private int _previousSlot = 2; // training Q toggle
        private WeaponActionStateMachine _actions;

        // 0 before Awake, as the old field defaulted: capture tools
        // build a controller without running its Awake.
        private int _current { get { return _actions == null ? 0 : _actions.CurrentIndex; } }
        private int _slot; // 0 primary, 1 sidearm, 2 knife
        private int _primaryPosition;
        private int _sidearmPosition;
        private bool _aiming;
        private bool _aimLatched;      // click mode: toggled on
        private bool _holdAimBlocked;  // forced exit with the button still down
        private AimInputMode _appliedAimInputMode;
        private float _aimAmount;
        private readonly MovementErrorState _movementError = new MovementErrorState();
        private PlayerHealth _playerHealth; // tagging subscription, same object
        private SeededRandom _spreadRandom;
        // Its own stream, so the recoil tail can never shift the next
        // bullet's cone draw and a calibration seed keeps its spray.
        private SeededRandom _recoilRandom;
        private int _appliedSpreadSeed;
        private bool _spreadSeedApplied;

        public WeaponData Current { get { return _weapons[_current]; } }

        /// <summary>The six range assets in catalogue order, for the bots
        /// and every training caller: same WeaponData the player fires,
        /// never a copy, and still six when a match has appended the
        /// starting pistol to the controller. That is deliberate - the
        /// bot range picks a random weapon out of this array and its
        /// settings spell 6 as WeaponRandom, so a seventh entry here
        /// would quietly arm training bots with the starting pistol.
        /// Match code asks for AllWeapons or a weapon by id.</summary>
        public WeaponData[] Weapons
        {
            get
            {
                if (_rangeWeapons == null && _weapons != null)
                {
                    List<WeaponData> range = new List<WeaponData>();
                    for (int i = 0; i < _weapons.Length; i++)
                        if (_weapons[i] != null && _weapons[i].InRangeRotation)
                            range.Add(_weapons[i]);
                    _rangeWeapons = range.ToArray();
                }
                return _rangeWeapons;
            }
        }

        /// <summary>Every asset the controller was wired with, in index
        /// order: the six, plus the starting pistol at 6 in a scene built
        /// for a match. Indices into this are the indices the action
        /// state, the viewmodels and CurrentIndex all speak.</summary>
        public WeaponData[] AllWeapons { get { return _weapons; } }
        public int CurrentIndex { get { return _current; } }
        public int Slot { get { return _slot; } }

        /// <summary>The primary in the slot, or null in a match round
        /// that bought none. Training always has one. A HUD drawing this
        /// must null-check it - showing the range's Vandal in a pistol
        /// round would be a lie with a name on it.</summary>
        public WeaponData Primary
        {
            get
            {
                int index = SlotIndex(0);
                return index >= 0 ? _weapons[index] : null;
            }
        }
        public WeaponData Sidearm
        {
            get
            {
                int index = SlotIndex(1);
                return index >= 0 ? _weapons[index] : null;
            }
        }
        public WeaponData Knife { get { return _weapons[_knifeIndex]; } }
        public int Ammo { get { return _actions == null ? 0 : _actions.Ammo; } }

        /// <summary>Rounds behind the magazine in hand. Only a number to
        /// show when FiniteReserve: training reloads forever and this
        /// stays at the issued reserve.</summary>
        public int Reserve { get { return _actions == null ? 0 : _actions.Reserve; } }
        public bool FiniteReserve
        {
            get { return _actions != null && _actions.FiniteReserve; }
        }
        public bool MatchLoadoutActive { get { return _matchLoadout; } }

        /// <summary>The match's one damage door, installed by MatchMode
        /// for exactly the match's lifetime and null everywhere else.
        /// While it is set, a hit on any target is the sink's to judge
        /// (phase, friendly fire, armour, statistics) and TargetHealth
        /// is never damaged directly; a refused hit shows no hitmarker
        /// and rings no event, so a buy-phase trial shot spends the
        /// round and the recoil but never pretends it hurt anybody.</summary>
        public IActorDamageSink DamageSink { get; set; }

        /// <summary>Who owns the rebindable cycle queues. B is not a fixed
        /// key: it is BindableAction.CyclePrimary, rebindable and
        /// persisted, and the sampler queues it. While this is false the
        /// controller does not touch either queue at all, so a match can
        /// consume TryConsumeCyclePrimary itself as its buy-menu toggle
        /// and the player's rebind keeps working; while it is true in a
        /// match the queues are consumed and dropped (a bought loadout
        /// is never cycled), and in training they cycle the six as
        /// always. Entering a match turns it off, leaving turns it back
        /// on and drops whatever was queued, so no press leaks across.
        /// Which contract a match uses is the match's to state.</summary>
        public bool CycleInputEnabled
        {
            get { return _cycleInputEnabled; }
            set { _cycleInputEnabled = value; }
        }

        /// <summary>Slot keys and the wheel in training. Off consumes
        /// and drops them (a buy menu open, a spectator, a dead
        /// player), so nothing queued under a menu switches a weapon
        /// when it closes. Deliberately independent of
        /// FireInputEnabled: the device in hand locks fire, never
        /// selection (patch v2 item 4 - copying one into the other
        /// was the bug). In a match InventoryDriven takes over and
        /// this flag is not consulted.</summary>
        public bool SelectionInputEnabled
        {
            get { return _selectionInputEnabled; }
            set { _selectionInputEnabled = value; }
        }

        /// <summary>The trigger and the knife. Off is a menu, a spectator
        /// or a phase that may not shoot; it is not the damage gate - a
        /// round that may move but not hurt anyone belongs in the one
        /// damage entry, where bots are stopped by the same check.</summary>
        public bool FireInputEnabled
        {
            get { return _fireInputEnabled; }
            set { _fireInputEnabled = value; }
        }
        /// <summary>Match inventory owns selection; see the field.
        /// Toggling drains every selection queue so a press queued
        /// under the old owner cannot fire under the new one.</summary>
        public bool InventoryDriven
        {
            get { return _inventoryDriven; }
            set
            {
                if (_inventoryDriven == value)
                    return;
                _inventoryDriven = value;
                if (_input != null)
                {
                    _input.ConsumeSlot();
                    _input.ConsumeScrollSteps();
                    _input.TryConsumeSpikeSlotPress();
                    _input.TryConsumePreviousWeapon();
                    _input.TryConsumeCycleSidearm();
                }
            }
        }

        /// <summary>Whether a weapon slot (0/1/2) holds anything.</summary>
        public bool HasSlot(int slot)
        {
            return SlotIndex(slot) >= 0;
        }

        /// <summary>Equip seconds of whatever a weapon slot holds,
        /// 0 for an empty slot. The inventory's equip lock reads
        /// this; the action state's own timer still gates the shot.</summary>
        public float EquipSecondsForSlot(int slot)
        {
            int index = SlotIndex(slot);
            return index >= 0 ? _weapons[index].EquipTime : 0f;
        }

        public int LoadoutPrimaryIndex { get { return _matchLoadout ? _loadoutPrimary : -1; } }
        public int LoadoutSidearmIndex { get { return _matchLoadout ? _loadoutSidearm : -1; } }
        public int KnifeIndex { get { return _knifeIndex; } }

        /// <summary>Index of a WeaponIds value, -1 when this scene was
        /// not wired with it (an old scene has no starting pistol, and a
        /// match must find that out loudly at setup, not mid-round).</summary>
        public int IndexOfWeaponId(string weaponId)
        {
            if (_weapons == null || string.IsNullOrEmpty(weaponId))
                return -1;
            for (int i = 0; i < _weapons.Length; i++)
                if (_weapons[i] != null && _weapons[i].WeaponId == weaponId)
                    return i;
            return -1;
        }

        public WeaponData WeaponById(string weaponId)
        {
            int index = IndexOfWeaponId(weaponId);
            return index >= 0 ? _weapons[index] : null;
        }

        public int AmmoAt(int index)
        {
            return _actions == null ? 0 : _actions.AmmoAt(index);
        }

        public int ReserveAt(int index)
        {
            return _actions == null ? 0 : _actions.ReserveAt(index);
        }

        /// <summary>One weapon's ammunition as a value a drop, a round
        /// reset or a save can carry away. Reading it moves nothing.</summary>
        public WeaponAmmoState AmmoStateAt(int index)
        {
            if (_weapons == null || index < 0 || index >= _weapons.Length)
                return new WeaponAmmoState("", 0, 0);
            return new WeaponAmmoState(_weapons[index].WeaponId,
                AmmoAt(index), ReserveAt(index));
        }

        /// <summary>Set one weapon's rounds (a pickup's, a kept weapon's,
        /// a debug grant), clamped to its asset. Call before equipping
        /// it, never under a running reload.</summary>
        public void SetWeaponAmmo(int index, int magazine, int reserve)
        {
            if (_actions != null)
                _actions.SetAmmo(index, magazine, reserve);
        }

        public void ApplyAmmoState(WeaponAmmoState state)
        {
            SetWeaponAmmo(IndexOfWeaponId(state.WeaponId),
                state.Magazine, state.Reserve);
        }

        /// <summary>Full magazine and full reserve for one weapon: a
        /// purchase, or the per-round refill applied weapon by weapon.</summary>
        public void RefillWeaponAmmo(int index)
        {
            if (_actions != null)
                _actions.RefillAmmo(index);
        }

        /// <summary>The mode's reserve policy on its own, for a match
        /// setting that wants finite slots with training ammunition.
        /// SetMatchLoadout already turns it finite by default.</summary>
        public void SetFiniteReserve(bool finite)
        {
            if (_actions != null)
                _actions.SetFiniteReserve(finite);
        }
        public bool IsEquipping { get { return _actions != null && _actions.IsEquipping; } }
        public bool IsReloading { get { return _actions != null && _actions.IsReloading; } }
        public bool IsInspecting { get { return _actions != null && _actions.IsInspecting; } }
        public bool IsCyclingBolt
        {
            get { return _actions != null && _actions.IsCyclingBolt(Time.fixedTime); }
        }

        /// <summary>The 128 Hz action state, read-only, for the
        /// viewmodel: which action, how far through it, empty reload or
        /// not, bolt and interval remaining, and the single Fire overlay
        /// clock. The animation layer samples curves from this and keeps
        /// no combat timer of its own, so its durations are the combat
        /// layer's actual ticks (the Operator's 3.7 s reload is 473.6
        /// ticks and completes on the 474th; the snapshot says so, a
        /// clip length never gets a vote).</summary>
        public WeaponActionSnapshot ActionSnapshot
        {
            get
            {
                return _actions == null ? new WeaponActionSnapshot()
                    : _actions.Snapshot(Time.fixedTime);
            }
        }
        public bool IsScoped
        {
            get { return _aiming && Current.AimMode == WeaponAimMode.Scope; }
        }
        public bool IsAiming { get { return _aiming; } }

        /// <summary>The viewmodel's own ADS travel, 0 to 1, for the
        /// HUD's Vandal frame. The simulation's aim amount above runs
        /// on the weapon's AdsTime and the gun on the rig's blend; a
        /// frame drawn round the gun has to follow the gun.</summary>
        public float AimPresentationAmount
        {
            get { return _viewmodels != null ? _viewmodels.AimBlend : _aimAmount; }
        }

        /// <summary>Incremented on every target hit; the HUD polls it for the
        /// hitmarker, which keeps this class free of UI references/events.</summary>
        public int HitSequence { get; private set; }
        public bool LastHitWasHead { get; private set; }
        public bool LastHitWasKill { get; private set; }
        /// <summary>The last landed hit came through a wall: the
        /// hitmarker colours it apart from a direct hit.</summary>
        public bool LastHitWasThroughWall { get; private set; }
        // One reusable wallbang trace for every shot this
        // controller fires; the solver fills it, nothing allocates.
        private readonly PenetrationTrace _trace =
            new PenetrationTrace();

        /// <summary>Incremented on every shot or swing actually made.
        /// The mode manager diffs it for shots-fired and accuracy.</summary>
        public int ShotSequence { get; private set; }

        /// <summary>Every kill, in order, for the HUD's badge. A ring, not
        /// a last-kill field, so a slow frame holding several ticks drops
        /// no weapon and no level. The sound and the burst do not wait for
        /// a poll: they fire from the shot itself.</summary>
        public KillEventBuffer Kills { get { return _kills; } }

        /// <summary>Every landed hit, guns and knife alike, in order:
        /// the real distance, the staircase step, the whole-number
        /// damage, the armour split and what was left. Damage numbers
        /// and the debug panel poll this ring; nothing recomputes a hit
        /// after the fact.</summary>
        public HitEventBuffer HitEvents { get { return _hitEvents; } }

        private readonly KillEventBuffer _kills = new KillEventBuffer();
        private readonly HitEventBuffer _hitEvents = new HitEventBuffer();
        private readonly ShotEventBuffer _shotEvents = new ShotEventBuffer();
        // Patch v2 mechanisms state (spool/burst), reset on weapon
        // change or after recoveryTime without firing.
        private float _mechSpoolSeconds;
        private float _mechLastShotAt = -100f;
        private int _mechBurstShots;
        private WeaponData _mechWeapon;

        /// <summary>Every gun shot, hit or miss, for history detail and
        /// the calibration wall.</summary>
        public ShotEventBuffer ShotEvents { get { return _shotEvents; } }
        public RecoilModel Recoil { get { return _look.Recoil; } }
        public float AimAmount { get { return _aimAmount; } }

        /// <summary>Restart the spread sequence from a seed (the settings
        /// seed is applied automatically when it changes).</summary>
        public void ReseedSpread(int seed)
        {
            if (_spreadRandom == null)
                _spreadRandom = new SeededRandom(seed);
            else
                _spreadRandom.Reseed(seed);
            if (_recoilRandom == null)
                _recoilRandom = new SeededRandom(seed ^ 0x51F15EED);
            else
                _recoilRandom.Reseed(seed ^ 0x51F15EED);
            _appliedSpreadSeed = seed;
            _spreadSeedApplied = true;
        }
        private KillStreakState _streak;

        /// <summary>No streak, no deadline. Mode starts, restarts and
        /// 1v1 rounds reset through ResetForMode's boundary; the HUD
        /// calls this when the player dies, being the part that can see
        /// PlayerHealth. A peek attempt does not - see
        /// KillStreakBoundary; its window just keeps running. Kills
        /// already in the ring stay: a badge earned by a round-winning
        /// kill should finish showing.</summary>
        public void ResetKillStreak()
        {
            KillStreakLogic.Reset(ref _streak);
        }

        /// <summary>Spread the next shot would have, degrees. Drives the crosshair gap.</summary>
        public float CurrentSpreadDegrees
        {
            get { return CurrentSpread.Total; }
        }

        /// <summary>The next shot's cone taken apart, for the debug panel:
        /// the same breakdown the shot itself will draw from, this
        /// tick's movement snapshot included.</summary>
        public SpreadBreakdown CurrentSpread
        {
            get
            {
                SpreadBreakdown spread = SpreadModel.Compute(Current,
                    _movementError.Current, _motor.IsCrouching,
                    _look.Recoil.ShotsInBurst, _aimAmount);
                // Patch v2: spool cone scale + scoped base spread.
                spread.Total *= WeaponMechanisms.SpoolSpreadMultiplierAt(
                    Current, _mechSpoolSeconds, _aiming);
                if (_aiming && Current.AimMode == WeaponAimMode.Scope)
                {
                    float scopeBase = WeaponMechanisms.ScopeBaseSpread(
                        Current, _movementError.SpeedRatio);
                    spread.Total = Mathf.Max(0f,
                        spread.Total + scopeBase - spread.Base);
                    spread.Base = scopeBase;
                }
                return spread;
            }
        }

        /// <summary>This tick's movement snapshot - speed ratio r over
        /// the weapon's fixed baseline run speed, error coefficient,
        /// grounded - the same one the next shot draws and kicks from,
        /// for the debug panel.</summary>
        public MovementErrorState MovementError
        {
            get { return _movementError; }
        }

        public void Configure(WeaponData[] weapons, InputSampler input, FirstPersonCamera look,
            PlayerMotor motor, EffectsPool effects, WeaponViewmodels viewmodels,
            GameSettings settings = null)
        {
            _weapons = weapons;
            _rangeWeapons = null;
            _input = input;
            _look = look;
            _motor = motor;
            _effects = effects;
            _viewmodels = viewmodels;
            _settings = settings;
        }

        private void Awake()
        {
            if (_settings == null)
                _settings = GetComponent<GameSettings>();
            List<int> primaries = new List<int>();
            List<int> sidearms = new List<int>();
            _knifeIndex = 0;
            for (int i = 0; i < _weapons.Length; i++)
            {
                // The cycle lists are the range's, so a seventh match
                // asset appended to _weapons is in neither: B and V, the
                // calibration wall and the wheel reach the same six they
                // always did, and only a match loadout names the pistol.
                if (_weapons[i].IsMelee) _knifeIndex = i;
                else if (!_weapons[i].InRangeRotation) continue;
                else if (_weapons[i].Category == WeaponCategory.Primary) primaries.Add(i);
                else if (_weapons[i].Category == WeaponCategory.Sidearm) sidearms.Add(i);
            }
            _primaryIndices = primaries.ToArray();
            _sidearmIndices = sidearms.ToArray();
            if (_primaryIndices.Length == 0 || _sidearmIndices.Length == 0)
                Debug.LogError("WeaponController needs at least one primary and one sidearm.");


            _appliedAimInputMode = CurrentAimInputMode;
            ReseedSpread(_settings == null
                ? GameSettings.DefaultSpreadSeed : _settings.SpreadSeed);
            // Start on the first primary, already raised: no equip wait at spawn.
            InitialiseActions(_primaryIndices[0]);
            _slot = 0;
            _viewmodels.SetActiveWeapon(_current, 0.01f, Current.IsMelee);
            ApplyWeaponMovementAndAim();
            // Tagging, the player's head of it: every landed hit on the
            // player slows the motor by its source. Bot bullets are
            // direct today (their raycast stops at walls); the
            // through-wall flag is the reserved penetration seam. The
            // bots' head is TargetHealth.DamagedWithSource, subscribed
            // by whoever owns a bot's motor.
            _playerHealth = GetComponent<PlayerHealth>();
            if (_playerHealth != null)
                _playerHealth.DamagedWithSource += OnPlayerDamaged;
        }

        private void OnDestroy()
        {
            if (_playerHealth != null)
                _playerHealth.DamagedWithSource -= OnPlayerDamaged;
        }

        private void OnPlayerDamaged(BulletSource source, bool killed)
        {
            if (!killed && _motor != null)
                _motor.ApplyTagging(source.ThroughWall);
        }

        /// <summary>Build the action state from the assets and put one
        /// weapon in hand, raised. Awake's own step, public because the
        /// editor capture tools assemble a controller without Awake and
        /// used to write the old ammo/bolt fields by reflection; there
        /// are no such fields any more, and this is the one call that
        /// replaces them.</summary>
        public void InitialiseActions(int currentIndex)
        {
            WeaponActionSpec[] specs = new WeaponActionSpec[_weapons.Length];
            for (int i = 0; i < _weapons.Length; i++)
                specs[i] = SpecFor(_weapons[i]);
            _actions = new WeaponActionStateMachine(specs);
            _actions.SetCurrentReady(currentIndex);
        }

        private void FixedUpdate()
        {
            if (GameState.IsPaused)
                return;

            float now = Time.fixedTime;
            float dt = Time.fixedDeltaTime;

            // Recoil time advances here and nowhere else, before selection,
            // reload or fire can touch it: a shot later in this tick traces
            // this tick's offset, and the reset delay is measured in the
            // same 128 Hz time the fire cadence is. Paused ticks return
            // above, so a pause freezes recoil instead of expiring it.
            _look.Recoil.Tick(dt);

            // The assets, as they stand this tick, then selection before
            // any timer: a switch on the tick a reload would complete
            // cancels it unfilled, and a switch plus a fire press equips
            // and does not fire. Advance then spends the tick and arms an
            // auto-reload an equip or a bolt was holding back.
            for (int i = 0; i < _weapons.Length; i++)
                _actions.UpdateSpec(i, SpecFor(_weapons[i]));
            HandleSelection();
            if ((_actions.Advance(now, dt) &
                    WeaponActionEvents.ReloadStarted) != 0)
                PresentReload();

            // Reload before inspect, both consumed whatever happens, so
            // neither press can leak into a later weapon or tick.
            if (_input.TryConsumeReload())
                StartReload(now);
            if (_input.TryConsumeInspect() && _actions.TryStartInspect(now))
            {
                // The state decided; the viewmodel only shows it. If its
                // own timers are a frame behind and it refuses the pose,
                // the state does not keep an invisible inspect locking
                // the aim for two seconds.
                if (_viewmodels.StartInspect())
                    ExitAim(); // up to be looked at, not aimed
                else
                    _actions.CancelInspect();
            }

            // Changing the setting mid-game (or resetting defaults) drops
            // any aim on the first tick back; the settings screen also
            // calls ExitAim, this is the belt to that braces.
            if (CurrentAimInputMode != _appliedAimInputMode)
            {
                _appliedAimInputMode = CurrentAimInputMode;
            ReseedSpread(_settings == null
                ? GameSettings.DefaultSpreadSeed : _settings.SpreadSeed);
                ExitAim();
            }

            HandleRightClick(now);
            UpdateAim(dt);
            ApplyWeaponMovementAndAim();
            // Movement error on the same tick, before fire: the motor's
            // actual speed over the weapon's fixed baseline run speed,
            // no lag and no recovery timer of its own, so the tick the
            // stop reaches r 0.25 is the tick the shot is accurate.
            _movementError.Tick(Current, _motor.HorizontalSpeed,
                _motor.IsGrounded, _motor.IsCrouching, dt, _motor.Config);
            if (_settings != null && (!_spreadSeedApplied ||
                    _settings.SpreadSeed != _appliedSpreadSeed))
                ReseedSpread(_settings.SpreadSeed);
            HandleFire(now);
            _viewmodels.SyncCombatSnapshot(_actions.Snapshot(now));
        }

        // ---- Selection ----------------------------------------------------------

        private void HandleSelection()
        {
            if (_inventoryDriven)
                return; // the match inventory consumed and decided
            // No device outside a match: drain its press so it cannot
            // leak into one. Q is previous-slot here too.
            _input.TryConsumeSpikeSlotPress();
            if (!_selectionInputEnabled)
            {
                _input.ConsumeSlot();
                _input.ConsumeScrollSteps();
                _input.TryConsumePreviousWeapon();
                if (_cycleInputEnabled)
                {
                    _input.TryConsumeCyclePrimary();
                    _input.TryConsumeCycleSidearm();
                }
                return;
            }
            int slot = _input.ConsumeSlot();
            if (slot >= 0)
                EquipSlot(slot);
            if (_input.TryConsumePreviousWeapon() &&
                _previousSlot != _slot)
                EquipSlot(_previousSlot);

            // Only when this controller owns the queues (see
            // CycleInputEnabled): a match that took them for its buy
            // menu must find the press still there, whichever
            // FixedUpdate Unity runs first.
            bool cyclePrimary = _cycleInputEnabled &&
                _input.TryConsumeCyclePrimary();
            bool cycleSidearm = _cycleInputEnabled &&
                _input.TryConsumeCycleSidearm();
            if (!_matchLoadout && cyclePrimary && _primaryIndices.Length > 0)
            {
                _primaryPosition = (_primaryPosition + 1) % _primaryIndices.Length;
                Equip(_primaryIndices[_primaryPosition], 0);
            }
            if (!_matchLoadout && cycleSidearm && _sidearmIndices.Length > 0)
            {
                _sidearmPosition = (_sidearmPosition + 1) % _sidearmIndices.Length;
                Equip(_sidearmIndices[_sidearmPosition], 1);
            }

            int steps = _input.ConsumeScrollSteps();
            if (steps != 0)
            {
                // Through the slots that exist: all three in training;
                // a pistol round steps sidearm / knife, and a player
                // who dropped both guns (G) has only the knife. Empty
                // slots never eat a wheel notch.
                int[] available = new int[3];
                int count = 0;
                for (int i = 0; i < 3; i++)
                    if (SlotIndex(i) >= 0) available[count++] = i;
                if (count > 0)
                {
                    int at = 0;
                    for (int i = 0; i < count; i++)
                        if (available[i] == _slot) at = i;
                    int next = (at + steps) % count;
                    if (next < 0) next += count;
                    EquipSlot(available[next]);
                }
            }
        }

        /// <summary>What a slot holds right now, -1 for a match primary
        /// nobody bought (and before Awake has built the lists).</summary>
        private int SlotIndex(int slot)
        {
            if (slot == 2)
                return _knifeIndex;
            if (_matchLoadout)
                return slot == 0 ? _loadoutPrimary : _loadoutSidearm;
            if (slot == 0)
                return _primaryIndices != null && _primaryIndices.Length > 0
                    ? _primaryIndices[_primaryPosition] : -1;
            return _sidearmIndices != null && _sidearmIndices.Length > 0
                ? _sidearmIndices[_sidearmPosition] : -1;
        }

        private void EquipSlot(int slot)
        {
            int index = SlotIndex(slot);
            if (index >= 0)
                Equip(index, slot);
        }

        private void Equip(int index, int slot)
        {
            Equip(index, slot, false);
        }

        private void Equip(int index, int slot, bool instant)
        {
            if (index == _current && slot == _slot && !instant)
                return; // tapping the current slot never restarts an equip

            if (instant)
                _actions.SetCurrentReady(index); // spawn: already raised
            else if (!_actions.Equip(index))
                return; // switching cancels a reload, magazine untouched
            if (slot != _slot)
                _previousSlot = _slot;
            _slot = slot;
            ExitAim();
            _aimAmount = 0f;
            _look.Recoil.DropBurst(true);
            _viewmodels.SetActiveWeapon(_current,
                instant ? 0.01f : Current.EquipTime, Current.IsMelee);
            if (!instant)
                _effects.PlayEquip(Current.IsMelee);
        }

        // ---- Match loadout ------------------------------------------------------
        //
        // The seam a match drives, and the whole of it: slots and the
        // reserve policy here, money, rounds and menus elsewhere. Nothing
        // below knows a price, a team or a phase, and nothing above
        // changed for training - the same equip, reload, recoil, spread
        // and viewmodel paths carry whichever asset a slot names, the
        // starting pistol included. A sidearm still never aims: that is
        // WeaponData.CanAimDownSights, by category, not a match rule.

        /// <summary>Apply a bought loadout: primary/sidearm index or -1
        /// for none (a dropped sidearm stays dropped), the knife
        /// always. Categories are checked and a bad
        /// pair changes nothing and returns false, so a catalog bug cannot
        /// put a rifle in the pistol slot. Ammunition is NOT touched -
        /// the caller sets or refills each weapon first, because a kept
        /// weapon, a fresh purchase and a pickup all arrive differently.
        /// If the weapon in hand is no longer in a slot the best remaining
        /// one is raised at once (a round reset, a death, a refund); a
        /// purchase that should draw the new gun calls EquipLoadoutSlot
        /// after this and pays its EquipTime.</summary>
        public bool SetMatchLoadout(int primaryIndex, int sidearmIndex,
            bool finiteReserve = true)
        {
            if (_weapons == null || _actions == null ||
                (sidearmIndex >= 0 &&
                    !IsCategory(sidearmIndex, WeaponCategory.Sidearm)) ||
                (primaryIndex >= 0 &&
                    !IsCategory(primaryIndex, WeaponCategory.Primary)))
                return false;
            if (!_matchLoadout)
            {
                // Entering: hand the cycle queues over clean. Later
                // loadout updates (a purchase, a pickup) touch neither,
                // so a buy press queued this tick survives them.
                _cycleInputEnabled = false;
                if (_input != null)
                {
                    _input.TryConsumeCyclePrimary();
                    _input.TryConsumeCycleSidearm();
                }
            }
            _matchLoadout = true;
            _loadoutPrimary = primaryIndex;
            _loadoutSidearm = sidearmIndex;
            _actions.SetFiniteReserve(finiteReserve);
            if (_current != _loadoutPrimary &&
                _current != _loadoutSidearm && _current != _knifeIndex)
                EquipSlotReady(_loadoutPrimary >= 0 ? 0
                    : _loadoutSidearm >= 0 ? 1 : 2);
            else
                _slot = _current == _knifeIndex ? 2
                    : _current == _loadoutPrimary ? 0 : 1;
            return true;
        }

        /// <summary>By id, for a loadout layer that carries strings and
        /// must not reference Runtime. A null or empty gun id is an
        /// empty slot (no primary bought, or a sidearm dropped with
        /// G); an unknown id is a refusal, not a guess.</summary>
        public bool SetMatchLoadout(string primaryId, string sidearmId,
            bool finiteReserve = true)
        {
            int primary = string.IsNullOrEmpty(primaryId)
                ? -1 : IndexOfWeaponId(primaryId);
            int sidearm = string.IsNullOrEmpty(sidearmId)
                ? -1 : IndexOfWeaponId(sidearmId);
            if ((!string.IsNullOrEmpty(primaryId) && primary < 0) ||
                (!string.IsNullOrEmpty(sidearmId) && sidearm < 0))
                return false;
            return SetMatchLoadout(primary, sidearm, finiteReserve);
        }

        private bool IsCategory(int index, WeaponCategory category)
        {
            return index >= 0 && index < _weapons.Length &&
                _weapons[index] != null &&
                _weapons[index].Category == category;
        }

        /// <summary>Draw a slot the loadout holds, paying its EquipTime:
        /// a purchase, a pickup, a debug grant. False for an empty slot.</summary>
        public bool EquipLoadoutSlot(int slot)
        {
            int index = SlotIndex(slot);
            if (index < 0)
                return false;
            Equip(index, slot);
            return true;
        }

        /// <summary>Spawn with a slot already raised, no equip wait and no
        /// draw sound - a round start, not a switch.</summary>
        public bool EquipSlotReady(int slot)
        {
            int index = SlotIndex(slot);
            if (index < 0)
                return false;
            Equip(index, slot, true);
            ApplyWeaponMovementAndAim();
            return true;
        }

        /// <summary>Back to the training range: the six cycle again, the
        /// reserve is infinite again, and a starting pistol still in hand
        /// is replaced by the range primary rather than left as a seventh
        /// weapon the wheel cannot explain. The match caller owns calling
        /// this on every exit - menu, results, a mode start - because
        /// ResetForMode deliberately does not guess which game it is.</summary>
        public void ClearMatchLoadout()
        {
            if (!_matchLoadout)
                return;
            _matchLoadout = false;
            _loadoutPrimary = -1;
            _loadoutSidearm = -1;
            InventoryDriven = false;
            _cycleInputEnabled = true;
            _selectionInputEnabled = true;
            _fireInputEnabled = true;
            if (_input != null)
            {
                _input.TryConsumeCyclePrimary();
                _input.TryConsumeCycleSidearm();
            }
            if (_actions != null)
                _actions.SetFiniteReserve(false);
            if (_weapons != null && _current >= 0 &&
                _current < _weapons.Length &&
                !_weapons[_current].InRangeRotation)
                EquipSlotReady(0);
            else
            {
                // The range lists remember where B / V left them; point
                // the one in hand at the weapon actually raised, so the
                // HUD's slot names and the gun agree.
                for (int i = 0; _primaryIndices != null &&
                        i < _primaryIndices.Length; i++)
                    if (_primaryIndices[i] == _current)
                        _primaryPosition = i;
                for (int i = 0; _sidearmIndices != null &&
                        i < _sidearmIndices.Length; i++)
                    if (_sidearmIndices[i] == _current)
                        _sidearmPosition = i;
                _slot = _current == _knifeIndex ? 2
                    : _weapons[_current].Category ==
                        WeaponCategory.Primary ? 0 : 1;
            }
        }

        // ---- Aim ------------------------------------------------------------------

        private bool CanAim
        {
            get
            {
                return !IsEquipping && !IsReloading && !IsInspecting &&
                    !IsCyclingBolt && !GameState.ControlsLocked &&
                    WeaponData.CanAimDownSights(Current);
            }
        }

        private AimInputMode CurrentAimInputMode
        {
            get { return _settings == null ? AimInputMode.Click : _settings.AimInputMode; }
        }

        /// <summary>Leave ADS/scope now, whatever asked: switch, reload,
        /// bolt, pause, menu, death, a setting change. The latch goes, the
        /// zoom target goes back to 1 at once (a pause menu must not sit
        /// behind a scoped view), and if the button is still down, hold-aim
        /// stays blocked until it is released so the exit cannot undo
        /// itself. Aim amount eases out in UpdateAim unless the caller
        /// zeroes it for an equip or a reset.</summary>
        /// <summary>Stage 3: the device in hand replaces the gun model.
        /// Only the viewmodel root toggles; actions/ammo are untouched
        /// and the caller also gates fire input.</summary>
        public void SetViewmodelVisible(bool visible)
        {
            if (_viewmodels != null) _viewmodels.SetGunVisible(visible);
        }
        public Transform ViewmodelParent
        {
            get { return _viewmodels != null ? _viewmodels.transform : null; }
        }

        public void ExitAim()
        {
            if ((_aiming || _aimLatched) && _input != null && _input.AimHeld)
                _holdAimBlocked = true;
            _aimLatched = false;
            _aiming = false;
            if (_actions != null && _current >= 0) // Awake has run; before that nothing to unzoom
                ApplyWeaponMovementAndAim();
        }

        private void HandleRightClick(float now)
        {
            // Consumed whatever is in hand and whatever the setting, so a
            // right click made with a rifle out cannot scope, latch or
            // swing the knife after a switch.
            if (!_input.TryConsumeRightPress())
                return;

            if (Current.IsMelee)
            {
                TryKnifeSwing(now, true); // the knife never aims
                return;
            }
            if (CurrentAimInputMode != AimInputMode.Click ||
                !WeaponData.CanAimDownSights(Current))
                return; // hold mode reads the held state in UpdateAim;
                        // a sidearm aims in neither mode

            if (_aimLatched)
                ExitAim();
            else if (CanAim)
                _aimLatched = true;
        }

        private void UpdateAim(float dt)
        {
            if (!_input.AimHeld)
                _holdAimBlocked = false;
            if (!CanAim && (_aiming || _aimLatched))
                ExitAim(); // equip, reload, bolt or countdown always drops it

            bool want = CanAim && (CurrentAimInputMode == AimInputMode.Click
                ? _aimLatched
                : _input.AimHeld && !_holdAimBlocked);
            _aiming = want;

            // No separate scope-settle cone: the specified model is a
            // scoped stationary base of exactly zero, reached as the aim
            // amount completes over the weapon's AdsTime.
            _aimAmount = Mathf.MoveTowards(_aimAmount, _aiming ? 1f : 0f,
                dt / Mathf.Max(0.01f, Current.AdsTime));
        }

        private void ApplyWeaponMovementAndAim()
        {
            WeaponData weapon = Current;
            // The whole profile, not the legacy absolute call: baseline
            // run, the asset's walk / crouch overrides, and the ADS slow
            // with its switch, so the motor and the spread read one set
            // of numbers. Written every tick; the motor ticks first, so
            // a switch lands on the next tick, as PlayerMotor states.
            _motor.SetWeaponProfile(weapon.MovementProfile(_aimAmount));
            float userMultiplier = _settings == null ? 1f
                : weapon.AimMode == WeaponAimMode.Scope
                    ? _settings.ScopeSensitivityMultiplier
                    : _settings.AdsSensitivityMultiplier;
            _look.SetAim(_aiming ? weapon.AdsZoom : 1f,
                _aiming ? SettingsInput.AimSensitivity(
                    weapon.AdsSensitivityMultiplier, userMultiplier) : 1f);
            _viewmodels.SetAimPresentation(_aiming, IsScoped);
        }

        // ---- Firing -----------------------------------------------------------------

        /// <summary>One weapon's action numbers out of its asset. The
        /// inspect length is the animation logic's one duration table,
        /// so the state and the curve can never disagree about it.</summary>
        private WeaponActionSpec SpecFor(WeaponData weapon)
        {
            return new WeaponActionSpec
            {
                IsMelee = weapon.IsMelee,
                MagazineSize = weapon.MagazineSize,
                ReserveAmmo = weapon.ReserveAmmo,
                EquipSeconds = weapon.EquipTime,
                ReloadSeconds = weapon.ReloadTime,
                ReloadPerShellSeconds = weapon.ReloadPerShell
                    ? weapon.ReloadPerShellTime : 0f,
                ReloadShellsPerCycle = weapon.ReloadShellsPerCycle,
                BoltSeconds = weapon.BoltTime,
                // The rig's configured tuning, not the code default: the
                // state and the curve must spend the same seconds.
                InspectSeconds = ViewmodelAnimationLogic.Duration(
                    ViewmodelAnimationKind.Inspect, weapon,
                    _viewmodels != null ? _viewmodels.Tuning
                        : ViewmodelMotionTuning.Default)
            };
        }

        private void StartReload(float now)
        {
            if (_actions.TryStartReload(now))
                PresentReload();
        }

        /// <summary>A reload the state machine has already started,
        /// manual or automatic: aim and burst go, the viewmodel and the
        /// sound follow. Presentation only - the refill is Advance's.</summary>
        private void PresentReload()
        {
            ExitAim();
            _look.Recoil.DropBurst(true);
            _viewmodels.StartReload(Current.ReloadTime, _actions.ReloadEmpty);
            _effects.PlayReload();
        }

        private void HandleFire(float now)
        {
            if (!_fireInputEnabled || !_motor.CanFire)
                return; // a ladder or a fire lock: hands busy, no trigger
            WeaponData weapon = Current;
            bool automatic = weapon.FireMode == WeaponFireMode.Automatic;
            // The knife's light attack may be held; semi-automatic and bolt
            // weapons demand one fresh click per shot.
            bool wantsFire = automatic || weapon.IsMelee ? _input.FireHeld : _input.HasFirePress;
            if (!wantsFire)
                return;
            if (_actions.IsFireBlocked(now) &&
                !_actions.InterruptPerShellReload())
                return;
            // Fire intent ends an inspect at once, even a click a few
            // milliseconds before the interval allows the shot itself.
            if (_actions.CancelInspect())
                _viewmodels.CancelInspect();

            if (weapon.IsMelee)
            {
                TryKnifeSwing(now, false);
                return;
            }

            if (_actions.Ammo <= 0)
            {
                // Normally unreachable: empty reloads by itself. Kept so
                // a hand-edited magazine can never leave a dead trigger.
                _input.ConsumeFirePress();
                _effects.PlayDryClick(); // stage 5D, presentation only
                StartReload(now);
                return;
            }
            if (now < _actions.NextShotTime)
                return; // a slightly early click stays buffered, briefly

            if (!automatic)
                _input.ConsumeFirePress();

            // The interval as aimed when the trigger was pulled, before
            // a bolt or an auto-reload can drop the aim under it. The
            // anchor itself is the state machine's, unchanged.
            // Patch v2 interval: spool ramp / ADS burst replace the
            // plain interval; everything else keeps SpreadModel's.
            if (_mechWeapon != weapon ||
                now - _mechLastShotAt > weapon.recoveryTime)
            {
                _mechSpoolSeconds = 0f;
                _mechBurstShots = 0;
                _mechWeapon = weapon;
            }
            float interval = SpreadModel.FireInterval(weapon, _aiming);
            if (weapon.HasSpool)
                interval = WeaponMechanisms.SpoolIntervalAt(weapon,
                    _mechSpoolSeconds, _aiming);
            if (_aiming && WeaponMechanisms.BurstsWhileAiming(weapon))
            {
                _mechBurstShots++;
                interval = WeaponMechanisms.BurstDelayAfterShot(weapon,
                    _mechBurstShots);
                if (WeaponMechanisms.BurstComplete(weapon, _mechBurstShots))
                    _mechBurstShots = 0;
            }
            else _mechBurstShots = 0;
            _mechSpoolSeconds += interval;
            _mechLastShotAt = now;
            Shoot(now, weapon, interval, automatic);
        }

        private void Shoot(float now, WeaponData weapon, float interval,
            bool automatic)
        {
            ShotSequence++;
            // The order the specification names: recoil view first (the
            // camera already carries the pattern offset, so a pull-down
            // has genuinely moved this direction), then the seeded cone
            // around it, then the raycast, then the existing damage.
            _look.ApplyView();
            Transform view = _look.Camera.transform;
            Vector3 origin = view.position;
            SpreadBreakdown spread = CurrentSpread;
            int burstIndex = _look.Recoil.ShotsInBurst;
            Vector2 offset = SpreadModel.SampleOffset(_spreadRandom, weapon,
                spread.Total, _movementError.ErrorCoefficient,
                _movementError.IsGrounded);
            Vector3 direction = SpreadModel.ApplyCone(view.forward, view.right,
                view.up, offset);

            // Wallbang: one shared trace - layers measured and
            // passed by tier, actors settled in distance order,
            // damage read at total travel and scaled by the layers'
            // retention. Decals/particles come from the trace; the
            // tracer below runs muzzle to the trace end in one
            // segment, unbroken through walls.
            PenetrationSolver.Trace(_trace, origin, direction,
                weapon.Range, weapon, PenetrationConfig.Current,
                transform, float.MaxValue, HitZone.Body,
                DamageSink != null && !DamageSink.FriendlyFireEnabled
                    ? (int)DamageSink.HumanTeam
                    : PenetrationSolver.SkipTeamNone);
            Vector3 end = _trace.EndPoint;
            _effects.SpawnPenetrationFeedback(_trace, direction);

            int zone = -1;
            float hitDistance = 0f;
            bool throughWallHit = false;
            for (int i = 0; i < _trace.ActorHitCount; i++)
            {
                PenetrationActorHit actor = _trace.ActorHits[i];
                if (actor.Hitbox == null || actor.Hitbox.Target == null)
                    continue;
                if (zone < 0)
                {
                    zone = (int)actor.Zone;
                    hitDistance = actor.Distance;
                }
                throughWallHit |= actor.ThroughWall;
                ApplyHit(actor, weapon, direction, origin,
                    spread.Total, burstIndex);
            }
            _shotEvents.Add(new ShotEvent
            {
                WeaponIndex = _current,
                WeaponName = weapon.DisplayName,
                BurstIndex = burstIndex,
                BaseSpread = spread.Base,
                MovementSpread = spread.Movement,
                SpraySpread = spread.Spray,
                SpreadDegrees = spread.Total,
                SpreadOffset = offset,
                RecoilOffset = _look.Recoil.Offset,
                Origin = origin,
                Direction = direction,
                Point = end,
                HasHit = _trace.SegmentCount > 0 ||
                    _trace.ActorHitCount > 0,
                Zone = zone,
                Distance = hitDistance,
                Aiming = _aiming,
                Time = Time.fixedTimeAsDouble,
                Penetrations = _trace.PenetrationCount,
                ThroughWallHit = throughWallHit
            });

            _effects.SpawnTracer(_viewmodels.CurrentMuzzle.position, end);
            _effects.PlayShot(weapon.Sound, weapon.ShotVolume, weapon.ShotPitch);
            _viewmodels.Kick(weapon.ViewmodelKick);

            WeaponActionEvents events =
                _actions.CommitShot(now, interval, automatic);

            // Recoil lands after the shot, so shot one is never thrown off
            // by it. ADS scales this one pattern step only, so aiming or
            // unaiming mid-spray never snaps the accumulated offset. A
            // grounded run scales the vertical step alone (the rifles'
            // 1.8 at r 1), and the seeded tail rides past the asset's
            // deterministic opening. Crouching is not in here: posture
            // tightens spread only, and a crouch is under the walk ratio
            // the running scale eases in from.
            _look.Recoil.OnShot(weapon,
                Mathf.Lerp(1f, weapon.AdsRecoilMultiplier, _aimAmount),
                RecoilModel.RunningVerticalRecoilScale(weapon,
                    _movementError.SpeedRatio, _movementError.IsGrounded),
                _recoilRandom);

            if ((events & WeaponActionEvents.BoltStarted) != 0)
            {
                // Operator: the shot drops the scope and the bolt cycles
                // before the scope (or a reload) is available again. The
                // fire interval is longer still, so re-scoping early is
                // allowed but the next shot is not. On the last round the
                // bolt still goes first; Advance starts the auto-reload
                // on the tick the lockout ends.
                ExitAim();
                _aimAmount = 0f;
                _viewmodels.StartBolt(weapon.BoltTime);
                _effects.PlayBolt();
                ApplyWeaponMovementAndAim();
            }
            if ((events & WeaponActionEvents.ReloadStarted) != 0)
                PresentReload(); // the last round: already reloading
        }

        private void TryKnifeSwing(float now, bool heavy)
        {
            WeaponData weapon = Current;
            if (!_fireInputEnabled || !_motor.CanFire || IsEquipping ||
                now < _actions.NextShotTime)
                return;

            ShotSequence++;
            _actions.CommitMelee(now, heavy ? weapon.HeavyAttackInterval
                : weapon.FireInterval, heavy); // a swing ends an inspect
            bool second = _viewmodels.SwingKnife(heavy);
            _effects.PlayKnifeSwing(heavy, second, weapon.ShotVolume);

            // A short, fat cast rather than a ray: a knife swing should not
            // demand crosshair precision at arm's length. Walls still block
            // it, because only the closest hit counts.
            Transform view = _look.Camera.transform;
            float range = heavy ? weapon.HeavyRange : weapon.Range;
            int count = Physics.SphereCastNonAlloc(view.position, 0.22f, view.forward,
                _hits, range, GameLayers.WorldMask, QueryTriggerInteraction.Ignore);
            int closest = ClosestHit(count, 0f);
            if (closest < 0)
                return;

            ApplyHit(_hits[closest], weapon, true, heavy, view.forward, view.position, 0f, 0);
        }

        private int ClosestHit(int count, float minimumDistance)
        {
            int closest = -1;
            float closestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                // Friendly fire off: a team-mate's hitbox neither
                // takes the swing nor blocks it (same rule the
                // penetration solver applies to bullets).
                if (DamageSink != null &&
                    !DamageSink.FriendlyFireEnabled &&
                    _hits[i].collider.GetComponent<Hitbox>() != null)
                {
                    MatchActorTag tag = _hits[i].collider
                        .GetComponentInParent<MatchActorTag>();
                    if (tag != null && tag.Team == DamageSink.HumanTeam)
                        continue;
                }
                if (_hits[i].distance >= minimumDistance && _hits[i].distance < closestDistance)
                {
                    closestDistance = _hits[i].distance;
                    closest = i;
                }
            }
            return closest;
        }

        /// <returns>True if the hit was a target (so no wall decal).
        /// The knife's shape: a sphere cast's closest hit, direct by
        /// construction - a wall in front is the closest hit and the
        /// swing never reaches this.</returns>
        private bool ApplyHit(RaycastHit hit, WeaponData weapon, bool melee, bool heavy,
            Vector3 direction, Vector3 cameraOrigin, float spreadDegrees,
            int burstIndex)
        {
            Hitbox hitbox = hit.collider.GetComponent<Hitbox>();
            if (hitbox == null || hitbox.Target == null)
                return false;
            float distance = Vector3.Distance(cameraOrigin, hit.point);
            return ApplyHit(hitbox, hit.point, distance, 1f, 0, weapon,
                melee, heavy, direction, cameraOrigin, spreadDegrees,
                burstIndex);
        }

        /// <summary>A gun hit off the penetration trace: total travel
        /// for the staircase, the layers' retention as the scale.</summary>
        private bool ApplyHit(PenetrationActorHit actor, WeaponData weapon,
            Vector3 direction, Vector3 cameraOrigin, float spreadDegrees,
            int burstIndex)
        {
            if (actor.Hitbox == null || actor.Hitbox.Target == null)
                return false;
            return ApplyHit(actor.Hitbox, actor.Point, actor.Distance,
                actor.DamageMultiplier, actor.Penetrations, weapon,
                false, false, direction, cameraOrigin, spreadDegrees,
                burstIndex);
        }

        private bool ApplyHit(Hitbox hitbox, Vector3 hitPoint,
            float distance, float damageMultiplier, int penetrations,
            WeaponData weapon, bool melee, bool heavy,
            Vector3 direction, Vector3 cameraOrigin, float spreadDegrees,
            int burstIndex)
        {
            // The damage distance is total travel to the surface
            // actually hit - through walls included, the whole path
            // the bullet flew - not a range sign's nominal metres to
            // a target's root. The staircase number for that distance
            // and zone is then scaled by the layers' retention
            // (PenetrationLogic.ScaledDamage; 1 for a direct hit or
            // the knife): no headshot multiplier, no mode factor,
            // and the knife's backstab below is the other scale.
            // The knife is flat, light from its one table step and
            // heavy from HeavyDamage, and reports no step at all.
            int rangeIndex = melee ? -1
                : DamageCalculator.GetRangeIndex(weapon, distance);
            // Backstab, knife only: the victim's real facing (the
            // humanoid root the Body hangs from, so a bot's lean and
            // flinch cannot move its back; a sphere has no back) and
            // the attacker's own root, horizontally. The doubled raw
            // damage then goes through armour like any other hit.
            TargetHealth victim = hitbox.Target;
            Transform victimRoot = victim.transform.parent != null
                ? victim.transform.parent : victim.transform;
            bool backstab = melee && victim.HasDistinctHead &&
                DamageCalculator.IsBackstab(weapon, victimRoot.forward,
                    victimRoot.position,
                    _motor != null ? _motor.transform.position
                        : cameraOrigin);
            int damage = PenetrationLogic.ScaledDamage(
                DamageCalculator.GetHitDamage(weapon, hitbox.Zone,
                    distance, heavy, backstab),
                melee ? 1f : damageMultiplier);

            // Kill feedback is captured before the damage lands, and only
            // when this hit is going to kill. ApplyDamage turns the parts
            // off and its Damaged handlers may move or reset the target in
            // that same call - clicking places a fresh sphere elsewhere -
            // so a centre or a height read afterwards belongs to the next
            // target. Nothing here touches the damage, the timing or the
            // score; a target that cannot die (the tracking sphere, on a
            // million health) simply never gets this far.
            TargetHealth target = hitbox.Target;
            // WouldKill, not damage against health: armour decides how
            // much of the hit reaches health, and the split rule lives in
            // one place. Distinct-head is read here too, before a handler
            // can reset the target into something else.
            bool willKill = target.WouldKill(damage);
            bool distinctHead = target.HasDistinctHead;
            bool headshot = !melee && hitbox.Zone == HitZone.Head && distinctHead;
            Bounds bounds = new Bounds(hitPoint, Vector3.one * 0.5f);
            if (willKill)
                target.TryGetWorldBounds(out bounds);

            // The tagging source, from the trace: a gun hit that
            // passed a layer is ThroughWall, and the victim's motor
            // slows by the through-wall amount (25 percent), not
            // the direct-hit amount.
            BulletSource source = melee ? BulletSource.Knife
                : penetrations > 0 ? BulletSource.Penetrating
                : BulletSource.Direct;
            TargetDamageResult result;
            bool killed;
            if (DamageSink != null)
            {
                MatchActorTag tag =
                    target.GetComponentInParent<MatchActorTag>();
                ActorDamageResult judged = DamageSink.ApplyActorDamage(
                    new ActorDamageRequest
                    {
                        AttackerId = DamageSink.HumanActorId,
                        AttackerTeam = DamageSink.HumanTeam,
                        VictimId = tag != null ? tag.ActorId : -1,
                        WeaponId = weapon.WeaponId,
                        RawDamage = damage,
                        Zone = hitbox.Zone,
                        Distance = distance,
                        Headshot = headshot,
                        Melee = melee,
                        Heavy = heavy,
                        Backstab = backstab,
                        Tick = DamageSink.CurrentTick,
                        Point = hitPoint,
                        Direction = direction,
                        Source = source
                    });
                if (!judged.Applied)
                    return true; // gated: no marker, no ring, no decal lie
                result = new TargetDamageResult
                {
                    Applied = true,
                    Damage = judged.HealthDamage + judged.ArmorDamage,
                    ArmorDamage = judged.ArmorDamage,
                    HealthDamage = judged.HealthDamage,
                    RemainingHealth = judged.RemainingHealth,
                    RemainingArmor = judged.RemainingArmor,
                    Killed = judged.Killed
                };
                killed = judged.Killed;
            }
            else
            {
                killed = target.ApplyDamage(damage, hitbox.Zone, source,
                    out result);
            }
            if (result.Applied)
            {
                // The split and remainders are ApplyDamage's own, captured
                // before its handlers ran; the target may already be a
                // fresh sphere somewhere else by now.
                DamageRange[] ranges = weapon.DamageRanges;
                _hitEvents.Add(new HitEvent
                {
                    WeaponIndex = _current,
                    WeaponName = weapon.DisplayName,
                    Zone = hitbox.Zone,
                    Distance = distance,
                    Point = hitPoint,
                    RangeIndex = rangeIndex,
                    RangeLowerExclusive = rangeIndex > 0
                        ? ranges[rangeIndex - 1].MaxDistance : 0f,
                    RangeMaxDistance = rangeIndex >= 0
                        ? ranges[rangeIndex].MaxDistance : 0f,
                    Damage = result.Damage,
                    ArmorDamage = result.ArmorDamage,
                    HealthDamage = result.HealthDamage,
                    RemainingHealth = result.RemainingHealth,
                    RemainingArmor = result.RemainingArmor,
                    Killed = killed,
                    Melee = melee,
                    Heavy = heavy,
                    Backstab = backstab,
                    ThroughWall = source.ThroughWall,
                    Penetrations = penetrations,
                    DamageMultiplier = melee ? 1f : damageMultiplier,
                    DistinctHead = distinctHead,
                    Time = Time.fixedTimeAsDouble,
                    SpreadDegrees = spreadDegrees,
                    BurstIndex = burstIndex
                });
            }
            LastHitWasHead = !melee && hitbox.Zone == HitZone.Head;
            LastHitWasKill = killed;
            LastHitWasThroughWall = source.ThroughWall;
            HitSequence++;
            if (!killed)
            {
                if (melee)
                    _effects.PlayKnifeHit(heavy);
                else
                    _effects.PlayHit(LastHitWasHead, result.ArmorDamage > 0);
                return true;
            }

            // One level, decided here and carried on the event: the
            // badge reads it from the ring, the clip and the burst from
            // this same struct in PlayKill, so the three can never
            // disagree. Fixed time, not frame or wall time - this tick
            // is the 128 Hz tick the shot landed on, the clock only
            // moves forward, and pause (timeScale 0, and FixedUpdate
            // returns above besides) freezes it instead of spending the
            // window. Double, so a long session keeps the deadline
            // exact where a float clock would start rounding ticks.
            int level = KillStreakLogic.RegisterKill(ref _streak,
                Time.fixedTimeAsDouble);
            KillEvent kill = new KillEvent
            {
                Theme = KillThemes.ForSound(weapon.Sound),
                Headshot = headshot,
                ThroughWall = source.ThroughWall,
                Melee = melee,
                Heavy = heavy,
                Level = level,
                // A headshot bursts at the head; anything else at the
                // middle of what died, not at the shin that finished it.
                Position = headshot ? hitPoint : bounds.center,
                TargetHeight = bounds.size.y,
                Direction = direction,
                Distance = distance,
                Time = Time.fixedTime
            };
            _kills.Push(kill);
            _effects.PlayKill(kill,
                _settings == null ? 1f : _settings.KillSoundVolume,
                _settings == null || _settings.KillEffectsEnabled,
                _settings == null ? GraphicsTiers.Default : _settings.GraphicsQuality);
            return true;
        }

        /// <summary>Mode, round or attempt start: every magazine full, no
        /// reload, bolt, scope or recoil carried over. The weapon in hand
        /// stays in hand - choosing a mode should not undo choosing a gun.
        /// The boundary decides the streak and nothing else: a mode start,
        /// a restart and a new 1v1 round start it over, a peek attempt
        /// leaves it exactly as it was - not reset, not refreshed, so the
        /// attempt's waiting still spends the window and only a kill
        /// inside it chains (dying to the peek bot ends it at once,
        /// through the HUD).</summary>
        public void ResetForMode(
            KillStreakBoundary boundary = KillStreakBoundary.ModeOrRestart)
        {
            for (int i = 0; i < _weapons.Length; i++)
                _actions.UpdateSpec(i, SpecFor(_weapons[i]));
            _actions.ResetAll();
            KillStreakLogic.ApplyBoundary(ref _streak, boundary);
            ExitAim();
            _aimAmount = 0f;
            _look.Recoil.Reset();
            _movementError.Reset();
            _viewmodels.SetActiveWeapon(_current, 0.01f, Current.IsMelee);
            _viewmodels.SyncCombatSnapshot(_actions.Snapshot(Time.fixedTime));
            ApplyWeaponMovementAndAim();
        }
    }
}
