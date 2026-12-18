using UnityEngine;

namespace FpsTraining
{
    /// <summary>What the system hands every bot each tick: the player
    /// as a body, not as knowledge. A bot only acts on it through
    /// line of sight, hearing events or being shot. PlayerRoot is the
    /// player's SIMULATION position as of their last tick (bots tick
    /// first), never the interpolated transform.</summary>
    public struct BotTickContext
    {
        public Vector3 PlayerRoot;
        public float PlayerYaw;
        public bool PlayerCrouching;
        /// <summary>Authored-humanoid Y scale for the capsule height
        /// (0.90 standing, 0.65 crouched), through the transition.
        /// 0 derives it from PlayerCrouching.</summary>
        public float PlayerHeightScale;
        public bool PlayerAlive;
        public float Now;
        public long Tick;
        public bool HearingEnabled;
    }

    /// <summary>One spawn, as BotSystem lays it out.</summary>
    public struct BotSpawn
    {
        public BotBehaviorKind Behavior;
        public Vector3 Position;
        public Vector3 Anchor;    // strafe lane centre / rush start
        public Vector3 Axis;      // strafe or peek axis, unit
        public Vector3 Hide;      // peek hide point
        public Vector3 Goal;      // rush target before contact
        public float FaceYaw;
        public WaypointGraph Graph;
        /// <summary>Plan on a baked NavMesh (Dockyard) instead of the
        /// graph or a straight lane. The agent only plans either way.</summary>
        public bool UseNavMesh;
        public Vector3 BoundsCentre;
        public float HalfWidth;
        public float MinZ;
        public float MaxZ;
        public bool WeaponsFree;
    }

    /// <summary>
    /// One pooled bot: the shared KinematicMotor, a procedural body,
    /// fair senses and the shared BotCombatState trigger.
    ///
    /// Since 2026-12-16 a bot moves exactly as the player does, and
    /// by construction rather than by imitation: a behaviour names a
    /// goal (BotMoveOrder), BotPathPlanner names a steering point
    /// (NavMesh planning only, the range's waypoint graph, or the
    /// lane itself), BotSteering turns that into the same
    /// IMovementInput snapshot the player's keys produce, and the one
    /// KinematicMotor - same acceleration curve, same three
    /// deceleration tables, quiet walk, crouch, jump, ladder,
    /// tagging, steps, slopes, cover and actor capsules - decides
    /// what happens. Nothing here integrates a velocity, clamps a
    /// position or places a root; the only teleports are spawn,
    /// respawn and a staged capture, and they go through the motor.
    /// Bots therefore collide with cover they used to clip, can be
    /// blocked, jump once and pick again, and are exactly as
    /// inaccurate moving as the player is, off the measured speed.
    ///
    /// Order: ModeManager (-150) ticks the bots, PlayerMotor (-40)
    /// ticks the player and resolves actors for everybody, this
    /// agent (-30) snaps its transform back to the simulation the
    /// resolution may have moved, and only then does the weapon (0)
    /// fire. LateUpdate writes the interpolated picture and nothing
    /// simulates from it.
    ///
    /// Honest limits: the mesh is merged, so there are no swinging
    /// limbs - crouch is the capsule's own height scale on the one
    /// Body transform that carries mesh and hitboxes, death a fall.
    /// Lean and flinch still tilt that transform a few degrees, so a
    /// leaning head is not dead centre in its capsule. No behaviour
    /// routes itself to a ladder yet; the capability is the motor's
    /// and a directed goal through one climbs it.
    /// </summary>
    [DefaultExecutionOrder(-30)]
    public sealed class BotAgent : MonoBehaviour
    {
        private readonly RaycastHit[] _hits = new RaycastHit[32];
        // The shared wallbang trace: a training bot's bullet obeys
        // the same tiers/ceilings/retention as the player's.
        private readonly PenetrationTrace _trace =
            new PenetrationTrace();
        private readonly Vector3[] _samples = new Vector3[5];
        private readonly BotCombatState _combat = new BotCombatState();
        private readonly PeekCycle _peek = new PeekCycle();
        private readonly BotMovementInput _input = new BotMovementInput();
        private readonly BotPathPlanner _planner = new BotPathPlanner();

        private BotSystem _system;
        private TargetHealth _health;
        private Transform _muzzle;
        private Transform _body;
        private EffectsPool _effects;
        private PlayerHealth _playerHealth;
        private BotConfig _config;
        private MovementConfig _movement;
        private KinematicMotor _motor;
        private BotWeaponMount _weaponMount;
        private SeededRandom _rng;

