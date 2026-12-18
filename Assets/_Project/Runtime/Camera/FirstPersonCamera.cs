using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Look control applied in Update, the same frame the counts were sampled,
    /// so aiming is never a simulation tick behind the hand. Raw counts times
    /// degrees-per-count; no smoothing, no acceleration.
    ///
    /// Recoil is a separate offset on top of the player's own yaw/pitch,
    /// owned by RecoilModel and ticked ONLY by WeaponController on the
    /// 128 Hz simulation tick - never here, or it would advance twice and
    /// a shot would again depend on the frame rate. This class just reads
    /// the offset when it writes the transforms. Mouse movement is the
    /// player's own view and nothing else: pulling down compensates by
    /// moving that view against the offset, and the offset still returns
    /// to zero on its own when firing stops, as it did in stage 3.
    ///
    /// ADS and the Operator scope are a magnification on the horizontal FOV
    /// (proper tangent zoom, not FOV divided by the factor) plus a matching
    /// sensitivity multiplier, both eased over about a tenth of a second.
    /// The viewmodel camera is a separate overlay with its own fixed FOV, so
    /// zooming the world never stretches the gun.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class FirstPersonCamera : MonoBehaviour
    {
        [SerializeField] private InputSampler _input;
        [SerializeField] private GameSettings _settings;
        [SerializeField] private Transform _pivot;
        [SerializeField] private Camera _camera;

        private readonly RecoilModel _recoil = new RecoilModel();
        private float _yaw;
        private float _pitch;
        private float _appliedHorizontalFov = -1f;
        private float _appliedAspect = -1f;
        private float _appliedMagnification = -1f;
        private float _magnification = 1f;
        private float _targetMagnification = 1f;
        private float _sensitivityMultiplier = 1f;
        private float _targetSensitivityMultiplier = 1f;
        private MovementConfig _movement;
        private float _dipRemaining;
        private Vector2 _smoothDelta;
        private float _dipDepth;

        public Camera Camera { get { return _camera; } }

        /// <summary>The mouse's yaw / pitch as of the last rendered frame.
        /// The movement tick caches these, so look is never a tick behind
        /// the hand and the simulation never reads a device.</summary>
        public float YawDegrees { get { return _yaw; } }
        public float PitchDegrees { get { return _pitch; } }

        /// <summary>Landing dip, metres, negative while it lasts. There is
        /// no head bob and no strafe lean: this short dip and the motor's
        /// grounded vertical smoothing are the whole camera presentation.
        /// PlayerMotor adds it to the interpolated eye height.</summary>
        public float LandingOffset
        {
            get
            {
                if (_movement == null || _dipRemaining <= 0f)
                    return 0f;
                float total = Mathf.Max(0.01f, _movement.LandingDipSeconds);
                float phase = Mathf.Clamp01(1f - _dipRemaining / total);
                return -_dipDepth * Mathf.Sin(Mathf.PI * Mathf.Sqrt(phase));
            }
        }

        public void SetMovementConfig(MovementConfig config)
        {
            _movement = config;
        }

        /// <summary>One touchdown: depth scaled by fall speed, capped at
        /// the configured full jump. A step off a kerb barely registers.</summary>
        public void NotifyLanded(float fallSpeed)
        {
            if (_movement == null)
                return;
            float scale = Mathf.Clamp01(fallSpeed
                / Mathf.Max(0.1f, _movement.LandingDipFullFallSpeed));
            _dipDepth = _movement.LandingDipMetres * scale;
            _dipRemaining = _movement.LandingDipSeconds;
        }

        /// <summary>The one recoil state: WeaponController ticks it and
        /// lands shots in it, this class applies its offset.</summary>
        public RecoilModel Recoil { get { return _recoil; } }

        public void Configure(InputSampler input, GameSettings settings, Transform pivot, Camera cam)
        {
            _input = input;
            _settings = settings;
            _pivot = pivot;
            _camera = cam;
        }

        private void Awake()
        {
            _yaw = transform.eulerAngles.y;
            ApplyFovIfChanged();
        }

        private void Start()
        {
            // Stage 3 opens on the mode menu (paused, cursor free); locking
            // here would trap the mouse before a mode is even chosen.
            if (GameState.IsPaused)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        /// <summary>Point the player somewhere exact, recoil dropped.
        /// Used when a mode teleports between arenas.</summary>
        public void SetView(float yawDegrees, float pitchDegrees)
        {
            _yaw = yawDegrees;
            _pitch = Mathf.Clamp(pitchDegrees, -89f, 89f);
            _recoil.Reset();
            ApplyView();
        }

        private void Update()
        {
            // Zoom easing uses scaled time, so it simply holds while paused;
            // the FOV is still applied first so the pause slider works.
            float zoomBlend = 1f - Mathf.Exp(-16f * Time.deltaTime);
            _magnification = Mathf.Lerp(_magnification, _targetMagnification, zoomBlend);
            if (Mathf.Abs(_magnification - _targetMagnification) < 0.001f)
                _magnification = _targetMagnification;
            _sensitivityMultiplier = Mathf.Lerp(_sensitivityMultiplier,
                _targetSensitivityMultiplier, zoomBlend);
            ApplyFovIfChanged();

            if (_dipRemaining > 0f)
                _dipRemaining -= Time.deltaTime;

            if (GameState.IsPaused)
                return;

            Vector2 delta = _input.MouseDelta;
            float degreesPerCount = _settings.DegreesPerCount * _sensitivityMultiplier;
            // No-delay look (spec F): raw counts this frame, no
            // smoothing. CameraSmoothingSeconds defaults to 0; only a
            // deliberate config change trades delay for smoothness.
            if (_movement != null && _movement.CameraSmoothingSeconds > 0f)
            {
                float blend = 1f - Mathf.Exp(
                    -Time.deltaTime / _movement.CameraSmoothingSeconds);
                _smoothDelta = Vector2.Lerp(_smoothDelta, delta, blend);
                delta = _smoothDelta;
            }
            _yaw += delta.x * degreesPerCount;
            _pitch = Mathf.Clamp(_pitch - delta.y * degreesPerCount, -89f, 89f);

            ApplyView();
        }

        /// <summary>Write base look + recoil offset into the transforms.
        /// The weapon calls this just before tracing a shot: the base look
        /// is still the last rendered frame's (the mouse is sampled in
        /// Update, by design), but the recoil offset in it is this
        /// simulation tick's, not whatever the last frame left behind.</summary>
        public void ApplyView()
        {
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            _pivot.localRotation = Quaternion.Euler(
                _pitch - _recoil.Offset.y, _recoil.Offset.x, 0f);
        }

        /// <summary>Called by the weapon controller every tick: magnification
        /// 1 and sensitivity 1 when not aiming, the weapon's ADS/scope values
        /// while aiming. Idempotent; the easing happens here in Update.</summary>
        public void SetAim(float magnification, float sensitivityMultiplier)
        {
            _targetMagnification = Mathf.Max(1f, magnification);
            _targetSensitivityMultiplier = Mathf.Clamp(sensitivityMultiplier, 0.01f, 4f);
        }

        /// <summary>First-person spectate: write the world FOV for the
        /// spectated team-mate's magnification directly, from
        /// Spectate5's LateUpdate after this class's Update has run.
        /// The human aim state above is untouched (the dead human is
        /// not aiming); InvalidateFovCache on spectate exit makes the
        /// next Update reapply the human FOV instead of trusting the
        /// cache this write bypassed.</summary>
        public void ApplySpectateMagnification(float magnification)
        {
            if (_camera == null || _settings == null)
                return;
            float aspect = _camera.aspect;
            float halfHorizontalRad =
                _settings.HorizontalFov * 0.5f * Mathf.Deg2Rad;
            float zoomedHalfRad = Mathf.Atan(
                Mathf.Tan(halfHorizontalRad) /
                Mathf.Max(1f, magnification));
            float verticalRad = 2f * Mathf.Atan(
                Mathf.Tan(zoomedHalfRad) / Mathf.Max(0.1f, aspect));
            _camera.fieldOfView = verticalRad * Mathf.Rad2Deg;
        }

        public void InvalidateFovCache()
        {
            _appliedAspect = -1f;
            _appliedHorizontalFov = -1f;
            _appliedMagnification = -1f;
        }

        /// <summary>
        /// The setting is horizontal FOV (103 by default); Unity's
        /// Camera.fieldOfView is vertical, so convert through the aspect
        /// ratio and redo it when the window, the setting or the zoom
        /// changes. Magnification divides the tangent of the half-angle,
        /// which is what an optical zoom does.
        /// </summary>
        private void ApplyFovIfChanged()
        {
            if (_camera == null || _settings == null)
                return;
            float aspect = _camera.aspect;
            float horizontal = _settings.HorizontalFov;
            if (Mathf.Approximately(aspect, _appliedAspect) &&
                Mathf.Approximately(horizontal, _appliedHorizontalFov) &&
                Mathf.Abs(_magnification - _appliedMagnification) < 0.0005f)
                return;

            _appliedAspect = aspect;
            _appliedHorizontalFov = horizontal;
            _appliedMagnification = _magnification;
            float halfHorizontalRad = horizontal * 0.5f * Mathf.Deg2Rad;
            float zoomedHalfRad = Mathf.Atan(Mathf.Tan(halfHorizontalRad) / _magnification);
            float verticalRad = 2f * Mathf.Atan(Mathf.Tan(zoomedHalfRad) / Mathf.Max(0.1f, aspect));
            _camera.fieldOfView = verticalRad * Mathf.Rad2Deg;
        }
    }
}
