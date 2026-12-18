using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;
using FpsTraining.Stage5;

namespace FpsTraining
{
    /// <summary>
    /// The six training modes on one scene. Arenas are built once at
    /// startup (the stage-2 range plus four clean ones), dummies, bots and
    /// spheres are pooled and reused, and a mode is: clear the field,
    /// teleport, place what the mode needs, short locked countdown, play,
    /// score. Legal phase moves live in <see cref="ModeSession"/>; this
    /// class only touches the scene after the session accepts a move, and
    /// it owns pause, time scale and the cursor for every phase, so the
    /// menu, Esc and the results screen cannot disagree about the mouse.
    ///
    /// Stage 4: a finished session is appended once to history.json
    /// (HistoryStore) and the results screen compares it with the same
    /// mode and difficulty's best and previous session.
    /// </summary>
    [DefaultExecutionOrder(-150)]
    public sealed class ModeManager : MonoBehaviour
    {
        /// <summary>Plain dummies built at startup, the one number the
        /// pool, the config's ceiling and validation all answer to. The
        /// range is what sizes it: its eleven ordinary targets plus the
        /// distance lane's seven stations, all standing at once. Free
        /// practice is not sized by this and did not change with it - its
        /// own TrainingConfig.FreeMaxTargets still says how many a player
        /// may put down, well inside the pool.</summary>
        public const int DummyPoolSize = 18;

        private const string DifficultyKey = "stage3.difficulty";
        private const int ClickingColumns = 7;
        private const int ClickingRows = 4;

        [SerializeField] private TrainingConfig _config;
        [SerializeField] private InputSampler _input;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private FirstPersonCamera _look;
        [SerializeField] private WeaponController _weapons;
        [SerializeField] private EffectsPool _effects;
        [SerializeField] private PlayerHealth _playerHealth;
        [SerializeField] private ArenaMaterials _materials;
        [SerializeField] private GameSettings _settings;
        [SerializeField] private BotConfig _botConfig;
        [SerializeField] private BotDifficultyPreset[] _botPresets;

        private sealed class Humanoid
        {
            public GameObject Root;
            public TargetHealth Health;
            public bool InUse;
            public bool Moving;
            public Vector3 Anchor;
            public Vector3 Axis = Vector3.right;
            public float Amplitude;
            public float AngularSpeed;
            public float Phase;
            public float Elapsed;
        }

        private sealed class Sphere
        {
            public GameObject Root;
            public TargetHealth Health;
            public bool InUse;
            public int Cell = -1;
            /// <summary>Session clock when this target popped up, and
            /// whether its first hit still owes a reaction sample. Two
            /// plain fields: the 128 Hz path allocates nothing for this.</summary>
            public float SpawnedAt;
            public bool ReactionPending;
        }

        private enum PeekState { Waiting, MovingOut, Exposed, Retreating, Between }

        private readonly ModeSession _session = new ModeSession();
        private readonly SessionTimer _timer = new SessionTimer();
        private readonly FreePracticeParameters _free = new FreePracticeParameters();
        private readonly List<Humanoid> _placed = new List<Humanoid>();
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private Humanoid[] _dummies;
        private BotSystem _botSystem;
        private bool _botSession;
        private BotRunSettings _botRun;
        private float _botPlayerRespawn;
        private bool _botPerf;
        private bool _matchSession;
        private Sphere[] _clickSpheres;
        private Sphere _trackingSphere;
        private DifficultyProfile _profile;
        private TrainingDifficulty _difficulty = TrainingDifficulty.Normal;

        private float _countdownRemaining;
        private string _countdownLabel = "";
        private float _sessionElapsed;
        private int _shotsAtStart;
        private int _kills;
        private int _headshotKills;
        private int _deaths;
        private int _hitShots; // shots/swings that damaged something

        // Average reaction time, first hit only, and only where something
        // genuinely appears:
        // - Clicking: a replacement target popping up to the first hit on
        //   that target (one health, so the first hit is also the kill).
        //   The targets standing there through the countdown owe nothing -
        //   the player had the whole countdown to look at them. Several
        //   targets share the field, so this is honestly a target's
        //   lifetime under the player's own order of attack, not a
        //   laboratory reaction; average kill time (clock over kills) is
        //   the throughput beside it.
        // - Peek: the bot starting its move out to the first hit on it,
        //   whether the attempt is then won or lost. Same clock as the
        //   existing kill time, which includes the short run from behind
        //   the wall to the gap, so reaction and kill time differ by
        //   exactly first hit versus dead and nothing else.
        // - Nothing else. The 1v1 bot stands in plain sight through the
        //   round countdown, tracking never appears, and range/free
        //   targets wait as long as the player likes; a number there
        //   would be invented, so those records keep -1.
        // First hit, not first shot: the hit callbacks already report
        // every landed hit, and a panicked miss is not a reaction worth
        // rewarding. Both clocks are mode time, so pauses and countdowns
        // never inflate a sample.
        private ReactionAccumulator _reaction;
        private bool _peekReactionTaken;

        // This session's landed hits, drained from the weapon's ring on
        // this class's own cursor (the HUD keeps another, so neither can
        // starve the other). The list is preallocated and a hit is a
        // struct copy with the asset's name by reference: no string, no
        // LINQ, nothing allocated on the 128 Hz path until a session
        // outgrows 256 hits and the list doubles, once. Zone counts are
        // humanoid only; the damage and distance totals are every hit.
        private readonly List<HitRecord> _hitDetails = new List<HitRecord>(256);
        private long _hitEventCursor;
        private readonly List<ShotRecord> _shotDetails = new List<ShotRecord>(256);
        private long _shotEventCursor;
        private int _headHits;
        private int _bodyHits;
        private int _legHits;
        private int _humanoidHits;
        private int _totalDamage;
        private int _backstabHits;
        private float _totalHitDistance;

        private int _clickHits;
        private float _onTargetSeconds;
        private int _trackingHits;
        private Vector3 _trackingVelocity;
        private Vector3 _trackingDesired;
        private float _trackingDecisionRemaining;

        private BotAgent _peekBot;
        private PeekState _peekState;
        private float _peekTimer;
        private float _peekVisibleElapsed;
        private int _peekAttempt;
        private int _peekKills;
        private int _peekLosses;
        private float _peekKillTimeTotal;
        private int _peekLastGap = -1;
        private Vector3 _peekHidden;
        private Vector3 _peekExposed;

        private BotAgent _duelBot;
        private int _duelRound;
        private int _duelPlayerWins;
        private int _duelBotWins;
        private bool _duelRoundEndPending;
        private bool _duelPendingPlayerWon;

        public ModePhase Phase { get { return _session.Phase; } }
        public TrainingModeId Mode { get { return _session.Mode; } }
        public bool HasMode { get { return _session.HasMode; } }
        public ModeDefinition Definition { get { return TrainingModes.Find(_session.Mode); } }
        public TrainingDifficulty Difficulty { get { return _difficulty; } }
        public TrainingConfig Config { get { return _config; } }
        public bool IsCountingDown { get { return _countdownRemaining > 0f; } }
        public string CountdownLabel { get { return _countdownLabel; } }
        public string ResultTitle { get; private set; }
        public string ResultLines { get; private set; }
        private int ShotsFired { get { return _weapons.ShotSequence - _shotsAtStart; } }

        /// <summary>The bot range is an explicit session kind riding
        /// the range's session machinery (six registered modes stay
        /// six, as the calibration wall already does), branched at
        /// setup, HUD, results and history so the plain range's
        /// eighteen unarmed targets are never touched by it.</summary>
        public bool IsBotSession { get { return _botSession; } }
        public BotSystem Bots { get { return _botSystem; } }
        public BotConfig BotConfiguration { get { return _botConfig; } }
        public ArenaMaterials Materials { get { return _materials; } }

        /// <summary>A 5v5 match riding the range session machinery on
        /// the bot range's terms: the six registered modes stay six,
        /// but the field is empty (no eighteen dummies, no training
        /// bots), there is no countdown and no session timer, and
        /// MatchMode owns every actor, clock and screen. The plain
        /// range is never touched by it.</summary>
        public bool IsMatchSession { get { return _matchSession; } }

        /// <summary>Raised at the end of every SetupMode, so a match
        /// restarted from the generic pause menu can rebuild itself
        /// instead of standing in a cleared field.</summary>
        public event Action SessionSetupCompleted;