        private BotSpawn _spawn;
        private int _masterSeed;
        private int _life;
        private bool _wasAlive;
        private bool _suspended;
        private bool _visible;
        private AimPartVisibility _visibleParts;
        private Vector3 _playerVelocity;
        private Vector3 _lastSeenRoot;
        private float _lastSeenAt = -1f;
        private long _nextPerception;
        private float _memoryRemaining;
        private Vector3 _memoryRoot;
        private bool _provoked;
        private float _alertYaw;
        private float _alertRemaining;
        private float _retaliateIn;
        private float _retaliateYaw;
        private float _flinch;
        private float _kick;
        private float _deathElapsed;
        private float _stateTime;

        private float _strafeTarget;
        private float _strafeStop;
        private Vector3 _duelGoal;
        private bool _hasDuelGoal;
        private float _holdRemaining;
        private bool _walking;
        private BotMoveOrder _directed;
        private bool _hasDirected;
        private float _blockedFor;
        private bool _blockedJumped;

        public int Index { get; private set; }
        public TargetHealth Health { get { return _health; } }
        public BotBehaviorKind Behavior { get { return _spawn.Behavior; } }
        public BotCombatState Combat { get { return _combat; } }
        /// <summary>The shared motor itself, for probes and tests.</summary>
        public KinematicMotor Motor { get { return _motor; } }
        public BotPathPlanner Planner { get { return _planner; } }
        public bool IsVisibleToBot { get { return _visible; } }
        public float Speed
        {
            get { return _motor != null ? _motor.HorizontalSpeed : 0f; }
        }
        public Vector3 SimulationPosition
        {
            get
            {
                return _motor != null ? _motor.SimulationPosition
                    : transform.position;
            }
        }
        public bool InUse { get; set; }

        public void Bind(BotSystem system, int index, TargetHealth health,
            Transform muzzle, EffectsPool effects, PlayerHealth playerHealth)
        {
            _system = system;
            Index = index;
            _health = health;
            _muzzle = muzzle;
            _effects = effects;
            _playerHealth = playerHealth;
            _body = health.transform;
            _weaponMount = health.GetComponent<BotWeaponMount>();
            _health.KeepVisibleWhenDead = true;
            _planner.Bind(gameObject, index);
            // Tagging, subscribed once for the pooled life of the agent:
            // the bullet source decides standard or through-wall, the
            // motor owns the numbers. A killing hit tags nobody.
            _health.DamagedWithSource += OnDamagedWithSource;
        }

        private void OnDamagedWithSource(TargetHealth target, HitZone zone,
            int damage, bool killed, BulletSource source)
        {
            if (!killed && _motor != null)
                _motor.ApplyTagging(source.ThroughWall);
        }

        /// <summary>The player's own MovementConfig, handed over by
        /// BotSystem. Without one (a capture, a test) the shipped
        /// defaults stand in, stated rather than hidden.</summary>
        public void SetMovementConfig(MovementConfig movement)
        {
            _movement = movement;
        }

        private void EnsureMotor()
        {
            if (_motor != null)
                return;
            if (_movement == null)
                _movement = BotSimulation.DefaultMovement();
            _movement.EnsureDefaults();
            // Stable ids, player 0: actor pairs resolve in id order
            // however the pool was ticked.
            _motor = new KinematicMotor(_movement, 1000 + Index, _input);
            _combat.MovementTuning = _movement;
        }

        public void Spawn(BotConfig config, BotSkill skill, WeaponData weapon,
            int masterSeed, BotSpawn spawn, float health, int armor,
            float respawnSeconds, bool autoRespawn, bool invulnerable)
        {
            _config = config;
            _spawn = spawn;
            _masterSeed = masterSeed;
            _life = 0;
            _rng = new SeededRandom(BotLogic.DeriveSeed(masterSeed, Index, 5));
            EnsureMotor();
            _combat.MovementTuning = _movement;
            gameObject.SetActive(true); // a NavMeshAgent plans only while enabled
            _motor.Teleport(spawn.Position);
            _motor.MovementLock = MovementLock.None;
            _input.Clear();
            transform.position = spawn.Position;
            transform.rotation = Quaternion.Euler(0f, spawn.FaceYaw, 0f);
            _health.ConfigureHealth(health, armor, respawnSeconds, autoRespawn);
            _health.Invulnerable = invulnerable;
            _health.ResetTarget();
            _combat.Reset(config, skill, weapon, masterSeed, Index,
                spawn.FaceYaw, 0f, true);
            if (weapon != null)
                _motor.SetWeaponProfile(weapon.MovementProfile(0f));
            if (_weaponMount != null)
                _weaponMount.SetWeapon(weapon);
            _peek.Reset(config.PeekFor(spawn.Behavior),
                BotLogic.DeriveSeed(masterSeed, Index, 6));
            _planner.Configure(config, _movement, spawn.Graph, spawn.UseNavMesh);
            _wasAlive = true;
            _visible = false;
            _nextPerception = 0;
            _memoryRemaining = 0f;
            _provoked = false;
            _alertRemaining = 0f;
            _retaliateIn = 0f;
            _flinch = 0f;
            _kick = 0f;
            _deathElapsed = 0f;
            _strafeTarget = 0f;
            _strafeStop = 0f;
            _hasDuelGoal = false;
            _holdRemaining = 0f;
            _walking = false;
            _hasDirected = false;
            _blockedFor = 0f;
            _blockedJumped = false;
            ResetBody();
            InUse = true;
            _suspended = false;
            MovementWorld.Register(_motor);
        }

