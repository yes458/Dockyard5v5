using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using FpsTraining.Stage5;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>
    /// Everything on screen, built in code at startup: crosshair, hitmarker,
    /// scope, ammo, mode HUD, health, and the Chinese mode menu, pause
    /// menu, settings and results screens.
    ///
    /// The mode manager owns the phase, the time scale and the cursor; this
    /// class polls the phase and shows exactly one screen for it, so Esc, a
    /// timer running out and a button click all land in the same place.
    /// Esc means: settings -&gt; back, playing -&gt; pause, paused -&gt;
    /// resume, results -&gt; menu. In the menu it does nothing.
    ///
    /// uGUI rather than IMGUI on purpose: with Active Input Handling set to
    /// the Input System package, OnGUI receives no input events in a player
    /// build, so IMGUI sliders would render but never move. The EventSystem
    /// gets an InputSystemUIInputModule, which assigns its own default UI
    /// actions when added from code. Text uses an OS Chinese font (see
    /// <see cref="UiFont"/>) and is rewritten only when a value changes or
    /// at 10 Hz for clocks, so the HUD is not a per-frame allocation.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class HudAndPause : MonoBehaviour
    {
        private static readonly Color PanelColour = new Color(0.10f, 0.12f, 0.16f, 1f);
        private static readonly Color ButtonColour = new Color(0.16f, 0.20f, 0.26f, 1f);
        private static readonly Color AccentColour = new Color(0.05f, 0.55f, 0.52f, 1f);
        private static readonly Color MutedText = new Color(1f, 1f, 1f, 0.65f);

        [SerializeField] private GameSettings _settings;
        [SerializeField] private InputSampler _input;
        [SerializeField] private WeaponController _weapons;
        [SerializeField] private ModeManager _modes;
        [SerializeField] private PlayerHealth _playerHealth;
        [SerializeField] private Camera _mainCamera;
        [SerializeField] private CalibrationWall _calibration;
        [SerializeField] private BotSettingsUi _botUi;
        [SerializeField] private ViewmodelViewer _viewer;
        [SerializeField] private DockyardEntry _dockyard;
        [SerializeField] private MovementRange _movement;
        [SerializeField] private MatchMode _match;

        private Font _font;
        private Text _fpsText;
        private Text _ammoText;
        private Text _weaponText;
        private Text _loadoutText;
        private Text _modeText;
        private Text _hintText;
        private Text _countdownText;
        private Text _healthText;
        private Text _pauseTitle;
        private Text _resultTitle;
        private Text _resultLines;
        private GameObject _hudRoot;
        private GameObject _crosshairRoot;
        private GameObject _vandalReticleRoot;
        private VandalAdsReticle _vandalReticle;
        private float _vandalReticleAlpha = -1f; // nothing applied yet
        private GameObject _phantomReticleRoot;
        private PhantomAdsReticle _phantomReticle;
        private float _phantomReticleAlpha = -1f;
        private GameObject _scopeRoot;
        private GameObject _menuRoot;
        private GameObject _pauseRoot;
        private GameObject _settingsRoot;
        private GameObject _historyRoot;
        private Text _historyOverview;
        private Text _historyStatus;
        private Text _clearHistoryText;
        // One card per mode, built once with the panel and reused on every
        // open: the chart in particular must not be rebuilt per refresh.
        private HistoryChart[] _historyCharts;
        private Text[] _historyCardStats;
        private Text[] _historyCardNotes;
        private Text[] _historyCardEmpty;
        private readonly Text[] _historyRecentColumns = new Text[2];
        private bool _historyOpen;
        private bool _clearArmed;
        private float _clearConfirmUntil;
        private Text _weaponHintText;
        private Text _moveHintText;
        private GameObject _resultsRoot;
        private GameObject _healthRoot;
        private GameObject _hitmarkerRoot;
        private Image _damageFlash;
        private Image _healthFill;
        private Image[] _difficultyButtons;
        private Image[] _hitmarkerLines;
        private CrosshairView _crosshair;
        private CrosshairView _crosshairPreview;
        private GameObject _killBadgeRoot;
        private RectTransform _killBadgeRect;
        private KillBadge _killBadge;
        private KillBadgeFlash _killFlash;
        private Color _killFlashColour = Color.white;

        private readonly List<NumericRow> _numericRows = new List<NumericRow>();
        private readonly List<ToggleBinding> _toggleBindings = new List<ToggleBinding>();
        private GameObject _basicSettingsRoot;
        private GameObject _crosshairSettingsRoot;
        private GameObject _keysSettingsRoot;
        private GameObject _damageSettingsRoot;
        private Image _basicTab;
        private Image _crosshairTab;
        private Image _keysTab;
        private Image _damageTab;
        private readonly Image[] _armorButtons = new Image[3];
        private TextEntryField _codeField;
        private Text _resolutionText;
        private Image _aimClickButton;
        private Image _aimHoldButton;
        private readonly Image[] _graphicsButtons = new Image[3];
        private readonly Text[] _keyButtonTexts = new Text[KeyBindings.ActionCount];
        private readonly Text[] _mouseButtonTexts = new Text[MouseBindings.ActionCount];
        private int _capturingAction = -1;
        private int _capturingMouseAction = -1;
        // False until every mouse button is up, so the click that opened a
        // mouse capture can never be the button it captures.
        private bool _mouseCaptureArmed;
        private GameObject _captureBlocker;
        private Text _settingsStatus;
        private Text _cmPer360Text;
        private TextEntryField _hexField;
        private TextEntryField _focusedField;
        private bool _crosshairDirty = true;

        private float _fpsAccumulated;
        private int _fpsFrames;
        private float _fpsTimer;
        private float _hudTimer;
        private int _shownAmmo = -1;
        private int _shownReserve = -999;
        private bool _shownFinite;
        private int _shownWeapon = -1;
        private int _shownStatus = -1;
        private WeaponData _shownPrimary;
        private WeaponData _shownSidearm;
        private int _shownSlot = -1;
        private float _shownSpread = -1f;
        private int _seenHitSequence;
        private float _hitmarkerRemaining;
        private int _seenKillSequence;
        private float _killBadgeAge = 100f; // long finished: nothing showing
        private bool _playerWasAlive = true;
        private int _seenDamageSequence;
        private float _damageFlashRemaining;

        // Damage numbers and the last-hit panel, both fed by this class's
        // own cursor into the weapon's hit ring (the mode manager drains
        // the same ring on another, for history). The numbers are a pool
        // built once: a hit rewrites one text and nothing else, and a
        // frame with numbers up only reprojects points and sets colours.
        private sealed class DamageNumber
        {
            public Text Text;
            public Outline Outline;
            public Vector3 Point;
            public Color Colour;
            public float Age;
            public float XOffset;
            public bool Active;
        }

        private const int DamageNumberCount = 24;
        private const float DamageNumberSeconds = 0.8f;
        private readonly DamageNumber[] _damageNumbers =
            new DamageNumber[DamageNumberCount];
        private int _nextDamageNumber;
        private RectTransform _hudRect;
        private GameObject _damageDebugRoot;
        private Text _damageDebugText;
        private long _seenHitEventSequence;
        private HitEvent _lastHit;
        private bool _hasLastHit;
        private bool _damageDebugDirty = true;
        private GameObject _spreadDebugRoot;
        private Text _spreadDebugText;
        private Text _recoilAssistText;
        private float _spreadPanelTimer;
        private float _shownCrosshairFov = -1f;
        private bool _settingsOpen;
        private ModePhase _shownPhase = ModePhase.Results; // forces a first refresh
        private AppFlow5 _stage5;
        private readonly List<KeyValuePair<Text, int>> _legacyTexts =
            new List<KeyValuePair<Text, int>>();
        private bool _phaseShown;

        public void Configure(GameSettings settings, InputSampler input,
            WeaponController weapons, ModeManager modes, PlayerHealth playerHealth,
            Camera mainCamera = null, CalibrationWall calibration = null,
            BotSettingsUi botUi = null, ViewmodelViewer viewer = null,
            DockyardEntry dockyard = null, MovementRange movement = null, MatchMode match = null)
        {
            _settings = settings;
            _input = input;
            _weapons = weapons;
            _modes = modes;
            _playerHealth = playerHealth;
            _mainCamera = mainCamera;
            _calibration = calibration;
            _botUi = botUi;
            _viewer = viewer;
            _dockyard = dockyard;
            _movement = movement;
            _match = match;
        }

        private void Awake()
        {
            // Stage-5C boot services first (log, settings migration,
            // localization, resolution rollback, audio bus), so no
            // panel is built before the language is known.
            if (_settings == null) _settings = FindObjectOfType<GameSettings>();
            AppFlow5.InitializeServices(_settings);
            _font = UiFont.Load();

            if (EventSystem.current == null)
            {
                GameObject eventSystem = new GameObject("EventSystem");
                eventSystem.AddComponent<EventSystem>();
                eventSystem.AddComponent<InputSystemUIInputModule>();
            }

            GameObject canvasGo = new GameObject("HUD Canvas");
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode =
                CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            Ui5.RegisterScaler(scaler); // 5A unified rule, re-applied on resize
            canvasGo.AddComponent<GraphicRaycaster>();

            if (_mainCamera == null)
                _mainCamera = Camera.main;
            _hudRoot = MakeRect("HUD", canvasGo.transform).gameObject;
            _hudRect = (RectTransform)_hudRoot.transform;
            Stretch(_hudRect, 0f, 0f, 0f, 0f);
            BuildDamageFlash(_hudRoot.transform);
            BuildVandalReticle(_hudRoot.transform); // under the crosshair, always
            BuildPhantomReticle(_hudRoot.transform); // likewise: its centre star is under theirs
            BuildCrosshair(_hudRoot.transform);
            BuildScopeOverlay(_hudRoot.transform);
            BuildReadouts(_hudRoot.transform);
            BuildDamageFeedback(_hudRoot.transform); // numbers over the scope too
            BuildKillBadge(_hudRoot.transform); // over the scope, under the menus

            BuildMenuPanel(canvasGo.transform);
            BuildPausePanel(canvasGo.transform);
            BuildResultsPanel(canvasGo.transform);
            BuildHistoryPanel(canvasGo.transform);
            BuildSettingsPanel(canvasGo.transform); // last: settings sit on top
            _hitmarkerRoot.SetActive(false);
            _vandalReticleRoot.SetActive(false);
            _phantomReticleRoot.SetActive(false);
            _scopeRoot.SetActive(false);
            RefreshPhase();
            // The stage-5C shell owns menu/pause/settings from here;
            // the legacy panels above stay as the crosshair editor,
            // damage-test page, training history and the old probe
            // harness's menu (LegacyProbeRun stands the shell down).
            if (!AppFlow5.LegacyProbeRun() && _modes != null)
            {
                if (_match == null) _match = FindObjectOfType<MatchMode>();
                if (_dockyard == null) _dockyard = FindObjectOfType<DockyardEntry>();
                if (_movement == null) _movement = FindObjectOfType<MovementRange>();
                if (_viewer == null) _viewer = FindObjectOfType<ViewmodelViewer>();
                _stage5 = gameObject.AddComponent<AppFlow5>();
                _stage5.Configure(new ShellRefs5
                {
                    Legacy = _settings, Input = _input, Modes = _modes,
                    Match = _match, Dockyard = _dockyard,
                    Calibration = _calibration, BotUi = _botUi,
                    Viewer = _viewer, Movement = _movement,
                    Camera = _mainCamera,
                    OpenLegacyHistory = delegate
                    {
                        _stage5.SetLegacyUp(true);
                        OpenHistory();
                    },
                    RefreshLegacyFonts = RefreshLegacyFonts,
                    OpenLegacySettingsPage = delegate(int page)
                    {
                        _stage5.SetLegacyUp(true);
                        OpenSettings();
                        ShowSettingsPage(page);
                    }
                });
                RefreshPhase();
            }
        }

        /// <summary>FontSizeScale for the legacy canvas: base sizes
        /// recorded at MakeText, re-applied on every shell rebuild
        /// (language/font change), so old pages follow the setting
        /// instead of freezing at boot size.</summary>
        private void RefreshLegacyFonts()
        {
            float scale = Stage5App.Settings != null
                ? Stage5App.Settings.FontSizeScale : 1f;
            for (int i = 0; i < _legacyTexts.Count; i++)
                if (_legacyTexts[i].Key != null)
                    _legacyTexts[i].Key.fontSize = Mathf.Max(10,
                        Mathf.RoundToInt(_legacyTexts[i].Value * scale));
        }

        private void Update()
        {
            // A focused text box owns the keyboard: Escape cancels the
            // edit instead of closing settings, Enter or a click elsewhere
            // commits, and F3 cannot fire halfway through a number. Game
            // keys are already sampled as nothing while paused or in menu.
            bool typing = _focusedField != null;
            // Sampled before either capture can finish this frame: capturing
            // F3 itself (refused as reserved) or Esc (cancel) must not then
            // fall through to the frame-time toggle or the pause handling
            // in the same frame.
            bool wasCapturing = _capturingAction >= 0 || _capturingMouseAction >= 0;
            if (_capturingMouseAction >= 0)
                UpdateMouseCapture(); // the next mouse button, Esc cancels
            else if (_capturingAction >= 0)
                UpdateKeyCapture(); // the next key is the binding, Esc cancels
            else if (typing && _input.PausePressedThisFrame)
                CancelFocusedField();
            else if (typing)
                UpdateTextEntry();
            else if (_input.PausePressedThisFrame)
                OnEscape();

            if (_clearArmed && Time.unscaledTime >= _clearConfirmUntil)
                ResetClearConfirm();

            if (!typing && !wasCapturing && _input.FrameTimeTogglePressedThisFrame)
            {
                _settings.SetShowFrameTime(!_settings.ShowFrameTime);
                _settings.Save();
            }

            if (!_phaseShown || _modes.Phase != _shownPhase)
                RefreshPhase();

            // Alt-tab back into a running mode: one click takes the mouse.
            // Not while the Dockyard test panel holds it on purpose.
            if (_modes.Phase == ModePhase.Playing &&
                !GameState.UiFocusHeld &&
                Cursor.lockState != CursorLockMode.Locked &&
                Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            // Match mode owns health/ammo/hints (MatchUi); the training
            // readouts underneath were a double HUD in real screenshots.
            // Crosshair, hitmarker, scope and kill badge stay.
            bool trainingHud = !_modes.IsMatchSession;
            if (_ammoText != null && _ammoText.gameObject.activeSelf != trainingHud)
            {
                _ammoText.gameObject.SetActive(trainingHud);
                _weaponText.gameObject.SetActive(trainingHud);
                _loadoutText.gameObject.SetActive(trainingHud);
                _weaponHintText.gameObject.SetActive(trainingHud);
                _moveHintText.gameObject.SetActive(trainingHud);
                _modeText.gameObject.SetActive(trainingHud);
                _hintText.gameObject.SetActive(trainingHud);
            }
            UpdateFpsReadout();
            UpdateDamageFlash();
            // Before the Playing return below: the frame has to be able
            // to leave on a pause, a menu or a results screen, not only
            // while play is running.
            UpdateVandalReticle();
            UpdatePhantomReticle();
            // Drained in every phase, so a hit in the same frame as Esc or
            // the session ending still reaches the debug panel and never
            // pops up as a stale number on resume; numbers only spawn
            // while playing.
            UpdateDamageFeedback();
            UpdateSpreadPanels();
            if (_modes.Phase != ModePhase.Playing)
                return;
            UpdateScope();
            UpdateCrosshair();
            UpdateWeaponReadout();
            UpdateHitmarker();
            UpdateKillBadge();
            UpdateModeHud();
        }

        // ---- Screens ----------------------------------------------------------------

        private void OnEscape()
        {
            if (_settingsOpen)
            {
                CloseSettings();
                return;
            }
            if (_historyOpen)
            {
                CloseHistory();
                return;
            }
            if (_stage5 != null && _stage5.HandleEscape())
                return;
            switch (_modes.Phase)
            {
                case ModePhase.Playing: _modes.PauseGame(); break;
                case ModePhase.Paused: _modes.ResumeGame(); break;
                case ModePhase.Results: _modes.BackToMenu(); break;
                // Menu: Esc does nothing. Quitting is a button, not a reflex.
            }
        }

        /// <summary>One screen per phase, decided in one place.</summary>
        private void RefreshPhase()
        {
            _shownPhase = _modes.Phase;
            _phaseShown = true;
            CancelFocusedField();
            _settingsOpen = false;
            _historyOpen = false;
            ClearCapture();
            ResetClearConfirm();
            _hudTimer = 0f;

            _hudRoot.SetActive(_shownPhase == ModePhase.Playing ||
                _shownPhase == ModePhase.Paused);
            // Stage-5C shell present: it draws menu and pause.
            _menuRoot.SetActive(_stage5 == null && _shownPhase == ModePhase.Menu);
            _pauseRoot.SetActive(_stage5 == null && _shownPhase == ModePhase.Paused);
            _resultsRoot.SetActive(_shownPhase == ModePhase.Results);
            _settingsRoot.SetActive(false);
            _historyRoot.SetActive(false);

            if (_shownPhase == ModePhase.Menu)
                RefreshDifficultyButtons();
            if (_shownPhase == ModePhase.Paused && _modes.HasMode)
                _pauseTitle.text = _modes.Definition.DisplayName;
            if (_shownPhase == ModePhase.Results)
            {
                _resultTitle.text = _modes.ResultTitle;
                _resultLines.text = _modes.ResultLines;
            }
            if (_modes.HasMode)
                _hintText.text = _modes.HintLine();
            // A pause or a results screen is no place for a half-shown
            // badge. A round-winning kill is safe: the countdown after it
            // is still Playing, so that badge finishes in front of you.
            // The sequence is also caught up, not just hidden: a kill in
            // the same frame as Esc or the session ending was never
            // consumed (UpdateKillBadge only runs while Playing), and
            // without this its badge would pop up stale on resume or at
            // the next mode's countdown.
            if (_shownPhase != ModePhase.Playing)
            {
                HideKillBadge();
                HideDamageNumbers();
                if (_weapons != null)
                    _seenKillSequence = _weapons.Kills.Sequence;
            }
        }

        private void OpenSettings()
        {
            _settingsOpen = true;
            RefreshControls();
            _settingsRoot.SetActive(true);
            _menuRoot.SetActive(false);
            _pauseRoot.SetActive(false);
        }

        private void CloseSettings()
        {
            CommitFocusedField();
            ClearCapture(); // a capture must not outlive the page that opened it
            _settingsOpen = false;
            _settings.Save();
            _settingsRoot.SetActive(false);
            if (_stage5 != null) { _stage5.SetLegacyUp(false); return; }
            _menuRoot.SetActive(_modes.Phase == ModePhase.Menu);
            _pauseRoot.SetActive(_modes.Phase == ModePhase.Paused);
        }

        private void RefreshDifficultyButtons()
        {
            for (int i = 0; i < _difficultyButtons.Length; i++)
            {
                _difficultyButtons[i].color =
                    i == (int)_modes.Difficulty ? AccentColour : ButtonColour;
            }
        }

        private void RefreshControls()
        {
            for (int i = 0; i < _numericRows.Count; i++)
                SyncNumericRow(_numericRows[i]);
            for (int i = 0; i < _toggleBindings.Count; i++)
                _toggleBindings[i].Toggle.SetIsOnWithoutNotify(_toggleBindings[i].Get());
            if (_hexField != null && _focusedField != _hexField)
                _hexField.SetValueWithoutNotify(_settings.Crosshair.ColourHex);
            if (_codeField != null && _focusedField != _codeField)
                _codeField.SetValueWithoutNotify(CrosshairCode.Export(_settings.Crosshair));
            RefreshResolutionText();
            RefreshAimInputModeButtons();
            RefreshGraphicsButtons();
            RefreshArmorButtons();
            RefreshKeyButtons();
            _crosshairDirty = true;
            RefreshDerived();
        }

        /// <summary>Things that follow from the numbers: cm/360 and the
        /// crosshair preview. Safe to call before the panels exist.</summary>
        private void RefreshDerived()
        {
            if (_cmPer360Text != null)
                _cmPer360Text.text = string.Format("{0:0.0} cm/360", _settings.CmPer360);
            if (_crosshairPreview != null)
                _crosshairPreview.Apply(_settings.Crosshair, 0f, 2f);
            _crosshairDirty = true;
        }

        // ---- Per-frame readouts ------------------------------------------------

        private void UpdateFpsReadout()
        {
            bool show = _settings.ShowFrameTime;
            if (_fpsText.gameObject.activeSelf != show)
                _fpsText.gameObject.SetActive(show);
            if (!show)
                return;

            _fpsAccumulated += Time.unscaledDeltaTime;
            _fpsFrames++;
            _fpsTimer += Time.unscaledDeltaTime;
            if (_fpsTimer < 0.25f)
                return;

            float average = _fpsFrames > 0 ? _fpsAccumulated / _fpsFrames : 0f;
            _fpsText.text = average > 0f
                ? string.Format("{0:0} FPS   {1:0.00} ms", 1f / average, average * 1000f)
                : "-- FPS";
            _fpsAccumulated = 0f;
            _fpsFrames = 0;
            _fpsTimer = 0f;
        }

        private void UpdateCrosshair()
        {
            float spread = _weapons.CurrentSpreadDegrees;
            float fov = _mainCamera == null ? 0f : _mainCamera.fieldOfView;
            if (!_crosshairDirty && Mathf.Abs(spread - _shownSpread) < 0.01f &&
                Mathf.Abs(fov - _shownCrosshairFov) < 0.05f)
                return;
            _shownSpread = spread;
            _shownCrosshairFov = fov;
            _crosshairDirty = false;
            // The gap is the cone half-angle projected through the real
            // lens: tan(spread) against tan(half the vertical FOV), in
            // HUD units. Zooming widens the pixels the same cone covers,
            // exactly as it widens the wall. The player's own switch
            // (ShowDynamicSpread) still turns the whole thing off.
            float dynamicPixels = -1f;
            if (_mainCamera != null && _hudRect != null && fov > 1f)
                dynamicPixels = Mathf.Tan(spread * Mathf.Deg2Rad) *
                    (_hudRect.rect.height * 0.5f) /
                    Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            _crosshair.Apply(_settings.Crosshair, spread, 1f, dynamicPixels);
        }

        /// <summary>The live spread panel and the pull-down assist, 10 Hz
        /// text on their own switches, beside (never instead of) the
        /// damage panel. Both read the weapon's own breakdown and recoil
        /// state, so what they show is what the next shot draws from.</summary>
        private void UpdateSpreadPanels()
        {
            if (_spreadDebugRoot == null)
                return;
            bool playing = _modes.Phase == ModePhase.Playing;
            bool showPanel = playing && _settings.SpreadDebugPanelEnabled;
            bool showAssist = playing && _settings.RecoilAssistEnabled;
            if (_spreadDebugRoot.activeSelf != showPanel)
                _spreadDebugRoot.SetActive(showPanel);
            if (_recoilAssistText.gameObject.activeSelf != showAssist)
                _recoilAssistText.gameObject.SetActive(showAssist);
            if (!showPanel && !showAssist)
                return;
            _spreadPanelTimer -= Time.unscaledDeltaTime;
            if (_spreadPanelTimer > 0f)
                return;
            _spreadPanelTimer = 0.1f;
            SpreadBreakdown spread = _weapons.CurrentSpread;
            RecoilModel recoil = _weapons.Recoil;
            if (showPanel)
                _spreadDebugText.text = string.Format(
                    "散布调试 · {0}\n基础 {1:0.000}° · 移动 {2:0.000}°\n" +
                    "连射 {3:0.000}° · 姿态 ×{4:0.00}\n总散布 {5:0.000}° · 发数索引 {6}\n" +
                    "后坐力 pitch {7:0.00}° · yaw {8:0.00}°",
                    _weapons.Current.DisplayName, spread.Base, spread.Movement,
                    spread.Spray, spread.PostureMultiplier, spread.Total,
                    recoil.ShotsInBurst, recoil.Offset.y, recoil.Offset.x);
            if (showAssist)
                _recoilAssistText.text = recoil.ShotsInBurst == 0
                    ? "压枪辅助 · 未开火"
                    : string.Format(
                        "第 {0} 发 · 累计 pitch {1:0.00}° · yaw {2:0.00}°（往反方向拉）",
                        recoil.ShotsInBurst, recoil.BurstOffset.y,
                        recoil.BurstOffset.x);
        }

        /// <summary>The Vandal's broken gold ADS frame, and only ever
        /// that: the unsuppressed rifle in ordinary ADS, in play, alive,
        /// controls live, not equipping, reloading or cycling. Its
        /// opacity is the viewmodel rig's own aim blend through the
        /// frame's late fade, so it arrives with the last of the gun's
        /// travel and leaves on the same curve when the player lets go -
        /// click and hold alike, because both only move that blend.
        /// Everything else hides it outright in the same frame: a switch
        /// zeroes the blend and changes the weapon, a reload, a death, a
        /// countdown, Esc, the menu and the results all fail a gate
        /// here, and this runs before the Playing return so a pause
        /// cannot freeze it on screen. The player's crosshair is not
        /// read, hidden or touched: the frame has no centre of its own.
        /// </summary>
        /// <summary>The gates both ADS shapes share, so they can never
        /// disagree about a pause, a death or a reload: in play, alive,
        /// controls live, not equipping, reloading, cycling or scoped.
        /// Which gun is out is each shape's own AppliesTo, and those two
        /// are different WeaponSound values, so at most one can show.
        /// </summary>
        private bool AdsReticleEligible()
        {
            return _modes.Phase == ModePhase.Playing &&
                !GameState.ControlsLocked &&
                (!_playerHealth.IsEnabled || _playerHealth.IsAlive) &&
                !_weapons.IsEquipping && !_weapons.IsReloading &&
                !_weapons.IsCyclingBolt && !_weapons.IsScoped;
        }

        private void UpdateVandalReticle()
        {
            bool eligible = AdsReticleEligible() &&
                VandalAdsReticleLogic.AppliesTo(_weapons.Current.Sound,
                    _weapons.Current.AimMode);
            float alpha = eligible
                ? VandalAdsReticleLogic.AlphaAt(_weapons.AimPresentationAmount)
                : 0f;
            if (_vandalReticleRoot.activeSelf != (alpha > 0f))
                _vandalReticleRoot.SetActive(alpha > 0f);
            if (alpha > 0f && Mathf.Abs(alpha - _vandalReticleAlpha) > 0.001f)
            {
                _vandalReticleAlpha = alpha;
                _vandalReticle.color = new Color(1f, 1f, 1f, alpha);
            }
        }

        /// <summary>The Phantom's rose-violet arch, on exactly the
        /// Vandal frame's terms: the suppressed rifle in ordinary ADS
        /// only, opacity from the viewmodel rig's own aim blend through
        /// the same late fade, every other state hiding it outright in
        /// the same frame - a switch zeroes the blend and changes the
        /// weapon, a reload, a death, a countdown, Esc, the menu and
        /// the results all fail the shared gate, and this too runs
        /// before the Playing return. Its centre star is on the exact
        /// screen centre and built under the player's crosshair, which
        /// is not read, hidden or touched.</summary>
        private void UpdatePhantomReticle()
        {
            bool eligible = AdsReticleEligible() &&
                PhantomAdsReticleLogic.AppliesTo(_weapons.Current.Sound,
                    _weapons.Current.AimMode);
            float alpha = eligible
                ? PhantomAdsReticleLogic.AlphaAt(_weapons.AimPresentationAmount)
                : 0f;
            if (_phantomReticleRoot.activeSelf != (alpha > 0f))
                _phantomReticleRoot.SetActive(alpha > 0f);
            if (alpha > 0f && Mathf.Abs(alpha - _phantomReticleAlpha) > 0.001f)
            {
                _phantomReticleAlpha = alpha;
                _phantomReticle.color = new Color(1f, 1f, 1f, alpha);
            }
        }

        private void UpdateScope()
        {
            bool scoped = _weapons.IsScoped;
            if (_scopeRoot.activeSelf != scoped)
                _scopeRoot.SetActive(scoped);
            if (_crosshairRoot.activeSelf == scoped)
                _crosshairRoot.SetActive(!scoped);
        }

        private void UpdateWeaponReadout()
        {
            if (_weapons.Primary != _shownPrimary || _weapons.Sidearm != _shownSidearm ||
                _weapons.Slot != _shownSlot)
            {
                _shownPrimary = _weapons.Primary;
                _shownSidearm = _weapons.Sidearm;
                _shownSlot = _weapons.Slot;
                _loadoutText.text = string.Format(
                    "{0}{1} {2}    {3}{4} {5}    {6}{7} {8}",
                    _shownSlot == 0 ? "> " : "  ",
                    KeyBindings.Display(KeyBindings.For(BindableAction.SlotPrimary)),
                    _shownPrimary != null ? DisplayNames.WeaponName(_shownPrimary.WeaponId) : "—",
                    _shownSlot == 1 ? "> " : "  ",
                    KeyBindings.Display(KeyBindings.For(BindableAction.SlotSidearm)),
                    _shownSidearm != null ? DisplayNames.WeaponName(_shownSidearm.WeaponId) : "—",
                    _shownSlot == 2 ? "> " : "  ",
                    KeyBindings.Display(KeyBindings.For(BindableAction.SlotKnife)),
                    DisplayNames.WeaponName(_weapons.Knife.WeaponId));
            }

            int status = _weapons.IsReloading ? 1
                : _weapons.IsCyclingBolt ? 2
                : _weapons.IsEquipping ? 3 : 0;
            if (_weapons.CurrentIndex == _shownWeapon && _weapons.Ammo == _shownAmmo &&
                _weapons.Reserve == _shownReserve && _weapons.FiniteReserve == _shownFinite &&
                status == _shownStatus)
                return;
            _shownWeapon = _weapons.CurrentIndex;
            _shownAmmo = _weapons.Ammo;
            _shownReserve = _weapons.Reserve;
            _shownFinite = _weapons.FiniteReserve;
            _shownStatus = status;
            _weaponText.text = DisplayNames.WeaponName(_weapons.Current.WeaponId);
            _ammoText.text = status == 1 ? "换弹中"
                : status == 2 ? "拉栓"
                : status == 3 ? "--"
                : _weapons.Current.IsMelee ? "--"
                : _weapons.FiniteReserve ? string.Format("{0} / {1}", _shownAmmo, _shownReserve) : string.Format("{0} / {1}", _shownAmmo, _weapons.Current.MagazineSize);
        }

        private void UpdateHitmarker()
        {
            if (_weapons.HitSequence != _seenHitSequence)
            {
                _seenHitSequence = _weapons.HitSequence;
                _hitmarkerRemaining = 0.14f;
                // Kill red, head gold, through-wall cyan, direct
                // white: a wallbang hit reads apart at a glance.
                Color color = _weapons.LastHitWasKill ? new Color(1f, 0.3f, 0.25f)
                    : _weapons.LastHitWasHead ? new Color(1f, 0.85f, 0.2f)
                    : _weapons.LastHitWasThroughWall
                        ? new Color(0.35f, 0.9f, 1f)
                        : Color.white;
                for (int i = 0; i < _hitmarkerLines.Length; i++)
                    _hitmarkerLines[i].color = color;
                _hitmarkerRoot.SetActive(true);
            }

            if (_hitmarkerRemaining > 0f)
            {
                _hitmarkerRemaining -= Time.deltaTime;
                if (_hitmarkerRemaining <= 0f)
                    _hitmarkerRoot.SetActive(false);
            }
        }

        /// <summary>
        /// The kill badge, low and central: clear of the crosshair by some
        /// 300 pixels at 1080p, clear of the ammo on the right and the
        /// hints along the bottom, and inside the Operator's scope circle
        /// without ever reaching its reticle. Every kill the weapon ringed
        /// since the last frame is walked, however many 128 Hz ticks a slow
        /// frame held, and the badge lands on the newest - refreshed, never
        /// queued. Animation is scale, rise and alpha on prebuilt geometry:
        /// no triangulation and no allocation per frame or per kill.
        /// </summary>
        private void UpdateKillBadge()
        {
            // Death ends a streak. The weapon cannot see PlayerHealth and
            // the mode manager resets rounds, so the transition is caught
            // here, the one place holding both.
            bool alive = !_playerHealth.IsEnabled || _playerHealth.IsAlive;
            if (_playerWasAlive && !alive)
            {
                _weapons.ResetKillStreak();
                HideKillBadge();
            }
            _playerWasAlive = alive;

            KillEvent newest = default(KillEvent);
            bool any = false;
            while (_seenKillSequence < _weapons.Kills.Sequence)
            {
                _seenKillSequence++;
                KillEvent kill;
                if (_weapons.Kills.TryGet(_seenKillSequence, out kill))
                {
                    newest = kill;
                    any = true;
                }
            }
            if (any && _settings.KillBadgeEnabled)
            {
                _killBadge.Show(newest.Theme, newest.Level, newest.Headshot);
                _killFlashColour = newest.Headshot
                    ? new Color(1f, 0.35f, 0.18f)
                    : KillThemes.Spec(newest.Theme).Accent;
                _killBadgeAge = 0f;
                _killBadgeRoot.SetActive(true);
            }
            if (!_settings.KillBadgeEnabled)
            {
                HideKillBadge();
                return;
            }
            if (_killBadgeAge >= KillBadgeLogic.Seconds)
                return;

            _killBadgeAge += Time.deltaTime;
            if (_killBadgeAge >= KillBadgeLogic.Seconds)
            {
                HideKillBadge();
                return;
            }
            float scale = KillBadgeLogic.ScaleAt(_killBadgeAge);
            _killBadge.rectTransform.localScale = new Vector3(scale, scale, 1f);
            _killBadge.color = new Color(1f, 1f, 1f,
                KillBadgeLogic.AlphaAt(_killBadgeAge));
            _killBadgeRect.anchoredPosition = new Vector2(0f,
                KillBadgeY + KillBadgeLogic.RiseAt(_killBadgeAge));
            float flash = KillBadgeLogic.FlashScaleAt(_killBadgeAge);
            _killFlash.rectTransform.localScale = new Vector3(flash, flash, 1f);
            Color flashColour = _killFlashColour;
            flashColour.a = KillBadgeLogic.FlashAlphaAt(_killBadgeAge);
            _killFlash.color = flashColour;
        }

        private const float KillBadgeY = 168f;

        private void HideKillBadge()
        {
            _killBadgeAge = 100f;
            if (_killBadgeRoot != null && _killBadgeRoot.activeSelf)
                _killBadgeRoot.SetActive(false);
        }

        private void BuildKillBadge(Transform parent)
        {
            KillBadge.Prebuild(); // sixty emblems now, none on a kill
            _killBadgeRect = MakeRect("KillBadge", parent);
            _killBadgeRoot = _killBadgeRect.gameObject;
            Place(_killBadgeRect, new Vector2(0.5f, 0f),
                new Vector2(0f, KillBadgeY), new Vector2(340f, 190f));

            RectTransform flashRect = MakeRect("KillBadgeFlash", _killBadgeRect);
            flashRect.sizeDelta = new Vector2(340f, 190f);
            _killFlash = flashRect.gameObject.AddComponent<KillBadgeFlash>();
            _killFlash.raycastTarget = false;

            RectTransform badgeRect = MakeRect("KillEmblem", _killBadgeRect);
            badgeRect.sizeDelta = new Vector2(340f, 190f);
            _killBadge = badgeRect.gameObject.AddComponent<KillBadge>();
            _killBadge.raycastTarget = false;
            _killBadgeRoot.SetActive(false);
        }


        /// <summary>
        /// Every hit the weapon ringed since this cursor last looked: the
        /// newest is kept for the debug panel, and each one spawns a pooled
        /// damage number while playing. The panel's text is rebuilt only
        /// when a hit landed or the switch changed, never per frame.
        /// </summary>
        private void UpdateDamageFeedback()
        {
            if (_weapons != null)
            {
                HitEventBuffer events = _weapons.HitEvents;
                while (_seenHitEventSequence < events.LatestSequence)
                {
                    _seenHitEventSequence++;
                    HitEvent hit;
                    if (!events.TryGet(_seenHitEventSequence, out hit))
                        continue; // overwritten by a newer lap
                    _lastHit = hit;
                    _hasLastHit = true;
                    _damageDebugDirty = true;
                    // Match numbers are MatchHud5's (its own switch);
                    // this training pool stands down in a match so a
                    // hit never draws twice (5A integration).
                    if (_modes.Phase == ModePhase.Playing &&
                        !_modes.IsMatchSession &&
                        _settings.DamageNumbersEnabled)
                        SpawnDamageNumber(hit);
                }
            }
            if (!_settings.DamageNumbersEnabled || _modes.IsMatchSession)
                HideDamageNumbers();
            else
                UpdateDamageNumbers();

            bool show = _settings.DamageDebugPanelEnabled;
            if (_damageDebugRoot.activeSelf != show)
            {
                _damageDebugRoot.SetActive(show);
                _damageDebugDirty = true; // switched on: show the last hit
            }
            if (show && _damageDebugDirty)
            {
                _damageDebugDirty = false;
                _damageDebugText.text = _hasLastHit
                    ? DamageDebugLines(_lastHit)
                    : "伤害调试 · 最新命中\n还没命中";
            }
        }

        private void SpawnDamageNumber(HitEvent hit)
        {
            if (_mainCamera == null ||
                _mainCamera.WorldToViewportPoint(hit.Point).z <= 0f)
                return; // behind the eye already; the panel still has it
            // Round robin: at the fastest fire rate a number's 0.8 s holds
            // well under the pool, and a freak frame reuses the oldest.
            DamageNumber number = _damageNumbers[_nextDamageNumber];
            _nextDamageNumber = (_nextDamageNumber + 1) % DamageNumberCount;
            // A real headshot only: a clicking sphere is head zone all over
            // and wears the plain colour at the plain size.
            bool head = hit.DistinctHead && hit.Zone == HitZone.Head;
            number.Point = hit.Point;
            number.Age = 0f;
            number.Active = true;
            // A fixed stagger by sequence, so a spray's numbers do not sit
            // in one column and no random state is touched for decoration.
            number.XOffset = (int)((hit.Sequence * 37) % 41) - 20f;
            number.Colour = hit.Backstab ? new Color(1f, 0.35f, 0.55f)
                : head ? new Color(1f, 0.72f, 0.15f)
                : hit.DistinctHead && hit.Zone == HitZone.Legs
                    ? new Color(0.62f, 0.82f, 1f)
                    : Color.white;
            number.Text.fontSize = Mathf.Max(10, Mathf.RoundToInt(
                (head || hit.Backstab ? 42 : 31) *
                (Stage5App.Settings != null ? Stage5App.Settings.FontSizeScale : 1f)));
            number.Text.text = hit.Backstab
                ? hit.Damage + " 背刺" : hit.Damage.ToString();
            number.Text.gameObject.SetActive(true);
            PlaceDamageNumber(number);
        }

        private void UpdateDamageNumbers()
        {
            for (int i = 0; i < _damageNumbers.Length; i++)
            {
                DamageNumber number = _damageNumbers[i];
                if (!number.Active)
                    continue;
                number.Age += Time.deltaTime;
                if (number.Age >= DamageNumberSeconds || !PlaceDamageNumber(number))
                {
                    number.Active = false;
                    number.Text.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>Project the world hit point again and rise from it, so
        /// the number stays on the target the player is turning away from.
        /// Viewport to the HUD rect's own size, which is what the canvas
        /// scaler made of this monitor - no reference resolution assumed.
        /// Structs only.</summary>
        /// <returns>False once the point is behind the eye.</returns>
        private bool PlaceDamageNumber(DamageNumber number)
        {
            if (_mainCamera == null)
                return false;
            Vector3 viewport = _mainCamera.WorldToViewportPoint(number.Point);
            if (viewport.z <= 0f)
                return false;
            float t = Mathf.Clamp01(number.Age / DamageNumberSeconds);
            float rise = 58f * (1f - (1f - t) * (1f - t));
            Rect rect = _hudRect.rect;
            number.Text.rectTransform.anchoredPosition = new Vector2(
                viewport.x * rect.width + number.XOffset,
                viewport.y * rect.height + 18f + rise);
            float alpha = t < 0.55f ? 1f : 1f - (t - 0.55f) / 0.45f;
            Color colour = number.Colour;
            colour.a = alpha;
            number.Text.color = colour;
            number.Outline.effectColor = new Color(0f, 0f, 0f, alpha * 0.85f);
            return true;
        }

        private void HideDamageNumbers()
        {
            for (int i = 0; i < _damageNumbers.Length; i++)
            {
                if (_damageNumbers[i] == null || !_damageNumbers[i].Active)
                    continue;
                _damageNumbers[i].Active = false;
                _damageNumbers[i].Text.gameObject.SetActive(false);
            }
        }

        /// <summary>The last hit exactly as the weapon decided it: the real
        /// camera-to-surface distance, not a range sign's nominal metres,
        /// and the staircase step that distance fell on.</summary>
        private static string DamageDebugLines(HitEvent hit)
        {
            string zone = !hit.DistinctHead ? "球靶"
                : hit.Zone == HitZone.Head ? "头"
                : hit.Zone == HitZone.Legs ? "腿" : "身体";
            return string.Format(
                "伤害调试 · 最新命中\n{0} · {1}\n实际距离 {2:0.00} 米 · {3}\n" +
                "最终伤害 {4}（甲 {5} / 血 {6}）\n剩余 血 {7:0} · 甲 {8}{9}",
                string.IsNullOrEmpty(hit.WeaponName) ? "—" : hit.WeaponName,
                zone, hit.Distance, DamageRangeLabel(hit), hit.Damage,
                hit.ArmorDamage, hit.HealthDamage, hit.RemainingHealth,
                hit.RemainingArmor, hit.Killed ? " · 击杀" : "");
        }

        /// <summary>Which step applied, said without inventing a bound:
        /// the knife is flat melee, a last step written 999 is "past the
        /// previous bound" (or the whole table, when it is the only step),
        /// and a real step is above its lower bound and up to its own,
        /// boundary included - the rule DamageCalculator reads.</summary>
        private static string DamageRangeLabel(HitEvent hit)
        {
            if (hit.Melee)
                return (hit.Heavy ? "近战（重击" : "近战（轻击") +
                    (hit.Backstab ? "·背刺）" : "）");
            if (hit.RangeIndex < 0)
                return "区间 —";
            if (hit.RangeMaxDistance >= 999f)
                return hit.RangeLowerExclusive > 0f
                    ? string.Format("区间 >{0:0.#} 米", hit.RangeLowerExclusive)
                    : "区间 全距离";
            return hit.RangeLowerExclusive > 0f
                ? string.Format("区间 >{0:0.#} 且 ≤{1:0.#} 米",
                    hit.RangeLowerExclusive, hit.RangeMaxDistance)
                : string.Format("区间 ≤{0:0.#} 米", hit.RangeMaxDistance);
        }

        private void BuildDamageFeedback(Transform parent)
        {
            for (int i = 0; i < _damageNumbers.Length; i++)
            {
                Text text = MakeText("DamageNumber", parent, "", 31,
                    TextAnchor.MiddleCenter);
                text.fontStyle = FontStyle.Bold;
                // Anchored at the HUD's bottom left, so a viewport point
                // times the rect size is the position, nothing to convert.
                Place(text.rectTransform, Vector2.zero, Vector2.zero,
                    new Vector2(160f, 52f));
                Outline outline = text.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
                outline.effectDistance = new Vector2(2f, -2f);
                text.gameObject.SetActive(false);
                _damageNumbers[i] =
                    new DamageNumber { Text = text, Outline = outline };
            }

            // Top left, under the frame-time readout and clear of the mode
            // line in the middle. Built once, shown only on its switch.
            Image panel = MakeImage("DamageDebug", parent,
                new Color(0.04f, 0.05f, 0.08f, 0.78f), Vector2.zero,
                new Vector2(404f, 168f));
            panel.raycastTarget = false;
            Place(panel.rectTransform, new Vector2(0f, 1f),
                new Vector2(218f, -148f), new Vector2(404f, 168f));
            _damageDebugRoot = panel.gameObject;
            _damageDebugText = MakeText("DamageDebugLines", panel.transform,
                "", 19, TextAnchor.UpperLeft);
            _damageDebugText.lineSpacing = 1.35f;
            Stretch(_damageDebugText.rectTransform, 16f, 12f, 12f, 8f);
            _damageDebugRoot.SetActive(false);

            Image spreadPanel = MakeImage("SpreadDebug", parent,
                new Color(0.04f, 0.05f, 0.08f, 0.78f), Vector2.zero,
                new Vector2(404f, 176f));
            spreadPanel.raycastTarget = false;
            Place(spreadPanel.rectTransform, new Vector2(0f, 1f),
                new Vector2(218f, -330f), new Vector2(404f, 176f));
            _spreadDebugRoot = spreadPanel.gameObject;
            _spreadDebugText = MakeText("SpreadDebugLines", spreadPanel.transform,
                "", 19, TextAnchor.UpperLeft);
            _spreadDebugText.lineSpacing = 1.35f;
            Stretch(_spreadDebugText.rectTransform, 16f, 12f, 12f, 8f);
            _spreadDebugRoot.SetActive(false);

            _recoilAssistText = MakeText("RecoilAssist", parent, "", 21,
                TextAnchor.MiddleCenter);
            _recoilAssistText.color = new Color(0.55f, 0.95f, 0.85f);
            Place(_recoilAssistText.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -130f), new Vector2(900f, 36f));
            _recoilAssistText.gameObject.SetActive(false);
        }

        /// <summary>Clocks and scores at 10 Hz; health and the countdown
        /// every frame, because those are the ones you feel.</summary>
        private void UpdateModeHud()
        {
            bool counting = _modes.IsCountingDown;
            if (_countdownText.gameObject.activeSelf != counting)
                _countdownText.gameObject.SetActive(counting);
            if (counting && _countdownText.text != _modes.CountdownLabel)
                _countdownText.text = _modes.CountdownLabel;

            bool showHealth = _playerHealth.IsEnabled && !_modes.IsMatchSession;
            if (_healthRoot.activeSelf != showHealth)
                _healthRoot.SetActive(showHealth);
            if (showHealth)
            {
                float fraction = Mathf.Clamp01(
                    _playerHealth.Health / Mathf.Max(1f, _playerHealth.MaxHealth));
                RectTransform fill = _healthFill.rectTransform;
                fill.sizeDelta = new Vector2(280f * fraction, 18f);
                _healthFill.color = fraction > 0.5f ? new Color(0.2f, 0.9f, 0.65f)
                    : fraction > 0.25f ? new Color(1f, 0.75f, 0.2f)
                    : new Color(1f, 0.3f, 0.25f);
            }

            _hudTimer -= Time.unscaledDeltaTime;
            if (_hudTimer > 0f)
                return;
            _hudTimer = 0.1f;
            _modeText.text = _modes.HudLine();
            if (showHealth)
                _healthText.text = _playerHealth.MaxArmor > 0
                    ? string.Format("{0} + {1} 甲",
                        Mathf.CeilToInt(_playerHealth.Health), _playerHealth.Armor)
                    : Mathf.CeilToInt(_playerHealth.Health).ToString();
        }

        private void UpdateDamageFlash()
        {
            if (_playerHealth.DamageSequence != _seenDamageSequence)
            {
                _seenDamageSequence = _playerHealth.DamageSequence;
                _damageFlashRemaining = 0.35f;
            }
            if (_damageFlashRemaining <= 0f)
                return;
            _damageFlashRemaining -= Time.unscaledDeltaTime;
            float alpha = Mathf.Max(0f, _damageFlashRemaining / 0.35f) * 0.34f *
                (Stage5App.Settings != null && Stage5App.Settings.ReduceFlashes ? 0.3f : 1f);
            _damageFlash.color = new Color(0.85f, 0.08f, 0.06f, alpha);
        }

        // ---- Construction -------------------------------------------------------

        private void BuildCrosshair(Transform parent)
        {
            _crosshair = new CrosshairView("Crosshair", parent);
            _crosshairRoot = _crosshair.Root;
            _crosshair.Apply(_settings.Crosshair, 0f, 1f);

            _hitmarkerRoot = MakeRect("Hitmarker", parent).gameObject;
            _hitmarkerLines = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0) ? -11f : 11f;
                float y = (i < 2) ? 11f : -11f;
                Image line = MakeImage("HitLine", _hitmarkerRoot.transform, Color.white,
                    new Vector2(x, y), new Vector2(12f, 2.5f));
                line.rectTransform.localRotation = Quaternion.Euler(0f, 0f, (x * y > 0f) ? 45f : -45f);
                _hitmarkerLines[i] = line;
            }
        }

        /// <summary>The Vandal frame's one graphic, centred on the
        /// screen and sized only so its rect is honest - the geometry
        /// is VandalAdsReticleLogic's, about the rect's centre, which
        /// MakeRect anchors to the middle of the canvas. Built before
        /// the crosshair, so the player's own mark is always the top
        /// thing at the centre.</summary>
        private void BuildVandalReticle(Transform parent)
        {
            RectTransform rect = MakeRect("VandalAdsReticle", parent);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(VandalAdsReticleLogic.HalfWidth * 2f,
                VandalAdsReticleLogic.HalfHeight * 2f);
            _vandalReticleRoot = rect.gameObject;
            _vandalReticle = rect.gameObject.AddComponent<VandalAdsReticle>();
            _vandalReticle.raycastTarget = false;
            _vandalReticle.color = new Color(1f, 1f, 1f, 0f);
        }

        /// <summary>The arch's one graphic, centred and built before
        /// the crosshair like the Vandal frame. The rect is sized to the
        /// arch and its stem only so it is honest; the geometry is
        /// PhantomAdsReticleLogic's, about the rect's centre.</summary>
        private void BuildPhantomReticle(Transform parent)
        {
            RectTransform rect = MakeRect("PhantomAdsReticle", parent);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(PhantomAdsReticleLogic.HalfWidth * 2f,
                -PhantomAdsReticleLogic.StemBottomY * 2f);
            _phantomReticleRoot = rect.gameObject;
            _phantomReticle = rect.gameObject.AddComponent<PhantomAdsReticle>();
            _phantomReticle.raycastTarget = false;
            _phantomReticle.color = new Color(1f, 1f, 1f, 0f);
        }

        /// <summary>
        /// Operator scope: a procedurally generated circular mask (black
        /// corners, clear centre, soft edge), oversized black panels so no
        /// aspect ratio can see past it, and a thin reticle. No sprite asset
        /// and no third-party art.
        /// </summary>
        private void BuildScopeOverlay(Transform parent)
        {
            _scopeRoot = MakeRect("Scope", parent).gameObject;
            Transform root = _scopeRoot.transform;
            Color black = new Color(0f, 0f, 0f, 1f);

            const float diameter = 1080f;
            MakeImage("ScopeLeft", root, black,
                new Vector2(-diameter * 0.5f - 1500f, 0f), new Vector2(3000f, 4000f));
            MakeImage("ScopeRight", root, black,
                new Vector2(diameter * 0.5f + 1500f, 0f), new Vector2(3000f, 4000f));
            MakeImage("ScopeTop", root, black,
                new Vector2(0f, diameter * 0.5f + 1500f), new Vector2(4000f, 3000f));
            MakeImage("ScopeBottom", root, black,
                new Vector2(0f, -diameter * 0.5f - 1500f), new Vector2(4000f, 3000f));

            Image mask = MakeImage("ScopeMask", root, Color.white, Vector2.zero,
                new Vector2(diameter, diameter));
            mask.sprite = MakeScopeSprite();

            Color line = new Color(0.05f, 0.05f, 0.06f, 0.9f);
            MakeImage("ScopeLineH", root, line, Vector2.zero, new Vector2(1000f, 2f));
            MakeImage("ScopeLineV", root, line, Vector2.zero, new Vector2(2f, 1000f));
            MakeImage("ScopeDot", root, new Color(0.9f, 0.15f, 0.12f, 1f),
                Vector2.zero, new Vector2(4f, 4f));
            for (int i = 1; i <= 3; i++)
            {
                float offset = i * 90f;
                MakeImage("ScopeTick", root, line, new Vector2(offset, 0f), new Vector2(2f, 14f));
                MakeImage("ScopeTick", root, line, new Vector2(-offset, 0f), new Vector2(2f, 14f));
                MakeImage("ScopeTick", root, line, new Vector2(0f, -offset), new Vector2(14f, 2f));
            }
        }

        private static Sprite MakeScopeSprite()
        {
            const int size = 512;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[size * size];
            float centre = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Sqrt((x - centre) * (x - centre) +
                        (y - centre) * (y - centre)) / centre;
                    // Clear inside 0.94, solid black by 1.0.
                    float alpha = Mathf.Clamp01((distance - 0.94f) / 0.06f);
                    pixels[y * size + x] = new Color(0f, 0f, 0f, alpha);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f), 100f);
        }

        private void BuildDamageFlash(Transform parent)
        {
            _damageFlash = MakeImage("DamageFlash", parent,
                new Color(0.85f, 0.08f, 0.06f, 0f), Vector2.zero, Vector2.zero);
            Stretch(_damageFlash.rectTransform, 0f, 0f, 0f, 0f);
        }

        private void BuildReadouts(Transform parent)
        {
            _fpsText = MakeText("Fps", parent, "-- FPS", 22, TextAnchor.UpperLeft);
            Place(_fpsText.rectTransform, new Vector2(0f, 1f), new Vector2(170f, -24f), new Vector2(320f, 32f));
            // Bottom-left: top-left is the minimap in a match, and
            // the old centre pivot clipped the text off-screen.
            _fpsText.rectTransform.anchorMin = Vector2.zero;
            _fpsText.rectTransform.anchorMax = Vector2.zero;
            _fpsText.rectTransform.pivot = Vector2.zero;
            _fpsText.rectTransform.anchoredPosition = new Vector2(12f, 8f);
            _fpsText.alignment = TextAnchor.LowerLeft;

            _modeText = MakeText("Mode", parent, "", 31, TextAnchor.UpperCenter);
            Place(_modeText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(1300f, 46f));

            _hintText = MakeText("ModeHint", parent, "", 19, TextAnchor.UpperCenter);
            _hintText.color = new Color(1f, 1f, 1f, 0.72f);
            Place(_hintText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -82f), new Vector2(1400f, 30f));

            _countdownText = MakeText("Countdown", parent, "", 56, TextAnchor.MiddleCenter);
            Place(_countdownText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(1000f, 80f));
            _countdownText.gameObject.SetActive(false);

            // Health, only in the modes where something shoots back.
            _healthRoot = MakeRect("Health", parent).gameObject;
            RectTransform healthRect = (RectTransform)_healthRoot.transform;
            Place(healthRect, new Vector2(0f, 0f), new Vector2(190f, 104f), new Vector2(340f, 44f));
            Image barBack = MakeImage("HealthBack", _healthRoot.transform,
                new Color(0.05f, 0.06f, 0.08f, 0.75f), new Vector2(-10f, 0f), new Vector2(284f, 22f));
            barBack.raycastTarget = false;
            _healthFill = MakeImage("HealthFill", _healthRoot.transform,
                new Color(0.2f, 0.9f, 0.65f), Vector2.zero, new Vector2(280f, 18f));
            // Anchored to its own left edge, so shrinking it drains rightwards.
            _healthFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            _healthFill.rectTransform.anchoredPosition = new Vector2(-150f, 0f);
            _healthText = MakeText("HealthValue", _healthRoot.transform, "100", 30, TextAnchor.MiddleLeft);
            // Wide enough for "500 + 50 甲" when the test page hands armour out.
            Place(_healthText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(238f, 0f), new Vector2(200f, 40f));
            _healthRoot.SetActive(false);

            _ammoText = MakeText("Ammo", parent, "", 40, TextAnchor.LowerRight);
            Place(_ammoText.rectTransform, new Vector2(1f, 0f), new Vector2(-170f, 44f), new Vector2(320f, 56f));

            _weaponText = MakeText("Weapon", parent, "", 26, TextAnchor.LowerRight);
            Place(_weaponText.rectTransform, new Vector2(1f, 0f), new Vector2(-170f, 92f), new Vector2(320f, 36f));

            _loadoutText = MakeText("Loadout", parent, "", 20, TextAnchor.LowerLeft);
            _loadoutText.color = new Color(1f, 1f, 1f, 0.85f);
            Place(_loadoutText.rectTransform, new Vector2(0f, 0f), new Vector2(390f, 44f), new Vector2(760f, 32f));

            // Filled by RefreshBindingHints, never hard-coded: every key
            // named here can be rebound, the mouse buttons included.
            _weaponHintText = MakeText("Hint", parent, "", 18, TextAnchor.LowerCenter);
            _weaponHintText.color = new Color(1f, 1f, 1f, 0.55f);
            Place(_weaponHintText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 48f), new Vector2(1700f, 28f));

            _moveHintText = MakeText("MoveHint", parent, "", 18, TextAnchor.LowerCenter);
            _moveHintText.color = new Color(1f, 1f, 1f, 0.4f);
            Place(_moveHintText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(1700f, 28f));
            RefreshBindingHints();
        }

        private GameObject MakeScreen(Transform parent, string name, float dimAlpha)
        {
            Image dim = MakeImage(name, parent, new Color(0.02f, 0.03f, 0.05f, dimAlpha),
                Vector2.zero, Vector2.zero);
            dim.raycastTarget = true;
            Stretch(dim.rectTransform, 0f, 0f, 0f, 0f);
            return dim.gameObject;
        }

        private void BuildMenuPanel(Transform parent)
        {
            _menuRoot = MakeScreen(parent, "ModeMenu", 0.9f);
            Transform root = _menuRoot.transform;

            Text title = MakeText("Title", root, "练枪训练场", 58, TextAnchor.MiddleCenter);
            Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 452f), new Vector2(900f, 80f));
            Text subtitle = MakeText("Subtitle", root,
                "六把武器都在手上：滚轮切枪，切枪 / 换枪的键位可在设置里改", 20, TextAnchor.MiddleCenter);
            subtitle.color = MutedText;
            Place(subtitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 402f), new Vector2(1100f, 32f));

            Text difficultyLabel = MakeText("DifficultyLabel", root, "难度", 22, TextAnchor.MiddleRight);
            Place(difficultyLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-300f, 344f), new Vector2(120f, 36f));
            _difficultyButtons = new Image[3];
            string[] names = { "简单", "普通", "困难" };
            for (int i = 0; i < names.Length; i++)
            {
                TrainingDifficulty difficulty = (TrainingDifficulty)i;
                _difficultyButtons[i] = MakeButton(root, names[i],
                    new Vector2(-140f + i * 170f, 344f), new Vector2(150f, 50f), 22,
                    delegate
                    {
                        _modes.SetDifficulty(difficulty);
                        RefreshDifficultyButtons();
                    });
            }

            // Built from the registry, so the menu can never offer a mode
            // the manager does not have, or hide one it does.
            for (int i = 0; i < TrainingModes.All.Length; i++)
            {
                ModeDefinition definition = TrainingModes.All[i];
                float x = i % 2 == 0 ? -335f : 335f;
                float y = 228f - (i / 2) * 142f;
                Image card = MakeButton(root, "", new Vector2(x, y),
                    new Vector2(640f, 128f), 22,
                    delegate { _modes.StartMode(definition.Id); });
                Image stripe = MakeImage("Stripe", card.transform, AccentColour,
                    new Vector2(-314f, 0f), new Vector2(8f, 128f));
                stripe.raycastTarget = false;
                Text name = MakeText("ModeName", card.transform, definition.DisplayName,
                    34, TextAnchor.MiddleLeft);
                Place(name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-20f, 28f), new Vector2(560f, 48f));
                Text description = MakeText("ModeDescription", card.transform,
                    definition.Description, 20, TextAnchor.MiddleLeft);
                description.color = MutedText;
                Place(description.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-20f, -26f), new Vector2(560f, 40f));
            }

            // The workbench, out of the mode cards' way. Menu only: the
            // viewer is isolated from the 128 Hz game (see its class note).
            // The movement range mirrors the viewer across the title
            // (the title rect ends at x -450): a direct menu door that
            // moves nothing already placed and crowds no mode card.
            MakeButton(root, "移动测试场", new Vector2(-680f, 452f), new Vector2(220f, 50f), 21,
                delegate
                {
                    if (_movement == null)
                        _movement = FindObjectOfType<MovementRange>();
                    if (_movement != null)
                        _movement.Enter();
                });
            MakeButton(root, "武器查看器", new Vector2(680f, 452f), new Vector2(220f, 50f), 21,
                delegate
                {
                    if (_viewer == null)
                        _viewer = FindObjectOfType<ViewmodelViewer>();
                    if (_viewer != null)
                        _viewer.Open();
                });
            // Dockyard gets the strip between the mode cards (their
            // last row ends at y -120) and the button row (top y -220):
            // centred, wider than a utility button, and nothing already
            // placed moves for it.
            MakeButton(root, "Dockyard 5v5 比赛", new Vector2(-380f, -170f),
                new Vector2(360f, 48f), 22,
                delegate
                {
                    if (_match == null) _match = FindObjectOfType<MatchMode>();
                    if (_match != null) _match.OpenSetup();
                });
            MakeButton(root, "爆能器演练", new Vector2(0f, -170f),
                new Vector2(360f, 48f), 22,
                delegate
                {
                    if (_match == null) _match = FindObjectOfType<MatchMode>();
                    if (_match != null) _match.StartSpikeDrill();
                });
            MakeButton(root, "Dockyard 逛图", new Vector2(380f, -170f),
                new Vector2(360f, 48f), 22,
                delegate
                {
                    if (_dockyard == null)
                        _dockyard = FindObjectOfType<DockyardEntry>();
                    if (_dockyard != null)
                        _dockyard.Enter();
                });
            MakeButton(root, "Bot 靶场", new Vector2(-560f, -248f), new Vector2(240f, 56f), 22,
                delegate { if (_botUi != null) _botUi.Open(); });
            MakeButton(root, "校准靶墙", new Vector2(-280f, -248f), new Vector2(240f, 56f), 22,
                delegate { if (_calibration != null) _calibration.Enter(); });
            MakeButton(root, "统计 / 历史", new Vector2(0f, -248f), new Vector2(240f, 56f), 22,
                delegate { OpenHistory(); });
            MakeButton(root, "设置", new Vector2(280f, -248f), new Vector2(240f, 56f), 22,
                delegate { OpenSettings(); });
            MakeButton(root, "退出", new Vector2(560f, -248f), new Vector2(240f, 56f), 22,
                delegate
                {
                    _settings.Save();
                    Application.Quit();
                });

            Text footer = MakeText("Footer", root,
                "移动 / 武器 / 自由练习 / 鼠标开火开镜都可在设置里改键 · Esc 暂停",
                18, TextAnchor.MiddleCenter);
            footer.color = new Color(1f, 1f, 1f, 0.45f);
            Place(footer.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -330f), new Vector2(1400f, 30f));
            Text note = MakeText("Note", root,
                "站稳第一枪只有一个很小的散布锥，跑动和跳跃会飘 —— 急停再开枪",
                18, TextAnchor.MiddleCenter);
            note.color = new Color(1f, 1f, 1f, 0.45f);
            Place(note.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -368f), new Vector2(1400f, 30f));
        }

        private void BuildPausePanel(Transform parent)
        {
            _pauseRoot = MakeScreen(parent, "Pause", 0.82f);
            Image panel = MakeImage("Panel", _pauseRoot.transform, PanelColour,
                Vector2.zero, new Vector2(540f, 660f));
            panel.raycastTarget = true;
            Transform root = panel.transform;

            _pauseTitle = MakeText("Title", root, "", 38, TextAnchor.MiddleCenter);
            Place(_pauseTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 268f), new Vector2(460f, 56f));

            MakeButton(root, "继续", new Vector2(0f, 182f), new Vector2(380f, 62f), 24,
                delegate { _modes.ResumeGame(); });
            MakeButton(root, "重新开始", new Vector2(0f, 104f), new Vector2(380f, 62f), 24,
                delegate { _modes.RestartMode(); });
            MakeButton(root, "结束本局 · 看成绩", new Vector2(0f, 26f), new Vector2(380f, 62f), 24,
                delegate { _modes.EndSession(); });
            MakeButton(root, "设置", new Vector2(0f, -52f), new Vector2(380f, 62f), 24,
                delegate { OpenSettings(); });
            MakeButton(root, "返回模式菜单", new Vector2(0f, -130f), new Vector2(380f, 62f), 24,
                delegate { _modes.BackToMenu(); });

            Text hint = MakeText("Hint", root, "Esc 继续", 18, TextAnchor.MiddleCenter);
            hint.color = MutedText;
            Place(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -226f), new Vector2(400f, 30f));
        }

        private void BuildResultsPanel(Transform parent)
        {
            _resultsRoot = MakeScreen(parent, "Results", 0.85f);
            Image panel = MakeImage("Panel", _resultsRoot.transform, PanelColour,
                Vector2.zero, new Vector2(700f, 780f));
            panel.raycastTarget = true;
            Transform root = panel.transform;

            _resultTitle = MakeText("Title", root, "", 40, TextAnchor.MiddleCenter);
            Place(_resultTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 330f), new Vector2(620f, 60f));
            Image stripe = MakeImage("Stripe", root, AccentColour,
                new Vector2(0f, 292f), new Vector2(560f, 5f));
            stripe.raycastTarget = false;

            _resultLines = MakeText("Lines", root, "", 27, TextAnchor.UpperCenter);
            _resultLines.lineSpacing = 1.45f;
            Place(_resultLines.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 30f), new Vector2(620f, 500f));

            MakeButton(root, "再来一局", new Vector2(-150f, -330f), new Vector2(260f, 62f), 24,
                delegate { _modes.RestartMode(); });
            MakeButton(root, "返回模式菜单", new Vector2(150f, -330f), new Vector2(260f, 62f), 24,
                delegate { _modes.BackToMenu(); });
        }

        private void BuildSettingsPanel(Transform parent)
        {
            _settingsRoot = MakeScreen(parent, "Settings", 0.88f);
            Image panel = MakeImage("Panel", _settingsRoot.transform, PanelColour,
                Vector2.zero, new Vector2(1580f, 950f));
            panel.raycastTarget = true;
            Transform root = panel.transform;

            Text title = MakeText("Title", root, "设置", 38, TextAnchor.MiddleLeft);
            Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-600f, 422f), new Vector2(300f, 52f));

            // Four tabs at 200 where three sat at 220, so the typing hint
            // keeps its one line beside them (tabs end at x 130, the hint
            // runs 160 to 760 inside a panel that ends at 790).
            _basicTab = MakeButton(root, "基础设置", new Vector2(-600f, 362f),
                new Vector2(200f, 52f), 23, delegate { ShowSettingsPage(0); });
            _crosshairTab = MakeButton(root, "准星自定义", new Vector2(-390f, 362f),
                new Vector2(200f, 52f), 23, delegate { ShowSettingsPage(1); });
            _keysTab = MakeButton(root, "改键", new Vector2(-180f, 362f),
                new Vector2(200f, 52f), 23, delegate { ShowSettingsPage(2); });
            _damageTab = MakeButton(root, "伤害测试", new Vector2(30f, 362f),
                new Vector2(200f, 52f), 23, delegate { ShowSettingsPage(3); });

            Text how = MakeText("HowToType", root,
                "点数字框直接打字，回车或点别处生效，Esc 取消本次输入",
                19, TextAnchor.MiddleRight);
            how.color = MutedText;
            Place(how.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(460f, 362f), new Vector2(600f, 34f));

            _basicSettingsRoot = MakeRect("BasicSettings", root).gameObject;
            _crosshairSettingsRoot = MakeRect("CrosshairSettings", root).gameObject;
            _keysSettingsRoot = MakeRect("KeysSettings", root).gameObject;
            _damageSettingsRoot = MakeRect("DamageSettings", root).gameObject;
            BuildBasicSettings(_basicSettingsRoot.transform);
            BuildCrosshairSettings(_crosshairSettingsRoot.transform);
            BuildKeysSettings(_keysSettingsRoot.transform);
            BuildDamageSettings(_damageSettingsRoot.transform);

            _settingsStatus = MakeText("Status", root, "", 19, TextAnchor.MiddleLeft);
            _settingsStatus.color = new Color(1f, 0.82f, 0.4f);
            Place(_settingsStatus.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(-420f, -424f), new Vector2(680f, 34f));
            MakeButton(root, "返回", new Vector2(560f, -424f), new Vector2(240f, 56f), 22,
                delegate { CloseSettings(); });

            // On top of everything, only while a mouse button is being
            // captured. Without it the press that binds the left button
            // also lands on a uGUI button, and its release clicks that
            // button - binding left on the capture row itself would reopen
            // the capture it just finished.
            Image blocker = MakeImage("CaptureBlocker", _settingsRoot.transform,
                new Color(0.02f, 0.03f, 0.05f, 0.62f), Vector2.zero, Vector2.zero);
            blocker.raycastTarget = true;
            Stretch(blocker.rectTransform, 0f, 0f, 0f, 0f);
            Text prompt = MakeText("CapturePrompt", blocker.transform,
                "按一个鼠标键 · Esc 取消", 30, TextAnchor.MiddleCenter);
            Place(prompt.rectTransform, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(900f, 48f));
            _captureBlocker = blocker.gameObject;
            _captureBlocker.SetActive(false);
            RefreshControls();
            ShowSettingsPage(0);
        }

        private void ShowSettingsPage(int page)
        {
            CommitFocusedField();
            ClearCapture();
            _basicSettingsRoot.SetActive(page == 0);
            _crosshairSettingsRoot.SetActive(page == 1);
            _keysSettingsRoot.SetActive(page == 2);
            _damageSettingsRoot.SetActive(page == 3);
            _basicTab.color = page == 0 ? AccentColour : ButtonColour;
            _crosshairTab.color = page == 1 ? AccentColour : ButtonColour;
            _keysTab.color = page == 2 ? AccentColour : ButtonColour;
            _damageTab.color = page == 3 ? AccentColour : ButtonColour;
            RefreshControls();
        }


        // ---- History / statistics ------------------------------------------

        /// <summary>1580 x 950 panel. Overview at y 356, six 470 x 236 cards
        /// in three columns (centres x -495 / 0 / 495, rows y 214 / -36, so
        /// x within +/-730 and the cards span y 332 to -154), the last six
        /// sessions in two columns under them, a status line, then the
        /// buttons at y -420. Everything is built once here; opening the
        /// page only rewrites text and chart data.</summary>
        private void BuildHistoryPanel(Transform parent)
        {
            _historyRoot = MakeScreen(parent, "History", 0.9f);
            Image panel = MakeImage("Panel", _historyRoot.transform, PanelColour,
                Vector2.zero, new Vector2(1580f, 950f));
            panel.raycastTarget = true;
            Transform root = panel.transform;
            Text title = MakeText("Title", root, "统计 / 历史", 38, TextAnchor.MiddleLeft);
            Place(title.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(-600f, 422f), new Vector2(360f, 52f));
            Image stripe = MakeImage("Stripe", root, AccentColour,
                new Vector2(0f, 384f), new Vector2(1460f, 5f));
            stripe.raycastTarget = false;

            _historyOverview = MakeText("Overview", root, "", 20, TextAnchor.MiddleLeft);
            Place(_historyOverview.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 356f), new Vector2(1460f, 32f));

            int count = TrainingModes.All.Length;
            _historyCharts = new HistoryChart[count];
            _historyCardStats = new Text[count];
            _historyCardNotes = new Text[count];
            _historyCardEmpty = new Text[count];
            for (int i = 0; i < count; i++)
            {
                float x = -495f + (i % 3) * 495f;
                float y = i < 3 ? 214f : -36f;
                Image card = MakeImage("ModeCard", root,
                    new Color(0.13f, 0.16f, 0.21f, 1f),
                    new Vector2(x, y), new Vector2(470f, 236f));
                card.raycastTarget = false;
                Transform cardRoot = card.transform;
                Image edge = MakeImage("Stripe", cardRoot, AccentColour,
                    new Vector2(-232f, 0f), new Vector2(6f, 236f));
                edge.raycastTarget = false;
                Text name = MakeText("ModeName", cardRoot,
                    TrainingModes.All[i].DisplayName, 26, TextAnchor.MiddleLeft);
                Place(name.rectTransform, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 92f), new Vector2(434f, 38f));
                _historyCardStats[i] = MakeText("Stats", cardRoot, "", 18,
                    TextAnchor.UpperLeft);
                _historyCardStats[i].lineSpacing = 1.2f;
                Place(_historyCardStats[i].rectTransform, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 30f), new Vector2(434f, 80f));
                _historyCharts[i] = HistoryChart.Create(cardRoot,
                    new Vector2(0f, -48f), new Vector2(434f, 74f));
                _historyCardEmpty[i] = MakeText("Empty", cardRoot, "还没打过", 18,
                    TextAnchor.MiddleCenter);
                _historyCardEmpty[i].color = MutedText;
                Place(_historyCardEmpty[i].rectTransform, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, -48f), new Vector2(434f, 32f));
                _historyCardNotes[i] = MakeText("ChartNote", cardRoot, "", 16,
                    TextAnchor.MiddleLeft);
                _historyCardNotes[i].color = MutedText;
                Place(_historyCardNotes[i].rectTransform, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, -102f), new Vector2(434f, 24f));
            }

            Text recentTitle = MakeText("RecentTitle", root, "最近的局", 20,
                TextAnchor.MiddleLeft);
            Place(recentTitle.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -184f), new Vector2(1460f, 30f));
            for (int i = 0; i < _historyRecentColumns.Length; i++)
            {
                _historyRecentColumns[i] = MakeText("Recent", root, "", 17,
                    TextAnchor.UpperLeft);
                _historyRecentColumns[i].lineSpacing = 1.6f;
                Place(_historyRecentColumns[i].rectTransform, new Vector2(0.5f, 0.5f),
                    new Vector2(i == 0 ? -368f : 368f, -256f),
                    new Vector2(724f, 100f));
            }

            _historyStatus = MakeText("Status", root, "", 17, TextAnchor.MiddleLeft);
            _historyStatus.color = new Color(1f, 0.82f, 0.4f);
            _historyStatus.lineSpacing = 1.15f;
            Place(_historyStatus.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -350f), new Vector2(1460f, 50f));

            // Always here, records or not: an empty history still exports
            // (an empty file, honestly) and still has a way back.
            MakeButton(root, "导出历史", new Vector2(-590f, -420f),
                new Vector2(280f, 56f), 22, delegate { ExportHistory(); });
            Image clear = MakeButton(root, "清空历史", new Vector2(-285f, -420f),
                new Vector2(280f, 56f), 22, delegate { ClearHistory(); });
            _clearHistoryText = clear.GetComponentInChildren<Text>();
            MakeButton(root, "返回", new Vector2(590f, -420f), new Vector2(280f, 56f), 22,
                delegate { CloseHistory(); });
            _historyRoot.SetActive(false);
        }

        private void OpenHistory()
        {
            _historyOpen = true;
            ResetClearConfirm();
            _historyStatus.text = "";
            RefreshHistory();
            _historyRoot.SetActive(true);
            _menuRoot.SetActive(false);
        }

        private void CloseHistory()
        {
            _historyOpen = false;
            ResetClearConfirm();
            _historyRoot.SetActive(false);
            if (_stage5 != null) { _stage5.SetLegacyUp(false); return; }
            _menuRoot.SetActive(_modes.Phase == ModePhase.Menu);
        }

        private void ExportHistory()
        {
            ResetClearConfirm();
            GUIUtility.systemCopyBuffer = HistoryStore.ExportJson();
            string path = HistoryStore.ExportToDefaultFile();
            _historyStatus.text = path != null
                ? "已导出到 " + path + "，JSON 也已复制到剪贴板"
                : "文件导出失败，JSON 已复制到剪贴板";
        }

        /// <summary>Two clicks, the second within a few seconds. The store
        /// keeps one .bak generation, but that is for a mistaken click
        /// found later, not a reason to make the first click the deed.</summary>
        private void ClearHistory()
        {
            if (!_clearArmed)
            {
                if (HistoryStore.All().Count == 0)
                {
                    _historyStatus.text = "历史已经是空的";
                    return;
                }
                _clearArmed = true;
                _clearConfirmUntil = Time.unscaledTime + 4f;
                _clearHistoryText.text = "再点一次确认清空";
                _historyStatus.text = "再点一次就会清空全部历史（几秒后自动取消）";
                return;
            }
            bool cleared = HistoryStore.ClearAll();
            ResetClearConfirm();
            RefreshHistory();
            _historyStatus.text = cleared
                ? "历史已清空（旧文件留了一份 .bak）"
                : "清空失败，历史没有动";
        }

        private void ResetClearConfirm()
        {
            bool wasArmed = _clearArmed;
            _clearArmed = false;
            if (_clearHistoryText != null)
                _clearHistoryText.text = "清空历史";
            // A timed-out confirmation takes its prompt with it; callers
            // with something new to say set the status after this.
            if (wasArmed && _historyStatus != null)
                _historyStatus.text = "";
        }

        /// <summary>Rebuilt on open (and after a clear) only; history is read
        /// from memory, loaded once, and this never runs per frame.</summary>
        private void RefreshHistory()
        {
            IList<SessionRecord> records = HistoryStore.All();
            float seconds = 0f;
            int kills = 0;
            for (int i = 0; i < records.Count; i++)
            {
                seconds += records[i].durationSeconds;
                kills += records[i].kills;
            }
            _historyOverview.text = records.Count == 0
                ? "还没有记录。打完任意一局（无尽模式从暂停里结束本局）就会自动记到这里。"
                : string.Format("总览   {0} 局 · 练习 {1:0.0} 分钟 · 击倒 {2}",
                    records.Count, seconds / 60f, kills);
            // Head hits over humanoid hits, detailed records only: an old
            // history simply does not grow the clause.
            float headHitRate = StatsMath.AverageHeadHitRate(records, -1);
            if (headHitRate >= 0f)
                _historyOverview.text += string.Format(
                    " · 爆头命中率 {0:0}%", headHitRate * 100f);

            for (int m = 0; m < TrainingModes.All.Length; m++)
                RefreshHistoryCard(records, m);

            // Newest six, three to a column, one line each.
            StringBuilder[] columns = { new StringBuilder(), new StringBuilder() };
            int shown = 0;
            for (int i = records.Count - 1; i >= 0 && shown < 6; i--, shown++)
            {
                SessionRecord r = records[i];
                StringBuilder line = columns[shown / 3];
                if (line.Length > 0)
                    line.Append('\n');
                line.AppendFormat("{0}  {1} · {2} · {3} 分 · {4}",
                    HistoryLogic.DisplayTime(r.timestampUtc),
                    TrainingModes.Find((TrainingModeId)
                        Mathf.Clamp(r.modeId, 0, TrainingModes.All.Length - 1)).DisplayName,
                    r.difficultyName, r.score,
                    ScoreLogic.FormatSeconds(r.durationSeconds));
                if (r.modeId == (int)TrainingModeId.Tracking)
                {
                    if (r.onTargetFraction >= 0f)
                        line.AppendFormat(" · 贴靶率 {0:0}%", r.onTargetFraction * 100f);
                }
                else
                {
                    line.AppendFormat(" · 击倒 {0}", r.kills);
                    if (r.accuracy >= 0f)
                        line.AppendFormat(" · 命中率 {0:0}%", r.accuracy * 100f);
                }
            }
            for (int i = 0; i < _historyRecentColumns.Length; i++)
                _historyRecentColumns[i].text = columns[i].ToString();
        }

        private void RefreshHistoryCard(IList<SessionRecord> records, int index)
        {
            ModeDefinition mode = TrainingModes.All[index];
            int id = (int)mode.Id;
            HistoryChart chart = _historyCharts[index];
            float[] scores = StatsMath.RecentScoreValues(records, id, 15);
            chart.SetData(scores, new Color(0.2f, 0.85f, 0.75f, 1f));
            _historyCardEmpty[index].gameObject.SetActive(scores.Length == 0);

            SessionRecord best = HistoryLogic.Best(records, id, -1);
            if (best == null)
            {
                _historyCardStats[index].text = "还没有记录";
                _historyCardNotes[index].text = "";
                return;
            }

            // Totals, not means of per-session rates, so a ten-second
            // session cannot outweigh an hour.
            int shots = 0, hits = 0, playerRounds = 0, botRounds = 0;
            float onTargetTotal = 0f, onTargetBest = -1f;
            int onTargetCount = 0;
            for (int i = 0; i < records.Count; i++)
            {
                SessionRecord r = records[i];
                if (r == null || r.modeId != id)
                    continue;
                shots += r.shots;
                hits += r.hits;
                playerRounds += r.playerRounds;
                botRounds += r.botRounds;
                if (r.onTargetFraction >= 0f)
                {
                    onTargetTotal += r.onTargetFraction;
                    onTargetBest = Mathf.Max(onTargetBest, r.onTargetFraction);
                    onTargetCount++;
                }
            }

            StringBuilder stats = new StringBuilder();
            stats.AppendFormat("最佳 {0}（{1}）· {2} 局\n", best.score,
                best.difficultyName, HistoryLogic.CountFor(records, id));
            if (mode.Id == TrainingModeId.Tracking)
            {
                // No kills and no accuracy worth the name here: how long the
                // crosshair stayed on is the whole mode.
                stats.Append(onTargetCount > 0
                    ? string.Format("平均贴靶率 {0:0}%\n最佳贴靶率 {1:0}%",
                        onTargetTotal / onTargetCount * 100f, onTargetBest * 100f)
                    : "贴靶率 —");
            }
            else
            {
                stats.Append(shots > 0
                    ? string.Format("命中率 {0:0}%", hits * 100f / shots)
                    : "命中率 —");
                float perMinute = StatsMath.AverageKillsPerMinute(records, id);
                if (perMinute >= 0f)
                    stats.AppendFormat(" · 每分钟击杀 {0:0.0}", perMinute);
                // On the accuracy line, compact, and only where detailed
                // records hit a person - the card keeps its three lines.
                float headHits = StatsMath.AverageHeadHitRate(records, id);
                if (headHits >= 0f)
                    stats.AppendFormat(" · 爆头命中 {0:0}%", headHits * 100f);
                stats.Append('\n');
                if (mode.Id == TrainingModeId.Clicking ||
                    mode.Id == TrainingModeId.Peek)
                {
                    float reaction = StatsMath.AverageReactionSeconds(records, id);
                    stats.Append(reaction > 0f
                        ? string.Format("平均反应 {0:0.00} 秒（{1}）", reaction,
                            mode.Id == TrainingModeId.Clicking
                                ? "弹出到命中" : "探头到首中")
                        : "平均反应 —");
                }
                else if (mode.Id == TrainingModeId.Duel)
                {
                    stats.AppendFormat("总回合 你 {0} : {1} 机器人",
                        playerRounds, botRounds);
                }
                else
                {
                    stats.Append("无尽模式，分数随时长增长");
                }
            }
            _historyCardStats[index].text = stats.ToString();
            _historyCardNotes[index].text = scores.Length == 1
                ? string.Format("近 1 局分数 · {0:0}", scores[0])
                : string.Format("近 {0} 局分数 · {1:0} – {2:0} · 上局 {3:0}",
                    scores.Length, chart.MinValue, chart.MaxValue,
                    scores[scores.Length - 1]);
        }

        // ---- Resolution ------------------------------------------------------

        /// <summary>Monitor modes de-duplicated by size (refresh rates are
        /// the display's business; FullScreenWindow keeps the desktop one).</summary>
        private static List<Vector2Int> ResolutionOptions()
        {
            List<Vector2Int> options = new List<Vector2Int>();
            Resolution[] all = Screen.resolutions;
            for (int i = 0; i < all.Length; i++)
            {
                Vector2Int size = new Vector2Int(all[i].width, all[i].height);
                if (size.x >= 640 && size.y >= 360 && !options.Contains(size))
                    options.Add(size);
            }
            options.Sort(delegate(Vector2Int a, Vector2Int b)
            {
                return a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y);
            });
            return options;
        }

        private void CycleResolution(int step)
        {
            CommitFocusedField();
            List<Vector2Int> options = ResolutionOptions();
            if (options.Count == 0)
            {
                SetSettingsStatus("系统没有报出可用分辨率，保持当前");
                return;
            }
            int index = 0;
            long closest = long.MaxValue;
            for (int i = 0; i < options.Count; i++)
            {
                long distance = Math.Abs((long)options[i].x - _settings.ResolutionWidth) +
                    Math.Abs((long)options[i].y - _settings.ResolutionHeight);
                if (distance < closest)
                {
                    closest = distance;
                    index = i;
                }
            }
            index = Mathf.Clamp(index + step, 0, options.Count - 1);
            _settings.SetResolution(options[index].x, options[index].y,
                _settings.FullScreen);
            _settings.Save();
            RefreshResolutionText();
        }

        private void RefreshResolutionText()
        {
            if (_resolutionText != null)
                _resolutionText.text = _settings.ResolutionWidth + " × " +
                    _settings.ResolutionHeight;
        }

        // ---- Key rebinding ---------------------------------------------------

        /// <summary>23 keyboard actions and the two mouse buttons in three
        /// columns, each column 440 wide (left edges x -730 / -220 / 290, so
        /// x within +/-730): mouse and movement, weapons and the fixed
        /// keys, free practice. Rows are 52 apart with 42-high buttons,
        /// first row y 224; the deepest column (mouse + movement) ends at
        /// y -257, the reset button sits at y -330 and the status line at
        /// -424 is clear of both.</summary>
        private void BuildKeysSettings(Transform root)
        {
            Text note = MakeText("Note", root,
                "点按键后按新键（鼠标行点新的鼠标键），Esc 取消，撞键自动互换。Esc / F3 / 回车 / Tab 是保留键。",
                18, TextAnchor.MiddleLeft);
            note.color = MutedText;
            Place(note.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 312f), new Vector2(1460f, 30f));

            // Mouse, then movement: reload lives with the weapons.
            MakeKeysHeader(root, "鼠标", -730f, 268f);
            for (int i = 0; i < MouseBindings.ActionCount; i++)
                MakeMouseRow(root, i, -730f, 224f - i * 52f);
            MakeKeysHeader(root, "移动", -730f, 120f);
            for (int i = 0; i <= 6; i++)
                MakeKeyRow(root, i, -730f, 76f - i * 52f);

            MakeKeysHeader(root, "武器", -220f, 268f);
            for (int i = 7; i <= 12; i++)
                MakeKeyRow(root, i, -220f, 224f - (i - 7) * 52f);
            // Inspect (22) was appended for save compatibility, but it is a
            // weapon action: seventh weapon row, not free practice. The
            // fixed-keys block moves down to clear it (note bottom -298,
            // reset button top -304).
            MakeKeyRow(root, (int)BindableAction.Inspect, -220f, -88f);
            MakeKeysHeader(root, "固定（不能改）", -220f, -140f);
            Text fixedNote = MakeText("FixedNote", root,
                "滚轮 · 切枪\nF3 · 帧时间\nEsc · 暂停 / 取消\n鼠标移动 · 视角",
                19, TextAnchor.UpperLeft);
            fixedNote.color = MutedText;
            fixedNote.lineSpacing = 1.5f;
            Place(fixedNote.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -228f), new Vector2(440f, 140f));

            MakeKeysHeader(root, "自由练习", 290f, 268f);
            for (int i = 13; i <= 21; i++) // free practice only; 22 is Inspect, above
                MakeKeyRow(root, i, 290f, 224f - (i - 13) * 52f);
            MakeKeyRow(root, (int)BindableAction.SlotSpike, 290f, -244f);
            MakeKeyRow(root, (int)BindableAction.DropSpike, 290f, -296f);
            MakeKeyRow(root, (int)BindableAction.DropWeapon, 290f, -348f);

            MakeButton(root, "键位恢复默认", new Vector2(0f, -330f),
                new Vector2(320f, 52f), 21,
                delegate
                {
                    ClearCapture();
                    KeyBindings.ResetAll();
                    MouseBindings.ResetAll();
                    RefreshKeyButtons();
                    RefreshBindingHints();
                    SetSettingsStatus("键盘和鼠标键位已恢复默认");
                });
        }

        private void MakeKeysHeader(Transform root, string label, float left, float y)
        {
            Text header = MakeText("KeysHeader", root, label, 20, TextAnchor.MiddleLeft);
            header.color = new Color(0.35f, 0.9f, 0.82f, 1f);
            header.fontStyle = FontStyle.Bold;
            Place(header.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(left + 220f, y), new Vector2(440f, 30f));
        }

        private void MakeKeyRow(Transform root, int action, float left, float y)
        {
            Text label = MakeText("KeyLabel", root, KeyBindings.DisplayNames[action],
                19, TextAnchor.MiddleLeft);
            Place(label.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(left + 105f, y), new Vector2(210f, 34f));
            Image button = MakeButton(root, " ", new Vector2(left + 330f, y),
                new Vector2(220f, 42f), 19,
                delegate
                {
                    CommitFocusedField();
                    ClearCapture();
                    _capturingAction = action;
                    RefreshKeyButtons();
                    SetSettingsStatus("按一个新键，Esc 取消");
                });
            _keyButtonTexts[action] = button.GetComponentInChildren<Text>();
        }

        private void MakeMouseRow(Transform root, int action, float left, float y)
        {
            Text label = MakeText("MouseLabel", root, MouseBindings.DisplayNames[action],
                19, TextAnchor.MiddleLeft);
            Place(label.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(left + 105f, y), new Vector2(210f, 34f));
            Image button = MakeButton(root, " ", new Vector2(left + 330f, y),
                new Vector2(220f, 42f), 19,
                delegate
                {
                    CommitFocusedField();
                    ClearCapture();
                    _capturingMouseAction = action;
                    _mouseCaptureArmed = false; // see UpdateMouseCapture
                    if (_captureBlocker != null)
                        _captureBlocker.SetActive(true);
                    RefreshKeyButtons();
                    SetSettingsStatus("按一个鼠标键，Esc 取消");
                });
            _mouseButtonTexts[action] = button.GetComponentInChildren<Text>();
        }

        private void ClearCapture()
        {
            _capturingAction = -1;
            _capturingMouseAction = -1;
            _mouseCaptureArmed = false;
            if (_captureBlocker != null)
                _captureBlocker.SetActive(false);
        }

        /// <summary>Every row, both kinds: a swap changes the row that held
        /// the key or button too, not just the one that was clicked.</summary>
        private void RefreshKeyButtons()
        {
            for (int i = 0; i < _keyButtonTexts.Length; i++)
            {
                if (_keyButtonTexts[i] == null)
                    continue;
                _keyButtonTexts[i].text = i == _capturingAction
                    ? "按新键…"
                    : KeyBindings.Display(KeyBindings.For((BindableAction)i));
            }
            for (int i = 0; i < _mouseButtonTexts.Length; i++)
            {
                if (_mouseButtonTexts[i] == null)
                    continue;
                _mouseButtonTexts[i].text = i == _capturingMouseAction
                    ? "按鼠标键…"
                    : MouseBindings.Display(MouseBindings.For((MouseAction)i));
            }
        }

        private void UpdateKeyCapture()
        {
            UnityEngine.InputSystem.Key key;
            if (!KeyBindings.TryCapture(Keyboard.current, out key))
                return;
            int action = _capturingAction;
            ClearCapture();
            if (key == UnityEngine.InputSystem.Key.Escape)
                SetSettingsStatus("改键已取消");
            else if (KeyConflictLogic.IsFixed(key))
                SetSettingsStatus(Localization.Get("settings.key_reserved"));
            else if (KeyBindings.Bind((BindableAction)action, key))
                SetSettingsStatus(KeyBindings.DisplayNames[action] + " 已改为 " +
                    KeyBindings.Display(key));
            else
                SetSettingsStatus("这个键是保留键，不能占用");
            RefreshKeyButtons();
            RefreshBindingHints();
        }

        /// <summary>
        /// The click that opens this capture is itself a left press, so the
        /// capture arms only once every button is up - and returns that
        /// frame, so a press-and-release inside one frame cannot be read
        /// back as a fresh press. From the next frame the first button down
        /// is the binding, the left button included. Esc cancels; the
        /// caller sampled wasCapturing at the top of the frame, so that Esc
        /// cannot also pause and an F3 pressed mid-capture cannot toggle
        /// the frame time. No allocation while waiting.
        /// </summary>
        private void UpdateMouseCapture()
        {
            if (_input.PausePressedThisFrame)
            {
                ClearCapture();
                SetSettingsStatus("改键已取消");
                RefreshKeyButtons();
                return;
            }
            if (!_mouseCaptureArmed)
            {
                if (!MouseBindings.AnyButtonPressed(Mouse.current))
                    _mouseCaptureArmed = true;
                return;
            }
            BindableMouseButton button;
            if (!MouseBindings.TryCapture(Mouse.current, out button))
                return;
            int action = _capturingMouseAction;
            ClearCapture();
            MouseBindings.Bind((MouseAction)action, button);
            SetSettingsStatus(MouseBindings.DisplayNames[action] + " 已改为 " +
                MouseBindings.Display(button));
            RefreshKeyButtons();
            RefreshBindingHints();
        }

        /// <summary>The HUD lines that name keys, rebuilt from the live
        /// bindings on a rebind and at startup - never per frame. The mode
        /// hint (free practice names its keys) and the loadout readout
        /// follow too, so a rebind made from pause is already right on
        /// resume.</summary>
        private void RefreshBindingHints()
        {
            if (_weaponHintText != null)
            {
                _weaponHintText.text = string.Format(
                    "{0} 主武器   {1} 手枪   {2} 刀   {3} 换主武器   {4} 换手枪   滚轮切枪   {5} 机瞄 / 开镜 / 重刀",
                    KeyBindings.Display(KeyBindings.For(BindableAction.SlotPrimary)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.SlotSidearm)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.SlotKnife)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.CyclePrimary)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.CycleSidearm)),
                    MouseBindings.Display(MouseBindings.Aim));
            }
            if (_moveHintText != null)
            {
                _moveHintText.text = string.Format(
                    "{0} / {1} / {2} / {3} 移动   {4} 静步   {5} 蹲   {6} 跳   {7} 换弹   F3 帧时间   Esc 暂停",
                    KeyBindings.Display(KeyBindings.For(BindableAction.Forward)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.Left)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.Back)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.Right)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.Walk)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.Crouch)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.Jump)),
                    KeyBindings.Display(KeyBindings.For(BindableAction.Reload)));
            }
            _shownSlot = -1; // the loadout line names the slot keys
            if (_hintText != null && _modes != null && _modes.HasMode)
                _hintText.text = _modes.HintLine();
        }

        private void SetAimInputMode(AimInputMode mode)
        {
            _settings.SetAimInputMode(mode);
            _settings.Save();
            _weapons.ExitAim(); // immediate, and no aim state survives the switch
            RefreshAimInputModeButtons();
            SetSettingsStatus(mode == AimInputMode.Click
                ? "开镜方式：点击（开镜键点一下开、再点关）"
                : "开镜方式：长按（按住开镜键开、松开关）");
        }

        private void RefreshAimInputModeButtons()
        {
            if (_aimClickButton == null || _aimHoldButton == null)
                return;
            bool click = _settings.AimInputMode == AimInputMode.Click;
            _aimClickButton.color = click ? AccentColour : ButtonColour;
            _aimHoldButton.color = click ? ButtonColour : AccentColour;
        }

        private void SetGraphicsQuality(int quality)
        {
            _settings.SetGraphicsQuality(quality); // applies at once
            _settings.Save();
            RefreshGraphicsButtons();
            SetSettingsStatus(quality == GraphicsTiers.Low
                ? "画质：低（无 MSAA 无后期，0.85 渲染比例，保帧数）"
                : quality == GraphicsTiers.High
                    ? "画质：高（MSAA 8× + SMAA + Bloom，阴影更远）"
                    : "画质：中（MSAA 4× + SMAA + 轻 Bloom，原生分辨率）");
        }

        private void RefreshGraphicsButtons()
        {
            for (int i = 0; i < _graphicsButtons.Length; i++)
            {
                if (_graphicsButtons[i] != null)
                    _graphicsButtons[i].color =
                        i == _settings.GraphicsQuality ? AccentColour : ButtonColour;
            }
        }


        private void SetTestArmorTier(ArmorTier tier)
        {
            _settings.SetTestArmorTier(tier); // the mode manager re-hands it out
            _settings.Save();
            RefreshArmorButtons();
            SetSettingsStatus(tier == ArmorTier.None
                ? "护甲：无（默认）"
                : string.Format("护甲：{0} {1} 点",
                    tier == ArmorTier.Light ? "轻甲" : "重甲",
                    DamageCalculator.ArmorPoints(tier)));
        }

        private void RefreshArmorButtons()
        {
            for (int i = 0; i < _armorButtons.Length; i++)
            {
                if (_armorButtons[i] != null)
                    _armorButtons[i].color =
                        i == (int)_settings.TestArmorTier ? AccentColour : ButtonColour;
            }
        }

        /// <summary>
        /// The damage-test page: one armour tier and one health for the
        /// whole cast, the two HUD switches, and the scope said out loud
        /// on the page itself - who gets the numbers, who never does, and
        /// when a change lands - so nobody has to guess whether a clicking
        /// sphere just got armour or a dead 1v1 bot came back. Same slider,
        /// typed field, toggles and lit buttons as the other pages; no
        /// weapon damage is written here, the assets own those numbers.
        /// Rows: armour 300, health 235, switches 170, the note from 110
        /// down, reset -150, well clear of the status line at -424.
        /// </summary>
        private void BuildDamageSettings(Transform root)
        {
            float y = 300f;
            Text armorLabel = MakeText("ArmorLabel", root, "护甲",
                21, TextAnchor.MiddleLeft);
            Place(armorLabel.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(-560f, y), new Vector2(340f, 36f));
            string[] tiers =
            {
                "无甲",
                "轻甲 " + DamageCalculator.ArmorPoints(ArmorTier.Light),
                "重甲 " + DamageCalculator.ArmorPoints(ArmorTier.Heavy)
            };
            for (int i = 0; i < tiers.Length; i++)
            {
                ArmorTier tier = (ArmorTier)i;
                _armorButtons[i] = MakeButton(root, tiers[i],
                    new Vector2(-240f + i * 220f, y), new Vector2(200f, 46f), 21,
                    delegate { SetTestArmorTier(tier); });
            }
            Text armorNote = MakeText("ArmorNote", root, "默认无甲",
                17, TextAnchor.MiddleLeft);
            armorNote.color = MutedText;
            Place(armorNote.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(460f, y), new Vector2(240f, 34f));

            y -= 65f;
            MakeNumericRow(root, "生命", y, false,
                GameSettings.MinTestHealth, GameSettings.MaxTestHealth, 0, true,
                delegate { return _settings.TestHealth; },
                delegate(float v) { _settings.SetTestHealth(Mathf.RoundToInt(v)); },
                string.Format("默认 {0} · {1} - {2}", GameSettings.DefaultTestHealth,
                    GameSettings.MinTestHealth, GameSettings.MaxTestHealth));

            y -= 65f;
            MakeToggle(root, "伤害数字（命中处显示）", new Vector2(-500f, y),
                new Vector2(460f, 38f),
                delegate { return _settings.DamageNumbersEnabled; },
                delegate(bool v) { _settings.SetDamageNumbers(v); });
            MakeToggle(root, "伤害调试面板（最新命中）", new Vector2(40f, y),
                new Vector2(480f, 38f),
                delegate { return _settings.DamageDebugPanelEnabled; },
                delegate(bool v) { _settings.SetDamageDebugPanel(v); });

            y -= 50f;
            MakeToggle(root, "散布调试面板（基础/移动/连射/总）", new Vector2(-500f, y),
                new Vector2(460f, 38f),
                delegate { return _settings.SpreadDebugPanelEnabled; },
                delegate(bool v) { _settings.SetSpreadDebugPanel(v); });
            MakeToggle(root, "压枪辅助（发数+累计 pitch/yaw）", new Vector2(40f, y),
                new Vector2(480f, 38f),
                delegate { return _settings.RecoilAssistEnabled; },
                delegate(bool v) { _settings.SetRecoilAssist(v); });
            y -= 55f;
            MakeNumericRow(root, "散布种子", y, false,
                0f, 99999f, 0, true,
                delegate { return _settings.SpreadSeed; },
                delegate(float v) { _settings.SetSpreadSeed(Mathf.RoundToInt(v)); },
                "同种子同序列 · 校准墙按 N 重置");

            Text note = MakeText("DamageNote", root,
                "适用范围：普通假人（靶场静止 / 移动靶、东侧距离靶、自由练习）、峰窥和 1v1 机器人，" +
                "以及启用血量模式里的你。\n" +
                "豁免：点击球仍是 1 血，追踪球仍打不死；靶场里你仍无血量，靶不反击。\n" +
                "生效时间：进行中的靶场 / 自由练习，场上活靶立即按新值回满，已倒的等重生；" +
                "峰窥下一次探头、1v1 下一回合生效，不复活死者。\n" +
                "伤害按摄像机到命中点的实际距离分档。距离靶牌面是固定射击位到靶根的水平距离，" +
                "实际命中距离会略有出入，打开调试面板看实际值。",
                18, TextAnchor.UpperLeft);
            note.color = MutedText;
            note.lineSpacing = 1.7f;
            Place(note.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -60f), new Vector2(1460f, 150f));

            MakeButton(root, "伤害测试恢复默认", new Vector2(-520f, -200f),
                new Vector2(320f, 52f), 21,
                delegate
                {
                    CommitFocusedField();
                    _settings.SetTestArmorTier(ArmorTier.None);
                    _settings.SetTestHealth(GameSettings.DefaultTestHealth);
                    _settings.SetDamageNumbers(true);
                    _settings.SetDamageDebugPanel(false);
                    _settings.Save();
                    RefreshControls();
                    SetSettingsStatus("伤害测试已恢复默认（无甲、100 血、伤害数字开、调试面板关）");
                });
        }

        private void BuildBasicSettings(Transform root)
        {
            // Rows 50 apart from y 300 (the tabs end at 336): eight numeric /
            // choice rows to y -50, graphics -100, toggles -150, resolution
            // -205, the note -262 and the reset button -332, clear of the
            // status line at -424.
            float y = 300f;
            NumericRow sensitivity = MakeNumericRow(root, "灵敏度", y, false,
                0.01f, 3f, 4, false,
                delegate { return _settings.Sensitivity; },
                delegate(float v) { _settings.SetSensitivity(v); }, "");
            _cmPer360Text = sensitivity.Suffix;
            y -= 50f;
            MakeNumericRow(root, "机瞄灵敏度倍率", y, false, 0.1f, 3f, 4, false,
                delegate { return _settings.AdsSensitivityMultiplier; },
                delegate(float v) { _settings.SetAdsSensitivityMultiplier(v); },
                "1.0000 = 默认");
            y -= 50f;
            MakeNumericRow(root, "狙镜灵敏度倍率", y, false, 0.1f, 3f, 4, false,
                delegate { return _settings.ScopeSensitivityMultiplier; },
                delegate(float v) { _settings.SetScopeSensitivityMultiplier(v); },
                "1.0000 = 默认");
            y -= 50f;
            // Click or hold, the player's choice, for ADS and the Operator
            // scope alike. Two plain buttons with the live one lit, like the
            // difficulty picker; switching drops any current aim at once.
            Text aimLabel = MakeText("AimInputModeLabel", root, "开镜方式",
                21, TextAnchor.MiddleLeft);
            Place(aimLabel.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(-560f, y), new Vector2(340f, 36f));
            _aimClickButton = MakeButton(root, "点击", new Vector2(-240f, y),
                new Vector2(200f, 46f), 21,
                delegate { SetAimInputMode(AimInputMode.Click); });
            _aimHoldButton = MakeButton(root, "长按", new Vector2(-20f, y),
                new Vector2(200f, 46f), 21,
                delegate { SetAimInputMode(AimInputMode.Hold); });
            Text aimNote = MakeText("AimInputModeNote", root,
                "点一下开、再点关 / 按住开、松开关；机瞄和狙镜都按这个来",
                17, TextAnchor.MiddleLeft);
            aimNote.color = MutedText;
            Place(aimNote.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(400f, y), new Vector2(600f, 34f));
            y -= 50f;
            MakeNumericRow(root, "鼠标 DPI", y, false, 100f, 6400f, 0, true,
                delegate { return _settings.Dpi; },
                delegate(float v) { _settings.SetDpi(Mathf.RoundToInt(v)); },
                "只用于 cm/360");
            y -= 50f;
            MakeNumericRow(root, "视野 FOV（水平）", y, false, 70f, 130f, 1, false,
                delegate { return _settings.HorizontalFov; },
                delegate(float v) { _settings.SetHorizontalFov(v); }, "70 - 130");
            y -= 50f;
            MakeNumericRow(root, "FPS 上限", y, false, 0f, 1000f, 0, true,
                delegate { return _settings.FpsCap; },
                delegate(float v) { _settings.SetFpsCap(Mathf.RoundToInt(v)); },
                "0 = 不限");
            y -= 50f;
            MakeNumericRow(root, "主音量", y, false, 0f, 100f, 0, true,
                delegate { return _settings.MasterVolume * 100f; },
                delegate(float v) { _settings.SetMasterVolume(v / 100f); }, "%");
            y -= 50f;
            // Low / medium / high, applied the moment one is picked (the
            // settings setter raises GraphicsChanged for GraphicsApplier),
            // so the tier can be judged behind the menu. A basic-settings
            // reset deliberately leaves this alone.
            Text graphicsLabel = MakeText("GraphicsLabel", root, "画质",
                21, TextAnchor.MiddleLeft);
            Place(graphicsLabel.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(-560f, y), new Vector2(340f, 36f));
            string[] tiers = { "低", "中", "高" };
            for (int i = 0; i < tiers.Length; i++)
            {
                int quality = i;
                _graphicsButtons[i] = MakeButton(root, tiers[i],
                    new Vector2(-280f + i * 150f, y), new Vector2(140f, 46f), 21,
                    delegate { SetGraphicsQuality(quality); });
            }
            Text graphicsNote = MakeText("GraphicsNote", root,
                "低保帧数 · 中 MSAA 4× + SMAA + 轻 Bloom · 高 MSAA 8×",
                17, TextAnchor.MiddleLeft);
            graphicsNote.color = MutedText;
            Place(graphicsNote.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(420f, y), new Vector2(620f, 34f));

            y -= 50f;
            MakeToggle(root, "垂直同步", new Vector2(-600f, y), new Vector2(260f, 38f),
                delegate { return _settings.VSync; },
                delegate(bool v) { _settings.SetVSync(v); });
            MakeToggle(root, "显示 FPS / 帧时间 (F3)", new Vector2(-260f, y), new Vector2(380f, 38f),
                delegate { return _settings.ShowFrameTime; },
                delegate(bool v) { _settings.SetShowFrameTime(v); });
            MakeToggle(root, "敌人红色描边（靶和机器人）", new Vector2(200f, y), new Vector2(460f, 38f),
                delegate { return _settings.EnemyHighlight; },
                delegate(bool v) { _settings.SetEnemyHighlight(v); });

            y -= 55f;
            Text resolutionLabel = MakeText("ResolutionLabel", root, "分辨率",
                21, TextAnchor.MiddleLeft);
            Place(resolutionLabel.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(-560f, y), new Vector2(340f, 36f));
            MakeButton(root, "‹", new Vector2(-330f, y), new Vector2(56f, 44f), 26,
                delegate { CycleResolution(-1); });
            _resolutionText = MakeText("Resolution", root, "", 21,
                TextAnchor.MiddleCenter);
            Place(_resolutionText.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(-150f, y), new Vector2(280f, 36f));
            MakeButton(root, "›", new Vector2(30f, y), new Vector2(56f, 44f), 26,
                delegate { CycleResolution(1); });
            MakeToggle(root, "全屏（无边框）", new Vector2(300f, y),
                new Vector2(360f, 38f),
                delegate { return _settings.FullScreen; },
                delegate(bool v)
                {
                    _settings.SetResolution(_settings.ResolutionWidth,
                        _settings.ResolutionHeight, v);
                });
            Text note = MakeText("Note", root,
                "灵敏度 1.0 = 每个鼠标计数 0.07 度，原始输入，无平滑无加速。机瞄和狙镜倍率叠加在武器默认值上。",
                18, TextAnchor.MiddleLeft);
            note.color = MutedText;
            Place(note.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, y - 57f), new Vector2(1460f, 34f));
            MakeButton(root, "基础设置恢复默认", new Vector2(-520f, y - 127f),
                new Vector2(320f, 52f), 21,
                delegate
                {
                    CommitFocusedField();
                    _settings.ResetBasicSettings();
                    _weapons.ExitAim(); // defaults mean click; nothing stays aimed
                    RefreshControls();
                    SetSettingsStatus("基础设置已恢复默认（画质和分辨率不动，描边已关）");
                });

            // Kill feedback, in the reset button's row: the button ends at
            // x -360 and the panel runs to 790, so the two switches and the
            // kill-sound volume fit beside it at full size instead of a new
            // row pushing the page into the status line. All on by default;
            // the volume at 0 is the sound's off switch.
            float killY = y - 127f;
            MakeToggle(root, "击杀特效", new Vector2(-240f, killY), new Vector2(200f, 38f),
                delegate { return _settings.KillEffectsEnabled; },
                delegate(bool v) { _settings.SetKillEffects(v); });
            MakeToggle(root, "击杀图标", new Vector2(-20f, killY), new Vector2(200f, 38f),
                delegate { return _settings.KillBadgeEnabled; },
                delegate(bool v) { _settings.SetKillBadge(v); });
            Text killLabel = MakeText("KillSoundLabel", root, "击杀音量",
                21, TextAnchor.MiddleLeft);
            Place(killLabel.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(165f, killY), new Vector2(130f, 36f));
            // A numeric row by hand, at this row's width rather than the
            // full page's: same slider, same typed field, same refresh and
            // commit paths as every other number here.
            NumericRow killVolume = new NumericRow
            {
                Min = 0f, Max = 100f, Decimals = 0, Whole = true,
                Get = delegate { return _settings.KillSoundVolume * 100f; },
                Set = delegate(float v) { _settings.SetKillSoundVolume(v / 100f); }
            };
            killVolume.Slider = MakeSlider(root, "击杀音量",
                new Vector2(375f, killY), new Vector2(240f, 30f), 0f, 100f, true);
            killVolume.Field = MakeTextEntry(root, new Vector2(575f, killY),
                new Vector2(110f, 42f), TextEntryKind.Number);
            killVolume.Suffix = MakeText("KillSoundSuffix", root, "%",
                17, TextAnchor.MiddleLeft);
            killVolume.Suffix.color = MutedText;
            Place(killVolume.Suffix.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(665f, killY), new Vector2(60f, 32f));
            killVolume.Slider.onValueChanged.AddListener(delegate(float value)
            {
                if (_focusedField == killVolume.Field)
                    CancelFocusedField();
                killVolume.Set(Mathf.Round(value));
                SyncNumericRow(killVolume);
                RefreshDerived();
            });
            _numericRows.Add(killVolume);

            // Viewmodel glow and theatre, in the clear row between the
            // reset row (-332) and the status line (-424). Both on by
            // default; off changes no timing anywhere.
            MakeToggle(root, "武器发光（整体）", new Vector2(-500f, killY - 50f),
                new Vector2(420f, 38f),
                delegate { return _settings.ViewmodelEmissionEnabled; },
                delegate(bool v) { _settings.SetViewmodelEmission(v); });
            MakeToggle(root, "武器主题特效（翅膀/光环/星光/电路）",
                new Vector2(-40f, killY - 50f), new Vector2(560f, 38f),
                delegate { return _settings.ViewmodelThemeEffectsEnabled; },
                delegate(bool v) { _settings.SetViewmodelThemeEffects(v); });
        }

        private void BuildCrosshairSettings(Transform root)
        {
            // Preview on the right, drawn by the same CrosshairView as the
            // game, at twice the size so one-pixel changes are visible.
            Image previewBox = MakeImage("PreviewBox", root,
                new Color(0.05f, 0.07f, 0.09f, 1f), new Vector2(500f, 150f),
                new Vector2(460f, 330f));
            previewBox.raycastTarget = true;
            _crosshairPreview = new CrosshairView("CrosshairPreview", previewBox.transform);
            Text previewLabel = MakeText("PreviewLabel", root, "实时预览（2 倍）",
                20, TextAnchor.MiddleCenter);
            previewLabel.color = MutedText;
            Place(previewLabel.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(500f, -48f), new Vector2(420f, 32f));
            Text previewNote = MakeText("PreviewNote", root,
                "预览是站稳状态；\n开启动态扩散后，移动和连发时线条会向外张开。\n\n透明度单位是 %，\n长度、粗细、间距是 1080p 像素。",
                18, TextAnchor.UpperLeft);
            previewNote.color = MutedText;
            previewNote.lineSpacing = 1.35f;
            Place(previewNote.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(500f, -180f), new Vector2(430f, 190f));
            MakeButton(root, "准星恢复默认", new Vector2(500f, -330f),
                new Vector2(300f, 52f), 21,
                delegate
                {
                    CommitFocusedField();
                    _settings.ResetCrosshair();
                    RefreshControls();
                    SetSettingsStatus("准星已恢复默认");
                });

            Text colourLabel = MakeText("ColourLabel", root, "颜色", 20, TextAnchor.MiddleLeft);
            Place(colourLabel.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(-640f, 296f), new Vector2(180f, 34f));
            string[] presets =
            {
                "#33FF99", "#00FFFF", "#FFFF00", "#FF4040",
                "#FF66CC", "#FFFFFF", "#B066FF", "#3399FF"
            };
            for (int i = 0; i < presets.Length; i++)
            {
                string hex = presets[i];
                Image swatch = MakeButton(root, "", new Vector2(-500f + i * 52f, 296f),
                    new Vector2(42f, 36f), 18,
                    delegate
                    {
                        CommitFocusedField();
                        _settings.Crosshair.ColourHex = hex;
                        _settings.SaveCrosshair();
                        _settings.Save();
                        RefreshControls();
                    });
                swatch.color = SettingsInput.ColourFromHex(hex, Color.white);
            }
            _hexField = MakeTextEntry(root, new Vector2(60f, 296f),
                new Vector2(170f, 38f), TextEntryKind.HexColour);
            Text hexHint = MakeText("HexHint", root, "十六进制", 17, TextAnchor.MiddleLeft);
            hexHint.color = MutedText;
            Place(hexHint.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(190f, 296f), new Vector2(110f, 30f));

            MakeToggle(root, "动态扩散（移动 / 连发误差）", new Vector2(-420f, 252f),
                new Vector2(620f, 36f),
                delegate { return _settings.Crosshair.ShowDynamicSpread; },
                delegate(bool v) { _settings.Crosshair.ShowDynamicSpread = v; SaveCrosshairEdit(); });

            float y = 222f;
            y = CrosshairSection(root, "中心点", y,
                delegate { return _settings.Crosshair.DotEnabled; },
                delegate(bool v) { _settings.Crosshair.DotEnabled = v; SaveCrosshairEdit(); });
            MakeNumericRow(root, "大小", y, true, 1f, 12f, 1, false,
                delegate { return _settings.Crosshair.DotSize; },
                delegate(float v) { _settings.Crosshair.DotSize = v; SaveCrosshairEdit(); }, "");
            y -= 34f;
            MakeNumericRow(root, "透明度", y, true, 0f, 100f, 0, true,
                delegate { return _settings.Crosshair.DotOpacity; },
                delegate(float v) { _settings.Crosshair.DotOpacity = v; SaveCrosshairEdit(); }, "%");
            y -= 40f;
            y = CrosshairSection(root, "内线", y,
                delegate { return _settings.Crosshair.InnerEnabled; },
                delegate(bool v) { _settings.Crosshair.InnerEnabled = v; SaveCrosshairEdit(); });
            MakeNumericRow(root, "长度", y, true, 1f, 40f, 1, false,
                delegate { return _settings.Crosshair.InnerLength; },
                delegate(float v) { _settings.Crosshair.InnerLength = v; SaveCrosshairEdit(); }, "");
            y -= 34f;
            MakeNumericRow(root, "粗细", y, true, 1f, 12f, 1, false,
                delegate { return _settings.Crosshair.InnerThickness; },
                delegate(float v) { _settings.Crosshair.InnerThickness = v; SaveCrosshairEdit(); }, "");
            y -= 34f;
            MakeNumericRow(root, "间距", y, true, 0f, 60f, 1, false,
                delegate { return _settings.Crosshair.InnerOffset; },
                delegate(float v) { _settings.Crosshair.InnerOffset = v; SaveCrosshairEdit(); }, "");
            y -= 34f;
            MakeNumericRow(root, "透明度", y, true, 0f, 100f, 0, true,
                delegate { return _settings.Crosshair.InnerOpacity; },
                delegate(float v) { _settings.Crosshair.InnerOpacity = v; SaveCrosshairEdit(); }, "%");
            y -= 40f;
            y = CrosshairSection(root, "外线", y,
                delegate { return _settings.Crosshair.OuterEnabled; },
                delegate(bool v) { _settings.Crosshair.OuterEnabled = v; SaveCrosshairEdit(); });
            MakeNumericRow(root, "长度", y, true, 1f, 40f, 1, false,
                delegate { return _settings.Crosshair.OuterLength; },
                delegate(float v) { _settings.Crosshair.OuterLength = v; SaveCrosshairEdit(); }, "");
            y -= 34f;
            MakeNumericRow(root, "粗细", y, true, 1f, 12f, 1, false,
                delegate { return _settings.Crosshair.OuterThickness; },
                delegate(float v) { _settings.Crosshair.OuterThickness = v; SaveCrosshairEdit(); }, "");
            y -= 34f;
            MakeNumericRow(root, "间距", y, true, 0f, 90f, 1, false,
                delegate { return _settings.Crosshair.OuterOffset; },
                delegate(float v) { _settings.Crosshair.OuterOffset = v; SaveCrosshairEdit(); }, "");
            y -= 34f;
            MakeNumericRow(root, "透明度", y, true, 0f, 100f, 0, true,
                delegate { return _settings.Crosshair.OuterOpacity; },
                delegate(float v) { _settings.Crosshair.OuterOpacity = v; SaveCrosshairEdit(); }, "%");
            y -= 40f;
            y = CrosshairSection(root, "黑色描边", y,
                delegate { return _settings.Crosshair.OutlineEnabled; },
                delegate(bool v) { _settings.Crosshair.OutlineEnabled = v; SaveCrosshairEdit(); });
            MakeNumericRow(root, "粗细", y, true, 0f, 6f, 1, false,
                delegate { return _settings.Crosshair.OutlineThickness; },
                delegate(float v) { _settings.Crosshair.OutlineThickness = v; SaveCrosshairEdit(); }, "");
            y -= 34f;
            MakeNumericRow(root, "透明度", y, true, 0f, 100f, 0, true,
                delegate { return _settings.Crosshair.OutlineOpacity; },
                delegate(float v) { _settings.Crosshair.OutlineOpacity = v; SaveCrosshairEdit(); }, "%");

            Text codeLabel = MakeText("CodeLabel", root, "准星代码", 19,
                TextAnchor.MiddleLeft);
            Place(codeLabel.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(-660f, -368f), new Vector2(140f, 32f));
            _codeField = MakeTextEntry(root, new Vector2(-280f, -368f),
                new Vector2(600f, 40f), TextEntryKind.Code);
            Text codeText = _codeField.GetComponentInChildren<Text>();
            if (codeText != null)
            {
                codeText.fontSize = 15;
                codeText.alignment = TextAnchor.MiddleLeft;
            }
            MakeButton(root, "导出 · 复制", new Vector2(140f, -368f),
                new Vector2(200f, 44f), 20,
                delegate
                {
                    CommitFocusedField();
                    GUIUtility.systemCopyBuffer =
                        CrosshairCode.Export(_settings.Crosshair);
                    RefreshControls();
                    SetSettingsStatus("准星代码已复制；导入：点代码框，Ctrl+V 粘贴后回车");
                });
        }

        private float CrosshairSection(Transform root, string label, float y,
            Func<bool> get, Action<bool> set)
        {
            MakeToggle(root, label, new Vector2(-560f, y), new Vector2(340f, 36f), get, set);
            return y - 34f;
        }

        private void SaveCrosshairEdit()
        {
            _settings.SaveCrosshair();
            _crosshairDirty = true;
        }

        // ---- Typed numbers ----------------------------------------------------

        private sealed class NumericRow
        {
            public Slider Slider;
            public TextEntryField Field;
            public Text Suffix;
            public float Min;
            public float Max;
            public int Decimals;
            public bool Whole;
            public Func<float> Get;
            public Action<float> Set;
        }

        private sealed class ToggleBinding
        {
            public Toggle Toggle;
            public Func<bool> Get;
        }

        private NumericRow MakeNumericRow(Transform parent, string label, float y, bool compact,
            float min, float max, int decimals, bool whole,
            Func<float> get, Action<float> set, string suffix)
        {
            NumericRow row = new NumericRow
            {
                Min = min, Max = max, Decimals = decimals, Whole = whole, Get = get, Set = set
            };
            Text name = MakeText(label + " Label", parent, label, compact ? 19 : 21,
                TextAnchor.MiddleLeft);
            Place(name.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(compact ? -620f : -560f, y),
                new Vector2(compact ? 200f : 340f, 36f));

            row.Slider = MakeSlider(parent, label,
                new Vector2(compact ? -320f : -110f, y),
                new Vector2(compact ? 340f : 480f, 30f), min, max, whole);
            row.Field = MakeTextEntry(parent,
                new Vector2(compact ? -40f : 280f, y),
                new Vector2(compact ? 150f : 190f, compact ? 36f : 42f),
                TextEntryKind.Number);
            row.Suffix = MakeText(label + " Suffix", parent, suffix, 17, TextAnchor.MiddleLeft);
            row.Suffix.color = MutedText;
            Place(row.Suffix.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(compact ? 80f : 540f, y),
                new Vector2(compact ? 80f : 300f, 32f));

            row.Slider.onValueChanged.AddListener(delegate(float value)
            {
                if (_focusedField == row.Field)
                    CancelFocusedField();
                row.Set(row.Whole ? Mathf.Round(value) : value);
                SyncNumericRow(row);
                RefreshDerived();
            });
            _numericRows.Add(row);
            return row;
        }

        private TextEntryField MakeTextEntry(Transform parent, Vector2 position,
            Vector2 size, TextEntryKind kind)
        {
            Image background = MakeImage("TextEntry", parent,
                new Color(0.07f, 0.09f, 0.12f, 1f), position, size);
            background.raycastTarget = true;
            Text text = MakeText("Value", background.transform, "", 21, TextAnchor.MiddleCenter);
            Stretch(text.rectTransform, 6f, 0f, 6f, 0f);
            TextEntryField field = background.gameObject.AddComponent<TextEntryField>();
            field.Configure(background, text, kind);
            field.FocusRequested = FocusField;
            return field;
        }

        private void FocusField(TextEntryField field)
        {
            if (_focusedField == field)
                return;
            CommitFocusedField();
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
            _focusedField = field;
            field.Focus();
        }

        private void CancelFocusedField()
        {
            if (_focusedField == null)
                return;
            _focusedField.Blur(false);
            _focusedField = null;
        }

        private void CommitFocusedField()
        {
            if (_focusedField == null)
                return;
            TextEntryField field = _focusedField;
            _focusedField = null;
            string typed = field.Blur(true);

            if (field == _hexField)
            {
                string canonical;
                Color colour;
                if (SettingsInput.TryParseHexColour(typed, out canonical, out colour))
                {
                    _settings.Crosshair.ColourHex = canonical;
                    SaveCrosshairEdit();
                    _settings.Save();
                    SetSettingsStatus("");
                }
                else
                {
                    SetSettingsStatus("颜色格式不对，要像 #33FF99，已恢复原来的值");
                }
                _hexField.SetValueWithoutNotify(_settings.Crosshair.ColourHex);
                RefreshDerived();
                return;
            }

            if (field == _codeField)
            {
                CrosshairSettings imported;
                if (CrosshairCode.TryImport(typed, out imported))
                {
                    _settings.Crosshair.CopyFrom(imported);
                    _settings.SaveCrosshair();
                    _settings.Save();
                    SetSettingsStatus("准星代码已导入");
                }
                else
                {
                    SetSettingsStatus("准星代码无效，已保留原来的准星");
                }
                RefreshControls();
                return;
            }

            for (int i = 0; i < _numericRows.Count; i++)
            {
                NumericRow row = _numericRows[i];
                if (row.Field != field)
                    continue;
                float value;
                if (SettingsInput.TryParseClamped(typed, row.Min, row.Max, out value))
                {
                    row.Set(row.Whole ? Mathf.Round(value) : value);
                    _settings.Save();
                    SetSettingsStatus("");
                }
                else
                {
                    SetSettingsStatus("输入无效，已恢复原来的值");
                }
                // Always show what the setter actually kept: clamped ranges
                // and the FPS cap's 0-or-30-plus rule included.
                SyncNumericRow(row);
                RefreshDerived();
                return;
            }
        }

        /// <summary>Enter commits, a click anywhere else commits, and the
        /// caller has already given Escape to cancel. Returns true while a
        /// field owns the keyboard, so F3 and game keys stay out.</summary>
        private bool UpdateTextEntry()
        {
            if (_focusedField == null)
                return false;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null &&
                (keyboard.enterKey.wasPressedThisFrame ||
                 keyboard.numpadEnterKey.wasPressedThisFrame))
            {
                CommitFocusedField();
                return true;
            }
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame &&
                !RectTransformUtility.RectangleContainsScreenPoint(
                    (RectTransform)_focusedField.transform,
                    mouse.position.ReadValue(), null))
            {
                CommitFocusedField();
            }
            return true;
        }

        private void SyncNumericRow(NumericRow row)
        {
            float value = row.Get();
            row.Slider.SetValueWithoutNotify(Mathf.Clamp(value, row.Min, row.Max));
            if (_focusedField != row.Field)
                row.Field.SetValueWithoutNotify(SettingsInput.Format(value, row.Decimals));
        }

        private void SetSettingsStatus(string message)
        {
            if (_settingsStatus != null)
                _settingsStatus.text = message;
        }

        private Slider MakeSlider(Transform parent, string label, Vector2 position,
            Vector2 size, float min, float max, bool wholeNumbers)
        {
            RectTransform sliderRect = MakeRect(label + " Slider", parent);
            Place(sliderRect, new Vector2(0.5f, 0.5f), position, size);
            Slider slider = sliderRect.gameObject.AddComponent<Slider>();

            Image background = MakeImage("Background", sliderRect, new Color(0.22f, 0.25f, 0.31f),
                Vector2.zero, Vector2.zero);
            background.raycastTarget = true;
            background.rectTransform.anchorMin = new Vector2(0f, 0.3f);
            background.rectTransform.anchorMax = new Vector2(1f, 0.7f);
            background.rectTransform.offsetMin = Vector2.zero;
            background.rectTransform.offsetMax = Vector2.zero;

            RectTransform fillArea = MakeRect("Fill Area", sliderRect);
            fillArea.anchorMin = new Vector2(0f, 0.3f);
            fillArea.anchorMax = new Vector2(1f, 0.7f);
            fillArea.offsetMin = new Vector2(4f, 0f);
            fillArea.offsetMax = new Vector2(-4f, 0f);
            Image fill = MakeImage("Fill", fillArea, new Color(0.2f, 0.75f, 0.65f), Vector2.zero, Vector2.zero);
            Stretch(fill.rectTransform, 0f, 0f, 0f, 0f);

            RectTransform handleArea = MakeRect("Handle Slide Area", sliderRect);
            Stretch(handleArea, 10f, 0f, 10f, 0f);
            Image handle = MakeImage("Handle", handleArea, Color.white, Vector2.zero, new Vector2(18f, 26f));
            handle.raycastTarget = true;

            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = wholeNumbers;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            return slider;
        }

        private Toggle MakeToggle(Transform parent, string label, Vector2 position,
            Vector2 size, Func<bool> get, Action<bool> set)
        {
            RectTransform rect = MakeRect(label + " Toggle", parent);
            Place(rect, new Vector2(0.5f, 0.5f), position, size);
            Toggle toggle = rect.gameObject.AddComponent<Toggle>();

            Image box = MakeImage("Box", rect, new Color(0.22f, 0.25f, 0.31f),
                new Vector2(-size.x * 0.5f + 15f, 0f), new Vector2(26f, 26f));
            box.raycastTarget = true;
            Image check = MakeImage("Check", box.transform, new Color(0.2f, 0.9f, 0.7f),
                Vector2.zero, new Vector2(16f, 16f));

            Text text = MakeText("Label", rect, label, 20, TextAnchor.MiddleLeft);
            Place(text.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(24f, 0f), new Vector2(size.x - 48f, 34f));

            toggle.targetGraphic = box;
            toggle.graphic = check;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            toggle.onValueChanged.AddListener(delegate(bool value)
            {
                set(value);
                _settings.Save();
                RefreshDerived();
            });
            _toggleBindings.Add(new ToggleBinding { Toggle = toggle, Get = get });
            return toggle;
        }

        private Image MakeButton(Transform parent, string label, Vector2 position,
            Vector2 size, int fontSize, UnityAction onClick)
        {
            Image image = MakeImage((label.Length > 0 ? label : "Card") + " Button", parent,
                ButtonColour, position, size);
            image.raycastTarget = true;
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colours = button.colors;
            colours.normalColor = Color.white;
            colours.highlightedColor = new Color(1.35f, 1.35f, 1.35f, 1f);
            colours.pressedColor = new Color(0.7f, 0.95f, 0.92f, 1f);
            colours.selectedColor = Color.white;
            colours.fadeDuration = 0.06f;
            button.colors = colours;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            // Stage 5D: every menu button clicks, one place.
            button.onClick.AddListener(delegate
            {
                AudioBus5.UiClick();
                if (onClick != null) onClick();
            });
            if (label.Length > 0)
            {
                Text text = MakeText("Label", image.transform, label, fontSize,
                    TextAnchor.MiddleCenter);
                Stretch(text.rectTransform, 0f, 0f, 0f, 0f);
            }
            return image;
        }

        // ---- Small uGUI helpers ---------------------------------------------------

        private static RectTransform MakeRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            return rect;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect, float left, float top, float right, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private Image MakeImage(string name, Transform parent, Color color, Vector2 position, Vector2 size)
        {
            RectTransform rect = MakeRect(name, parent);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Text MakeText(string name, Transform parent, string content, int fontSize, TextAnchor anchor)
        {
            RectTransform rect = MakeRect(name, parent);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = Mathf.Max(10, Mathf.RoundToInt(fontSize *
                (Stage5App.Settings != null ? Stage5App.Settings.FontSizeScale : 1f)));
            _legacyTexts.Add(new KeyValuePair<Text, int>(text, fontSize));
            text.color = Color.white;
            text.alignment = anchor;
            text.raycastTarget = false;
            text.text = content;
            return text;
        }
    }
}
