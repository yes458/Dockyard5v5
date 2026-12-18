using System;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The player host for the shared KinematicMotor (2026-12-16). The
    /// motor owns the simulation; this class owns the scene wiring, the
    /// capsule collider, the sounds and the presentation.
    ///
    /// Order and authority, stated once: ModeManager (-150) ticks the
    /// modes and bots, this motor (-40) ticks the player, resolves
    /// actor-vs-actor for everybody, snaps the transform to the
    /// SIMULATION position and syncs physics, and only then does the
    /// weapon (0) fire - so a shot's origin is this tick's simulation,
    /// never an interpolated render position. The weapon profile the
    /// motor uses is the one the weapon wrote last tick (one tick of lag
    /// on a switch, the price of not reordering the weapon's own tick).
    /// LateUpdate writes the interpolated position for rendering only;
    /// anything simulating must read SimulationPosition, not the
    /// transform, which between ticks is a picture, not a place.
    ///
    /// Mouse look stays in FirstPersonCamera.Update, raw and immediate;
    /// the tick only caches its yaw. No head bob: a landing dip and
    /// grounded vertical smoothing are the whole presentation.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField] private MovementConfig _config;
        [SerializeField] private InputSampler _input;
        [SerializeField] private Transform _cameraPivot;
        [SerializeField] private EffectsPool _effects;

        private KinematicMotor _motor;
        private PlayerMovementInput _movementInput;
        private CapsuleCollider _capsule;
        private FirstPersonCamera _look;
        private float _presentationY;
        private float _presentationYVelocity;
        private bool _presentationReady;
        private float _stateTime;
        private bool _stateReady;
        // Calls that arrive before a config does (dynamic wiring) are
        // kept, not dropped and never dereferenced through a null motor.
        private bool _hasDeferredProfile;
        private WeaponMovementProfile _deferredProfile;
        private MovementLock _deferredLock;
        // Real interpolation-alpha distribution, recorded every rendered
        // frame for the probe (see InterpolationProbeReport). Ten bins
        // over the clamped alpha plus the raw extremes: fixedTime/time
        // semantics off by one tick show as raw values living outside
        // 0..1, which no offline test can produce or rule out.
        // Spec F: self-built 128 Hz accumulator + look history +
        // opt-in tick recorder. Bots/weapons still tick on Unity's
        // FixedUpdate at the same 128 Hz; phase may differ by under a
        // tick, which the diagnosis report flags for true-machine check.
        private TickAccumulator _accumulator = TickAccumulator.At128Hz(4);
        private readonly LookHistory _lookHistory = new LookHistory(64);
        private readonly InputRecorder _recorder = new InputRecorder(8192);
        private long _tickIndex;
        public InputRecorder Recorder { get { return _recorder; } }
        public long DroppedTicks { get { return _accumulator.DroppedTicks; } }
        private readonly int[] _alphaBins = new int[10];
        private int _alphaSamples;
        private int _alphaClampedLow;
        private int _alphaClampedHigh;
        private int _fixedTicks;
        private float _alphaRawMin;
        private float _alphaRawMax;

        public KinematicMotor Motor { get { EnsureMotor(); return _motor; } }
        public MovementConfig Config { get { return _config; } }
        public bool IsGrounded { get { return _motor != null && _motor.IsGrounded; } }
        public bool IsCrouching { get { return _motor != null && _motor.IsCrouching; } }
        public bool IsAirborne { get { return _motor != null && _motor.IsAirborne; } }
        public bool IsOnLadder { get { return _motor != null && _motor.IsOnLadder; } }
        public float HorizontalSpeed { get { return _motor != null ? _motor.HorizontalSpeed : 0f; } }
        public Vector3 SimulationPosition
        {
            get { return _motor != null ? _motor.SimulationPosition : transform.position; }
        }
        public Vector3 Velocity { get { return _motor != null ? _motor.Velocity : Vector3.zero; } }
        public float SpeedRatio { get { return _motor != null ? _motor.SpeedRatio : 0f; } }
        public float MovementErrorCoefficient
        {
            get { return _motor != null ? _motor.MovementErrorCoefficient : 0f; }
        }
        public MovementState State
        {
            get { return _motor != null ? _motor.State : MovementState.Standing; }
        }
        public DecelerationTier DecelerationTier
        {
            get { return _motor != null ? _motor.DecelerationTier : DecelerationTier.None; }
        }
        public float AirTime { get { return _motor != null ? _motor.AirTime : 0f; } }
        public Vector3 GroundNormal
        {
            get { return _motor != null ? _motor.GroundNormal : Vector3.up; }
        }
        public SurfaceType GroundSurface
        {
            get { return _motor != null ? _motor.GroundSurface : SurfaceType.Concrete; }
        }
        public float CapsuleHeight
        {
            get { return _motor != null ? _motor.CapsuleHeight
                : _config != null ? _config.StandingHeight : 1.8f; }
        }
        public float EyeHeight
        {
            get { return _motor != null ? _motor.EyeHeight
                : _config != null ? _config.StandingEyeHeight : 1.62f; }
        }
        /// <summary>False on a ladder or under a fire lock; the weapon asks.</summary>
        public bool CanFire { get { return _motor == null || _motor.CanFire; } }
        public MovementLock MovementLock
        {
            get { return _motor != null ? _motor.MovementLock : _deferredLock; }
            set
            {
                EnsureMotor();
                if (_motor != null)
                    _motor.MovementLock = value;
                else
                    _deferredLock = value; // no config yet: applied at build
            }
        }

        /// <summary>One discrete audible footstep or landing, at the
        /// player's simulation position. Running on the ground and a real
        /// fall are the only things that raise it; walking, crouching and
        /// the air generate no event at all, so bot hearing cannot leak a
        /// quiet approach.</summary>
        public event Action<Vector3> AudibleFootstep;
        /// <summary>The full event, surface and loudness included.</summary>
        public event Action<FootstepEvent> Footstep;

        /// <summary>Run speed with the current weapon out, before the aim
        /// slowdown. Falls back to the config until a weapon is equipped.</summary>
        public float CurrentRunSpeed
        {
            get { return _motor != null ? _motor.CurrentRunSpeed
                : _config != null ? _config.RunSpeed : 5.4f; }
        }

        public void SetWeaponProfile(WeaponMovementProfile profile)
        {
            EnsureMotor();
            if (_motor != null)
                _motor.SetWeaponProfile(profile);
            else
            {
                _deferredProfile = profile; // no config yet: applied at build
                _hasDeferredProfile = true;
            }
        }

        /// <summary>
        /// The pre-2026-12-16 call, kept so the weapon tick compiles and
        /// runs unchanged. The absolute walk / crouch speeds are NOT used:
        /// the new spec derives them from MovementConfig's multipliers
        /// (0.6 / 0.5), and quietly keeping the old 2.75 / 2.2 would be
        /// the old movement wearing the new one's name. A weapon that
        /// really wants its own absolute speeds sends a
        /// WeaponMovementProfile with the override fields set. The
        /// multiplier arriving here is already the effective ADS factor,
        /// so it is stored as one.
        /// </summary>
        public void SetWeaponMovement(float runSpeed, float walkSpeed,
            float crouchSpeed, float speedMultiplier)
        {
            SetWeaponProfile(new WeaponMovementProfile
            {
                RunSpeed = runSpeed,
                WalkSpeedOverride = 0f,
                CrouchSpeedOverride = 0f,
                AdsSpeedMultiplier = speedMultiplier,
                AdsSlowEnabled = true,
                AimAmount = 1f
            });
        }

        public void ApplyTagging(bool throughWall)
        {
            EnsureMotor();
            if (_motor != null)
                _motor.ApplyTagging(throughWall); // no body yet: nothing to slow
        }

        /// <summary>Atomic: simulation, interpolation snapshots, velocity,
        /// crouch, ladder, tagging and the transform all move together,
        /// then physics is synced, so no ray and no rendered frame can
        /// find the player half way between arenas.</summary>
        public void Teleport(Vector3 position)
        {
            EnsureMotor();
            if (_motor != null)
                _motor.Teleport(position);
            // Without a motor the transform still moves; EnsureMotor
            // teleports the simulation to the transform when it is built.
            transform.position = position;
            _presentationY = position.y;
            _presentationYVelocity = 0f;
            _presentationReady = true;
            SyncCapsule();
            Physics.SyncTransforms();
        }

        /// <summary>Scene wiring, legal before OR after the motor exists
        /// (2026-12-16 code-review fix: it used to leave the motor sampling
        /// the old InputSampler, and a null config left every entry point
        /// one call from a NullReferenceException). A new sampler is pushed
        /// into the live input; a different non-null config rebuilds the
        /// motor around the same simulation position, velocity, weapon
        /// profile and lock (transient state - ladder, crouch, tagging -
        /// resets, as a config swap mid-ladder deserves); a null config
        /// never tears a working motor down, and before any config every
        /// entry point above defers or no-ops instead of dereferencing.</summary>
        public void Configure(MovementConfig config, InputSampler input, Transform cameraPivot,
            EffectsPool effects)
        {
            _input = input;
            _cameraPivot = cameraPivot;
            _effects = effects;
            if (_motor != null && config != null && config != _config)
            {
                Vector3 position = _motor.SimulationPosition;
                Vector3 velocity = _motor.Velocity;
                WeaponMovementProfile profile = _motor.Profile;
                MovementLock movementLock = _motor.MovementLock;
                MovementWorld.Unregister(_motor);
                _motor.OnFootstep -= OnMotorFootstep;
                _motor.OnLand -= OnMotorLand;
                _motor = null;
                _stateReady = false;
                _config = config;
                EnsureMotor();
                if (_motor != null)
                {
                    _motor.Teleport(position);
                    _motor.SetVelocity(velocity);
                    _motor.SetWeaponProfile(profile);
                    _motor.MovementLock = movementLock;
                    transform.position = position;
                    SyncCapsule();
                }
                return;
            }
            if (config != null || _motor == null)
                _config = config;
            if (_movementInput != null)
                _movementInput.SetSampler(_input);
            if (_input != null)
                _input.SetMovementConfig(_config);
            if (_motor != null && _look != null)
                _look.SetMovementConfig(_config);
        }

        /// <summary>Rendered frames the alpha probe has recorded.</summary>
        public int InterpolationSamples { get { return _alphaSamples; } }
        public float InterpolationRawMin { get { return _alphaRawMin; } }
        public float InterpolationRawMax { get { return _alphaRawMax; } }

        public void ResetInterpolationProbe()
        {
            for (int i = 0; i < _alphaBins.Length; i++)
                _alphaBins[i] = 0;
            _alphaSamples = 0;
            _alphaClampedLow = 0;
            _alphaClampedHigh = 0;
            _fixedTicks = 0;
            _alphaRawMin = 0f;
            _alphaRawMax = 0f;
        }

        /// <summary>The real alpha distribution since the last reset, for
        /// the PlayMode probe and any integration log: raw extremes (the
        /// off-by-one-tick detector), clamped-frame counts and a ten-bin
        /// histogram, with the clock it was measured on. Allocates - call
        /// it from probes, never per frame.</summary>
        public string InterpolationProbeReport()
        {
            string bins = "";
            for (int i = 0; i < _alphaBins.Length; i++)
                bins += (i > 0 ? " " : "") + _alphaBins[i];
            return "interpolation alpha: " + _alphaSamples + " frames, "
                + _fixedTicks + " fixed ticks, fixedDeltaTime "
                + Time.fixedDeltaTime + ", raw min " + _alphaRawMin
                + " max " + _alphaRawMax + ", clamped low " + _alphaClampedLow
                + " high " + _alphaClampedHigh + ", bins[0..1] " + bins;
        }

        private void Awake()
        {
            EnsureMotor();
        }

        private void OnDestroy()
        {
            if (_motor != null)
                MovementWorld.Unregister(_motor);
        }

        private void EnsureMotor()
        {
            if (_motor != null || _config == null)
                return;
            _config.EnsureDefaults();
            if (_movementInput == null)
                _movementInput = new PlayerMovementInput(_input);
            else
                _movementInput.SetSampler(_input);
            _motor = new KinematicMotor(_config, 0, _movementInput);
            _motor.Teleport(transform.position);
            _motor.OnFootstep += OnMotorFootstep;
            _motor.OnLand += OnMotorLand;
            MovementWorld.Register(_motor);
            if (_hasDeferredProfile)
                _motor.SetWeaponProfile(_deferredProfile);
            _motor.MovementLock = _deferredLock;

            // A scene serialised before the shared motor still carries a
            // CharacterController; the motor must not share the body with
            // it. The capsule that remains is a plain collider on the
            // player's Ignore Raycast layer, synced to the simulation
            // height every tick - it moves nothing.
            CharacterController legacy = GetComponent<CharacterController>();
            if (legacy != null)
                Destroy(legacy);
            _capsule = GetComponent<CapsuleCollider>();
            if (_capsule == null)
                _capsule = gameObject.AddComponent<CapsuleCollider>();
            _capsule.direction = 1; // Y
            _motor.AddIgnoredCollider(_capsule);
            _look = GetComponent<FirstPersonCamera>();
            if (_look != null)
                _look.SetMovementConfig(_config);
            if (_input != null)
                _input.SetMovementConfig(_config);
            _accumulator = TickAccumulator.At128Hz(
                _config != null ? _config.MaxTicksPerFrame : 4);
            _motor.SetSimTime(Time.time);
            SyncCapsule();
        }

        private void OnMotorFootstep(FootstepEvent step)
        {
            if (_effects != null)
                _effects.PlayFootstep(step.Landing, step.Surface);
            if (Footstep != null)
                Footstep(step);
            if (AudibleFootstep != null)
                AudibleFootstep(step.Position);
        }

        private void OnMotorLand(float fallSpeed)
        {
            if (_look == null)
                _look = GetComponent<FirstPersonCamera>();
            if (_look != null)
            {
                _look.SetMovementConfig(_config);
                _look.NotifyLanded(fallSpeed);
            }
        }

        private void SyncCapsule()
        {
            if (_capsule == null || _motor == null)
                return;
            _capsule.radius = _config.Radius;
            _capsule.height = _motor.CapsuleHeight;
            _capsule.center = new Vector3(0f, _motor.CapsuleHeight * 0.5f, 0f);
        }

        // Spec F: the player ticks from a self-built 128 Hz
        // accumulator in Update (execution order -40: after the
        // sampler at -100 and the camera at -50, so this frame's mouse
        // is in the look history before ticks consume it). At most
        // MaxTicksPerFrame ticks run; excess time is dropped and
        // counted, never spiralled. Pause resets the accumulator so
        // resuming does not replay the paused span.
        private void Update()
        {
            if (GameState.IsPaused)
            {
                _accumulator.Reset();
                if (_motor != null)
                    _motor.SetSimTime(Time.time);
                return;
            }
            EnsureMotor();
            if (_motor == null)
                return;
            if (_look == null)
                _look = GetComponent<FirstPersonCamera>();
            float yaw = _look != null ? _look.YawDegrees : transform.eulerAngles.y;
            float pitch = _look != null ? _look.PitchDegrees : 0f;
            _lookHistory.Push(Time.time, yaw, pitch);

            int ticks = _accumulator.Advance(Time.deltaTime);
            const float dt = 1f / 128f;
            for (int i = 0; i < ticks; i++)
            {
                double tickTime = _motor.SimTime + dt;
                float tickYaw, tickPitch;
                _lookHistory.SampleAt(tickTime, out tickYaw, out tickPitch);
                _movementInput.SetView(tickYaw, tickPitch);
                _motor.Tick(dt);
                _stateTime = (float)_motor.SimTime;
                _stateReady = true;
                _fixedTicks++;
                _tickIndex++;
                if (_recorder.Enabled)
                    _recorder.Record(new MovementTickRecord
                    {
                        Tick = _tickIndex,
                        Time = _motor.SimTime,
                        Grounded = _motor.IsGrounded,
                        Position = _motor.SimulationPosition,
                        HorizontalVelocity = _motor.HorizontalVelocity,
                        Alpha = _accumulator.Alpha
                    });
            }
            if (ticks == 0)
                return;
            // The one central actor pass after the player's ticks.
            // Bots tick on FixedUpdate at the same rate; resolving here
            // keeps player-vs-bot separation at most a tick stale.
            MovementWorld.ResolveActorCollisions();

            // Simulation authority: weapons, rays and combat read this,
            // not the interpolated picture LateUpdate draws.
            transform.position = _motor.SimulationPosition;
            if (_cameraPivot != null)
            {
                Vector3 local = _cameraPivot.localPosition;
                local.y = _motor.EyeHeight;
                _cameraPivot.localPosition = local;
            }
            SyncCapsule();
            Physics.SyncTransforms();
        }

        private void LateUpdate()
        {
            if (_motor == null || GameState.IsPaused || !_stateReady)
                return; // no tick yet: _stateTime means nothing, show nothing new
            // Alpha from the accumulator remainder: clamped 0..1,
            // presentation lags up to a tick, never extrapolates.
            float rawAlpha = _accumulator.Alpha;
            float alpha = Mathf.Clamp01(rawAlpha);
            if (_alphaSamples == 0 || rawAlpha < _alphaRawMin)
                _alphaRawMin = rawAlpha;
            if (_alphaSamples == 0 || rawAlpha > _alphaRawMax)
                _alphaRawMax = rawAlpha;
            _alphaSamples++;
            if (rawAlpha < 0f)
                _alphaClampedLow++;
            if (rawAlpha > 1f)
                _alphaClampedHigh++;
            _alphaBins[Mathf.Min(_alphaBins.Length - 1, (int)(alpha * _alphaBins.Length))]++;
            Vector3 position = _motor.InterpolatedPosition(alpha);

            // Steps and slope joins move the feet in one tick; the picture
            // eases that vertical step over a few frames. Airborne Y is
            // the jump itself and is never smoothed.
            if (!_presentationReady || _motor.IsAirborne || _motor.IsOnLadder)
            {
                _presentationY = position.y;
                _presentationYVelocity = 0f;
                _presentationReady = true;
            }
            else
            {
                _presentationY = Mathf.SmoothDamp(_presentationY, position.y,
                    ref _presentationYVelocity, _config.VerticalSmoothSeconds);
            }
            position.y = _presentationY;
            transform.position = position;

            if (_cameraPivot != null)
            {
                Vector3 local = _cameraPivot.localPosition;
                local.y = _motor.InterpolatedEyeHeight(alpha)
                    + (_look != null ? _look.LandingOffset : 0f);
                _cameraPivot.localPosition = local;
            }
        }
    }
}