        public void Release()
        {
            InUse = false;
            _visible = false;
            if (_motor != null)
                MovementWorld.Unregister(_motor);
            _planner.ClearGoal();
            gameObject.SetActive(false);
        }

        public void SetWeaponsFree(bool free)
        {
            _spawn.WeaponsFree = free;
            if (!free)
                _visible = false;
        }

        /// <summary>The peek mode's between-attempts hide: no tick,
        /// no senses, no colliders, no actor capsule, so a reaction
        /// can never start before the bot is really there.</summary>
        public void SetSuspended(bool suspended)
        {
            _suspended = suspended;
            _visible = false;
            if (_motor != null)
            {
                if (suspended)
                    MovementWorld.Unregister(_motor);
                else if (InUse)
                    MovementWorld.Register(_motor);
            }
            gameObject.SetActive(!suspended);
        }

        /// <summary>Walk to a point somebody else named - the peek
        /// mode's hidden and exposed marks, a probe, a ladder top.
        /// This replaced placing the root: the point is a goal, the
        /// motor does the walking, and a bot shot on the way out is
        /// tagged on the way out.</summary>
        public void DirectTo(Vector3 goal, float stopDistance = 0f,
            bool exactStop = true, bool walk = false, bool crouch = false)
        {
            _directed = BotMoveOrder.To(goal, stopDistance, exactStop);
            _directed.Walk = walk;
            _directed.Crouch = crouch;
            _hasDirected = true;
        }

        public void ClearDirected()
        {
            _hasDirected = false;
        }

        /// <summary>True once the directed point is really reached and
        /// the feet have settled, measured, never assumed from a
        /// timer.</summary>
        public bool DirectedArrived
        {
            get
            {
                if (!_hasDirected || _motor == null)
                    return false;
                Vector3 to = _directed.Goal - _motor.SimulationPosition;
                to.y = 0f;
                return to.magnitude <= _directed.StopDistance + 0.09f &&
                    _motor.HorizontalSpeed <= 0.8f;
            }
        }

        public void RequestJump() { _input.PressJump(); }

        public void NotifyNavMeshChanged() { _planner.NotifyNavMeshChanged(); }

        /// <summary>Spawn staging and screenshots only: the motor's
        /// atomic teleport, transform with it. Nothing that ticks
        /// may call this to get somewhere.</summary>
        public void Teleport(Vector3 position)
        {
            EnsureMotor();
            _motor.Teleport(position);
            transform.position = position;
            _planner.ClearGoal();
        }

        private void OnDestroy()
        {
            if (_motor != null)
                MovementWorld.Unregister(_motor);
        }

        private void ResetBody()
        {
            if (_body == null)
                return;
            _body.localPosition = Vector3.zero;
            _body.localRotation = Quaternion.identity;
            _body.localScale = new Vector3(1f, HumanoidHitboxes.ActorScale(
                _movement != null ? _movement.StandingHeight : 0f), 1f);
        }

        // ---- senses, from the system -----------------------------------

        public void OnFootstep(Vector3 at, bool hearingEnabled)
        {
            if (!InUse || !_health.IsAlive || !hearingEnabled || _visible)
                return;
            Vector3 to = at - SimulationPosition;
            to.y = 0f;
            if (_config == null || to.magnitude > _config.HearingRangeMetres)
                return;
            float yaw, pitch;
            BotLogic.YawPitchOf(to, out yaw, out pitch);
            // A bearing, not a position: imprecise by the config's
            // error, and it only turns the head.
            _alertYaw = yaw + (_rng.NextFloat() * 2f - 1f) *
                _config.HearingBearingErrorDegrees;
            _alertRemaining = _config.MemorySeconds;
        }

        public void OnDamaged(HitZone zone, Vector3 playerRoot)
        {
            _flinch = zone == HitZone.Head ? 1f : 0.6f;
            _provoked = true;
            if (_visible || !_health.IsAlive)
                return;
            Vector3 to = playerRoot - SimulationPosition;
            to.y = 0f;
            float yaw, pitch;
            BotLogic.YawPitchOf(to, out yaw, out pitch);
            _retaliateYaw = yaw;
            _retaliateIn = Mathf.Max(
                _config != null ? _config.ReactionFloorSeconds
                    : BotLogic.ReactionFloorSeconds,
                _combat.Skill.RetaliationDelaySeconds);
        }

