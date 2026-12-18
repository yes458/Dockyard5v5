using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The pool, the layouts and the tick. Bots are built once, on
    /// demand up to BotConfig's capacity, before a session starts -
    /// a tick never instantiates, never allocates a list and never
    /// builds a string. Each tick runs every bot's movement, syncs
    /// physics once so colliders are where the meshes are, then runs
    /// perception and fire, all at the game's fixed 128 Hz.
    ///
    /// Since the shared motor (2026-12-16) every bot here walks on
    /// the player's KinematicMotor, with the player's own
    /// MovementConfig handed to each agent at build time. Long moves
    /// in the range use explicit waypoint graphs - not NavMesh and
    /// not called NavMesh, the arenas are procedural and known - and
    /// a spawn that asks for it plans on a baked mesh instead; both
    /// planners only name a point for the same IMovementInput.
    /// Dockyard fields no bots yet, so the NavMesh path is exercised
    /// by its PlayMode test, not by a mode, and said so.
    /// </summary>
    public sealed class BotSystem
    {
        private readonly BotConfig _config;
        private readonly BotDifficultyPreset[] _presets;
        private readonly WeaponData[] _weapons;
        private readonly ArenaMaterials _materials;
        private readonly PlayerMotor _motor;
        private readonly FirstPersonCamera _look;
        private readonly PlayerHealth _playerHealth;
        private readonly EffectsPool _effects;
        private readonly Transform _parent;
        private readonly List<BotAgent> _pool = new List<BotAgent>();
        private readonly List<GameObject> _cover = new List<GameObject>();
        private readonly BotStats _stats = new BotStats();

        private long _tick;
        private float _now;
        private bool _hearing = true;
        private WaypointGraph _botGraph;
        private WaypointGraph _duelGraph;

        /// <summary>Mode logic (peek attempts, duel rounds, kill
        /// counters) stays in ModeManager; this is its ear.</summary>
        public event Action<BotAgent, HitZone, int, bool> BotDamaged;

        public BotConfig Config { get { return _config; } }
        /// <summary>Fixed ticks run, for the performance probe's
        /// queries-a-tick arithmetic.</summary>
        public long TickCount { get { return _tick; } }

        /// <summary>Barriers switched or a mesh rebaked: every
        /// NavMesh bot waits out the carving settle, then replans.</summary>
        public void NotifyNavMeshChanged()
        {
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i].InUse)
                    _pool[i].NotifyNavMeshChanged();
        }
        public BotStats Stats { get { return _stats; } }
        public int PoolSize { get { return _pool.Count; } }

        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _pool.Count; i++)
                    if (_pool[i].InUse) count++;
                return count;
            }
        }

        public BotSystem(BotConfig config, BotDifficultyPreset[] presets,
            WeaponData[] weapons, ArenaMaterials materials, PlayerMotor motor,
            FirstPersonCamera look, PlayerHealth playerHealth,
            EffectsPool effects, Transform parent)
        {
            _config = config != null ? config
                : ScriptableObject.CreateInstance<BotConfig>();
            _presets = presets != null && presets.Length >= 5 ? presets
                : DefaultPresets();
            _weapons = weapons;
            _materials = materials;
            _motor = motor;
            _look = look;
            _playerHealth = playerHealth;
            _effects = effects;
            _parent = parent;
            if (_motor != null)
                _motor.AudibleFootstep += OnFootstep;
        }

        // Preset array layout (BotCatalog order): Easy, Medium,
        // Hard, Expert, Custom, Master, Apex. Note this is NOT the
        // BotDifficultyChoice value for Master/Apex (6/7, appended
        // after Random=5 for save compatibility) - always go
        // through PresetFor.
        private static BotDifficultyPreset[] DefaultPresets()
        {
            BotDifficultyChoice[] order =
            {
                BotDifficultyChoice.Easy, BotDifficultyChoice.Medium,
                BotDifficultyChoice.Hard, BotDifficultyChoice.Expert,
                BotDifficultyChoice.Custom, BotDifficultyChoice.Master,
                BotDifficultyChoice.Apex
            };
            BotDifficultyPreset[] presets =
                new BotDifficultyPreset[order.Length];
            for (int i = 0; i < presets.Length; i++)
                presets[i] = BotDefaults.Fill(
                    ScriptableObject.CreateInstance<BotDifficultyPreset>(),
                    order[i]);
            return presets;
        }

        private BotDifficultyPreset _masterFallback;
        private BotDifficultyPreset _apexFallback;

        public BotDifficultyPreset PresetFor(BotDifficultyChoice choice)
        {
            int index;
            switch (choice)
            {
                case BotDifficultyChoice.Medium: index = 1; break;
                case BotDifficultyChoice.Hard: index = 2; break;
                case BotDifficultyChoice.Expert: index = 3; break;
                case BotDifficultyChoice.Custom: index = 4; break;
                case BotDifficultyChoice.Master: index = 5; break;
                case BotDifficultyChoice.Apex: index = 6; break;
                default: index = 0; break; // Easy, and Random pre-resolved
            }
            if (index < _presets.Length && _presets[index] != null)
                return _presets[index];
            // A preset array built before patch v2 has only five
            // entries; Master/Apex then come from BotDefaults until
            // BotCatalog supplies the real assets.
            if (choice == BotDifficultyChoice.Master)
            {
                if (_masterFallback == null)
                    _masterFallback = BotDefaults.Fill(
                        ScriptableObject.CreateInstance<BotDifficultyPreset>(),
                        choice);
                return _masterFallback;
            }
            if (choice == BotDifficultyChoice.Apex)
            {
                if (_apexFallback == null)
                    _apexFallback = BotDefaults.Fill(
                        ScriptableObject.CreateInstance<BotDifficultyPreset>(),
                        choice);
                return _apexFallback;
            }
            return _presets[Mathf.Clamp(index, 0, _presets.Length - 1)];
        }

        /// <summary>The existing modes' three difficulties on the new
        /// presets: easy, medium, hard. Expert is the bot range's.</summary>
        public BotDifficultyPreset PresetFor(TrainingDifficulty difficulty)
        {
            return _presets[Mathf.Clamp((int)difficulty, 0, 2)];
        }

        public WeaponData WeaponAt(int index)
        {
            if (_weapons == null || _weapons.Length == 0)
                return null;
            return _weapons[Mathf.Clamp(index, 0, _weapons.Length - 1)];
        }

        // ---- pool -------------------------------------------------------

        public void Prewarm(int count)
        {
            int wanted = Mathf.Clamp(count, 0, _config.PoolCapacity);
            while (_pool.Count < wanted)
            {
                TargetHealth health;
                Transform muzzle;
                GameObject root = ArenaFactory.BuildBot(_parent, _materials,
                    out health, out muzzle,
                    _motor != null && _motor.Config != null
                        ? _motor.Config.StandingHeight
                        : HumanoidHitboxes.DefaultActorHeight);
                BotAgent agent = root.AddComponent<BotAgent>();
                agent.Bind(this, _pool.Count, health, muzzle, _effects,
                    _playerHealth);
                // The player's own config object, not a copy: one set
                // of movement numbers in the whole game.
                if (_motor != null)
                    agent.SetMovementConfig(_motor.Config);
                BotAgent captured = agent;
                health.Damaged += delegate(TargetHealth target, HitZone zone,
                    int damage, bool killed)
                {
                    OnBotDamaged(captured, zone, damage, killed);
                };
                root.SetActive(false);
                _pool.Add(agent);
            }
        }

        private BotAgent Take()
        {
            for (int i = 0; i < _pool.Count; i++)
                if (!_pool[i].InUse)
                    return _pool[i];
            if (_pool.Count >= _config.PoolCapacity)
                return null; // clamped at the settings, never grown in a tick
            Prewarm(_pool.Count + 1);
            return _pool[_pool.Count - 1];
        }

        public void Clear()
        {
            for (int i = 0; i < _pool.Count; i++)
                _pool[i].Release();
            for (int i = 0; i < _cover.Count; i++)
                _cover[i].SetActive(false);
        }

        private GameObject CoverWall(Vector3 at)
        {
            GameObject wall = null;
            for (int i = 0; i < _cover.Count; i++)
            {
                if (!_cover[i].activeSelf)
                {
                    wall = _cover[i];
                    break;
                }
            }
            if (wall == null)
            {
                wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "BotPeekCover";
                wall.transform.SetParent(_parent, false);
                wall.transform.localScale = new Vector3(3.2f, 2.6f, 0.5f);
                if (_materials != null && _materials.Wall != null)
                    wall.GetComponent<Renderer>().sharedMaterial = _materials.Wall;
                _cover.Add(wall);
            }
            wall.transform.position = new Vector3(at.x, 1.3f, at.z);
            wall.transform.rotation = Quaternion.identity;
            wall.SetActive(true);
            return wall;
        }

        /// <summary>Release every active bot past the first
        /// <paramref name="allowed"/>: ModeManager's hard guard.</summary>
        public int ReleaseBeyond(int allowed)
        {
            int kept = 0;
            int released = 0;
            for (int i = 0; i < _pool.Count; i++)
            {
                if (!_pool[i].InUse)
                    continue;
                if (kept < allowed)
                    kept++;
                else
                {
                    _pool[i].Release();
                    released++;
                }
            }
            return released;
        }

        // ---- sessions ---------------------------------------------------

        public void BeginSession(BotRunSettings settings)
        {
            _stats.Reset((BotStatFilter)settings.statFilter);
            _hearing = settings.hearing; // the panel decides; config only seeds it
            _now = 0f;
        }

        public void BeginModeSession()
        {
            _stats.Reset(BotStatFilter.All);
            _hearing = _config.HearingEnabledByDefault;
            _now = 0f;
        }

        private BotSkill SkillFor(BotRunSettings settings, SeededRandom rng)
        {
            BotDifficultyChoice choice = (BotDifficultyChoice)settings.difficulty;
            if (choice == BotDifficultyChoice.Random)
            {
                // Random draws from the six real difficulties
                // (Custom excluded), Master/Apex included.
                BotDifficultyChoice[] pool =
                {
                    BotDifficultyChoice.Easy, BotDifficultyChoice.Medium,
                    BotDifficultyChoice.Hard, BotDifficultyChoice.Expert,
                    BotDifficultyChoice.Master, BotDifficultyChoice.Apex
                };
                choice = pool[Mathf.Min(pool.Length - 1,
                    (int)(rng.NextFloat() * pool.Length))];
            }
            return settings.SkillFor(PresetFor(choice));
        }

        private WeaponData WeaponFor(BotRunSettings settings, SeededRandom rng)
        {
            if (_weapons == null || _weapons.Length == 0)
                return null;
            int index = settings.weapon == BotRunSettings.WeaponRandom
                ? Mathf.Min(_weapons.Length - 1,
                    (int)(rng.NextFloat() * _weapons.Length))
                : settings.weapon;
            return WeaponAt(index);
        }

        /// <summary>The bot range as the settings leave it: a grid at
        /// the set distance, peek behaviours behind their own pooled
        /// cover, duel bots on the waypoint graph.</summary>
        public int SpawnRun(BotRunSettings settings)
        {
            settings.Normalize(_config.PoolCapacity);
            if (settings.behavior == BotRunSettings.BehaviorTestAll)
                return SpawnTestAll(settings);
            Prewarm(settings.count);
            SeededRandom rng = new SeededRandom(
                BotLogic.DeriveSeed(settings.seed, 999, 7));
            BotBehaviorKind behavior = (BotBehaviorKind)settings.behavior;
            int columns = Mathf.Min(settings.count, 12);
            int placed = 0;
            for (int i = 0; i < settings.count; i++)
            {
                int column = i % columns;
                int row = i / columns;
                float x = ArenaLayout.BotCentre.x +
                    (column - (columns - 1) * 0.5f) * 3.4f;
                float z = ArenaLayout.BotSpawn.z + settings.distanceMetres +
                    row * 2.6f;
                z = Mathf.Min(z, ArenaLayout.BotCentre.z + 33f);
                if (SpawnAt(settings, rng, behavior, new Vector3(x, 0f, z),
                        i % 2 == 0 ? 1f : -1f) != null)
                    placed++;
            }
            return placed;
        }

        /// <summary>Every behaviour in one field, a lane each: the
        /// test scene the specification asks for, entered from the
        /// same panel.</summary>
        public int SpawnTestAll(BotRunSettings settings)
        {
            BotBehaviorKind[] lanes =
            {
                BotBehaviorKind.Standing, BotBehaviorKind.Strafe,
                BotBehaviorKind.Retaliate, BotBehaviorKind.PeekWide,
                BotBehaviorKind.PeekShoulder, BotBehaviorKind.PeekJiggle,
                BotBehaviorKind.HoldAngle, BotBehaviorKind.Rush,
                BotBehaviorKind.Duel
            };
            Prewarm(lanes.Length);
            SeededRandom rng = new SeededRandom(
                BotLogic.DeriveSeed(settings.seed, 999, 7));
            int placed = 0;
            for (int i = 0; i < lanes.Length; i++)
            {
                float x = ArenaLayout.BotCentre.x + (i - 4) * 5.4f;
                float z = ArenaLayout.BotSpawn.z + settings.distanceMetres;
                if (SpawnAt(settings, rng, lanes[i], new Vector3(x, 0f, z),
                        i % 2 == 0 ? 1f : -1f) != null)
                    placed++;
            }
            return placed;
        }

        private BotAgent SpawnAt(BotRunSettings settings, SeededRandom rng,
            BotBehaviorKind behavior, Vector3 at, float side)
        {
            BotAgent agent = Take();
            if (agent == null)
                return null;
            BotSpawn spawn = new BotSpawn
            {
                Behavior = behavior,
                Position = at,
                Anchor = at,
                Axis = new Vector3(side, 0f, 0f),
                Hide = at,
                Goal = new Vector3(at.x, 0f, ArenaLayout.BotSpawn.z),
                FaceYaw = 180f,
                BoundsCentre = ArenaLayout.BotCentre,
                HalfWidth = 24f,
                MinZ = -28f,
                MaxZ = 34f,
                WeaponsFree = settings.firingEnabled
            };
            if (behavior == BotBehaviorKind.PeekWide ||
                behavior == BotBehaviorKind.PeekShoulder ||
                behavior == BotBehaviorKind.PeekJiggle ||
                behavior == BotBehaviorKind.HoldAngle)
            {
                CoverWall(new Vector3(at.x, 0f, at.z - 0.9f));
                // Just hidden behind the edge: the cycle's offset is
                // then how much of the bot the player gets to see.
                float edge = at.x + side * 1.6f;
                spawn.Hide = new Vector3(edge - side * 0.6f, 0f, at.z);
                spawn.Position = spawn.Hide;
            }
            if (behavior == BotBehaviorKind.Duel)
                spawn.Graph = BotGraph();
            agent.Spawn(_config, SkillFor(settings, rng),
                WeaponFor(settings, rng), settings.seed, spawn,
                settings.health,
                DamageCalculator.ArmorPoints((ArmorTier)settings.armorTier),
                settings.respawnSeconds, true, settings.invulnerable);
            _stats.BotLifeStarted(agent.Index, _now);
            return agent;
        }

        /// <summary>One bot for the existing peek and 1v1 modes, on
        /// the same pool and rules as the bot range.</summary>
        public BotAgent SpawnModeBot(TrainingDifficulty difficulty,
            BotSpawn spawn, float health, int armor)
        {
            BotAgent agent = Take();
            if (agent == null)
                return null;
            agent.Spawn(_config, BotSkill.From(PresetFor(difficulty)),
                WeaponAt(_config.ModeWeaponIndex), _config.DefaultSeed,
                spawn, health, armor, _config.DefaultRespawnSeconds,
                false, false);
            _stats.BotLifeStarted(agent.Index, _now);
            return agent;
        }

        /// <summary>The same bot again for a new peek attempt or duel
        /// round: fresh life, fresh streams offset by the round.</summary>
        public void ResetModeBot(BotAgent agent, TrainingDifficulty difficulty,
            BotSpawn spawn, float health, int armor, int lifeOffset)
        {
            if (agent == null)
                return;
            agent.Spawn(_config, BotSkill.From(PresetFor(difficulty)),
                WeaponAt(_config.ModeWeaponIndex),
                _config.DefaultSeed + lifeOffset * 7919, spawn, health, armor,
                _config.DefaultRespawnSeconds, false, false);
            _stats.BotLifeStarted(agent.Index, _now);
        }

        // ---- tick ---------------------------------------------------------

        public void Tick(float dt, float now)
        {
            _now = now;
            _tick++;
            BotTickContext ctx = new BotTickContext
            {
                // Simulation, never the interpolated transform; bots
                // tick before the player, so this is last tick's truth.
                PlayerRoot = _motor != null ? _motor.SimulationPosition
                    : Vector3.zero,
                PlayerYaw = _look != null ? _look.YawDegrees
                    : _motor != null ? _motor.transform.eulerAngles.y : 0f,
                PlayerCrouching = _motor != null && _motor.IsCrouching,
                // Authored-humanoid Y scale, not capsule/standing:
                // the analytic body is the 2.00 m figure, so standing
                // is 0.90 and its head top is the 1.8 m capsule.
                PlayerHeightScale = _motor != null
                    ? HumanoidHitboxes.ActorScale(_motor.CapsuleHeight)
                    : 0f,
                PlayerAlive = _playerHealth == null || _playerHealth.IsAlive,
                Now = now,
                Tick = _tick,
                HearingEnabled = _hearing
            };
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i].InUse)
                    _pool[i].MoveTick(dt, ctx);
            // One sync for the whole pool: colliders are where the
            // meshes are before anybody perceives, shoots, or is shot
            // by the player's tick later this step.
            Physics.SyncTransforms();
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i].InUse)
                    _pool[i].CombatTick(dt, ctx);
        }

        private void OnFootstep(Vector3 at)
        {
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i].InUse)
                    _pool[i].OnFootstep(at, _hearing);
        }

        private void OnBotDamaged(BotAgent agent, HitZone zone, int damage,
            bool killed)
        {
            agent.OnDamaged(zone, _motor != null ? _motor.SimulationPosition
                : Vector3.zero);
            _stats.PlayerHitBot(agent.Index, zone, killed, _now);
            if (BotDamaged != null)
                BotDamaged(agent, zone, damage, killed);
        }

        // ---- agent callbacks ----------------------------------------------

        public void BotFired(BotAgent agent)
        {
            _stats.BotFired();
        }

        public void BotHitPlayer(BotAgent agent, int damage,
            bool backstab = false)
        {
            _stats.BotHitPlayer(damage, backstab);
        }

        public void BotLifeStarted(BotAgent agent, float now)
        {
            _stats.BotLifeStarted(agent.Index, now);
        }

        public void PeekTryStarted(BotAgent agent, BotTickContext ctx)
        {
            bool preAimed = false;
            if (_look != null && _look.Camera != null)
            {
                Vector3 point = PlayerBody.AimPoint(agent.SimulationPosition,
                    false, _config, true);
                Vector3 to = point - _look.Camera.transform.position;
                preAimed = to.sqrMagnitude > 0.01f &&
                    Vector3.Angle(_look.Camera.transform.forward, to) <=
                        _config.PreAimAngleDegrees;
            }
            _stats.PeekTryStarted(agent.Index, agent.Behavior, preAimed,
                ctx.Now);
        }

        // ---- waypoint graphs ------------------------------------------------

        public WaypointGraph BotGraph()
        {
            if (_botGraph != null)
                return _botGraph;
            Vector3 c = ArenaLayout.BotCentre;
            // Nodes behind and beside the fixed cover, and the lanes
            // between, so a duel bot repositions through cover instead
            // of across the open.
            float[] xs = { -18f, -11f, -5f, 0f, 5f, 11f, 18f };
            float[] zs = { -14f, -4f, 6f, 14f, 22f, 30f };
            _botGraph = Grid(c, xs, zs);
            return _botGraph;
        }

        public WaypointGraph DuelGraph()
        {
            if (_duelGraph != null)
                return _duelGraph;
            float[] xs = { -11f, -7f, -3.5f, 0f, 3.5f, 7f, 11f };
            float[] zs = { -4f, 2f, 8f, 13f, 17f };
            _duelGraph = Grid(ArenaLayout.DuelCentre, xs, zs);
            return _duelGraph;
        }

        private static WaypointGraph Grid(Vector3 centre, float[] xs, float[] zs)
        {
            int columns = xs.Length;
            Vector3[] nodes = new Vector3[xs.Length * zs.Length];
            int[][] edges = new int[nodes.Length][];
            for (int z = 0; z < zs.Length; z++)
            {
                for (int x = 0; x < xs.Length; x++)
                {
                    int at = z * columns + x;
                    nodes[at] = new Vector3(centre.x + xs[x], 0f,
                        centre.z + zs[z]);
                    List<int> links = new List<int>(4);
                    if (x > 0) links.Add(at - 1);
                    if (x < columns - 1) links.Add(at + 1);
                    if (z > 0) links.Add(at - columns);
                    if (z < zs.Length - 1) links.Add(at + columns);
                    edges[at] = links.ToArray();
                }
            }
            return new WaypointGraph(nodes, edges);
        }
    }
}