        public void Configure(TrainingConfig config, InputSampler input, PlayerMotor motor,
            FirstPersonCamera look, WeaponController weapons, EffectsPool effects,
            PlayerHealth playerHealth, ArenaMaterials materials,
            GameSettings settings = null, BotConfig botConfig = null,
            BotDifficultyPreset[] botPresets = null)
        {
            _config = config;
            _input = input;
            _motor = motor;
            _look = look;
            _weapons = weapons;
            _effects = effects;
            _playerHealth = playerHealth;
            _materials = materials;
            _settings = settings;
            _botConfig = botConfig;
            _botPresets = botPresets;
        }

        private void Awake()
        {
            _difficulty = (TrainingDifficulty)Mathf.Clamp(
                PlayerPrefs.GetInt(DifficultyKey, (int)TrainingDifficulty.Normal), 0, 2);
            _profile = _config.ProfileFor(_difficulty);
            if (_settings == null)
                _settings = FindObjectOfType<GameSettings>();
            if (_settings != null)
                _settings.DamageTestChanged += OnDamageTestChanged;
            ConfigurePlayerHealth();
            _playerHealth.ResetHealth(false);
            ResultTitle = "";
            ResultLines = "";

            GameObject arenas = new GameObject("Training Arenas");
            ArenaFactory.BuildArenas(arenas.transform, _materials);

            GameObject pools = new GameObject("Training Pools");
            _dummies = new Humanoid[DummyPoolSize];
            for (int i = 0; i < _dummies.Length; i++)
            {
                TargetHealth health;
                GameObject root = ArenaFactory.BuildDummy(pools.transform, _materials, out health,
                    _motor != null && _motor.Config != null
                        ? _motor.Config.StandingHeight
                        : HumanoidHitboxes.DefaultActorHeight);
                health.Damaged += OnDummyDamaged;
                _dummies[i] = new Humanoid { Root = root, Health = health };
                root.SetActive(false);
            }
            _botSystem = new BotSystem(_botConfig, _botPresets,
                _weapons.Weapons, _materials, _motor, _look, _playerHealth,
                _effects, pools.transform);
            _botConfig = _botSystem.Config;
            _botSystem.BotDamaged += OnBotDamaged;
            _botSystem.Prewarm(2); // peek and 1v1; the range asks for more
            _clickSpheres = new Sphere[6];
            for (int i = 0; i < _clickSpheres.Length; i++)
            {
                TargetHealth health;
                GameObject root = ArenaFactory.BuildSphere(pools.transform, _materials,
                    HitZone.Head, out health);
                health.Damaged += OnClickSphereDamaged;
                _clickSpheres[i] = new Sphere { Root = root, Health = health };
                root.SetActive(false);
            }
            {
                TargetHealth health;
                GameObject root = ArenaFactory.BuildSphere(pools.transform, _materials,
                    HitZone.Body, out health);
                health.Damaged += OnTrackingSphereDamaged;
                _trackingSphere = new Sphere { Root = root, Health = health };
                root.SetActive(false);
            }

            // The game opens on the mode menu.
            ApplyPhase();
        }

        private void Start()
        {
            // Not Awake: the first real probe run entered the range
            // before WeaponController.Awake and died in ResetForMode.
            // By Start every Awake has run.
            if (BotPerfProbe.Requested)
                StartBotPerf();
        }

        private void StartBotPerf()
        {
            string sandbox;
            if (!ProbeArgs5.TryGate("BotPerf", out sandbox))
            { Application.Quit(ProbeArgs5.ExitRefused); return; }
            int bots = Mathf.Clamp(Mathf.RoundToInt(
                BotPerfProbe.CommandLineFloat("-botPerfBots",
                    _botConfig.PoolCapacity)), 1, _botConfig.PoolCapacity);
            _botPerf = true;
            BotRunSettings settings = new BotRunSettings
            {
                count = bots,
                distanceMetres = 20f,
                difficulty = (int)BotDifficultyChoice.Hard,
                weapon = 0,
                behavior = (int)BotBehaviorKind.Strafe,
                firingEnabled = true,
                invulnerable = true,
                outline = true
            };
            StartBotRange(settings);
            BotPerfProbe probe = gameObject.AddComponent<BotPerfProbe>();
            probe.SandboxRoot = sandbox;
            probe.Begin(this, _settings, _botConfig, bots);
        }

        /// <summary>Enter the bot range from the menu panel. The only
        /// door armed bots have besides the existing peek and 1v1.</summary>
        public void StartBotRange(BotRunSettings settings)
        {
            if (_session.Phase == ModePhase.Playing ||
                _session.Phase == ModePhase.Paused)
                return;
            _botRun = settings != null ? settings.Clone()
                : new BotRunSettings();
            _botRun.Normalize(_botConfig.PoolCapacity);
            _botSession = true;
            _matchSession = false;
            if (!_session.StartMode(TrainingModeId.Range))
            {
                _botSession = false;
                return;
            }
            SetupMode();
        }

        /// <summary>Enter a match session: an empty field and the
        /// playing phase, nothing else. MatchMode calls this, then
        /// builds the map visit, the actors and the state machine.</summary>
        public bool StartMatchSession()
        {
            if (_session.Phase == ModePhase.Playing ||
                _session.Phase == ModePhase.Paused)
                return false;
            _botSession = false;
            _botPerf = false;
            _matchSession = true;
            if (!_session.StartMode(TrainingModeId.Range))
            {
                _matchSession = false;
                return false;
            }
            SetupMode();
            return true;
        }

        // ---- Session control (called by the UI) --------------------------------

        public void SetDifficulty(TrainingDifficulty difficulty)
        {
            _difficulty = difficulty;
            _profile = _config.ProfileFor(difficulty);
            PlayerPrefs.SetInt(DifficultyKey, (int)difficulty);
            PlayerPrefs.Save();
        }

        public void StartMode(TrainingModeId mode)
        {
            _botSession = false;
            _botPerf = false;
            _matchSession = false;
            if (_session.StartMode(mode))
                SetupMode();
        }

        public void PauseGame()
        {
            if (_session.Pause())
                ApplyPhase();
        }

        public void ResumeGame()
        {
            if (_session.Resume())
                ApplyPhase();
        }

        public void RestartMode()
        {
            if (_session.Restart())
                SetupMode();
        }

        /// <summary>End now and show the score. This is how the endless
        /// modes finish, from the pause menu.</summary>
        public void EndSession()
        {
            FinishSession();
        }

        public void BackToMenu()
        {
            if (!_session.BackToMenu())
                return;
            ClearField();
            // Stage-5C cleanup: EffectsPool never stopped its voices,
            // so gunfire/device tails rang into the menu at timeScale
            // 0. Every AudioSource stops on every door back here.
            AudioSource[] sources = FindObjectsOfType<AudioSource>();
            for (int i = 0; i < sources.Length; i++)
                if (sources[i] != null) sources[i].Stop();
            _botSession = false;
            _botPerf = false;
            _matchSession = false;
            if (_settings != null)
                EnemyHighlight.SetEnabled(_settings.EnemyHighlight);
            _countdownRemaining = 0f;
            GameState.ControlsLocked = false;
            _playerHealth.ResetHealth(false);
            _motor.Teleport(ArenaLayout.RangeSpawn);
            _look.SetView(0f, 0f);
            ApplyPhase();
        }

        /// <summary>Pause, time scale and cursor for the current phase, in
        /// exactly one place. Playing is the only phase with a locked mouse.</summary>
        private void ApplyPhase()
        {
            bool playing = _session.Phase == ModePhase.Playing;
            // Pause, results and the menu all leave ADS/scope, click-latched
            // or held, so no screen sits behind a zoom and resuming never
            // finds the gun still aimed.
            if (!playing)
                _weapons.ExitAim();
            GameState.IsPaused = !playing;
            Time.timeScale = playing ? 1f : 0f;
            Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !playing;
        }

        private void FinishSession()
        {
            if (_session.Phase != ModePhase.Playing && _session.Phase != ModePhase.Paused)
                return;
            BuildResults();
            if (!_session.Finish())
                return;
            _countdownRemaining = 0f;
            GameState.ControlsLocked = false;
            // Bots stop shooting the moment the score is up.
            _botSystem.Clear();
            ApplyPhase();
        }

        private void StartCountdown(float seconds, string label)
        {
            _countdownRemaining = Mathf.Max(0f, seconds);
            _countdownLabel = label;
            GameState.ControlsLocked = _countdownRemaining > 0f;
            if (_countdownRemaining > 0f)
                _effects.PlayCountdown(false);
        }

        // ---- Damage-test health and armour ---------------------------------------
        //
        // One health and one armour tier from the settings page, handed to
        // ordinary dummies (the range's distance stations and free practice
        // included), the peek / 1v1 bots and the player in the modes that
        // enable player health. The spheres are exempt by construction -
        // clicking stays one health, tracking stays unkillable, neither is
        // configured here - and whether the player has health at all is
        // still the mode definition's call, so the range player has none
        // whatever the page says. The config's health numbers are only the
        // fallback for a manager built without settings.