        // ---- movement half of the tick ---------------------------------

        public void MoveTick(float dt, BotTickContext ctx)
        {
            if (!InUse || _suspended || _motor == null)
                return;
            if (_health.IsAlive && !_wasAlive)
                Respawned(ctx);
            _wasAlive = _health.IsAlive;
            if (!_health.IsAlive)
            {
                // A corpse is not an actor: no capsule to stand on or
                // be shoved by, colliders already off.
                MovementWorld.Unregister(_motor);
                _visible = false;
                _deathElapsed += dt;
                Animate(dt);
                return;
            }
            if (_alertRemaining > 0f) _alertRemaining -= dt;
            if (_memoryRemaining > 0f) _memoryRemaining -= dt;
            if (_retaliateIn > 0f)
            {
                _retaliateIn -= dt;
                if (_retaliateIn <= 0f)
                {
                    _alertYaw = _retaliateYaw;
                    _alertRemaining = _config != null
                        ? _config.MemorySeconds : 2.5f;
                }
            }

            BotMoveOrder order = Order(dt, ctx);
            // The weapon in hand, aim amount and all, every tick: the
            // same profile the player's weapon writes, so ADS, quiet
            // walk and crouch speeds cannot be a bot's own numbers.
            if (_combat.Weapon != null)
                _motor.SetWeaponProfile(
                    _combat.Weapon.MovementProfile(_combat.AimAmount));
            _input.Set(Snapshot(order, dt));
            _motor.Tick(dt);
            _stateTime = Time.fixedTime; // measured: +dt is one tick late (PlayerMotor)
            _planner.SyncPosition(_motor.SimulationPosition);
            TrackBlocked(order, dt);
            transform.position = _motor.SimulationPosition;
            Animate(dt);
        }

        /// <summary>After PlayerMotor (-40) has resolved actors: the
        /// separation may have moved this bot, and the weapon (0) must
        /// shoot at the capsule that exists, not the one from before
        /// the pass. Auto sync is on, so the query sees the snap.</summary>
        private void FixedUpdate()
        {
            if (InUse && !_suspended && _motor != null && _health.IsAlive)
                transform.position = _motor.SimulationPosition;
        }

        private void LateUpdate()
        {
            if (!InUse || _suspended || _motor == null || !_health.IsAlive ||
                GameState.IsPaused)
                return;
            // The picture only, lagging by up to a tick exactly as the
            // player's does; the next tick snaps it back to the truth.
            float alpha = MovementLogic.InterpolationAlpha(
                Time.time, _stateTime, Time.fixedDeltaTime);
            transform.position = _motor.InterpolatedPosition(alpha);
        }

        private void Respawned(BotTickContext ctx)
        {
            _life++;
            _motor.Teleport(_spawn.Position);
            transform.position = _spawn.Position;
            _deathElapsed = 0f;
            _provoked = false;
            _visible = false;
            _hasDuelGoal = false;
            _hasDirected = false;
            _blockedFor = 0f;
            _blockedJumped = false;
            _combat.Reset(_config, _combat.Skill, _combat.Weapon,
                _masterSeed, Index + _life * 256, _spawn.FaceYaw, 0f, true);
            _peek.Reset(_config.PeekFor(_spawn.Behavior),
                BotLogic.DeriveSeed(_masterSeed, Index + _life * 256, 6));
            _planner.Configure(_config, _movement, _spawn.Graph,
                _spawn.UseNavMesh);
            ResetBody();
            MovementWorld.Register(_motor);
            if (_system != null)
                _system.BotLifeStarted(this, ctx.Now);
        }

        // ---- behaviours: goals, never velocities -------------------------

        private BotMoveOrder Order(float dt, BotTickContext ctx)
        {
            BotMoveOrder order;
            switch (_spawn.Behavior)
            {
                case BotBehaviorKind.External:
                    order = _hasDirected ? _directed
                        : BotMoveOrder.Stop(false);
                    break;
                case BotBehaviorKind.Strafe: order = StrafeOrder(dt); break;
                case BotBehaviorKind.PeekWide:
                case BotBehaviorKind.PeekShoulder:
                case BotBehaviorKind.PeekJiggle:
                case BotBehaviorKind.HoldAngle:
                    order = PeekOrder(dt, ctx); break;
                case BotBehaviorKind.Rush: order = RushOrder(ctx); break;
                case BotBehaviorKind.Duel: order = DuelOrder(dt); break;
                default: // standing, retaliate
                    order = BotMoveOrder.Stop(_combat.WantsCounterStrafe);
                    break;
            }
            if (_spawn.Behavior != BotBehaviorKind.External)
                order.Crouch = _combat.CrouchWanted && _visible && Speed < 0.6f;
            if (order.HasGoal)
                order.Goal = ClampGoal(order.Goal);
            return order;
        }

