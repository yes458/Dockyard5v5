using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Accessibility visual audio cues, OFF by default
    /// (Stage5Settings.VisualAudioCues). One presentation subscriber on
    /// AudioEventBus5, below the authoritative bot-hearing handler:
    /// it can never change what the AI hears, and a throw here is
    /// fenced by the bus.
    ///
    /// Fairness terms, stated plainly: a marker appears only for an
    /// important sound (gunshot, footsteps, reload, device, defuse
    /// channel) whose own hearing radius actually reaches the living
    /// human, never for the human's own sounds at their feet, and it
    /// shows one of EIGHT coarse directions relative to the camera
    /// plus the sound kind - no distance, no team, no name, no map
    /// position, nothing on the minimap. That is the information a
    /// hearing player gets from the same sound, rounded down; it is
    /// still an accessibility aid a competitive ruleset might refuse,
    /// which is why it ships off.
    /// </summary>
    public sealed class VisualAudioCues5 : MonoBehaviour
    {
        public const int Sectors = 8;
        private const float LifeSeconds = 0.9f;   // estimate
        private const float OwnSoundMetres = 2.5f; // estimate
        private const float RingRadius = 210f;

        private MatchMode _mode;
        private GameObject _canvas;
        private readonly Image[] _markers = new Image[Sectors];
        private readonly float[] _until = new float[Sectors];
        private readonly Color[] _colour = new Color[Sectors];
        private bool _subscribed;

        public void Bind(MatchMode mode) { _mode = mode; }

        private void OnEnable()
        {
            if (_subscribed) return;
            AudioEventBus5.Gameplay += OnSound;
            _subscribed = true;
        }

        private void OnDisable()
        {
            if (!_subscribed) return;
            AudioEventBus5.Gameplay -= OnSound;
            _subscribed = false;
        }

        /// <summary>Pure gate + sector, so EditMode can judge it:
        /// -1 = no marker. Yaw is Unity yaw (0 = +Z, 90 = +X).</summary>
        public static int SectorFor(Vector3 listener, float yawDegrees,
            Vector3 at, float radiusMetres)
        {
            Vector3 delta = at - listener;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < OwnSoundMetres || distance > radiusMetres)
                return -1;
            float bearing = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            float relative = Mathf.DeltaAngle(yawDegrees, bearing);
            int sector = Mathf.RoundToInt(relative / (360f / Sectors));
            return ((sector % Sectors) + Sectors) % Sectors;
        }

        private void OnSound(AudioGameEvent5 sound)
        {
            Stage5Settings settings = Stage5App.Settings;
            if (settings == null || !settings.VisualAudioCues ||
                _mode == null || !_mode.IsActive || _mode.ManualDrive ||
                _mode.SuppressPresentation || _mode.Human == null ||
                !_mode.Human.Alive || _mode.Motor == null)
                return;
            Color colour;
            switch (sound.Source)
            {
                case ContactSource.AudioGunshot: colour = Hud5Ui.Bad; break;
                case ContactSource.AudioSpike:
                case ContactSource.AudioDefuse: colour = Hud5Ui.Device; break;
                case ContactSource.AudioFootstep:
                case ContactSource.AudioReload: colour = Hud5Ui.Ink; break;
                default: return; // visual / damage / death are not sounds
            }
            int sector = SectorFor(_mode.Motor.SimulationPosition,
                _mode.Look != null ? _mode.Look.YawDegrees : 0f,
                sound.Position, sound.RadiusMetres);
            if (sector < 0) return;
            _colour[sector] = colour;
            _until[sector] = Time.unscaledTime + LifeSeconds;
        }

        private void Update()
        {
            Stage5Settings settings = Stage5App.Settings;
            bool on = settings != null && settings.VisualAudioCues &&
                      _mode != null && _mode.IsActive &&
                      _mode.Human != null && _mode.Human.Alive &&
                      !GameState.IsPaused;
            if (!on)
            {
                if (_canvas != null) _canvas.SetActive(false);
                return;
            }
            EnsureCanvas();
            _canvas.SetActive(true);
            float now = Time.unscaledTime;
            for (int i = 0; i < Sectors; i++)
            {
                float left = _until[i] - now;
                _markers[i].gameObject.SetActive(left > 0f);
                if (left > 0f)
                    _markers[i].color = Hud5Ui.WithAlpha(_colour[i],
                        Mathf.Clamp01(left / LifeSeconds));
            }
        }

        private void EnsureCanvas()
        {
            if (_canvas != null) return;
            CanvasScaler scaler;
            Canvas canvas = Hud5Ui.MakeCanvas(transform,
                "Visual Audio Cues 5", 45, out scaler);
            _canvas = canvas.gameObject;
            Ui5.RegisterScaler(scaler);
            for (int i = 0; i < Sectors; i++)
            {
                // Sector 0 = ahead (top), clockwise seen from above,
                // which is clockwise on screen for a right-handed yaw.
                float a = i * (360f / Sectors) * Mathf.Deg2Rad;
                _markers[i] = Hud5Ui.Icon("Cue" + i, _canvas.transform,
                    new Vector2(0.5f, 0.5f),
                    new Vector2(Mathf.Sin(a) * RingRadius,
                                Mathf.Cos(a) * RingRadius),
                    new Vector2(34f, 34f), Icons5.Arrow, Hud5Ui.Ink);
                _markers[i].rectTransform.localRotation =
                    Quaternion.Euler(0f, 0f, -i * (360f / Sectors));
                _markers[i].gameObject.SetActive(false);
            }
        }
    }
}