        private float TestHealth(float fallback)
        {
            return _settings != null ? _settings.TestHealth : fallback;
        }

        private int TestArmorPoints
        {
            get
            {
                return _settings != null
                    ? DamageCalculator.ArmorPoints(_settings.TestArmorTier) : 0;
            }
        }

        /// <summary>Maxima only, as TargetHealth.ConfigureHealth promises:
        /// the caller's ResetTarget (or a dead target's respawn) is what
        /// applies them.</summary>
        private void ConfigureHumanoidHealth(TargetHealth health, float fallback,
            float respawnDelay, bool autoRespawn)
        {
            health.ConfigureHealth(TestHealth(fallback), TestArmorPoints,
                respawnDelay, autoRespawn);
        }

        /// <summary>Player maxima. Configure also refills, so this is only
        /// ever called where a reset was already about to happen: mode
        /// setup, a peek attempt, a 1v1 round.</summary>
        private void ConfigurePlayerHealth()
        {
            _playerHealth.Configure(TestHealth(_config.PlayerMaxHealth),
                TestArmorPoints);
        }

        /// <summary>The settings page changed test health or armour. A range
        /// or free-practice field already standing is safe to re-hand the
        /// numbers to: targets still up go back to the new full, targets
        /// already down keep waiting for their respawn and rise with the
        /// new maxima - nothing is revived early. A peek attempt or 1v1
        /// round in progress is left exactly as it is, dead included; the
        /// next attempt or round configures both sides afresh. In the menu
        /// or on the results screen the next mode setup does it.</summary>
        private void OnDamageTestChanged()
        {
            if (_dummies == null ||
                (_session.Phase != ModePhase.Playing &&
                 _session.Phase != ModePhase.Paused) ||
                (_session.Mode != TrainingModeId.Range &&
                 _session.Mode != TrainingModeId.FreePractice))
                return;
            for (int i = 0; i < _dummies.Length; i++)
            {
                if (!_dummies[i].InUse)
                    continue;
                ConfigureHumanoidHealth(_dummies[i].Health,
                    _config.DummyMaxHealth, _config.DummyRespawnSeconds, true);
                if (_dummies[i].Health.IsAlive)
                    _dummies[i].Health.ResetTarget();
            }
        }

        /// <summary>Every hit the weapon ringed since this cursor last
        /// looked, copied into the session's history detail and totals.
        /// Called each tick and once more before the results are built, so
        /// a hit in the session's last tick is in the record; the cursor is
        /// aligned to the ring at mode setup, so no earlier session's hit
        /// can be counted again and none of this one's can be skipped
        /// (the ring is 64 deep and a tick lands a handful at most).</summary>
        private void DrainHitEvents()
        {
            if (_weapons == null)
                return;
            HitEventBuffer events = _weapons.HitEvents;
            while (_hitEventCursor < events.LatestSequence)
            {
                _hitEventCursor++;
                HitEvent hit;
                if (!events.TryGet(_hitEventCursor, out hit))
                    continue; // overwritten by a newer lap; never invent it
                _hitDetails.Add(new HitRecord
                {
                    weaponIndex = hit.WeaponIndex,
                    weapon = hit.WeaponName,
                    zone = (int)hit.Zone,
                    distinctHead = hit.DistinctHead,
                    distance = hit.Distance,
                    rangeIndex = hit.RangeIndex,
                    rangeLowerExclusive = hit.RangeLowerExclusive,
                    rangeMaxDistance = hit.RangeMaxDistance,
                    damage = hit.Damage,
                    armorDamage = hit.ArmorDamage,
                    healthDamage = hit.HealthDamage,
                    killed = hit.Killed,
                    melee = hit.Melee,
                    heavy = hit.Heavy,
                    backstab = hit.Backstab,
                    spreadDegrees = hit.SpreadDegrees,
                    burstIndex = hit.BurstIndex
                });
                _totalDamage += hit.Damage;
                if (hit.Backstab)
                    _backstabHits++;
                _totalHitDistance += hit.Distance;
                if (!hit.DistinctHead)
                    continue; // a sphere has no zone worth counting
                _humanoidHits++;
                if (hit.Zone == HitZone.Head)
                    _headHits++;
                else if (hit.Zone == HitZone.Legs)
                    _legHits++;
                else
                    _bodyHits++;
            }
            // Per-shot spread detail on its own cursor, same terms: every
            // gun shot of this session, hit or miss, struct copies only.
            ShotEventBuffer shots = _weapons.ShotEvents;
            while (_shotEventCursor < shots.LatestSequence)
            {
                _shotEventCursor++;
                ShotEvent shot;
                if (!shots.TryGet(_shotEventCursor, out shot))
                    continue;
                _shotDetails.Add(new ShotRecord
                {
                    weaponIndex = shot.WeaponIndex,
                    weapon = shot.WeaponName,
                    burstIndex = shot.BurstIndex,
                    baseSpread = shot.BaseSpread,
                    movementSpread = shot.MovementSpread,
                    spraySpread = shot.SpraySpread,
                    spreadDegrees = shot.SpreadDegrees,
                    zone = shot.Zone,
                    distance = shot.Distance,
                    aiming = shot.Aiming
                });
                if (_botSession || _session.Mode == TrainingModeId.Peek ||
                    _session.Mode == TrainingModeId.Duel)
                    _botSystem.Stats.PlayerShot(shot.Zone);
            }
        }

        // ---- Field and pools ------------------------------------------------------

        private void ClearField()
        {
            for (int i = 0; i < _dummies.Length; i++)
                Release(_dummies[i]);
            _botSystem.Clear();
            for (int i = 0; i < _clickSpheres.Length; i++)
            {
                _clickSpheres[i].InUse = false;
                _clickSpheres[i].Cell = -1;
                _clickSpheres[i].ReactionPending = false;
                _clickSpheres[i].Root.SetActive(false);
            }
            _trackingSphere.InUse = false;
            _trackingSphere.Root.SetActive(false);
            _placed.Clear();
            // The target pools are not the only pools: frozen tracers,
            // bursts and old decals go too (see EffectsPool).
            if (_effects != null)
                _effects.ClearFieldEffects();
            _peekBot = null;
            _duelBot = null;
            _duelRoundEndPending = false;
        }

        private static void Release(Humanoid humanoid)
        {
            humanoid.InUse = false;
            humanoid.Moving = false;
            humanoid.Root.transform.localScale = Vector3.one;
            humanoid.Root.SetActive(false);
        }