        /// <summary>The arena bounds clamp the GOAL. The old code
        /// clamped the position after integrating, which is a teleport
        /// a tick; the walls themselves are real colliders now.</summary>
        private Vector3 ClampGoal(Vector3 goal)
        {
            if (_spawn.HalfWidth <= 0f)
                return goal;
            goal.x = Mathf.Clamp(goal.x,
                _spawn.BoundsCentre.x - _spawn.HalfWidth,
                _spawn.BoundsCentre.x + _spawn.HalfWidth);
            goal.z = Mathf.Clamp(goal.z, _spawn.BoundsCentre.z + _spawn.MinZ,
                _spawn.BoundsCentre.z + _spawn.MaxZ);
            return goal;
        }

        private bool SettledAt(Vector3 goal, float metres)
        {
            Vector3 to = goal - _motor.SimulationPosition;
            to.y = 0f;
            return to.magnitude <= metres && Speed <= 0.8f;
        }

        private BotMoveOrder StrafeOrder(float dt)
        {
            if (_strafeStop > 0f)
            {
                _strafeStop -= dt;
                return BotMoveOrder.Stop(true);
            }
            Vector3 target = _spawn.Anchor + _spawn.Axis * _strafeTarget;
            if (SettledAt(target, 0.09f))
            {
                float amp = _config != null ? _config.StrafeAmplitudeMetres : 2.2f;
                _strafeTarget = (_rng.NextFloat() * 2f - 1f) * amp;
                _strafeStop = Roll(_config != null
                        ? _config.StrafeStopMinSeconds : 0.25f,
                    _config != null ? _config.StrafeStopMaxSeconds : 0.8f);
                return BotMoveOrder.Stop(true);
            }
            return BotMoveOrder.To(target, 0f, true);
        }

        private BotMoveOrder PeekOrder(float dt, BotTickContext ctx)
        {
            Vector3 relative = _motor.SimulationPosition - _spawn.Hide;
            relative.y = 0f;
            _peek.Tick(dt, Vector3.Dot(relative, _spawn.Axis),
                Vector3.Dot(_motor.HorizontalVelocity, _spawn.Axis));
            if (_peek.JustExposed && _system != null)
                _system.PeekTryStarted(this, ctx);
            return BotMoveOrder.To(_spawn.Hide + _spawn.Axis * _peek.TargetOffset,
                0f, true);
        }

        private BotMoveOrder RushOrder(BotTickContext ctx)
        {
            if (_visible && _combat.WantsCounterStrafe &&
                Vector3.Distance(_motor.SimulationPosition, ctx.PlayerRoot) <=
                    (_config != null ? _config.MidRangeMetres : 25f))
                return BotMoveOrder.Stop(true); // in range: plant and shoot
            Vector3 goal = _visible ? ctx.PlayerRoot
                : _memoryRemaining > 0f ? _memoryRoot : _spawn.Goal;
            float stop = _combat.Weapon != null && _combat.Weapon.IsMelee
                ? 1.1f
                : _config != null ? _config.RushStopDistanceMetres : 6f;
            return BotMoveOrder.To(goal, stop, true);
        }

        private BotMoveOrder DuelOrder(float dt)
        {
            if (_visible && _combat.WantsCounterStrafe)
                return BotMoveOrder.Stop(true);
            WeaponData weapon = _combat.Weapon;
            bool lowAmmo = weapon != null && !weapon.IsMelee &&
                weapon.MagazineSize > 0 && _combat.Ammo <=
                    weapon.MagazineSize *
                    (_config != null ? _config.DuelLowAmmoFraction : 0.25f);
            if (!_visible && lowAmmo && !_combat.Reloading)
                _combat.RequestReload(); // behind cover if the path took it there
            if (_holdRemaining > 0f && !_combat.Reloading)
            {
                _holdRemaining -= dt;
                return BotMoveOrder.Stop(true);
            }
            if (_spawn.Graph == null || _spawn.Graph.Count == 0)
            {
                if (!_spawn.UseNavMesh)
                    return BotMoveOrder.Stop(false);
                if (!_hasDuelGoal)
                    return BotMoveOrder.Stop(false); // no nodes to pick from
            }
            else if (!_hasDuelGoal)
            {
                int goal = Mathf.Min(_spawn.Graph.Count - 1,
                    (int)(_rng.NextFloat() * _spawn.Graph.Count));
                _duelGoal = _spawn.Graph.Node(goal);
                _hasDuelGoal = true;
                _walking = _rng.NextFloat() < 0.3f; // sometimes quiet
            }
            if (_hasDuelGoal && SettledAt(_duelGoal, 0.12f))
            {
                _hasDuelGoal = false;
                _holdRemaining = Roll(_config != null
                        ? _config.DuelHoldMinSeconds : 0.8f,
                    _config != null ? _config.DuelHoldMaxSeconds : 2.2f);
                return BotMoveOrder.Stop(true);
            }
            BotMoveOrder order = BotMoveOrder.To(_duelGoal, 0f, true);
            order.Walk = _walking;
            return order;
        }

