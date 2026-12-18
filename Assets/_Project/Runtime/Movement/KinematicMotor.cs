using System;
using System.Collections.Generic;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The one kinematic capsule motor the player and every bot run
    /// (2026-12-16). Hand-written CapsuleCast collide-and-slide - no
    /// Rigidbody, no CharacterController - at the project's fixed 128 Hz,
    /// all numbers from MovementConfig plus the weapon profile.
    ///
    /// Position is the FEET. Simulation state lives here, never in a
    /// Transform: hosts snap their transform to SimulationPosition inside
    /// the tick (so shooting and collision read the simulation) and write
    /// the interpolated position only for rendering. Presentation lags by
    /// up to one tick and never extrapolates, so interpolation cannot
    /// move physics backwards.
    ///
    /// Collision notes, each learned the hard way by somebody:
    /// - PhysX sweeps report nothing for a shape that already overlaps, so
    ///   every move keeps SkinWidth, the ground cast starts lifted, and a
    ///   depenetration pass (OverlapCapsule + ComputePenetration) runs at
    ///   the top of the tick.
    /// - At most four slide iterations; a second plane in one tick projects
    ///   the remainder onto the two planes' intersection line, which is
    ///   what stops corner jitter.
    /// - A step is only tried against a near-vertical riser, and the top
    ///   is probed with a ray past the face, so a 50-degree slope can never
    ///   be stepped up and a 0.5 m crate stays a wall.
    /// - Ground snap only when previously grounded, not jumping and not
    ///   rising, so running off a ledge falls and a jump is never eaten.
    /// - Hitboxes are not world geometry: actors collide with each other
    ///   as registered capsules (MovementWorld), never with head/body/leg
    ///   boxes, and a head is never ground.
    /// - All query buffers are preallocated and collider classification is
    ///   cached by instance id, so a warmed-up tick allocates nothing
    ///   managed (measured separately for pure logic and for Physics).
    /// No moving platforms, no fall damage, no variable jump, no double
    /// jump, no slide - by spec, not by omission.
    /// </summary>
    public sealed class KinematicMotor
    {
        private const int QueryBufferSize = 32;
        private const int OverflowBufferSize = 256;

        /// <summary>Physics queries issued by every motor since the last
        /// reset. BufferSaturations counts primary buffers that came back
        /// full (a full NonAlloc buffer may have missed the nearest hit -
        /// exactly-full is indistinguishable from truncated, so it is
        /// treated as truncated); OverflowQueries counts the re-queries
        /// into the preallocated overflow buffers that saturation triggers;
        /// SaturationFailures counts queries that filled even the overflow
        /// buffer and were answered conservatively (movement blocked,
        /// ground not claimed, occupancy refused) instead of from a
        /// truncated list. 2026-12-16 code-review fix: a truncated result
        /// is never silently used as a complete one, and the perf probe
        /// reports all three numbers, so "24 was enough" is a measurement,
        /// not an assumption. Plain counters; the hot path pays a few
        /// increments and allocates nothing on any of these paths.</summary>
        public static long TotalQueries { get; private set; }
        public static long BufferSaturations { get; private set; }
        public static long OverflowQueries { get; private set; }
        public static long SaturationFailures { get; private set; }
        /// <summary>Colliders classified so far. A first-touch collider
        /// allocates one cache entry by design; the zero-GC probe reports
        /// this before and after so Editor noise, first-touch caching and
        /// a real hot-path allocation can be told apart.</summary>
        public static int ColliderInfoCacheSize { get { return InfoCache.Count; } }

        public static void ResetDiagnostics()
        {
            TotalQueries = 0;
            BufferSaturations = 0;
            OverflowQueries = 0;
            SaturationFailures = 0;
        }

        private static bool CountQuery(int count, int bufferSize)
        {
            TotalQueries++;
            return count >= bufferSize;
        }

        // Shared overflow buffers, one per query shape. Motors tick
        // sequentially on the main thread and no caller holds a buffer
        // across a nested query of the same shape (a cast copies its best
        // hit out before TryStep raycasts; the raycast copies its best out
        // before CanOccupy overlaps), so one static set serves every actor
        // and saturation recovery never allocates. 256 swept colliders in
        // one tick's capsule is far past any authored geometry plus the
        // hitboxes the filter has not removed yet; filling it is reported
        // as a SaturationFailure and answered conservatively, never used
        // as if complete.
        private static readonly RaycastHit[] OverflowHits = new RaycastHit[OverflowBufferSize];
        private static readonly RaycastHit[] OverflowRayHits = new RaycastHit[OverflowBufferSize];
        private static readonly Collider[] OverflowOverlaps = new Collider[OverflowBufferSize];

        private RaycastHit[] CapsuleCastQuery(Vector3 bottom, Vector3 top, float radius,
            Vector3 direction, float distance, out int count, out bool truncated)
        {
            count = Physics.CapsuleCastNonAlloc(bottom, top, radius, direction,
                _hits, distance, CollisionMask, QueryTriggerInteraction.Ignore);
            truncated = false;
            if (!CountQuery(count, QueryBufferSize))
                return _hits;
            BufferSaturations++;
            OverflowQueries++;
            count = Physics.CapsuleCastNonAlloc(bottom, top, radius, direction,
                OverflowHits, distance, CollisionMask, QueryTriggerInteraction.Ignore);
            truncated = CountQuery(count, OverflowBufferSize);
            if (truncated)
                SaturationFailures++;
            return OverflowHits;
        }

        private RaycastHit[] RaycastQuery(Vector3 origin, Vector3 direction,
            float distance, out int count, out bool truncated)
        {
            count = Physics.RaycastNonAlloc(origin, direction, _rayHits,
                distance, CollisionMask, QueryTriggerInteraction.Ignore);
            truncated = false;
            if (!CountQuery(count, QueryBufferSize))
                return _rayHits;
            BufferSaturations++;
            OverflowQueries++;
            count = Physics.RaycastNonAlloc(origin, direction, OverflowRayHits,
                distance, CollisionMask, QueryTriggerInteraction.Ignore);
            truncated = CountQuery(count, OverflowBufferSize);
            if (truncated)
                SaturationFailures++;
            return OverflowRayHits;
        }

        private Collider[] OverlapQuery(Vector3 bottom, Vector3 top, float radius,
            out int count, out bool truncated)
        {
            count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius,
                _overlaps, CollisionMask, QueryTriggerInteraction.Ignore);
            truncated = false;
            if (!CountQuery(count, QueryBufferSize))
                return _overlaps;
            BufferSaturations++;
            OverflowQueries++;
            count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius,
                OverflowOverlaps, CollisionMask, QueryTriggerInteraction.Ignore);
            truncated = CountQuery(count, OverflowBufferSize);
            if (truncated)
                SaturationFailures++;
            return OverflowOverlaps;
        }

        private readonly MovementConfig _config;
        private readonly RaycastHit[] _hits = new RaycastHit[QueryBufferSize];
        private readonly RaycastHit[] _rayHits = new RaycastHit[QueryBufferSize];
        private readonly Collider[] _overlaps = new Collider[QueryBufferSize];
        private readonly List<Collider> _ignored = new List<Collider>();

        private Vector3 _position;
        private Vector3 _previousPosition;
        private Vector3 _horizontal;
        private float _verticalVelocity;
        private float _height;
        private float _previousHeight;
        private bool _grounded;
        private bool _crouching;
        private bool _walkHeld;
        private float _airTime;
        private float _jumpLockout;
        // Spec F: presses queue with expiry times (never merged);
        // _simTime is this motor's tick clock, anchored by the host
        // for the player and free-running for bots.
        private readonly JumpBufferQueue _jumpQueue = new JumpBufferQueue(16);
        private double _simTime;
        private GroundHysteresis _groundHysteresis;
        private int _bhopGraceTicks;
        private Vector3 _groundNormal = Vector3.up;
        private SurfaceType _groundSurface = SurfaceType.Concrete;
        private WeaponMovementProfile _profile;
        private TaggingState _tagging;
        private float _stepAccumulated;
        private bool _steppedThisTick;
        private LadderVolume _ladder;
        private float _ladderSideOffset;
        private float _ladderCooldown;

        public KinematicMotor(MovementConfig config, int actorId, IMovementInput input)
        {
            _config = config;
            ActorId = actorId;
            Input = input;
            _height = config != null ? config.StandingHeight : 1.8f;
            _previousHeight = _height;
            _profile = WeaponMovementProfile.Run(config != null ? config.RunSpeed : 5.4f);
            _tagging.Clear();
            _stepAccumulated = config != null ? config.FootstepStrideMetres * 0.5f : 0.85f;
            CollisionMask = GameLayers.WorldMask;
        }

        public MovementConfig Config { get { return _config; } }
        /// <summary>Stable id: actor pairs resolve in id order, so two runs
        /// of the same inputs separate the same way.</summary>
        public int ActorId { get; private set; }
        public IMovementInput Input { get; set; }
        public int CollisionMask { get; set; }
        public MovementLock MovementLock { get; set; }

        public Vector3 SimulationPosition { get { return _position; } }
        public Vector3 PreviousPosition { get { return _previousPosition; } }
        public Vector3 Velocity
        {
            get { return _horizontal + Vector3.up * _verticalVelocity; }
        }
        public Vector3 HorizontalVelocity { get { return _horizontal; } }
        public float VerticalVelocity { get { return _verticalVelocity; } }
        public float HorizontalSpeed { get { return _horizontal.magnitude; } }
        public float CurrentRunSpeed
        {
            get { return _profile.RunSpeed > 0f ? _profile.RunSpeed : _config.RunSpeed; }
        }
        public WeaponMovementProfile Profile { get { return _profile; } }
        public float SpeedRatio
        {
            get { return MovementLogic.SpeedRatio(HorizontalSpeed, CurrentRunSpeed); }
        }
        public float MovementErrorCoefficient
        {
            get
            {
                if (_ladder != null)
                    return _config.LadderErrorCoefficient;
                if (!_grounded)
                    return _config.AirborneErrorCoefficient;
                return MovementLogic.ErrorCoefficient(SpeedRatio, _config);
            }
        }
        public MovementState State
        {
            get
            {
                if (_ladder != null) return MovementState.Ladder;
                if (!_grounded) return MovementState.Airborne;
                if (_crouching) return MovementState.Crouching;
                return _walkHeld ? MovementState.Walking : MovementState.Standing;
            }
        }
        public DecelerationTier DecelerationTier { get; private set; }
        public DecelerationMode LastDecelerationMode { get; private set; }
        public bool IsGrounded { get { return _grounded && _ladder == null; } }
        public bool IsCrouching { get { return _crouching; } }
        public bool IsAirborne { get { return !_grounded && _ladder == null; } }
        public bool IsOnLadder { get { return _ladder != null; } }
        /// <summary>A step was climbed this tick (debug / presentation).</summary>
        public bool SteppedThisTick { get { return _steppedThisTick; } }
        public float AirTime { get { return _airTime; } }
        /// <summary>This motor's tick clock (game seconds).</summary>
        public double SimTime { get { return _simTime; } }
        public void SetSimTime(double time) { _simTime = time; }
        public int QueuedJumpPresses { get { return _jumpQueue.Count; } }
        /// <summary>Air time of the jump that just landed, for probes.</summary>
        public float LastAirTime { get; private set; }
        public Vector3 GroundNormal { get { return _groundNormal; } }
        public SurfaceType GroundSurface { get { return _groundSurface; } }
        public float CapsuleHeight { get { return _height; } }
        public float Radius { get { return _config.Radius; } }
        public float EyeHeight { get { return EyeFor(_height); } }
        public float TaggingMultiplier { get { return _tagging.Multiplier; } }
        /// <summary>False on a ladder or under a fire lock. Whoever owns
        /// the trigger asks this; the motor never reaches into weapons.</summary>
        public bool CanFire
        {
            get { return _ladder == null && (MovementLock & MovementLock.Fire) == 0; }
        }

        public event Action OnJump;
        /// <summary>Fall speed at touchdown, positive m/s.</summary>
        public event Action<float> OnLand;
        public event Action<FootstepEvent> OnFootstep;
        public event Action<bool> OnCrouchChanged;

        private float WalkableCos
        {
            get { return Mathf.Cos(_config.MaxSlopeDegrees * Mathf.Deg2Rad) - 0.0015f; }
        }

        private float EyeFor(float height)
        {
            float span = Mathf.Max(0.0001f, _config.StandingHeight - _config.CrouchingHeight);
            float t = Mathf.Clamp01((_config.StandingHeight - height) / span);
            return Mathf.Lerp(_config.StandingEyeHeight, _config.CrouchingEyeHeight, t);
        }

        public void SetWeaponProfile(WeaponMovementProfile profile)
        {
            _profile = profile;
        }

        /// <summary>Own colliders the queries must never see (a bot's visual
        /// capsule, say). Hitboxes and triggers are filtered already.</summary>
        public void AddIgnoredCollider(Collider collider)
        {
            if (collider != null && !_ignored.Contains(collider))
                _ignored.Add(collider);
        }

        public void ApplyTagging(bool throughWall)
        {
            _tagging.Apply(_config, throughWall);
        }

        public void Teleport(Vector3 position)
        {
            _position = position;
            _previousPosition = position;
            _horizontal = Vector3.zero;
            _verticalVelocity = 0f;
            _grounded = false;
            _crouching = false;
            _height = _config.StandingHeight;
            _previousHeight = _height;
            _airTime = 0f;
            _jumpLockout = 0f;
            _jumpQueue.Clear();
            _bhopGraceTicks = 0;
            _groundHysteresis.Reset();
            _ladder = null;
            _tagging.Clear();
            _stepAccumulated = _config.FootstepStrideMetres * 0.5f;
            DecelerationTier = DecelerationTier.None;
        }

        /// <summary>Probes and tests only: put the motor at a known speed
        /// (the range's one-click stop test starts at full run).</summary>
        public void SetVelocity(Vector3 velocity)
        {
            _horizontal = new Vector3(velocity.x, 0f, velocity.z);
            _verticalVelocity = velocity.y;
        }

        public Vector3 InterpolatedPosition(float alpha)
        {
            return MovementLogic.Interpolate(_previousPosition, _position, alpha);
        }

        public float InterpolatedCapsuleHeight(float alpha)
        {
            return Mathf.Lerp(_previousHeight, _height, Mathf.Clamp01(alpha));
        }

        public float InterpolatedEyeHeight(float alpha)
        {
            return EyeFor(InterpolatedCapsuleHeight(alpha));
        }

        // ---- Tick ---------------------------------------------------------------

        public void Tick(float dt)
        {
            ITimedMovementInput timed = Input as ITimedMovementInput;
            Tick(dt, timed != null
                ? timed.SampleAt(_simTime + dt)
                : Input != null ? Input.Sample() : new MovementInputSnapshot());
        }

        public void Tick(float dt, MovementInputSnapshot input)
        {
            if (dt <= 0f || _config == null)
                return;
            _previousPosition = _position;
            _previousHeight = _height;
            Vector3 tickStart = _position;
            _walkHeld = input.Walk;
            if (_jumpLockout > 0f)
                _jumpLockout -= dt;
            if (_ladderCooldown > 0f)
                _ladderCooldown -= dt;
            _tagging.Tick(dt, _config, ref _horizontal);
            _simTime += dt;
            int presses = input.JumpPressCount > 0
                ? input.JumpPressCount : input.JumpPressed ? 1 : 0;
            for (int i = 0; i < presses; i++)
            {
                double pressTime = _simTime;
                if (input.JumpPressTime > 0.0)
                {
                    double last = input.JumpPressTimeLast > input.JumpPressTime
                        ? input.JumpPressTimeLast : input.JumpPressTime;
                    pressTime = presses == 1
                        ? input.JumpPressTime
                        : input.JumpPressTime
                            + (last - input.JumpPressTime) * i / (presses - 1);
                }
                _jumpQueue.Push(pressTime,
                    Mathf.Max(dt, _config.JumpBufferSeconds));
            }
            _jumpQueue.Expire(_simTime);

            if ((MovementLock & MovementLock.Movement) != 0)
            {
                _horizontal = Vector3.zero;
                _verticalVelocity = 0f;
                DecelerationTier = DecelerationTier.None;
                // b19: a movement lock (plant/defuse channel) still
                // honours crouch, so the channel posture is the real
                // capsule, not a visual scale. No translation, no
                // jump - only the stance transition.
                UpdateCrouch(dt, input);
                return;
            }

            Depenetrate();

            if (_ladder != null)
            {
                TickLadder(dt, input, true);
                return;
            }

            RefreshGround();
            UpdateCrouch(dt, input);

            float magnitude;
            Vector3 wish = MovementLogic.ResolveWish(input, out magnitude);
            if (TryAttachLadder(input, wish))
            {
                // The attach tick can never jump off: TryAttachLadder has
                // already cleared the jump buffer, and the press that may
                // have arrived with this very tick is not a jump-off press.
                TickLadder(dt, input, false);
                return;
            }

            bool jumped = false;
            bool wantJump = _jumpQueue.HasLive(_simTime)
                || (_config.HoldToAutoHop && input.JumpHeld);
            if (_grounded && wantJump && _jumpLockout <= 0f)
            {
                _jumpQueue.TryConsume(_simTime);
                // Horizontal speed is continuous through takeoff: only
                // the hard cap (run*1.2) trims, never run speed itself,
                // so air-strafe gain survives the next jump.
                ClampHorizontalToHardCap();
                _verticalVelocity = MovementLogic.JumpSpeed(_config);
                _grounded = false;
                _groundHysteresis.Reset();
                _bhopGraceTicks = 0;
                _airTime = 0f;
                jumped = true;
                if (OnJump != null)
                    OnJump();
            }

            if (_grounded)
                TickGrounded(dt, input, wish, magnitude);
            else
                TickAirborne(dt, wish, jumped);

            UpdateFootsteps(tickStart);
        }

        private void ClampHorizontalToHardCap()
        {
            float hardCap = CurrentRunSpeed
                * Mathf.Max(1f, _config.HardSpeedCapMultiplier)
                * _tagging.Multiplier;
            float speed = _horizontal.magnitude;
            if (speed > hardCap && speed > 0f)
                _horizontal *= hardCap / speed;
        }

        private void TickGrounded(float dt, MovementInputSnapshot input,
            Vector3 wish, float magnitude)
        {
            float target = MovementLogic.StanceSpeed(_profile, _config,
                    _crouching, input.Walk)
                * _profile.EffectiveAdsMultiplier
                * _tagging.Multiplier
                * magnitude;
            DecelerationTier tier;
            DecelerationMode mode;
            if (_bhopGraceTicks > 0
                && _horizontal.magnitude > CurrentRunSpeed)
            {
                // Landing grace (1-2 ticks): friction skipped so a
                // buffered re-jump keeps its gain; steering resumes
                // when grace ends or speed is back at run speed.
                _bhopGraceTicks--;
                tier = DecelerationTier.None;
                mode = DecelerationMode.Release;
            }
            else
            {
                if (_bhopGraceTicks > 0) _bhopGraceTicks--;
                _horizontal = MovementLogic.GroundVelocity(_horizontal, wish, target,
                    CurrentRunSpeed, input.Walk, dt, _config, out tier, out mode);
            }
            DecelerationTier = tier;
            LastDecelerationMode = mode;
            _verticalVelocity = 0f;

            Vector3 displacement = _horizontal * dt;
            // Along the ground plane with the same XZ, so a slope neither
            // slows the map speed nor launches the capsule off the top.
            if (_groundNormal.y > 0.2f)
                displacement.y = -(displacement.x * _groundNormal.x
                    + displacement.z * _groundNormal.z) / _groundNormal.y;
            _steppedThisTick = false;
            CollideAndSlide(displacement, true);

            float groundY;
            Vector3 normal;
            SurfaceType surface;
            _groundHysteresis.LeaveConfirmTicks =
                _config.GroundLeaveConfirmTicks;
            if (ProbeGround(_config.GroundSnapDistance + _config.SkinWidth,
                    out groundY, out normal, out surface) &&
                groundY <= _position.y + _config.SkinWidth + 0.02f)
            {
                _groundHysteresis.Observe(true);
                _position.y = groundY;
                _groundNormal = normal;
                _groundSurface = surface;
                _grounded = true;
                _airTime = 0f;
            }
            else
            {
                // Probe missed after the move (seam or ledge edge).
                // Grounded is NOT dropped here: RefreshGround owns the
                // leave-confirm count at the top of each tick, so a
                // seam never flickers and a real ledge confirms in
                // GroundLeaveConfirmTicks ticks, horizontal speed kept
                // exactly through the transition.
                _grounded = true;
                _verticalVelocity = 0f;
            }
        }

        private void TickAirborne(float dt, Vector3 wish, bool jumped)
        {
            DecelerationTier = DecelerationTier.None;
            _horizontal = MovementLogic.AirVelocity(_horizontal, wish,
                CurrentRunSpeed,
                CurrentRunSpeed * Mathf.Max(1f, _config.HardSpeedCapMultiplier)
                    * _tagging.Multiplier,
                dt, _config);
            float gravity = MovementLogic.Gravity(_config);
            // Exact constant-acceleration step, not Euler: the sampled apex
            // and air time are the tuned height and time, tick for tick.
            float dy = _verticalVelocity * dt - 0.5f * gravity * dt * dt;
            _verticalVelocity -= gravity * dt;
            _airTime += dt;
            float fallSpeed = -_verticalVelocity;

            CollideAndSlide(_horizontal * dt + Vector3.up * dy, false);

            if (_verticalVelocity > 0f || jumped && dy > 0f)
                return;
            float groundY;
            Vector3 normal;
            SurfaceType surface;
            if (!ProbeGround(_config.SkinWidth + 0.01f, out groundY, out normal, out surface))
                return;
            if (groundY > _position.y + _config.SkinWidth + 0.02f)
                return;
            _position.y = groundY;
            _groundNormal = normal;
            _groundSurface = surface;
            _grounded = true;
            LastAirTime = _airTime;
            _airTime = 0f;
            _verticalVelocity = 0f;
            _jumpLockout = _config.LandingJumpLockout;
            // Landing keeps horizontal speed (hard cap only): the
            // ground tables / grace decide what happens next, not a
            // clamp that would erase air-strafe gain at touchdown.
            ClampHorizontalToHardCap();
            _bhopGraceTicks = Mathf.Clamp(_config.BhopGraceTicks, 0, 4);
            _groundHysteresis.Reset();
            _stepAccumulated = 0f;
            if (OnLand != null)
                OnLand(Mathf.Max(0f, fallSpeed));
            if (fallSpeed > _config.AudibleLandingFallSpeed && OnFootstep != null)
            {
                // Silent jump-peek: walk held at touchdown quiets the
                // landing (config multiplier, estimate).
                float loudness = _config.LandingLoudness;
                if (_config.JumpPeekEnabled && _walkHeld)
                    loudness *= _config.SilentJumpPeekLandingLoudnessMultiplier;
                OnFootstep(new FootstepEvent
                {
                    Surface = _groundSurface,
                    Loudness = loudness,
                    Position = _position,
                    Landing = true
                });
            }
        }

        /// <summary>Keep or lose the ground already held. Acquiring it
        /// is the airborne tick's job (that is where OnLand lives), except
        /// at a ladder exit, which asks explicitly.</summary>
        private void RefreshGround(bool allowAcquire = false)
        {
            if (_verticalVelocity > 0.01f)
            {
                _grounded = false;
                return;
            }
            if (!_grounded && !allowAcquire)
                return;
            float distance = _grounded
                ? _config.GroundSnapDistance
                : _config.SkinWidth * 2f;
            float groundY;
            Vector3 normal;
            SurfaceType surface;
            if (ProbeGround(distance, out groundY, out normal, out surface)
                && groundY <= _position.y + _config.SkinWidth + 0.02f)
            {
                _groundHysteresis.Observe(true);
                _position.y = groundY;
                _groundNormal = normal;
                _groundSurface = surface;
                _grounded = true;
            }
            else if (_grounded && !allowAcquire)
            {
                // Hysteresis: one failed probe at a seam does not drop
                // grounded; LeaveConfirmTicks consecutive misses do.
                // TickGrounded never drops grounded itself.
                _groundHysteresis.LeaveConfirmTicks =
                    _config.GroundLeaveConfirmTicks;
                if (!_groundHysteresis.Observe(false))
                    _grounded = false;
            }
            else if (_grounded)
            {
                _grounded = false;
            }
        }

        private void UpdateFootsteps(Vector3 tickStart)
        {
            Vector3 moved = _position - tickStart;
            moved.y = 0f;
            bool audible = _grounded && _ladder == null && !_crouching && !_walkHeld;
            if (FootstepLogic.Advance(ref _stepAccumulated, moved.magnitude, audible,
                    _config.FootstepStrideMetres) && OnFootstep != null)
            {
                OnFootstep(new FootstepEvent
                {
                    Surface = _groundSurface,
                    Loudness = _config.FootstepLoudness,
                    Position = _position,
                    Landing = false
                });
            }
        }

        // ---- Crouch ---------------------------------------------------------------

        /// <summary>Capsule, eye and (through the host) hitboxes move
        /// together over CrouchTransitionSeconds. Grounded the feet are
        /// anchored; airborne the HEAD is anchored, so crouching in the air
        /// lifts the feet - that is the crouch-jump - and uncrouching in
        /// the air lowers them, after checking the space below. A ceiling
        /// simply keeps the crouch until there is room.</summary>
        private void UpdateCrouch(float dt, MovementInputSnapshot input)
        {
            if (input.Crouch && !_crouching)
            {
                _crouching = true;
                if (OnCrouchChanged != null)
                    OnCrouchChanged(true);
            }
            else if (!input.Crouch && _crouching)
            {
                Vector3 standingFeet = _position;
                if (!_grounded)
                    standingFeet.y -= _config.StandingHeight - _height;
                if (CanOccupy(standingFeet, _config.StandingHeight))
                {
                    _crouching = false;
                    if (OnCrouchChanged != null)
                        OnCrouchChanged(false);
                }
            }

            float target = _crouching ? _config.CrouchingHeight : _config.StandingHeight;
            if (Mathf.Approximately(_height, target))
                return;
            float rate = (_config.StandingHeight - _config.CrouchingHeight)
                / Mathf.Max(0.01f, _config.CrouchTransitionSeconds);
            float next = Mathf.MoveTowards(_height, target, rate * dt);
            if (!_grounded)
                _position.y -= next - _height; // head anchored
            _height = next;
        }

        public bool CanOccupy(Vector3 feet, float height)
        {
            float skin = _config.SkinWidth;
            Vector3 bottom;
            Vector3 top;
            CapsuleEnds(feet + Vector3.up * skin, height - skin * 2f,
                _config.Radius - skin, out bottom, out top);
            int count;
            bool truncated;
            Collider[] overlaps = OverlapQuery(bottom, top, _config.Radius - skin,
                out count, out truncated);
            if (truncated)
                return false; // cannot prove the space is empty: refuse it
            for (int i = 0; i < count; i++)
                if (IsWorld(overlaps[i]))
                    return false;
            return true;
        }

        // ---- Ladder ---------------------------------------------------------------

        private bool TryAttachLadder(MovementInputSnapshot input, Vector3 wish)
        {
            if (_ladderCooldown > 0f)
                return false;
            List<LadderVolume> ladders = LadderVolume.All;
            for (int i = 0; i < ladders.Count; i++)
            {
                LadderVolume ladder = ladders[i];
                if (ladder == null)
                    continue;
                Vector3 relative = _position - ladder.Bottom;
                float outward = Vector3.Dot(relative, ladder.Outward);
                float side = Vector3.Dot(relative, ladder.Side);
                if (Mathf.Abs(side) > ladder.HalfWidth + _config.Radius
                    || outward < -0.1f
                    || outward > _config.Radius + _config.LadderAttachDistance
                    || _position.y < ladder.Bottom.y - 0.1f
                    || _position.y > ladder.TopY)
                    continue;
                bool pushingIn = Vector3.Dot(wish, -ladder.Outward) > 0.5f;
                if (!pushingIn && !input.InteractPressed && !input.InteractHeld)
                    continue;
                _ladder = ladder;
                _ladderSideOffset = Mathf.Clamp(side, -ladder.HalfWidth, ladder.HalfWidth);
                _grounded = false;
                _crouching = false;
                _height = _config.StandingHeight;
                _horizontal = Vector3.zero;
                _verticalVelocity = 0f;
                // A jump buffered on the way in (pressed early in the air,
                // or held against the ladder) dies at the attach: without
                // this the ladder tick that follows in the same Tick read
                // the buffer as a jump-off and spat the actor straight
                // back out into the reattach cooldown (2026-12-16 review).
                _jumpQueue.Clear();
                PlaceOnLadder(Mathf.Clamp(_position.y, ladder.Bottom.y, ladder.TopY));
                return true;
            }
            return false;
        }

        private void PlaceOnLadder(float y)
        {
            _position = _ladder.Bottom
                + _ladder.Outward * (_config.Radius + _config.SkinWidth)
                + _ladder.Side * _ladderSideOffset;
            _position.y = y;
        }

        private void TickLadder(float dt, MovementInputSnapshot input,
            bool mayJumpOff)
        {
            DecelerationTier = DecelerationTier.None;
            // Jump-off is a FRESH press on a tick after the attach, never
            // the buffer: a buffered press belongs to whatever the actor
            // was doing before the ladder, and a movement lock released
            // mid-ladder must not replay one either.
            if (mayJumpOff && input.JumpPressed)
            {
                _jumpQueue.Clear();
                Vector3 outward = _ladder.Outward;
                _ladder = null;
                _ladderCooldown = _config.LadderReattachCooldown;
                _grounded = false;
                _airTime = 0f;
                _horizontal = outward * _config.LadderJumpOutSpeed;
                _verticalVelocity = MovementLogic.JumpSpeed(_config)
                    * _config.LadderJumpSpeedMultiplier;
                return;
            }

            float climb = Mathf.Clamp(input.ClimbAxis, -1f, 1f);
            _ladderSideOffset = Mathf.Clamp(
                _ladderSideOffset + input.MoveAxis.x * _config.LadderClimbSpeed * 0.5f * dt,
                -_ladder.HalfWidth, _ladder.HalfWidth);
            float y = _position.y + climb * _config.LadderClimbSpeed * dt;
            _horizontal = Vector3.zero;
            _verticalVelocity = climb * _config.LadderClimbSpeed;

            if (y >= _ladder.TopY && climb > 0f)
            {
                // Flip over the top to the level's declared exit.
                Vector3 exit = _ladder.TopExit;
                if (exit == Vector3.zero)
                {
                    exit = _ladder.Bottom - _ladder.Outward * (_config.Radius + 0.1f);
                    exit.y = _ladder.TopY;
                }
                _ladder = null;
                _ladderCooldown = _config.LadderReattachCooldown;
                if (CanOccupy(exit, _height))
                    _position = exit;
                _verticalVelocity = 0f;
                _grounded = false;
                RefreshGround(true);
                return;
            }
            if (y <= _ladder.Bottom.y && climb < 0f)
            {
                PlaceOnLadder(_ladder.Bottom.y);
                _ladder = null;
                _ladderCooldown = _config.LadderReattachCooldown;
                _verticalVelocity = 0f;
                _grounded = false;
                RefreshGround(true);
                return;
            }
            PlaceOnLadder(Mathf.Clamp(y, _ladder.Bottom.y, _ladder.TopY));
        }

        // ---- Collision ------------------------------------------------------------

        private static void CapsuleEnds(Vector3 feet, float height, float radius,
            out Vector3 bottom, out Vector3 top)
        {
            float centreSpan = Mathf.Max(0f, height - radius * 2f);
            bottom = feet + Vector3.up * radius;
            top = bottom + Vector3.up * centreSpan;
        }

        private enum CastOutcome
        {
            Clear,
            Hit,
            /// <summary>Even the overflow buffer filled: the nearest hit
            /// is unknowable, so the move is refused outright rather than
            /// swept against a truncated list (already counted as a
            /// SaturationFailure by the query).</summary>
            UnknownBlocked
        }

        private CastOutcome CastCapsule(Vector3 feet, Vector3 direction, float distance,
            out RaycastHit best)
        {
            best = new RaycastHit();
            Vector3 bottom;
            Vector3 top;
            // Sweep the capsule INSET by the skin (same centres, radius
            // minus skin). Real PhysX, measured 2026-12-16: a full
            // capsule resting exactly on the floor reports the floor
            // as a zero-distance hit opposing ANY sweep, so grounded
            // runs stopped after centimetres and a jump read its own
            // floor as a ceiling. Inset, touching geometry is a skin
            // away and only a real approach hits; the caller casts
            // 2 skins past the move and stops 2 skins short of the
            // hit, which is exactly one skin from the real surface.
            CapsuleEnds(feet, _height, _config.Radius, out bottom, out top);
            int count;
            bool truncated;
            RaycastHit[] hits = CapsuleCastQuery(bottom, top,
                _config.Radius - _config.SkinWidth,
                direction, distance, out count, out truncated);
            if (truncated)
                return CastOutcome.UnknownBlocked;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                if (!IsWorld(hits[i].collider))
                    continue;
                // Touching contacts that do not oppose the move (the floor
                // under a horizontal run) are not collisions.
                if (Vector3.Dot(hits[i].normal, direction) >= -0.0001f)
                    continue;
                if (!found || hits[i].distance < best.distance)
                {
                    best = hits[i];
                    found = true;
                }
            }
            return found ? CastOutcome.Hit : CastOutcome.Clear;
        }

        /// <summary>Downward CapsuleCast from a lifted start. Walkable by
        /// normal, or a support edge: a solid whose top is at the feet
        /// (a crate edge the capsule sphere meets diagonally) still holds
        /// the actor up, with an up normal. A steep slope's bounds top is
        /// far above the feet, so it never sneaks in through that door.</summary>
        public bool ProbeGround(float maxDistance, out float groundY,
            out Vector3 normal, out SurfaceType surface)
        {
            groundY = _position.y;
            normal = Vector3.up;
            surface = _groundSurface;
            float lift = _config.GroundProbeLift;
            Vector3 bottom;
            Vector3 top;
            CapsuleEnds(_position + Vector3.up * lift, _height, _config.Radius,
                out bottom, out top);
            int count;
            bool truncated;
            RaycastHit[] hits = CapsuleCastQuery(bottom, top, _config.Radius,
                Vector3.down, lift + maxDistance, out count, out truncated);
            if (truncated)
                return false; // ground is never claimed from a truncated cast
            // The nearest hit that could be ground decides: a walkable or
            // steep surface, or a support edge (a solid whose top is at
            // the feet, which the capsule sphere may meet almost
            // side-on just after a step). Wall faces are neither and are
            // skipped, so a floor beside a wall is still found; a steep
            // slope is NOT skipped, so the floor under it cannot ground
            // anyone through it.
            // Measured 2026-12-16 (.3 down-step): rolling off a ledge,
            // the capsule sphere meets the corner ever more side-on;
            // that steep corner hit was nearest, failed the walkable
            // and support tests, and vetoed the floor a snap below, so
            // the actor fell a step the spec says to snap. A low steep
            // hit is a ledge corner, not a slope: only a solid whose
            // top is a step-height above the feet may block the floor
            // under it (a real 50 degree slope), and only when nearer.
            bool found = false;
            RaycastHit hit = new RaycastHit();
            float blockerDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (!IsWorld(hits[i].collider))
                    continue;
                float solidTop = hits[i].collider.bounds.max.y;
                bool edge = solidTop <= _position.y + _config.SkinWidth + 0.02f
                    && solidTop >= _position.y - maxDistance - 0.02f;
                if (hits[i].normal.y <= 0.05f && !edge)
                    continue;
                if (hits[i].normal.y < WalkableCos && !edge)
                {
                    if (solidTop > _position.y + _config.StepHeight)
                        blockerDistance = Mathf.Min(blockerDistance,
                            hits[i].distance);
                    continue;
                }
                // A walkable face whose surface sits above the feet
                // is a crate/container top the capsule overlaps from
                // the side, not ground: reading it as groundY lifted
                // the feet by the probe lift every tick and ratcheted
                // bots up geometry to y~2.8 (stage-6 batch). Skip it;
                // the real floor hit in the same cast still grounds.
                if (hits[i].normal.y >= WalkableCos &&
                    lift - hits[i].distance >
                        _config.SkinWidth + 0.02f)
                    continue;
                if (!found || hits[i].distance < hit.distance)
                {
                    hit = hits[i];
                    found = true;
                }
            }
            if (found && blockerDistance < hit.distance)
                return false;
            if (!found)
                return false;
            surface = SurfaceOf(hit.collider);
            if (hit.normal.y >= WalkableCos)
            {
                groundY = _position.y + lift - hit.distance;
                normal = hit.normal;
                return true;
            }
            float topY = hit.collider.bounds.max.y;
            if (topY <= _position.y + _config.SkinWidth + 0.02f
                && topY >= _position.y - maxDistance - 0.02f)
            {
                groundY = topY;
                normal = Vector3.up;
                return true;
            }
            return false;
        }

        private void CollideAndSlide(Vector3 displacement, bool allowStep)
        {
            Vector3 remaining = displacement;
            Vector3 previousNormal = Vector3.zero;
            bool hasPrevious = false;
            int iterations = Mathf.Clamp(_config.MaxSlideIterations, 1, 4);
            for (int i = 0; i < iterations; i++)
            {
                float distance = remaining.magnitude;
                if (distance < 0.000001f)
                    return;
                Vector3 direction = remaining / distance;
                RaycastHit hit;
                CastOutcome outcome = CastCapsule(_position, direction,
                    distance + _config.SkinWidth * 2f, out hit);
                if (outcome == CastOutcome.UnknownBlocked)
                    return; // remainder discarded; what already moved was proven
                if (outcome == CastOutcome.Clear)
                {
                    _position += remaining;
                    return;
                }
                float travel = Mathf.Clamp(
                    hit.distance - _config.SkinWidth * 2f, 0f, distance);
                _position += direction * travel;
                remaining -= direction * travel;

                Vector3 normal = hit.normal;
                // A .2 m stair meets the capsule SPHERE diagonally
                // (normal.y about .45, measured 2026-12-16 - twelve
                // stairs were a wall), so wall-likeness alone misses
                // low steps. A solid whose whole top is within step
                // height may also be tried; a 50 degree slope's top is
                // metres above, so it still never gets stepped up.
                if (allowStep && _grounded
                    && (normal.y <= _config.StepWallMaxNormalY
                        || hit.collider.bounds.max.y - _position.y
                            <= _config.StepHeight + 0.001f)
                    && Mathf.Abs(direction.y) < 0.35f && TryStep(hit, direction))
                {
                    _steppedThisTick = true;
                    continue; // same remainder, now above the riser
                }

                if (normal.y < _config.CeilingNormalY && _verticalVelocity > 0f)
                    _verticalVelocity = 0f; // ceiling: vertical clears, horizontal kept

                // A slope too steep to stand on is a wall to a grounded
                // runner (no free climb), and a slide to a falling actor.
                Vector3 slideNormal = normal;
                if (_grounded && normal.y < WalkableCos && normal.y > _config.StepWallMaxNormalY)
                {
                    slideNormal = new Vector3(normal.x, 0f, normal.z);
                    if (slideNormal.sqrMagnitude > 0.0001f)
                        slideNormal.Normalize();
                    else
                        slideNormal = normal;
                }

                // Along-wall: only the normal component is removed.
                // Corner: remainder projects onto the two planes'
                // intersection line (no jitter, no tangential loss
                // beyond what the corner geometry forces).
                if (hasPrevious && Vector3.Dot(previousNormal, slideNormal) < 0.999f)
                    remaining = MovementLogic.CornerSlideVelocity(
                        remaining, previousNormal, slideNormal);
                else
                    remaining = MovementLogic.SlideVelocity(remaining, slideNormal);
                previousNormal = slideNormal;
                hasPrevious = true;

                // Velocity follows the slide, except onto walkable ground
                // while grounded, where map speed is the tuned speed.
                if (!(_grounded && normal.y >= WalkableCos))
                {
                    Vector3 velocity = Velocity;
                    if (Vector3.Dot(velocity, slideNormal) < 0f)
                    {
                        velocity = MovementLogic.SlideVelocity(velocity, slideNormal);
                        _horizontal = new Vector3(velocity.x, 0f, velocity.z);
                        _verticalVelocity = _grounded ? 0f : velocity.y;
                    }
                }
                if (remaining.sqrMagnitude < 0.0000000001f)
                    return;
            }
        }

        /// <summary>Probe the top past a riser face. The ray starts at step
        /// height, so a taller crate is entered from inside and reports no
        /// walkable top within reach - it stays a wall without a special
        /// case. Success lifts the feet to the top; the slide loop then
        /// spends the same remainder above it.</summary>
        private bool TryStep(RaycastHit hit, Vector3 direction)
        {
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude < 0.0001f)
                return false;
            flat.Normalize();
            Vector3 probe = hit.point + flat * _config.StepProbeDepth;
            probe.y = _position.y + _config.StepHeight + _config.SkinWidth + 0.01f;
            int count;
            bool truncated;
            RaycastHit[] rayHits = RaycastQuery(probe, Vector3.down,
                _config.StepHeight + _config.SkinWidth + 0.05f,
                out count, out truncated);
            if (truncated)
                return false; // a step top is never read off a truncated ray
            bool found = false;
            RaycastHit best = new RaycastHit();
            for (int i = 0; i < count; i++)
            {
                if (!IsWorld(rayHits[i].collider))
                    continue;
                if (!found || rayHits[i].distance < best.distance)
                {
                    best = rayHits[i];
                    found = true;
                }
            }
            if (!found || best.normal.y < WalkableCos)
                return false;
            float rise = best.point.y - _position.y;
            if (rise <= 0.01f || rise > _config.StepHeight + 0.001f)
                return false;
            Vector3 lifted = _position;
            lifted.y = best.point.y;
            if (!CanOccupy(lifted, _height))
                return false;
            _position = lifted;
            _groundNormal = best.normal;
            _groundSurface = SurfaceOf(best.collider);
            return true;
        }

        /// <summary>Push out of anything the capsule already overlaps (a
        /// spawn in a wall, an actor separation into one). One shared
        /// hidden probe capsule; ComputePenetration does the geometry.</summary>
        public void Depenetrate()
        {
            // Up to three passes, re-querying after any pass that pushed
            // against more than one solid (or ran truncated): pushing out
            // of one box can push into its neighbour, and a single
            // sequential pass over a stale overlap list leaves a corner
            // spawn still embedded. The common tick - touching the floor,
            // zero or one shallow push - costs exactly one query, as
            // before. A truncated pass is the one place a partial list is
            // acted on, and only as recovery: it is already counted as a
            // SaturationFailure, every push is a real ComputePenetration
            // against a real collider, and the next pass re-queries from
            // the new position instead of calling the partial list done.
            // A concave mesh ComputePenetration cannot solve simply
            // reports no penetration; the passes then end and the sweep's
            // skin width is what keeps the actor out - authored collision
            // here is boxes, and the PlayMode corner test names the scope.
            int maxPasses = Mathf.Clamp(
                _config.PenetrationRecoveryIterations, 1, 4);
            for (int pass = 0; pass < maxPasses; pass++)
            {
                Vector3 bottom;
                Vector3 top;
                CapsuleEnds(_position, _height, _config.Radius, out bottom, out top);
                int count;
                bool truncated;
                Collider[] overlaps = OverlapQuery(bottom, top, _config.Radius,
                    out count, out truncated);
                int pushes = 0;
                for (int i = 0; i < count; i++)
                {
                    Collider other = overlaps[i];
                    if (!IsWorld(other))
                        continue;
                    CapsuleCollider probe = Probe();
                    probe.radius = _config.Radius;
                    probe.height = _height;
                    probe.center = new Vector3(0f, _height * 0.5f, 0f);
                    Vector3 direction;
                    float distance;
                    if (Physics.ComputePenetration(probe, _position, Quaternion.identity,
                            other, other.transform.position, other.transform.rotation,
                            out direction, out distance) && distance > 0.0001f)
                    {
                        Vector3 push = direction * distance;
                        // Never depenetrate UP a tall solid. Squeezed
                        // into a wall/crate corner, the shortest exit
                        // gains an upward component tick after tick and
                        // the capsule climbs the face to the roof line
                        // (stage-6 batch: bots stranded at y~2.8 under
                        // the B tunnel roof, y~4.8-5.0 on walls). A
                        // solid whose top is above step height may only
                        // push the capsule sideways/down; floors and
                        // low steps keep their upward recovery.
                        if (push.y > 0f &&
                            other.bounds.max.y >
                                _position.y + _config.StepHeight)
                            push.y = 0f;
                        if (push.sqrMagnitude <= 0.00000001f)
                            continue;
                        _position += push;
                        pushes++;
                    }
                }
                if (pushes <= 1 && !truncated)
                    return;
                if (pushes == 0)
                    return; // truncated but nothing known penetrates: counted, no guess
            }
        }

        private static CapsuleCollider _probe;

        private static CapsuleCollider Probe()
        {
            if (_probe == null)
            {
                GameObject go = new GameObject("Movement Penetration Probe");
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = GameLayers.IgnoreRaycast;
                _probe = go.AddComponent<CapsuleCollider>();
                _probe.direction = 1; // Y
            }
            return _probe;
        }

        // ---- Collider classification (cached; a tick must not allocate) ----------

        private struct ColliderInfo
        {
            public Collider Collider;
            public bool IsHitbox;
            public SurfaceType Surface;
        }

        private static readonly Dictionary<int, ColliderInfo> InfoCache =
            new Dictionary<int, ColliderInfo>();

        private static ColliderInfo InfoFor(Collider collider)
        {
            int id = collider.GetInstanceID();
            ColliderInfo info;
            if (InfoCache.TryGetValue(id, out info) && info.Collider == collider)
                return info;
            SurfaceTag tag = collider.GetComponent<SurfaceTag>();
            info = new ColliderInfo
            {
                Collider = collider,
                IsHitbox = collider.GetComponent<Hitbox>() != null,
                Surface = tag != null ? tag.Surface : SurfaceType.Concrete
            };
            InfoCache[id] = info;
            return info;
        }

        private bool IsWorld(Collider collider)
        {
            if (collider == null || collider.isTrigger)
                return false;
            for (int i = 0; i < _ignored.Count; i++)
                if (_ignored[i] == collider)
                    return false;
            return !InfoFor(collider).IsHitbox;
        }

        private static SurfaceType SurfaceOf(Collider collider)
        {
            return collider == null ? SurfaceType.Concrete : InfoFor(collider).Surface;
        }

        // ---- Actor vs actor (called by MovementWorld) -----------------------------

        internal void MoveBy(Vector3 delta)
        {
            _position += delta;
        }

        internal void CancelVelocityInto(Vector3 direction)
        {
            float into = Vector3.Dot(_horizontal, direction);
            if (into > 0f)
                _horizontal -= direction * into;
        }

        /// <summary>Landing on a head: held at the head top for the tick,
        /// never grounded, slid off sideways at a fixed speed (dead centre
        /// picks a deterministic direction from the actor id), then falls.</summary>
        internal void SlideOffHead(KinematicMotor other)
        {
            _position.y = other._position.y + other._height;
            _grounded = false;
            _verticalVelocity = 0f; // held for the tick, not accumulating a fall
            Vector3 away = _position - other._position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0004f)
            {
                float angle = (ActorId * 137 % 360) * Mathf.Deg2Rad;
                away = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            }
            away.Normalize();
            _horizontal = away * _config.ActorHeadSlideSpeed;
        }
    }

    /// <summary>
    /// The registered actors and the one central actor-vs-actor pass.
    /// Hosts tick every motor first, then call ResolveActorCollisions once
    /// per fixed tick (PlayerMotor does it, after the mode manager has
    /// ticked the bots): pairs in stable ActorId order, symmetric
    /// separation, then a wall clamp for whoever was pushed, so order of
    /// ticking can never favour one actor and nobody is shoved through a
    /// wall. Fifty actors is 1,225 cheap pair checks - no jobs, no spatial
    /// hash until a measurement asks for one.
    /// </summary>
    public static class MovementWorld
    {
        private static readonly List<KinematicMotor> Actors = new List<KinematicMotor>();

        public static int ActorCount { get { return Actors.Count; } }

        public static void Register(KinematicMotor motor)
        {
            if (motor == null || Actors.Contains(motor))
                return;
            int at = Actors.Count;
            while (at > 0 && Actors[at - 1].ActorId > motor.ActorId)
                at--;
            Actors.Insert(at, motor);
        }

        public static void Unregister(KinematicMotor motor)
        {
            Actors.Remove(motor);
        }

        /// <summary>Tests and scene teardown.</summary>
        public static void Clear()
        {
            Actors.Clear();
        }

        public static void ResolveActorCollisions()
        {
            for (int i = 0; i < Actors.Count; i++)
            {
                for (int j = i + 1; j < Actors.Count; j++)
                    ResolvePair(Actors[i], Actors[j]);
            }
        }

        private static void ResolvePair(KinematicMotor a, KinematicMotor b)
        {
            if (a.IsOnLadder || b.IsOnLadder)
                return;
            Vector3 delta = b.SimulationPosition - a.SimulationPosition;
            delta.y = 0f;
            float reach = a.Radius + b.Radius;
            float distance = delta.magnitude;
            if (distance >= reach)
                return;
            float aFeet = a.SimulationPosition.y;
            float bFeet = b.SimulationPosition.y;
            float aTop = aFeet + a.CapsuleHeight;
            float bTop = bFeet + b.CapsuleHeight;
            float tolerance = a.Config.ActorHeadContactTolerance;

            if (aFeet >= bTop - tolerance && aFeet <= bTop + a.Config.SkinWidth + 0.02f
                && aFeet > bFeet)
            {
                a.SlideOffHead(b);
                return;
            }
            if (bFeet >= aTop - tolerance && bFeet <= aTop + b.Config.SkinWidth + 0.02f
                && bFeet > aFeet)
            {
                b.SlideOffHead(a);
                return;
            }
            if (aFeet >= bTop || bFeet >= aTop)
                return; // clear above / below

            Vector3 direction;
            if (distance < 0.0001f)
            {
                float angle = (a.ActorId * 137 + b.ActorId * 61) % 360 * Mathf.Deg2Rad;
                direction = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                distance = 0f;
            }
            else
            {
                direction = delta / distance;
            }
            float overlap = reach - distance;
            bool aLocked = (a.MovementLock & MovementLock.Movement) != 0;
            bool bLocked = (b.MovementLock & MovementLock.Movement) != 0;
            if (aLocked && bLocked)
                return;
            float aShare = aLocked ? 0f : bLocked ? 1f : 0.5f;
            a.MoveBy(-direction * (overlap * aShare));
            b.MoveBy(direction * (overlap * (1f - aShare)));
            a.CancelVelocityInto(direction);
            b.CancelVelocityInto(-direction);
            if (!aLocked)
                a.Depenetrate();
            if (!bLocked)
                b.Depenetrate();
        }
    }
}