        private Humanoid Take(Humanoid[] pool)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                if (!pool[i].InUse)
                {
                    pool[i].InUse = true;
                    pool[i].Moving = false;
                    pool[i].Elapsed = 0f;
                    pool[i].Root.transform.localScale = Vector3.one;
                    pool[i].Root.SetActive(true);
                    return pool[i];
                }
            }
            return null;
        }

        private static void FaceTowards(GameObject root, Vector3 point)
        {
            Vector3 direction = point - root.transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.01f)
                root.transform.rotation = Quaternion.LookRotation(direction.normalized);
        }

        private Humanoid PlaceDummy(Vector3 position, Vector3 facePoint)
        {
            Humanoid dummy = Take(_dummies);
            if (dummy == null)
                return null;
            dummy.Root.transform.position = position;
            FaceTowards(dummy.Root, facePoint);
            ConfigureHumanoidHealth(dummy.Health, _config.DummyMaxHealth,
                _config.DummyRespawnSeconds, true);
            dummy.Health.ResetTarget();
            return dummy;
        }

        private void MakeMoving(Humanoid dummy, Vector3 axis, float amplitude,
            float angularSpeed, float phase)
        {
            if (dummy == null)
                return;
            dummy.Moving = true;
            dummy.Anchor = dummy.Root.transform.position;
            dummy.Axis = axis.normalized;
            dummy.Amplitude = amplitude;
            dummy.AngularSpeed = angularSpeed;
            dummy.Phase = phase;
            dummy.Elapsed = 0f;
        }

        /// <summary>One bot for the existing peek and 1v1 modes,
        /// from the shared pool on the shared rules: the mode's
        /// difficulty preset, BotConfig's mode weapon, the damage-test
        /// page's health and armour as before. No damage scale and no
        /// hit chance survive from the old bot.</summary>
        private BotSpawn ModeSpawn(Vector3 position, BotBehaviorKind behavior)
        {
            BotSpawn spawn = new BotSpawn
            {
                Behavior = behavior,
                Position = position,
                Anchor = position,
                Axis = Vector3.right,
                Hide = position,
                Goal = position,
                FaceYaw = 180f,
                WeaponsFree = true
            };
            if (behavior == BotBehaviorKind.Duel)
            {
                spawn.Graph = _botSystem.DuelGraph();
                spawn.BoundsCentre = ArenaLayout.DuelCentre;
                spawn.HalfWidth = 13f;
                spawn.MinZ = -8f;
                spawn.MaxZ = 18f;
            }
            return spawn;
        }

        private BotAgent PlaceModeBot(Vector3 position, BotBehaviorKind behavior)
        {
            return _botSystem.SpawnModeBot(_difficulty,
                ModeSpawn(position, behavior),
                TestHealth(_config.BotMaxHealth), TestArmorPoints);
        }

        private void MovePlayer(Vector3 spawn)
        {
            _motor.Teleport(spawn);
            _look.SetView(0f, 0f); // every arena is laid out facing +Z
        }

        // ---- Mode setup -------------------------------------------------------------

        private void SetupMode()
        {
            ClearField();
            _profile = _config.ProfileFor(_difficulty);
            _sessionElapsed = 0f;
            _kills = 0;
            _headshotKills = 0;
            _deaths = 0;
            _hitShots = 0;
            _reaction.Reset();
            _peekReactionTaken = false;
            _clickHits = 0;
            _onTargetSeconds = 0f;
            _trackingHits = 0;
            _timer.Start(0f);
            _input.ClearTrainingCommands();
            ConfigurePlayerHealth();
            // Health or not is the definition's, untouched by the test
            // page: the range player still has none.
            _playerHealth.ResetHealth(Definition.UsesPlayerHealth);
            _weapons.ResetForMode();
            _shotsAtStart = _weapons.ShotSequence;
            _hitDetails.Clear();
            _headHits = 0;
            _bodyHits = 0;
            _legHits = 0;
            _humanoidHits = 0;
            _totalDamage = 0;
            _backstabHits = 0;
            _totalHitDistance = 0f;
            _hitEventCursor = _weapons.HitEvents.LatestSequence;
            _shotDetails.Clear();
            _shotEventCursor = _weapons.ShotEvents.LatestSequence;

            string label = Definition.DisplayName;
            switch (_session.Mode)
            {
                case TrainingModeId.Range:
                    if (_matchSession)
                    {
                        // Empty field, real health, no countdown: the
                        // match teleports, arms and times everything.
                        _playerHealth.Configure(100f, 0);
                        _playerHealth.ResetHealth(true);
                        label = "Dockyard 5v5";
                    }
                    else if (_botSession) { SetupBotRange(); label = "Bot 靶场"; }
                    else SetupRange();
                    break;
                case TrainingModeId.Clicking: SetupClicking(); break;
                case TrainingModeId.Tracking: SetupTracking(); break;
                case TrainingModeId.Peek: SetupPeek(); break;
                case TrainingModeId.Duel:
                    SetupDuel();
                    label = "第 1 回合";
                    break;
                case TrainingModeId.FreePractice: SetupFree(); break;
            }
            EnforceArmedBotCount();
            ApplyPhase();
            StartCountdown(_matchSession ? 0f : _config.CountdownSeconds,
                label);
            if (SessionSetupCompleted != null)
                SessionSetupCompleted();
        }

        /// <summary>Hard guard, not a convention: a mode may only field
        /// as many armed bots as its definition allows (the range allows
        /// none). Anything extra is released before play starts.</summary>
        private void EnforceArmedBotCount()
        {
            // The bot range is the one explicit exception, entered
            // only from its own panel; every registered mode keeps
            // its definition's allowance, the plain range's zero
            // included.
            if (_botSession || _matchSession)
                return; // a match fields its own actors, never this pool
            if (_botSystem.ReleaseBeyond(Definition.ArmedBots) > 0)
                Debug.LogError(Definition.DisplayName +
                    " fielded an armed bot it is not allowed; released.");
        }

        /// <summary>The bot range: its own arena, the panel's run,
        /// player health on (100, or effectively endless for the
        /// performance probe), outline as the panel says. The plain
        /// range below is untouched.</summary>
        private void SetupBotRange()
        {
            MovePlayer(ArenaLayout.BotSpawn);
            _botSystem.BeginSession(_botRun);
            _playerHealth.Configure(_botPerf ? 100000f : 100f, 0);
            _playerHealth.ResetHealth(true);
            _botPlayerRespawn = 0f;
            EnemyHighlight.SetEnabled(_botRun.outline);
            _botSystem.SpawnRun(_botRun);
        }

        private void SetupRange()
        {
            MovePlayer(ArenaLayout.RangeSpawn);
            Vector3 spawn = ArenaLayout.RangeSpawn;
            PlaceDummy(new Vector3(-9f, 0f, -1f), spawn);
            PlaceDummy(new Vector3(9f, 0f, 1f), spawn);
            PlaceDummy(new Vector3(-4.5f, 0f, 11f), spawn);
            PlaceDummy(new Vector3(5.5f, 0f, 19f), spawn);
            PlaceDummy(new Vector3(13f, 0f, 18f), spawn);
            PlaceDummy(new Vector3(-13f, 0f, 14f), spawn);

            float scale = _profile.MovingTargetSpeedScale;
            MakeMoving(PlaceDummy(new Vector3(0f, 0f, 6f), spawn),
                Vector3.right, 3f, 1.2f * scale, 0f);
            MakeMoving(PlaceDummy(new Vector3(-9f, 0f, 19f), spawn),
                Vector3.right, 2.5f, 0.9f * scale, 2.1f);
            MakeMoving(PlaceDummy(new Vector3(11f, 0f, -5f), spawn),
                Vector3.right, 2f, 1.7f * scale, 4.2f);

            // Plain targets only (2026-12-15 user correction): armed bots
            // mixed in here interfered with shooting the normal targets.
            // Shooting-back bots live in peek and 1v1, where duelling is
            // the point. These two spots keep their targets, unarmed.
            PlaceDummy(new Vector3(0f, 0f, 21f), spawn);
            MakeMoving(PlaceDummy(new Vector3(7f, 0f, 10f), spawn),
                Vector3.right, 2.5f, 0.8f * scale, 1.3f);

            // The distance lane, from the layout the paint and boards were
            // built from: seven still dummies, each turned to the fixed
            // pad rather than the spawn, because the pad is where they are
            // shot from and what their boards are true from. Still plain
            // targets - the range fields no armed bot, and the guard above
            // still says so - with the ordinary dummy health and respawn,
            // so a station shot down is back for the next weapon.
            for (int i = 0; i < ArenaLayout.DistanceTargets.Length; i++)
                PlaceDummy(ArenaLayout.DistanceTargets[i].Position,
                    ArenaLayout.DistancePad);
        }

        private void SetupClicking()
        {
            MovePlayer(ArenaLayout.AimSpawn);
            _timer.Start(_config.ClickingSeconds);
            int count = Mathf.Clamp(_config.ClickingTargetsAtOnce, 1, _clickSpheres.Length);
            for (int i = 0; i < count; i++)
            {
                Sphere sphere = _clickSpheres[i];
                sphere.InUse = true;
                sphere.Root.SetActive(true);
                sphere.Root.transform.localScale = Vector3.one * _profile.ClickTargetDiameter;
                sphere.Health.ConfigureHealth(1f, 0f, false);
                PlaceClickSphere(sphere);
                // Visible through the countdown, so no reaction sample:
                // only replacements that pop up mid-session are timed.
                sphere.ReactionPending = false;
            }
        }

        private void PlaceClickSphere(Sphere sphere)
        {
            int cell = sphere.Cell;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int candidate = Random.Range(0, ClickingColumns * ClickingRows);
                bool taken = false;
                for (int i = 0; i < _clickSpheres.Length; i++)
                {
                    if (_clickSpheres[i] != sphere && _clickSpheres[i].InUse &&
                        _clickSpheres[i].Cell == candidate)
                        taken = true;
                }
                cell = candidate;
                if (!taken)
                    break;
            }
            sphere.Cell = cell;
            int column = cell % ClickingColumns;
            int row = cell / ClickingColumns;
            sphere.Root.transform.position = ArenaLayout.AimCentre + new Vector3(
                -4.5f + column * 1.5f, 1.1f + row * 0.6f, ArenaLayout.ClickingPlaneZ);
            sphere.Health.ResetTarget();
            // The session clock, not Time.time: it stands still through
            // pauses and countdowns, so a sample is play time only.
            sphere.SpawnedAt = _sessionElapsed;
            sphere.ReactionPending = true;
        }

        private void SetupTracking()
        {
            MovePlayer(ArenaLayout.AimSpawn);
            _timer.Start(_config.TrackingSeconds);
            _trackingSphere.InUse = true;
            _trackingSphere.Root.SetActive(true);
            _trackingSphere.Root.transform.localScale =
                Vector3.one * _profile.TrackingTargetDiameter;
            _trackingSphere.Root.transform.position = ArenaLayout.AimCentre +
                new Vector3(0f, 1.9f, ArenaLayout.TrackingPlaneZ);
            // Effectively unkillable: the score is crosshair time, and
            // shooting it is feedback, not a way to end the drill.
            _trackingSphere.Health.ConfigureHealth(1000000f, 0f, false);
            _trackingSphere.Health.ResetTarget();
            _trackingVelocity = new Vector3(_profile.TrackingSpeed * 0.7f, 0f, 0f);
            _trackingDesired = _trackingVelocity;
            _trackingDecisionRemaining = 0f;
        }

        private void SetupPeek()
        {
            MovePlayer(ArenaLayout.PeekSpawn);
            _peekAttempt = 1;
            _peekKills = 0;
            _peekLosses = 0;
            _peekKillTimeTotal = 0f;
            _peekLastGap = -1;
            _botSystem.BeginModeSession();
            _peekBot = PlaceModeBot(ArenaLayout.PeekCentre + new Vector3(0f, 0f, 12f),
                BotBehaviorKind.External);
            BeginPeekAttempt();
        }

        private void SetupDuel()
        {
            _duelRound = 1;
            _duelPlayerWins = 0;
            _duelBotWins = 0;
            _botSystem.BeginModeSession();
            _duelBot = PlaceModeBot(ArenaLayout.DuelBotSpawn, BotBehaviorKind.Duel);
            SetupDuelRound();
        }

        private void SetupDuelRound()
        {
            MovePlayer(ArenaLayout.DuelSpawn);
            ConfigurePlayerHealth(); // this round's numbers, both sides
            _playerHealth.ResetHealth(true);
            _weapons.ResetForMode(KillStreakBoundary.DuelRound);
            _timer.Start(_config.DuelRoundSeconds);
            _duelRoundEndPending = false;
            if (_duelBot == null)
                return;
            _botSystem.ResetModeBot(_duelBot, _difficulty,
                ModeSpawn(ArenaLayout.DuelBotSpawn, BotBehaviorKind.Duel),
                TestHealth(_config.BotMaxHealth), TestArmorPoints, _duelRound);
        }

        private void SetupFree()
        {
            MovePlayer(ArenaLayout.FreeSpawn);
            // Parameters survive a restart on purpose; the targets do not.
        }

        // ---- Per-tick ---------------------------------------------------------------

        private void FixedUpdate()
        {
            if (_session.Phase != ModePhase.Playing)
                return;
            DrainHitEvents(); // last tick's hits; the weapon ticks after us
            float dt = Time.fixedDeltaTime;

            if (_countdownRemaining > 0f)
            {
                _countdownRemaining -= dt;
                if (_countdownRemaining <= 0f)
                {
                    _countdownRemaining = 0f;
                    GameState.ControlsLocked = false;
                    _effects.PlayCountdown(true);
                }
                return; // clocks, targets and bots all wait for the go
            }

            _sessionElapsed += dt;
            UpdateMovingDummies(dt);
            if (_session.Mode != TrainingModeId.FreePractice)
                _input.ClearTrainingCommands();

            switch (_session.Mode)
            {
                case TrainingModeId.Range: UpdateRange(dt); break;
                case TrainingModeId.Clicking:
                    if (_timer.Tick(dt)) FinishSession();
                    break;
                case TrainingModeId.Tracking: UpdateTracking(dt); break;
                case TrainingModeId.Peek: UpdatePeek(dt); break;
                case TrainingModeId.Duel: UpdateDuel(dt); break;
                case TrainingModeId.FreePractice: UpdateFree(); break;
            }
            _botSystem.Tick(dt, _sessionElapsed);
        }

        private void UpdateMovingDummies(float dt)
        {
            for (int i = 0; i < _dummies.Length; i++)
            {
                Humanoid dummy = _dummies[i];
                if (!dummy.InUse || !dummy.Moving)
                    continue;
                dummy.Elapsed += dt;
                float offset = Mathf.Sin(dummy.Elapsed * dummy.AngularSpeed + dummy.Phase) *
                    dummy.Amplitude;
                Vector3 position = dummy.Anchor + dummy.Axis * offset;
                if (_session.Mode == TrainingModeId.FreePractice)
                    position = ClampToFreeArena(position);
                dummy.Root.transform.position = position;
            }
        }

        private void UpdateRange(float dt)
        {
            if (!_botSession)
                return; // the plain range: nothing here can hurt the player
            if (_playerHealth.IsAlive)
                return;
            if (_botPlayerRespawn <= 0f)
            {
                _deaths++;
                _botSystem.Stats.PlayerDied();
                _weapons.ExitAim();
                _botPlayerRespawn = _botConfig.PlayerRespawnSeconds;
                return;
            }
            _botPlayerRespawn -= dt;
            if (_botPlayerRespawn <= 0f)
            {
                MovePlayer(ArenaLayout.BotSpawn);
                _playerHealth.ResetHealth(true);
                _weapons.ResetForMode(KillStreakBoundary.DuelRound);
            }
        }

        private void UpdateTracking(float dt)
        {
            _trackingDecisionRemaining -= dt;
            if (_trackingDecisionRemaining <= 0f)
            {
                // A new intention every half second or so, mostly lateral,
                // sometimes a full reversal. Velocity eases towards it, so
                // the target is smooth but never predictable for long.
                _trackingDecisionRemaining = Random.Range(0.45f, 1.1f);
                float direction = Random.value < 0.42f
                    ? -Mathf.Sign(_trackingDesired.x == 0f ? 1f : _trackingDesired.x)
                    : Mathf.Sign(_trackingDesired.x == 0f ? 1f : _trackingDesired.x);
                _trackingDesired = new Vector3(
                    direction * _profile.TrackingSpeed * Random.Range(0.55f, 1f),
                    Random.Range(-1.3f, 1.3f), 0f);
            }
            _trackingVelocity = Vector3.MoveTowards(_trackingVelocity, _trackingDesired,
                16f * dt);

            Vector3 centre = ArenaLayout.AimCentre;
            Vector3 position = _trackingSphere.Root.transform.position +
                _trackingVelocity * dt;
            if (position.x < centre.x - 6.5f || position.x > centre.x + 6.5f)
            {
                position.x = Mathf.Clamp(position.x, centre.x - 6.5f, centre.x + 6.5f);
                _trackingVelocity.x = -_trackingVelocity.x;
                _trackingDesired.x = -_trackingDesired.x;
            }
            if (position.y < 0.9f || position.y > 3.1f)
            {
                position.y = Mathf.Clamp(position.y, 0.9f, 3.1f);
                _trackingVelocity.y = -_trackingVelocity.y;
                _trackingDesired.y = -_trackingDesired.y;
            }
            position.z = centre.z + ArenaLayout.TrackingPlaneZ;
            _trackingSphere.Root.transform.position = position;

            bool onTarget = CrosshairOn(_trackingSphere.Root.transform);
            if (onTarget)
                _onTargetSeconds += dt;
            _trackingSphere.Health.SetHighlighted(onTarget, new Color(0.2f, 1f, 0.55f));

            if (_timer.Tick(dt))
                FinishSession();
        }

        /// <summary>Is the centre of the screen on this object, with nothing
        /// in between? The same non-alloc raycast the weapons use.</summary>
        private bool CrosshairOn(Transform target)
        {
            Transform view = _look.Camera.transform;
            int count = Physics.RaycastNonAlloc(view.position, view.forward, _hits, 60f,
                GameLayers.WorldMask, QueryTriggerInteraction.Ignore);
            int closest = -1;
            float closestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].distance < closestDistance)
                {
                    closestDistance = _hits[i].distance;
                    closest = i;
                }
            }
            return closest >= 0 && _hits[closest].collider.transform.IsChildOf(target);
        }

        // ---- Peek ---------------------------------------------------------------------

        private void BeginPeekAttempt()
        {
            // Both sides take the test page's numbers here, at the attempt
            // boundary: a settings visit mid-attempt changes neither, and
            // the bot's maxima wait in ConfigureHealth until it is reset
            // on its way out.
            ConfigurePlayerHealth();
            _playerHealth.ResetHealth(true);
            if (_peekBot != null)
                ConfigureHumanoidHealth(_peekBot.Health, _config.BotMaxHealth,
                    _config.BotRespawnSeconds, false);
            _weapons.ResetForMode(KillStreakBoundary.PeekAttempt); // magazines
            // and health back; the streak is neither reset nor refreshed,
            // so the waiting below still runs against its window
            _peekState = PeekState.Waiting;
            _peekTimer = Random.Range(0.7f, 1.4f);
            _peekVisibleElapsed = 0f;
            _peekReactionTaken = false; // one first hit per attempt

            int gap = Random.Range(0, ArenaLayout.PeekGapCentres.Length);
            if (gap == _peekLastGap && Random.value < 0.7f)
                gap = (gap + 1 + Random.Range(0, ArenaLayout.PeekGapCentres.Length - 1)) %
                    ArenaLayout.PeekGapCentres.Length;
            _peekLastGap = gap;
            float side = Random.value < 0.5f ? -1f : 1f;
            float centre = ArenaLayout.PeekGapCentres[gap];
            float z = ArenaLayout.PeekWallZ + 1f;
            _peekExposed = ArenaLayout.PeekCentre + new Vector3(centre, 0f, z);
            // Behind the wall segment next to the gap, out of every sightline.
            _peekHidden = ArenaLayout.PeekCentre + new Vector3(centre + side * 2.6f, 0f, z);

            if (_peekBot != null)
            {
                // Staging between attempts is a teleport; the attempt
                // itself is walked on the shared motor.
                _peekBot.Teleport(_peekHidden);
                _peekBot.SetSuspended(true);
            }
        }

        private void UpdatePeek(float dt)
        {
            if (_peekBot == null)
                return;

            if ((_peekState == PeekState.MovingOut || _peekState == PeekState.Exposed) &&
                !_playerHealth.IsAlive)
            {
                _peekLosses++;
                _weapons.ExitAim(); // dead men do not hold a scope
                _peekBot.SetWeaponsFree(false);
                _peekState = PeekState.Between;
                _peekTimer = 0.9f;
                _effects.PlayRoundEnd(false);
                return;
            }

            switch (_peekState)
            {
                case PeekState.Waiting:
                    _peekTimer -= dt;
                    if (_peekTimer > 0f)
                        return;
                    _botSystem.ResetModeBot(_peekBot, _difficulty,
                        ModeSpawn(_peekHidden, BotBehaviorKind.External),
                        TestHealth(_config.BotMaxHealth), TestArmorPoints,
                        _peekAttempt);
                    // Pre-aimed at the angle it is about to clear, the
                    // way a player would be; seeing the player still
                    // takes line of sight and the preset's reaction.
                    float peekYaw, peekPitch;
                    BotLogic.YawPitchOf(ArenaLayout.PeekSpawn - _peekHidden,
                        out peekYaw, out peekPitch);
                    _peekBot.Combat.SetAim(peekYaw, 0f);
                    _peekVisibleElapsed = 0f;
                    _peekState = PeekState.MovingOut;
                    break;

                case PeekState.MovingOut:
                    _peekVisibleElapsed += dt;
                    // Fast out, then a dead stop in the gap, on the
                    // player's own motor and braking tables: the mode
                    // names the point, it no longer carries the root
                    // there at a flat run speed (2026-12-16).
                    _peekBot.DirectTo(_peekExposed);
                    // Arrived, or honestly given up on: a bot blocked
                    // by something must not hold the attempt forever.
                    if (_peekBot.DirectedArrived || _peekVisibleElapsed > 4f)
                    {
                        _peekState = PeekState.Exposed;
                        _peekTimer = _config.PeekExposeTimeout;
                    }
                    break;

                case PeekState.Exposed:
                    _peekVisibleElapsed += dt;
                    _peekTimer -= dt;
                    if (_peekTimer <= 0f)
                    {
                        _peekLosses++;
                        _peekBot.SetWeaponsFree(false);
                        _peekState = PeekState.Retreating;
                    }
                    break;

                case PeekState.Retreating:
                    _peekBot.DirectTo(_peekHidden);
                    if (_peekBot.DirectedArrived)
                        NextPeekAttempt();
                    break;

                case PeekState.Between:
                    _peekTimer -= dt;
                    if (_peekTimer <= 0f)
                        NextPeekAttempt();
                    break;
            }
        }

        private void NextPeekAttempt()
        {
            if (_peekAttempt >= _config.PeekAttempts)
            {
                FinishSession();
                return;
            }
            _peekAttempt++;
            BeginPeekAttempt();
        }

        // ---- Duel -----------------------------------------------------------------------

        private void UpdateDuel(float dt)
        {
            if (!_duelRoundEndPending && !_playerHealth.IsAlive)
            {
                _weapons.ExitAim();
                _duelRoundEndPending = true;
                _duelPendingPlayerWon = false;
            }
            if (!_duelRoundEndPending && _timer.Tick(dt))
            {
                // You are the attacker: running the clock out loses the round.
                _duelRoundEndPending = true;
                _duelPendingPlayerWon = false;
            }
            if (!_duelRoundEndPending)
                return;

            // Applied here, never inside the weapon's shot, so a teleport
            // cannot happen halfway through a tracer.
            _duelRoundEndPending = false;
            if (_duelPendingPlayerWon) _duelPlayerWins++;
            else { _duelBotWins++; _deaths++; }
            _effects.PlayRoundEnd(_duelPendingPlayerWon);

            if (_duelPlayerWins >= _config.DuelRoundsToWin ||
                _duelBotWins >= _config.DuelRoundsToWin)
            {
                FinishSession();
                return;
            }
            _duelRound++;
            SetupDuelRound();
            StartCountdown(Mathf.Max(_config.CountdownSeconds, 1.1f),
                string.Format("第 {0} 回合", _duelRound));
        }

        // ---- Free practice ----------------------------------------------------------------

        private void UpdateFree()
        {
            if (_input.TryConsumeCommand(TrainingCommand.DistanceDown)) _free.AdjustDistance(-1);
            if (_input.TryConsumeCommand(TrainingCommand.DistanceUp)) _free.AdjustDistance(1);
            if (_input.TryConsumeCommand(TrainingCommand.SizeDown)) _free.AdjustSize(-1);
            if (_input.TryConsumeCommand(TrainingCommand.SizeUp)) _free.AdjustSize(1);
            if (_input.TryConsumeCommand(TrainingCommand.SpeedDown)) _free.AdjustSpeed(-1);
            if (_input.TryConsumeCommand(TrainingCommand.SpeedUp)) _free.AdjustSpeed(1);
            if (_input.TryConsumeCommand(TrainingCommand.PlaceTarget)) PlaceFreeTarget();
            if (_input.TryConsumeCommand(TrainingCommand.RemoveLastTarget) && _placed.Count > 0)
            {
                Release(_placed[_placed.Count - 1]);
                _placed.RemoveAt(_placed.Count - 1);
            }
            if (_input.TryConsumeCommand(TrainingCommand.ClearTargets))
            {
                for (int i = 0; i < _placed.Count; i++)
                    Release(_placed[i]);
                _placed.Clear();
            }
        }

        private void PlaceFreeTarget()
        {
            if (_placed.Count >= _config.FreeMaxTargets)
                return;
            Vector3 forward = _motor.transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
            Vector3 position = ClampToFreeArena(
                _motor.transform.position + forward * _free.Distance);
            position.y = 0f;

            Humanoid dummy = PlaceDummy(position, _motor.transform.position);
            if (dummy == null)
                return;
            dummy.Root.transform.localScale = Vector3.one * _free.Size;
            if (_free.Speed > 0f)
            {
                // Sine strafe across the player's view; amplitude times
                // angular speed is the top speed the player asked for.
                const float amplitude = 2.5f;
                Vector3 right = new Vector3(forward.z, 0f, -forward.x);
                MakeMoving(dummy, right, amplitude, _free.Speed / amplitude, 0f);
            }
            _placed.Add(dummy);
        }

        private static Vector3 ClampToFreeArena(Vector3 position)
        {
            position.x = Mathf.Clamp(position.x,
                ArenaLayout.FreeCentre.x - ArenaLayout.FreeHalfWidth,
                ArenaLayout.FreeCentre.x + ArenaLayout.FreeHalfWidth);
            position.z = Mathf.Clamp(position.z,
                ArenaLayout.FreeCentre.z + ArenaLayout.FreeMinZ,
                ArenaLayout.FreeCentre.z + ArenaLayout.FreeMaxZ);
            return position;
        }

        // ---- Hit reports --------------------------------------------------------------------

        private void OnDummyDamaged(TargetHealth target, HitZone zone, int damage, bool killed)
        {
            if (_session.Phase == ModePhase.Playing)
                _hitShots++;
            if (!killed || _session.Phase != ModePhase.Playing)
                return;
            _kills++;
            if (zone == HitZone.Head)
                _headshotKills++;
        }

        private void OnBotDamaged(BotAgent agent, HitZone zone, int damage, bool killed)
        {
            TargetHealth target = agent.Health;
            if (_session.Phase == ModePhase.Playing)
            {
                _hitShots++;
                // Peek reaction: the first landed hit of the attempt, on
                // the same clock the kill time uses, kept even if the bot
                // then wins the attempt. A hit on a retreating bot is not
                // a reaction to anything and owes nothing.
                if (_session.Mode == TrainingModeId.Peek && _peekBot != null &&
                    target == _peekBot.Health && !_peekReactionTaken &&
                    (_peekState == PeekState.MovingOut || _peekState == PeekState.Exposed) &&
                    _reaction.Add(_peekVisibleElapsed))
                    _peekReactionTaken = true;
            }
            if (!killed || _session.Phase != ModePhase.Playing)
                return;
            _kills++;
            if (zone == HitZone.Head)
                _headshotKills++;

            if (_session.Mode == TrainingModeId.Peek && _peekBot != null &&
                target == _peekBot.Health &&
                (_peekState == PeekState.MovingOut || _peekState == PeekState.Exposed))
            {
                _peekKills++;
                _peekKillTimeTotal += _peekVisibleElapsed;
                _peekBot.SetWeaponsFree(false);
                _peekState = PeekState.Between;
                _peekTimer = 0.7f;
                _effects.PlayRoundEnd(true);
            }
            else if (_session.Mode == TrainingModeId.Duel && _duelBot != null &&
                target == _duelBot.Health && !_duelRoundEndPending)
            {
                _duelRoundEndPending = true;
                _duelPendingPlayerWon = true;
            }
        }

        private void OnClickSphereDamaged(TargetHealth target, HitZone zone, int damage,
            bool killed)
        {
            if (_session.Phase != ModePhase.Playing ||
                _session.Mode != TrainingModeId.Clicking)
                return;
            _hitShots++;
            Sphere sphere = null;
            for (int i = 0; i < _clickSpheres.Length; i++)
                if (_clickSpheres[i].Health == target)
                    sphere = _clickSpheres[i];
            // First hit on this target, timed from when it popped up. One
            // health makes that hit the kill today; sampling before the
            // kill check keeps the meaning if the target ever toughens.
            if (sphere != null && sphere.ReactionPending)
            {
                sphere.ReactionPending = false;
                _reaction.Add(_sessionElapsed - sphere.SpawnedAt);
            }
            if (!killed)
                return;
            _clickHits++;
            if (sphere != null)
                PlaceClickSphere(sphere); // a new one, immediately
        }

        private void OnTrackingSphereDamaged(TargetHealth target, HitZone zone, int damage,
            bool killed)
        {
            if (_session.Phase == ModePhase.Playing &&
                _session.Mode == TrainingModeId.Tracking)
            {
                _trackingHits++;
                _hitShots++;
            }
        }

        // ---- HUD and results ------------------------------------------------------------------

        /// <summary>One line, rebuilt by the UI at 10 Hz - never per tick.</summary>
        public string HudLine()
        {
            if (_matchSession)
                return ""; // the match HUD is MatchUI's, whole
            switch (_session.Mode)
            {
                case TrainingModeId.Range:
                    if (_botSession)
                        return Localization.Format("training.hud_bot",
                            _botSystem.ActiveCount, _kills, _deaths,
                            _botSystem.Stats.DamageToPlayer);
                    return Localization.Format("training.hud_range",
                        Localization.Get(_difficulty == TrainingDifficulty.Easy ? "setup.difficulty.easy" : _difficulty == TrainingDifficulty.Hard ? "setup.difficulty.hard" : "setup.difficulty.normal"), _kills, _headshotKills);
                case TrainingModeId.Clicking:
                    return Localization.Format("training.hud_clicking",
                        ScoreLogic.FormatSeconds(_timer.Remaining), _clickHits,
                        ScoreLogic.Accuracy(_clickHits, ShotsFired) * 100f,
                        ScoreLogic.ClickingScore(_clickHits, ShotsFired));
                case TrainingModeId.Tracking:
                    return Localization.Format("training.hud_tracking",
                        ScoreLogic.FormatSeconds(_timer.Remaining), _onTargetSeconds,
                        ScoreLogic.OnTargetFraction(_onTargetSeconds,
                            Mathf.Max(0.01f, _timer.Elapsed)) * 100f,
                        ScoreLogic.TrackingScore(_onTargetSeconds));
                case TrainingModeId.Peek:
                    return Localization.Format("training.hud_peek",
                        _peekAttempt, _config.PeekAttempts, _peekKills, _peekLosses,
                        _peekKills > 0
                            ? Localization.Format("training.hud_peek_avg",
                                _peekKillTimeTotal / _peekKills)
                            : "");
                case TrainingModeId.Duel:
                    return Localization.Format("training.hud_duel",
                        _duelRound, _duelPlayerWins, _duelBotWins,
                        ScoreLogic.FormatSeconds(_timer.Remaining));
                case TrainingModeId.FreePractice:
                    return Localization.Format("training.hud_free",
                        _free.Distance, _free.Size, _free.Speed, _placed.Count,
                        _config.FreeMaxTargets, _kills);
                default:
                    return "";
            }
        }

        public string HintLine()
        {
            if (_matchSession)
                return "";
            switch (_session.Mode)
            {
                case TrainingModeId.Clicking:
                    return Localization.Get("training.hint_clicking");
                case TrainingModeId.Tracking:
                    return Localization.Get("training.hint_tracking");
                case TrainingModeId.Peek:
                    return Localization.Get("training.hint_peek");
                case TrainingModeId.Duel:
                    return Localization.Get("training.hint_duel");
                case TrainingModeId.FreePractice:
                    return Localization.Format("training.hint_free",
                        KeyBindings.Display(KeyBindings.For(BindableAction.PlaceTarget)),
                        KeyBindings.Display(KeyBindings.For(BindableAction.DistanceDown)),
                        KeyBindings.Display(KeyBindings.For(BindableAction.DistanceUp)),
                        KeyBindings.Display(KeyBindings.For(BindableAction.SizeDown)),
                        KeyBindings.Display(KeyBindings.For(BindableAction.SizeUp)),
                        KeyBindings.Display(KeyBindings.For(BindableAction.SpeedDown)),
                        KeyBindings.Display(KeyBindings.For(BindableAction.SpeedUp)),
                        KeyBindings.Display(KeyBindings.For(BindableAction.RemoveLastTarget)),
                        KeyBindings.Display(KeyBindings.For(BindableAction.ClearTargets)));
                case TrainingModeId.Range:
                    if (_botSession)
                        return Localization.Get("training.hint_bot");
                    return Localization.Get("training.hint_range");
                default:
                    return "";
            }
        }

        private string ReactionText()
        {
            return _reaction.Samples > 0
                ? string.Format("{0:0.00} 秒", _reaction.AverageSeconds)
                : "—";
        }

        private string KillsPerMinuteText(int kills)
        {
            float rate = StatsMath.KillsPerMinute(kills, _sessionElapsed);
            return rate >= 0f ? string.Format("{0:0.0}", rate) : "—";
        }

        private void BuildResults()
        {
            DrainHitEvents(); // the last tick's hits belong to this session
            ModeDefinition definition = Definition;
            ResultTitle = definition.DisplayName + " · " + _profile.DisplayName;
            int shots = ShotsFired;
            switch (_session.Mode)
            {
                case TrainingModeId.Clicking:
                    ResultLines = string.Format(
                        "得分  {0}\n\n命中  {1} 个\n开枪  {2} 发\n命中率  {3:0}%\n每个靶  {4:0.00} 秒\n平均反应  {5}（弹出到命中）\n每分钟击杀  {6}",
                        ScoreLogic.ClickingScore(_clickHits, shots), _clickHits, shots,
                        ScoreLogic.Accuracy(_clickHits, shots) * 100f,
                        _clickHits > 0 ? _timer.Elapsed / _clickHits : 0f,
                        ReactionText(), KillsPerMinuteText(_clickHits));
                    break;
                case TrainingModeId.Tracking:
                    ResultLines = string.Format(
                        "得分  {0}\n\n贴靶  {1:0.0} / {2:0.0} 秒\n贴靶率  {3:0}%\n子弹命中  {4} 发",
                        ScoreLogic.TrackingScore(_onTargetSeconds), _onTargetSeconds,
                        _timer.Elapsed,
                        ScoreLogic.OnTargetFraction(_onTargetSeconds, _timer.Elapsed) * 100f,
                        _trackingHits);
                    break;
                case TrainingModeId.Peek:
                {
                    float average = _peekKills > 0 ? _peekKillTimeTotal / _peekKills : 0f;
                    ResultLines = string.Format(
                        "得分  {0}\n\n击杀  {1} / {2} 次探头\n失手  {3} 次\n平均反应  {4}（探头到首中）\n平均击杀  {5}\n爆头击杀  {6}",
                        ScoreLogic.PeekScore(_peekKills, average), _peekKills,
                        _peekKills + _peekLosses, _peekLosses, ReactionText(),
                        _peekKills > 0 ? string.Format("{0:0.00} 秒", average) : "—",
                        _headshotKills);
                    break;
                }
                case TrainingModeId.Duel:
                    ResultTitle = (_duelPlayerWins > _duelBotWins ? "赢了" :
                        _duelPlayerWins < _duelBotWins ? "输了" : "未分胜负") +
                        " · 1v1 " + _profile.DisplayName;
                    ResultLines = string.Format(
                        "你  {0} : {1}  机器人\n\n打了  {2} 个回合\n击杀  {3}\n爆头击杀  {4}\n开枪  {5} 发",
                        _duelPlayerWins, _duelBotWins, _duelPlayerWins + _duelBotWins,
                        _kills, _headshotKills, shots);
                    break;
                case TrainingModeId.FreePractice:
                    ResultLines = string.Format(
                        "练了  {0}\n\n击倒  {1}\n爆头击杀  {2}\n每分钟击杀  {3}\n开枪  {4} 发\n场上还剩  {5} 个靶",
                        ScoreLogic.FormatSeconds(_sessionElapsed), _kills,
                        _headshotKills, KillsPerMinuteText(_kills), shots, _placed.Count);
                    break;
                default:
                    if (_botSession)
                    {
                        ResultTitle = "Bot 靶场 · 汇总";
                        ResultLines = "练了  " +
                            ScoreLogic.FormatSeconds(_sessionElapsed) + "\n\n" +
                            _botSystem.Stats.SummaryLines();
                    }
                    else
                        ResultLines = string.Format(
                            "练了  {0}\n\n击倒  {1}\n爆头击杀  {2}\n每分钟击杀  {3}\n开枪  {4} 发",
                            ScoreLogic.FormatSeconds(_sessionElapsed), _kills,
                            _headshotKills, KillsPerMinuteText(_kills), shots);
                    break;
            }
            // One line, only where a person was actually hit: head hits
            // over humanoid hits, beside (never instead of) the headshot
            // kills the mode lines already count.
            if (_humanoidHits > 0)
                ResultLines += string.Format(
                    "\n爆头命中率  {0:0}%（头 {1} / 身 {2} / 腿 {3}）",
                    StatsMath.HeadHitRate(_headHits, _humanoidHits) * 100f,
                    _headHits, _bodyHits, _legHits);
            RecordSession(shots);
        }

        /// <summary>Compare first, then append once - so "best" and
        /// "previous" are genuinely before this session. Endless modes
        /// reach here through the pause menu's end button, timed and
        /// round modes on their own; FinishSession's phase guard means
        /// a session can never be recorded twice.</summary>
        private void RecordSession(int shots)
        {
            SessionRecord record = BuildRecord(shots);
            IList<SessionRecord> history = HistoryStore.All();
            SessionRecord best = HistoryLogic.Best(history, record.modeId,
                record.difficulty);
            SessionRecord previous = HistoryLogic.Latest(history, record.modeId,
                record.difficulty);
            HistoryStore.Append(record);

            if (best == null)
            {
                ResultLines += string.Format(
                    "\n\n本局 {0} 分 · 同难度第一局，已记入历史", record.score);
                return;
            }
            ResultLines += string.Format(
                "\n\n本局 {0} 分{1}\n同难度最佳  {2}    上局  {3}",
                record.score,
                record.score > best.score ? " · 新最佳！" : "",
                Mathf.Max(best.score, record.score),
                previous != null ? previous.score : best.score);
        }

        private SessionRecord BuildRecord(int shots)
        {
            SessionRecord record = new SessionRecord
            {
                timestampUtc = HistoryLogic.TimestampUtc(DateTime.UtcNow),
                mode = _session.Mode.ToString(),
                modeId = (int)_session.Mode,
                difficulty = (int)_difficulty,
                difficultyName = _profile.DisplayName,
                durationSeconds = _sessionElapsed,
                shots = shots,
                hits = _hitShots,
                accuracy = shots > 0 ? ScoreLogic.Accuracy(_hitShots, shots) : -1f,
                kills = _kills,
                headshotKills = _headshotKills,
                deaths = _deaths
            };
            switch (_session.Mode)
            {
                case TrainingModeId.Clicking:
                    record.score = ScoreLogic.ClickingScore(_clickHits, shots);
                    record.kills = _clickHits;
                    record.averageKillSeconds = _clickHits > 0
                        ? _timer.Elapsed / _clickHits : -1f;
                    // -1 with no timed replacement hit (see _reaction).
                    record.averageReactionSeconds = _reaction.AverageSeconds;
                    record.reactionSamples = _reaction.Samples;
                    break;
                case TrainingModeId.Tracking:
                    record.score = ScoreLogic.TrackingScore(_onTargetSeconds);
                    record.onTargetSeconds = _onTargetSeconds;
                    record.onTargetFraction =
                        ScoreLogic.OnTargetFraction(_onTargetSeconds, _timer.Elapsed);
                    break;
                case TrainingModeId.Peek:
                {
                    float average = _peekKills > 0
                        ? _peekKillTimeTotal / _peekKills : 0f;
                    record.score = ScoreLogic.PeekScore(_peekKills, average);
                    record.kills = _peekKills;
                    record.attempts = _peekKills + _peekLosses;
                    record.averageKillSeconds = _peekKills > 0 ? average : -1f;
                    // First hits, won attempts or not; -1 when none landed.
                    record.averageReactionSeconds = _reaction.AverageSeconds;
                    record.reactionSamples = _reaction.Samples;
                    break;
                }
                case TrainingModeId.Duel:
                    record.score = HistoryLogic.DuelScore(_duelPlayerWins,
                        _duelBotWins, _kills, _headshotKills);
                    record.playerRounds = _duelPlayerWins;
                    record.botRounds = _duelBotWins;
                    break;
                default: // range, free practice
                    record.score = HistoryLogic.EndlessScore(_kills, _headshotKills);
                    break;
            }
            record.headshotRate = record.kills > 0 &&
                    _session.Mode != TrainingModeId.Clicking &&
                    _session.Mode != TrainingModeId.Tracking
                ? Mathf.Clamp01(_headshotKills / (float)record.kills) : -1f;
            // Per-hit detail, appended to the same version-1 record.
            // Accuracy above stays hits over shots and headshotRate stays
            // kills-based; this is beside them. The list is copied, not
            // handed over: the next mode setup clears the session's list,
            // and a record already in the history must not empty with it.
            record.hitDetailVersion = 1;
            record.hitDetails = new List<HitRecord>(_hitDetails);
            record.headHits = _headHits;
            record.bodyHits = _bodyHits;
            record.legHits = _legHits;
            record.humanoidHits = _humanoidHits;
            record.totalDamage = _totalDamage;
            record.backstabHits = _backstabHits;
            record.totalHitDistance = _totalHitDistance;
            record.headHitRate = StatsMath.HeadHitRate(_headHits, _humanoidHits);
            record.shotDetailVersion = 1;
            record.shotDetails = new List<ShotRecord>(_shotDetails);
            if (_botSession || _session.Mode == TrainingModeId.Peek ||
                _session.Mode == TrainingModeId.Duel)
            {
                BotStats stats = _botSystem.Stats;
                record.botDetailVersion = 1;
                record.botRun = _botSession && _botRun != null
                    ? JsonUtility.ToJson(_botRun) : "";
                record.botCount = _botSession && _botRun != null
                    ? _botRun.count : 1;
                record.botShots = stats.BotShots;
                record.botHitsOnPlayer = stats.BotHits;
                record.damageToPlayer = stats.DamageToPlayer;
                record.botBackstabsOnPlayer = stats.BotBackstabs;
                record.botAccuracy = stats.Accuracy;
                record.botHeadRate = stats.HeadRate;
                record.meanTtkSeconds = stats.MeanTtk;
                record.meanBotReactionSeconds = stats.MeanReaction;
                record.botReactionSamples = stats.ReactionSamples;
                record.peekTries = new List<PeekTryRecord>(stats.PeekTries);
                if (_botSession)
                {
                    record.mode = "BotRange";
                    record.deaths = _deaths;
                }
            }
            return record;
        }
    }
}