        /// <summary>Order to the player's own input snapshot. The
        /// planner may honestly have nothing (pending, off the mesh,
        /// settling, no route): then the keys come up and the motor
        /// stops the bot, which is a state, not a stall in the code.</summary>
        private MovementInputSnapshot Snapshot(BotMoveOrder order, float dt)
        {
            MovementInputSnapshot snapshot = new MovementInputSnapshot
            {
                FacingYawDegrees = _combat.AimYaw,
                LookPitchDegrees = _combat.AimPitch,
                Walk = order.Walk,
                Crouch = order.Crouch
            };
            if (!order.HasGoal)
            {
                if (_planner.Status != BotPlanStatus.Idle)
                    _planner.ClearGoal();
                snapshot.WishDirection = BotSteering.StopWish(
                    _motor.HorizontalVelocity, order.CounterStrafeStop);
                return snapshot;
            }
            Vector3 steering;
            bool finalLeg;
            if (!_planner.TrySteering(_motor.SimulationPosition, order.Goal,
                    dt, out steering, out finalLeg))
                return snapshot; // no keys: the release tables stop it

            float cap = MovementLogic.StanceSpeed(_motor.Profile, _movement,
                    order.Crouch, order.Walk)
                * _motor.Profile.EffectiveAdsMultiplier
                * _motor.TaggingMultiplier;
            bool arrived;
            snapshot.WishDirection = BotSteering.WishFor(
                _motor.SimulationPosition, steering,
                finalLeg ? order.StopDistance : 0f,
                finalLeg && order.ExactStop, cap, _motor.CurrentRunSpeed,
                _movement, out arrived);

            // Ladders: a goal well above or below is a climb, and on
            // the ladder the axis is the whole input. Attaching still
            // takes pushing into it or interact, the player's rules;
            // interact is only held when the goal really is up there,
            // so passing a ladder on the flat never grabs it.
            float rise = order.Goal.y - _motor.SimulationPosition.y;
            if (_motor.IsOnLadder)
                snapshot.ClimbAxis = rise < -0.2f ? -1f : 1f;
            else if (Mathf.Abs(rise) > 0.8f)
            {
                snapshot.ClimbAxis = rise > 0f ? 1f : -1f;
                snapshot.InteractHeld = true;
            }
            return snapshot;
        }

        /// <summary>Blocked is measured, not guessed: a goal still
        /// well away, feet on the ground, and the motor getting
        /// nowhere. One jump (a crate under a metre is a route), then
        /// the behaviour picks again instead of pushing at a wall for
        /// the rest of the session.</summary>
        private void TrackBlocked(BotMoveOrder order, float dt)
        {
            bool wanting = order.HasGoal && _motor.IsGrounded;
            if (wanting)
            {
                Vector3 to = order.Goal - _motor.SimulationPosition;
                to.y = 0f;
                wanting = to.magnitude > order.StopDistance + 0.35f &&
                    _motor.HorizontalSpeed < 0.35f;
            }
            if (!wanting)
            {
                _blockedFor = 0f;
                if (_motor.HorizontalSpeed > 1f)
                    _blockedJumped = false;
                return;
            }
            _blockedFor += dt;
            float limit = _config != null && _config.BlockedSeconds > 0f
                ? _config.BlockedSeconds : 0.6f;
            if (_blockedFor < limit)
                return;
            _blockedFor = 0f;
            if (!_blockedJumped && (_config == null || _config.JumpWhenBlocked))
            {
                _blockedJumped = true;
                _input.PressJump();
                return;
            }
            _blockedJumped = false;
            _planner.ClearGoal(); // a fresh path next tick, whatever else
            if (_spawn.Behavior == BotBehaviorKind.Duel)
                _hasDuelGoal = false;
            else if (_spawn.Behavior == BotBehaviorKind.Strafe)
                _strafeTarget = -_strafeTarget;
            // Peek legs time out in PeekCycle; a rush or a directed
            // point keeps its goal and replans, which is the truthful
            // thing to do about a player standing behind a wall.
        }

        private float Roll(float lo, float hi)
        {
            return lo + _rng.NextFloat() * Mathf.Max(0f, hi - lo);
        }

        private void Animate(float dt)
        {
            if (_body == null)
                return;
            if (!_health.IsAlive)
            {
                // Fall backward over about half a second, colliders
                // already off, and stay down until the respawn.
                float fall = Mathf.Clamp01(_deathElapsed / 0.45f);
                float eased = fall * fall * (3f - 2f * fall);
                _body.localRotation = Quaternion.Euler(-86f * eased, 0f,
                    8f * eased);
                _body.localPosition = new Vector3(0f, 0.06f * eased, 0f);
                return;
            }
            _flinch = Mathf.MoveTowards(_flinch, 0f, dt * 6f);
            _kick = Mathf.MoveTowards(_kick, 0f, dt * 9f);
            // Capsule, eye and hitboxes in one number: the Body that
            // carries mesh and colliders wears the motor's capsule
            // height over standing, through the whole 0.15 s crouch.
            // No bob - it moved the hitboxes off the capsule.
            // Authored 2.00 m figure onto the live capsule: head top
            // is the capsule top standing, crouched and between.
            float scale = HumanoidHitboxes.ActorScale(_motor.CapsuleHeight);
            _body.localScale = new Vector3(1f, scale, 1f);
            _body.localPosition = Vector3.zero;
            // Lean with the feet, pitch with the flinch and the shot.
            Vector3 local = transform.InverseTransformDirection(
                _motor.HorizontalVelocity);
            _body.localRotation = Quaternion.Euler(
                Mathf.Clamp(local.z * 1.2f, -7f, 7f) - _flinch * 7f -
                    _kick * 3.5f,
                0f,
                Mathf.Clamp(-local.x * 1.6f, -9f, 9f) + _flinch * 4f);
            transform.rotation = Quaternion.Euler(0f, _combat.AimYaw, 0f);
        }

        // ---- perception and fire half of the tick ----------------------

        public Vector3 Eye
        {
            get
            {
                return _motor != null
                    ? _motor.SimulationPosition + Vector3.up * _motor.EyeHeight
                    : transform.position + Vector3.up * 1.62f;
            }
        }

        public void CombatTick(float dt, BotTickContext ctx)
        {
            if (!InUse || _suspended || !_health.IsAlive || _motor == null)
                return;
            int interval = _config != null
                ? Mathf.Clamp(_config.PerceptionIntervalTicks, 1, 2) : 2;
            if ((ctx.Tick + Index) % interval == 0 || _nextPerception == 0)
            {
                _nextPerception = ctx.Tick + interval;
                _visible = Perceive(ctx);
                if (_visible)
                {
                    _memoryRoot = ctx.PlayerRoot;
                    _memoryRemaining = _config != null
                        ? _config.MemorySeconds : 2.5f;
                }
            }
            if (!_visible)
            {
                float yaw = _alertRemaining > 0f ? _alertYaw : _spawn.FaceYaw;
                _combat.LookTowards(yaw, 0f, dt);
            }
            bool free = _spawn.WeaponsFree &&
                (_spawn.Behavior != BotBehaviorKind.Retaliate || _provoked);
            BotCombatInput input = new BotCombatInput
            {
                Eye = Eye,
                TargetRoot = ctx.PlayerRoot,
                TargetCrouching = ctx.PlayerCrouching,
                TargetHeightScale = ctx.PlayerHeightScale,
                Visible = _visible,
                VisibleParts = _visibleParts,
                TargetVelocity = _playerVelocity,
                TargetAlive = ctx.PlayerAlive,
                WeaponsFree = free,
                OwnCrouching = _motor.IsCrouching,
                OwnSpeed = _motor.HorizontalSpeed,
                OwnAirborne = _motor.IsAirborne || _motor.IsOnLadder,
                FireBlocked = !_motor.CanFire
            };
            BotShot shot;
            if (_combat.Tick(input, dt, out shot))
                Resolve(shot, ctx);
        }

        private bool Perceive(BotTickContext ctx)
        {
            _visibleParts = AimPartVisibility.None;
            if (!ctx.PlayerAlive)
            {
                _playerVelocity = Vector3.zero;
                _lastSeenAt = -1f;
                return false;
            }
            Vector3 eye = Eye;
            // Patch v2: five part samples at the player's current
            // height scale; any one clear part is contact, and the
            // mask of clear parts is what combat may aim at.
            AimTargetSelector.SamplePoints(ctx.PlayerRoot,
                ctx.PlayerHeightScale > 0f ? ctx.PlayerHeightScale
                    : PlayerBody.HeightScale(ctx.PlayerCrouching, _config),
                _samples);
            for (int i = 0; i < _samples.Length; i++)
            {
                if (!BotLogic.InView(eye, _combat.AimYaw,
                        _combat.AimPitch, _samples[i], _config))
                    continue; // mathematics first, rays only for candidates
                Vector3 to = _samples[i] - eye;
                float distance = to.magnitude;
                if (distance < 0.05f)
                {
                    _visibleParts |= AimTargetSelector.Bit((AimBodyPart)i);
                    continue;
                }
                int count = Physics.RaycastNonAlloc(eye, to / distance,
                    _hits, distance - 0.22f, GameLayers.WorldMask,
                    QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int h = 0; h < count; h++)
                {
                    // Order is not guaranteed; any real hit that is not
                    // this bot blocks. Another bot in front blocks too.
                    if (_hits[h].distance > 0.05f &&
                        !_hits[h].collider.transform.IsChildOf(transform))
                    {
                        blocked = true;
                        break;
                    }
                }
                if (!blocked)
                    _visibleParts |= AimTargetSelector.Bit((AimBodyPart)i);
            }
            bool seen = AimTargetSelector.AnyVisible(_visibleParts);
            if (seen)
            {
                // Velocity estimated from consecutive visible
                // snapshots only (for lead); a gap resets it.
                float dt = ctx.Now - _lastSeenAt;
                _playerVelocity = _lastSeenAt >= 0f && dt > 0.001f &&
                        dt < 0.5f
                    ? (ctx.PlayerRoot - _lastSeenRoot) / dt
                    : Vector3.zero;
                _lastSeenRoot = ctx.PlayerRoot;
                _lastSeenAt = ctx.Now;
            }
            else
            {
                _playerVelocity = Vector3.zero;
                _lastSeenAt = -1f;
            }
            return seen;
        }

        private void Resolve(BotShot shot, BotTickContext ctx)
        {
            _kick = 1f;
            if (_system != null)
                _system.BotFired(this);
            WeaponData weapon = _combat.Weapon;
            float range = weapon.Range + (shot.Melee ? 0.4f : 0f);
            // The analytic player body is the solver's candidate;
            // walls between are measured and passed or stop the
            // bullet by the same table the player's gun obeys.
            // Another bot's hitbox in line stops it too (no damage
            // to that bot, as before: only the player is settled
            // here), which the trace expresses as an actor hit we
            // simply do not apply.
            HitZone zone;
            float bodyDistance;
            bool body = PlayerBody.TryRaycast(shot.Origin, shot.Direction,
                    ctx.PlayerRoot, ctx.PlayerYaw,
                    ctx.PlayerHeightScale > 0f ? ctx.PlayerHeightScale
                        : PlayerBody.HeightScale(ctx.PlayerCrouching, _config),
                    out zone, out bodyDistance) &&
                bodyDistance <= range;
            PenetrationSolver.Trace(_trace, shot.Origin, shot.Direction,
                range, weapon, PenetrationConfig.Current, transform,
                body ? bodyDistance : float.MaxValue, zone);
            Vector3 end = _trace.EndPoint;
            if (_effects != null && !shot.Melee)
                _effects.SpawnPenetrationFeedback(_trace, shot.Direction);
            bool hitPlayer = false;
            for (int i = 0; i < _trace.ActorHitCount; i++)
            {
                PenetrationActorHit actor = _trace.ActorHits[i];
                if (!actor.Analytic)
                    continue;
                hitPlayer = true;
                AimDiagnostics.RecordHit(actor.Zone);
                // The player's own rules back at them, backstab
                // included: a knife bot behind the player's real
                // facing (their yaw, horizontally) doubles the raw
                // damage before the player's armour; a gun never
                // does. Knife bots swing light only, as before.
                // Through a wall, total travel reads the staircase
                // and retention scales it; the source carries
                // ThroughWall so tagging slows by 25 percent.
                bool backstab = shot.Melee &&
                    DamageCalculator.IsBackstab(weapon,
                        BotLogic.DirectionOf(ctx.PlayerYaw, 0f),
                        ctx.PlayerRoot, SimulationPosition);
                int damage = PenetrationLogic.ScaledDamage(
                    DamageCalculator.GetHitDamage(weapon, actor.Zone,
                        actor.Distance, false, backstab),
                    shot.Melee ? 1f : actor.DamageMultiplier);
                if (damage > 0 && _playerHealth != null &&
                    _playerHealth.IsEnabled && _playerHealth.IsAlive)
                {
                    _playerHealth.ApplyDamage(damage,
                        shot.Melee ? BulletSource.Knife
                            : actor.ThroughWall
                                ? BulletSource.Penetrating
                                : BulletSource.Direct);
                    if (_system != null)
                        _system.BotHitPlayer(this, damage, backstab);
                }
            }
            if (!hitPlayer)
                AimDiagnostics.RecordMiss(_trace.SegmentCount > 0
                    ? AimMissReason.BlockedByWorld
                    : AimMissReason.AimOrSpreadError);
            if (_effects != null && !shot.Melee)
            {
                Vector3 muzzle = _muzzle != null ? _muzzle.position : Eye;
                _effects.SpawnTracer(muzzle, end);
                _effects.PlayBotShot(muzzle, weapon.Sound);
            }
        }
    }
}
