using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FpsTraining.Stage5
{
    public enum AppState5 { Boot, MainMenu, Loading, Match, Range, Results }

    /// <summary>Pure application-flow rules. DEVIATION, stated plainly:
    /// this is ONE Unity scene (Range) with lazily built regions
    /// (training arenas at the origin, calibration x=400, movement
    /// x=-100, Dockyard x=800), exactly as the stage-5 audit found and
    /// recommended keeping. Boot/MainMenu/Loading/Match/Range/Results
    /// are real application states with real cleanup assertions, not
    /// physical scenes, and nothing here calls SceneManager.</summary>
    public static class AppFlowLogic
    {
        public static bool CanGo(AppState5 from, AppState5 to)
        {
            if (from == to) return true;
            switch (from)
            {
                case AppState5.Boot: return to == AppState5.MainMenu;
                case AppState5.MainMenu: return to == AppState5.Loading;
                case AppState5.Loading:
                    return to == AppState5.Match || to == AppState5.Range ||
                           to == AppState5.MainMenu; // failed step
                case AppState5.Match:
                case AppState5.Range:
                    return to == AppState5.Results ||
                           to == AppState5.MainMenu ||
                           to == AppState5.Loading; // restart
                case AppState5.Results:
                    return to == AppState5.MainMenu ||
                           to == AppState5.Loading; // rematch
                default: return false;
            }
        }

        /// <summary>Derive the state from the session machinery that
        /// actually exists: ModePhase plus the match bool riding the
        /// range session (there is no Match TrainingModeId). A finished
        /// match keeps ModePhase.Playing while its results panel is up,
        /// so the caller passes that fact in.</summary>
        public static AppState5 Derive(ModePhase phase, bool matchSession,
            bool matchResultsUp)
        {
            if (phase == ModePhase.Menu) return AppState5.MainMenu;
            if (phase == ModePhase.Results) return AppState5.Results;
            if (matchSession && matchResultsUp) return AppState5.Results;
            return matchSession ? AppState5.Match : AppState5.Range;
        }
    }

    public static class FirstRunLogic
    {
        /// <summary>Only a genuinely new player: brand-new stage-5 file,
        /// guide not completed, no legacy evidence (old PlayerPrefs,
        /// history, match settings, backups or wreckage), and never in
        /// a probe/sandbox run.</summary>
        public static bool ShouldShow(bool isNewFile, bool completed,
            bool legacyEvidence, bool probeOrSandbox)
        {
            return isNewFile && !completed && !legacyEvidence &&
                   !probeOrSandbox;
        }

        /// <summary>Project-estimate quality recommendation from what
        /// Unity reports; the player can override it in the same panel.
        /// 0 low / 1 medium / 2 high (GraphicsTiers).</summary>
        public static int RecommendTier(int graphicsMemoryMb,
            int systemMemoryMb, int processorCount)
        {
            if (graphicsMemoryMb >= 6000 && systemMemoryMb >= 12000 &&
                processorCount >= 6) return 2;
            if (graphicsMemoryMb >= 3000 && systemMemoryMb >= 7000)
                return 1;
            return 0;
        }
    }

    [Serializable]
    public sealed class ResolutionChoice5
    {
        public int Width; public int Height; public bool FullScreen;
        public ResolutionChoice5() { }
        public ResolutionChoice5(int w, int h, bool fs)
        { Width = w; Height = h; FullScreen = fs; }
        public bool SameAs(ResolutionChoice5 o)
        {
            return o != null && Width == o.Width && Height == o.Height &&
                   FullScreen == o.FullScreen;
        }
    }

    public enum ResolutionConfirmState { Idle, Pending, Confirmed, Reverted }

    /// <summary>Pure 15-second resolution confirmation. The candidate
    /// is applied to the screen but NEVER persisted until Confirm;
    /// GameSettings keeps the previous confirmed choice on disk the
    /// whole time, so a crash, a kill or a timeout all land back on
    /// it. The pending file on disk is only evidence that a change
    /// was in flight (boot deletes it and says so).</summary>
    public sealed class ResolutionConfirm5
    {
        public const float ConfirmSeconds = 15f; // specification
        public ResolutionConfirmState State { get; private set; }
        public ResolutionChoice5 Previous { get; private set; }
        public ResolutionChoice5 Candidate { get; private set; }
        public float Deadline { get; private set; }

        public bool Begin(ResolutionChoice5 previous,
            ResolutionChoice5 candidate, float now)
        {
            if (previous == null || candidate == null ||
                candidate.Width < 640 || candidate.Height < 360)
                return false;
            if (previous.SameAs(candidate)) { State = ResolutionConfirmState.Idle; return false; }
            Previous = previous; Candidate = candidate;
            Deadline = now + ConfirmSeconds;
            State = ResolutionConfirmState.Pending;
            return true;
        }

        public float SecondsLeft(float now)
        {
            return State == ResolutionConfirmState.Pending
                ? Mathf.Max(0f, Deadline - now) : 0f;
        }

        /// <summary>True exactly once, when the deadline passes
        /// unconfirmed: the caller re-applies Previous.</summary>
        public bool Tick(float now)
        {
            if (State != ResolutionConfirmState.Pending || now < Deadline)
                return false;
            State = ResolutionConfirmState.Reverted;
            return true;
        }

        public ResolutionChoice5 Confirm()
        {
            if (State != ResolutionConfirmState.Pending) return null;
            State = ResolutionConfirmState.Confirmed;
            return Candidate;
        }

        public ResolutionChoice5 Cancel()
        {
            if (State != ResolutionConfirmState.Pending) return null;
            State = ResolutionConfirmState.Reverted;
            return Previous;
        }
    }

    [Serializable]
    public sealed class ResolutionPendingFile5
    {
        public int SchemaVersion = 1;
        public ResolutionChoice5 Previous;
        public ResolutionChoice5 Candidate;
    }

    /// <summary>Everything stage-5C screens need, wired once by
    /// HudAndPause (the component that already holds every reference).</summary>
    public sealed class ShellRefs5
    {
        public GameSettings Legacy;
        public InputSampler Input;
        public ModeManager Modes;
        public MatchMode Match;
        public DockyardEntry Dockyard;
        public CalibrationWall Calibration;
        public BotSettingsUi BotUi;
        public ViewmodelViewer Viewer;
        public MovementRange Movement;
        public Camera Camera;
        public Action OpenLegacyHistory;
        public Action<int> OpenLegacySettingsPage; // 1 crosshair, 3 damage
        public Action RefreshLegacyFonts;
    }

    /// <summary>The loaded stage-5 services, one place. Other stage-5
    /// modules read Settings from here instead of loading the file a
    /// second time; nobody else writes it except through MarkDirty.</summary>
    public static class Stage5App
    {
        public static Stage5Settings Settings { get; internal set; }
        public static string SandboxRoot { get; internal set; }
        public static string Notice { get; internal set; }
        public static bool LegacyEvidence { get; internal set; }
        public static bool ServicesReady { get; internal set; }
        /// <summary>A probe flag was present but no valid sandbox:
        /// services are in-memory defaults, nothing was loaded from or
        /// written to the human root, and the process is quitting.</summary>
        public static bool ProbeRefused { get; internal set; }
        public static event Action SettingsChanged;
        private static bool _dirty;
        private static float _dirtyAt;

        public static string SaveRoot
        {
            get
            {
                return string.IsNullOrEmpty(SandboxRoot)
                    ? Application.persistentDataPath : SandboxRoot;
            }
        }

        public static void MarkDirty()
        {
            _dirty = true; _dirtyAt = Time.unscaledTime;
            Action h = SettingsChanged; if (h != null) h();
        }

        /// <summary>Debounced auto-save: a slider drag is one file write
        /// 0.4 s after it settles, not sixty.</summary>
        public static void FlushIfDue(GameSettings legacy, bool force)
        {
            if (!_dirty || Settings == null) return;
            if (!force && Time.unscaledTime - _dirtyAt < 0.4f) return;
            _dirty = false;
            string error;
            if (!Settings.Save(out error))
                GameLog.Warn("settings", "auto-save failed: " + error);
            // Legacy settings are PlayerPrefs (the human's). A probe
            // or sandbox run never flushes them, however dirty the
            // stage-5 file got (review 2026-12-17).
            if (legacy != null && !ProbeArgs5.AnyProbeRun() &&
                string.IsNullOrEmpty(SandboxRoot))
                legacy.Save();
        }
    }

    /// <summary>Boot -&gt; main menu -&gt; loading -&gt; match/range -&gt;
    /// results -&gt; menu, over the single procedural scene. Owns the
    /// stage-5C canvas, the menu camera orbit, the loading coroutine
    /// (the first production coroutine; its handle lives here and is
    /// cancelled on every return to menu) and the return-to-menu
    /// cleanup assertions. Time scale and cursor stay ModeManager's
    /// alone (ApplyPhase); this class never writes either except the
    /// cursor while its own menu panels are up in Menu phase.</summary>
    [DefaultExecutionOrder(150)]
    public sealed class AppFlow5 : MonoBehaviour
    {
        private ShellRefs5 _r;
        private GameObject _canvas;
        private MainMenu5 _menu;
        private Loading5 _loading;
        private Pause5 _pause;
        private SettingsMenu5 _settings;
        private FirstRun5 _firstRun;
        private Coroutine _job;
        private bool _booted;
        private bool _settingsOpen;
        private bool _firstRunOpen;
        private ModePhase _seenPhase = ModePhase.Results;
        private bool _seenAny;
        private float _orbit;
        private Camera _viewmodelCamera;
        private bool _cameraTaken;
        private bool _warmed;
        private bool _legacyUp;
        private MatchPresentation5 _presentation;
        private bool _externalUp;

        public AppState5 State { get; private set; }
        public ShellRefs5 Refs { get { return _r; } }
        public bool SettingsOpen { get { return _settingsOpen; } }
        public bool Busy { get { return _job != null; } }
        public MatchPresentation5 Presentation { get { return _presentation; } }

        private static readonly string[] LegacyProbeFlags =
        {
            "-humanEntryProbe", "-matchCapture", "-matchPerf", "-matchFast",
            "-matchClick", "-spikeCapture", "-spikeBot", "-spikePerf",
            "-tacticalBatch", "-tacticalPerf", "-tacticalCapture",
            "-tacticalFair", "-botPerf", "-dockyardPerf", "-dockyardCapture",
            "-movementCapture"
        };

        /// <summary>Old probes click the old Chinese menu by name and
        /// drive sessions directly; the new shell stands down entirely
        /// for them rather than breaking a working harness. Stage-5
        /// probes (sandbox flag) get the shell but no first-run guide
        /// and no menu map build.</summary>
        public static bool LegacyProbeRun()
        {
            for (int i = 0; i < LegacyProbeFlags.Length; i++)
                if (ProbeArgs5.Has(LegacyProbeFlags[i])) return true;
            return false;
        }

        /// <summary>Services only, called by HudAndPause before it
        /// builds anything: log, settings (migration/recovery inside
        /// Stage5Settings.Load), localization, resolution crash
        /// rollback, audio bus. Never throws into boot.</summary>
        public static void InitializeServices(GameSettings legacy)
        {
            if (Stage5App.ServicesReady) return;
            Stage5App.ServicesReady = true;
            try
            {
                string sandbox = ProbeArgs5.Value(ProbeArgs5.SandboxFlag, "");
                string sandboxError = null;
                if (!string.IsNullOrEmpty(sandbox))
                {
                    string root;
                    if (SaveStore.TryResolveSandboxRoot(sandbox, out root,
                            out sandboxError))
                        Stage5App.SandboxRoot = root;
                    else
                        Debug.LogError("[Stage5] sandbox refused: " +
                                       sandboxError);
                }
                if (ProbeArgs5.AnyProbeRun() &&
                    string.IsNullOrEmpty(Stage5App.SandboxRoot))
                {
                    // Hard gate at boot, not in each probe's Start: no
                    // human log, no human settings load (which can write
                    // corrupt/migration backups), no resolution-pending
                    // deletion. In-memory defaults only, then quit
                    // refused; the probe's own gate would also refuse,
                    // but by then Awake has run (review 2026-12-17).
                    Stage5App.ProbeRefused = true;
                    Stage5App.Settings = new Stage5Settings();
                    Localization.Initialize(Stage5App.Settings.Language);
                    Debug.LogError("[Stage5] REFUSED: probe run without " +
                        "a valid -stage5Sandbox" +
                        (sandboxError != null ? " (" + sandboxError + ")"
                                              : "") +
                        ". Human save untouched.");
                    Application.Quit(ProbeArgs5.ExitRefused);
                    return;
                }
                GameLog.Initialize(string.IsNullOrEmpty(Stage5App.SandboxRoot)
                    ? null : Path.Combine(Stage5App.SandboxRoot, "Logs"));
                Stage5App.LegacyEvidence = DetectLegacyEvidence();
                string path = Path.Combine(Stage5App.SaveRoot,
                    Stage5Settings.FileName);
                Stage5Settings s = Stage5Settings.Load(path);
                if (legacy != null)
                    s.SeedFromLegacy(legacy.MasterVolume,
                        legacy.DamageNumbersEnabled);
                Stage5App.Settings = s;
                Localization.Initialize(s.Language);
                if (!string.IsNullOrEmpty(s.RecoveryNotice))
                    Stage5App.Notice = s.LoadStatus == SaveLoadStatus.NewerVersion
                        ? Localization.Get("settings.newer_version")
                        : Localization.Format("settings.corrupt_recovered",
                            Path.GetFileName(s.BackupPath ?? ""));
                RollbackPendingResolution(legacy);
                AudioBus5.Ensure().ApplySettings(s);
                Ui5.FontScale = s.FontSizeScale;
                GameLog.Info("boot", "settings " + s.LoadStatus +
                    ", language " + s.Language + ", legacy evidence " +
                    Stage5App.LegacyEvidence + ", sandbox " +
                    (!string.IsNullOrEmpty(Stage5App.SandboxRoot)));
            }
            catch (Exception e)
            {
                // No black screen for a settings problem: defaults,
                // Chinese table attempt, and the game still opens.
                Debug.LogError("[Stage5] boot services: " + e);
                if (Stage5App.Settings == null)
                    Stage5App.Settings = new Stage5Settings();
                try { Localization.Initialize(Stage5App.Settings.Language); }
                catch (Exception) { }
            }
        }

        private static bool DetectLegacyEvidence()
        {
            if (!string.IsNullOrEmpty(Stage5App.SandboxRoot))
                return File.Exists(Path.Combine(Stage5App.SandboxRoot, "history.json")) ||
                       File.Exists(Path.Combine(Stage5App.SandboxRoot, "match-history.json"));
            string[] prefs = { "stage1.sensitivity", "stage1.dpi",
                "match.settings", "match.preset", "stage3.difficulty",
                "settings.key.Forward", "settings.crosshair.colour" };
            for (int i = 0; i < prefs.Length; i++)
                if (PlayerPrefs.HasKey(prefs[i])) return true;
            string root = Application.persistentDataPath;
            string[] files = { "history.json", "history.json.corrupt.bak",
                "match-history.json", "match-history.json.corrupt.bak",
                "bot-presets.json",
                Stage5Settings.FileName + SaveStore.CorruptSuffix };
            for (int i = 0; i < files.Length; i++)
                if (File.Exists(Path.Combine(root, files[i]))) return true;
            return false;
        }

        public static string ResolutionPendingPath
        {
            get { return Path.Combine(Stage5App.SaveRoot, "resolution-pending.json"); }
        }

        private static void RollbackPendingResolution(GameSettings legacy)
        {
            try
            {
                if (!File.Exists(ResolutionPendingPath)) return;
                // The candidate was never persisted, so GameSettings
                // already re-applied the confirmed choice in its Awake.
                // Delete the evidence and tell the player once.
                File.Delete(ResolutionPendingPath);
                Stage5App.Notice = Localization.Get("settings.resolution_reverted");
                GameLog.Warn("video", "unconfirmed resolution change " +
                    "found at boot; confirmed choice kept");
                if (legacy != null) { /* already applied, see above */ }
            }
            catch (Exception e) { GameLog.Exception("video", e); }
        }

        public void Configure(ShellRefs5 refs)
        {
            _r = refs;
            if (!string.IsNullOrEmpty(Stage5App.SandboxRoot) && _r.Match != null)
                _r.Match.SetProbeSandboxRoot(Stage5App.SandboxRoot);
            // Stage-5 integration: 5B (spectate / recap / results /
            // statistics / recorder) only runs if this component exists.
            // It lives beside MatchMode, is configured once here with the
            // one shared settings instance, and MatchMode points at it so
            // the minimap and HUD read Spectate5, the only spectate left.
            if (_r.Match != null)
            {
                _presentation = _r.Match.gameObject
                    .GetComponent<MatchPresentation5>() ??
                    _r.Match.gameObject.AddComponent<MatchPresentation5>();
                _presentation.Configure(_r.Match, Stage5App.Settings);
                _r.Match.Presentation5 = _presentation;
            }
            State = AppState5.Boot;
            TintOutline();
            Rebuild();
            _job = StartCoroutine(Boot());
        }

        /// <summary>Enemy outline colour: tint the shared material (and
        /// the runtime fallback) with the accessibility choice. On/off
        /// stays GameSettings/EnemyHighlight. b24: only enemies show
        /// the shell (OutlineLogic), teammates never do, so this tint
        /// can only ever mark opponents and range targets.</summary>
        public void TintOutline()
        {
            if (Stage5App.Settings == null) return;
            Color c = Stage5App.Settings.OutlineUnityColor();
            Material supplied = _r != null && _r.Modes != null &&
                _r.Modes.Materials != null ? _r.Modes.Materials.EnemyOutline : null;
            Material[] mats = { supplied, EnemyHighlight.OutlineMaterial(null) };
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                if (mats[i].HasProperty("_BaseColor"))
                    mats[i].SetColor("_BaseColor", c);
                mats[i].color = c;
            }
        }

        public void Rebuild()
        {
            bool settingsWas = _settingsOpen;
            int page = _settings != null ? _settings.Page : 0;
            if (_canvas != null) Destroy(_canvas);
            Ui5.FontScale = Stage5App.Settings.FontSizeScale;
            if (_r.RefreshLegacyFonts != null) _r.RefreshLegacyFonts();
            _canvas = Ui5.Canvas("Stage5 Shell Canvas", transform);
            _menu = new MainMenu5(this, _canvas.transform);
            _pause = new Pause5(this, _canvas.transform);
            _settings = new SettingsMenu5(this, _canvas.transform);
            _firstRun = new FirstRun5(this, _canvas.transform);
            _loading = new Loading5(this, _canvas.transform);
            _seenAny = false;
            if (settingsWas) { _settings.Show(page); }
            if (_firstRunOpen) _firstRun.Show();
            RefreshScreens(true);
        }

        private IEnumerator Boot()
        {
            List<LoadStep5> steps = new List<LoadStep5>
            {
                new LoadStep5("loading.step_settings", delegate
                {
                    InitializeServices(_r.Legacy); TintOutline();
                }),
                new LoadStep5("loading.step_audio", delegate
                {
                    AudioBus5.Ensure().ApplySettings(Stage5App.Settings);
                }),
                new LoadStep5("loading.step_shaders", WarmShadersOnce),
            };
            if (string.IsNullOrEmpty(Stage5App.SandboxRoot) && _r.Dockyard != null)
                steps.Add(new LoadStep5("loading.step_map", delegate
                {
                    // Synchronous lazy build + NavMesh bake, shown as
                    // one honest step (audit 1.7): the loading page is
                    // already on screen for a frame before it runs.
                    // EnterForMatch is the only public build door;
                    // LeaveMatch immediately hands the visit back.
                    _r.Dockyard.EnterForMatch();
                    _r.Dockyard.LeaveMatch();
                }));
            yield return _loading.Run("app.title", steps);
            _job = null;
            _booted = true;
            State = AppState5.MainMenu;
            if (FirstRunLogic.ShouldShow(Stage5App.Settings.IsNewFile,
                    Stage5App.Settings.FirstRunGuideCompleted,
                    Stage5App.LegacyEvidence,
                    !string.IsNullOrEmpty(Stage5App.SandboxRoot)))
            {
                _firstRunOpen = true;
                _firstRun.Show();
            }
            RefreshScreens(true);
        }

        private void WarmShadersOnce()
        {
            if (_warmed) return;
            _warmed = true;
            ShaderWarmupResult r = ShaderWarmup.WarmUp();
            GameLog.Info("boot", "shader warmup: " + r.Note);
        }

        /// <summary>Run real steps behind the loading page, then land in
        /// whatever state the session machinery reports. A throwing
        /// step is logged, shown, and returns to the menu - never a
        /// black screen, never a half-started session left standing.</summary>
        public void Load(string titleKey, List<LoadStep5> steps)
        {
            if (_job != null) return;
            State = AppState5.Loading;
            // _job first: RefreshScreens keys menu visibility off it,
            // and refreshing before assignment left the menu showing
            // through the loading page (stage5 screenshot find).
            _job = StartCoroutine(LoadJob(titleKey, steps));
            RefreshScreens(true);
        }

        private IEnumerator LoadJob(string titleKey, List<LoadStep5> steps)
        {
            string failure = null;
            yield return _loading.Run(titleKey, steps, delegate(string e) { failure = e; });
            _job = null;
            if (failure != null)
            {
                Stage5App.Notice = Localization.Format("error.generic", failure);
                ReturnToMenu("loading failure");
                yield break;
            }
            ReleaseCamera();
            RefreshScreens(true);
        }

        public List<LoadStep5> CommonSteps(bool dockyard)
        {
            List<LoadStep5> steps = new List<LoadStep5>
            {
                new LoadStep5("loading.step_cleanup", delegate { StopAllAudio(); }),
                new LoadStep5("loading.step_shaders", WarmShadersOnce),
            };
            if (dockyard && _r.Dockyard != null)
                steps.Add(new LoadStep5("loading.step_map", delegate
                {
                    _r.Dockyard.EnterForMatch();
                    _r.Dockyard.LeaveMatch();
                }));
            return steps;
        }

        public static void StopAllAudio()
        {
            AudioSource[] sources = FindObjectsOfType<AudioSource>();
            for (int i = 0; i < sources.Length; i++)
                if (sources[i] != null) sources[i].Stop();
            if (AudioBus5.Instance != null)
                AudioBus5.Instance.SetPortAmbience(false);
        }

        /// <summary>One return door, with the audit's ledger checked:
        /// match cleanup (actors, device, camera, focus, map visit),
        /// field pools, every AudioSource stopped (EffectsPool never
        /// stopped its voices), loading coroutine cancelled, controls
        /// unlocked. Resident by design and NOT torn down: lazy map
        /// geometry/NavMesh, pools, synthesized clips, static caches
        /// bounded by the single scene. Counts go to the log so a
        /// 10-match smoke can read them instead of trusting a picture.</summary>
        public void ReturnToMenu(string why)
        {
            if (_job != null) { StopCoroutine(_job); _job = null; }
            _loading.Hide();
            _settingsOpen = false;
            try
            {
                if (_r.Match != null && _r.Match.IsActive) _r.Match.ExitToMenu();
                else if (_r.Modes.Phase != ModePhase.Menu) _r.Modes.BackToMenu();
            }
            catch (Exception e)
            {
                GameLog.Exception("flow", e);
                try { _r.Modes.BackToMenu(); } catch (Exception) { }
            }
            StopAllAudio();
            GameState.ControlsLocked = false;
            ReleaseCamera();
            int playing = 0;
            AudioSource[] sources = FindObjectsOfType<AudioSource>();
            for (int i = 0; i < sources.Length; i++)
                if (sources[i] != null && sources[i].isPlaying) playing++;
            GameLog.Info("flow", "menu (" + why + "): phase " + _r.Modes.Phase +
                ", matchActive " + (_r.Match != null && _r.Match.IsActive) +
                ", audioPlaying " + playing + "/" + sources.Length +
                ", uiFocus " + GameState.UiFocusHeld +
                ", controlsLocked " + GameState.ControlsLocked +
                ", outlines " + EnemyHighlight.RegisteredCount);
            State = AppState5.MainMenu;
            RefreshScreens(true);
        }

        public void OpenSettings()
        {
            _settingsOpen = true;
            _settings.Show(_settings.Page);
            RefreshScreens(true);
        }

        public void CloseSettings()
        {
            _settingsOpen = false;
            Stage5App.FlushIfDue(_r.Legacy, true);
            RefreshScreens(true);
        }

        /// <summary>A reused legacy page (crosshair editor, damage
        /// test, training history) is up: the shell hides until it
        /// closes, then returns exactly where it was.</summary>
        public void SetLegacyUp(bool up)
        {
            _legacyUp = up;
            RefreshScreens(true);
        }

        public void CloseFirstRun()
        {
            _firstRunOpen = false;
            RefreshScreens(true);
        }

        /// <summary>Esc, after legacy panels and match panels have had
        /// theirs. True = consumed here.</summary>
        public bool HandleEscape()
        {
            if (_job != null) return true; // loading owns the keyboard
            if (_settingsOpen) return _settings.HandleEscape();
            if (_firstRunOpen) return true;
            if (_r.Modes.Phase == ModePhase.Menu) return _menu.HandleEscape();
            if (_r.Modes.Phase == ModePhase.Paused && _pause.ConfirmUp)
            {
                _pause.HideConfirm(); return true;
            }
            return false; // Playing->pause, Paused->resume, Results->menu
        }

        private void Update()
        {
            if (_r == null) return;
            Ui5.RefreshScalersIfResolutionChanged();
            // 5A team-panel side: settings field -> live HUD (created
            // lazily by MatchMode, so checked, not assumed at boot).
            if (_r.Match != null && _r.Match.Hud5 != null &&
                _r.Match.Hud5.TeamPanelRight != Stage5App.Settings.TeamPanelOnRight)
            {
                _r.Match.Hud5.TeamPanelRight = Stage5App.Settings.TeamPanelOnRight;
                _r.Match.Hud5.ApplySettings(false); // stamp includes the side
            }
            Stage5App.FlushIfDue(_r.Legacy, false);
            if (_settingsOpen) _settings.Tick();
            bool external = (_r.BotUi != null && _r.BotUi.IsOpen) ||
                            (_r.Viewer != null && _r.Viewer.IsOpen);
            if (!_seenAny || _r.Modes.Phase != _seenPhase ||
                external != _externalUp)
            {
                _externalUp = external;
                RefreshScreens(false);
            }
        }

        public void RefreshScreens(bool force)
        {
            if (_r == null || _menu == null) return;
            _seenPhase = _r.Modes.Phase; _seenAny = true;
            bool menu = _booted && _job == null && !_legacyUp && !_externalUp &&
                        _r.Modes.Phase == ModePhase.Menu &&
                        !_settingsOpen && !_firstRunOpen;
            _menu.Root.SetActive(menu);
            if (menu) _menu.Refresh();
            _pause.Root.SetActive(_job == null && !_legacyUp && !_settingsOpen &&
                                  _r.Modes.Phase == ModePhase.Paused);
            if (_pause.Root.activeSelf) _pause.Refresh();
            _settings.Root.SetActive(_settingsOpen && !_legacyUp);
            _firstRun.Root.SetActive(_firstRunOpen && !_legacyUp && _job == null);
            if (_job == null && _booted)
                State = AppFlowLogic.Derive(_r.Modes.Phase,
                    _r.Modes.IsMatchSession,
                    _r.Match != null && _r.Match.IsActive &&
                    _r.Match.Match != null &&
                    _r.Match.Match.Phase == FpsTraining.Match.MatchPhase.MatchEnd);
            if (_r.Modes.Phase != ModePhase.Menu) ReleaseCamera();
        }

        // ---- menu camera ------------------------------------------------
        private void LateUpdate()
        {
            if (_r == null || !_booted || _job != null ||
                _r.Modes.Phase != ModePhase.Menu || _r.Camera == null ||
                _r.Dockyard == null || _r.Dockyard.Map == null ||
                !string.IsNullOrEmpty(Stage5App.SandboxRoot))
                return;
            // Slow orbit over one corner of the real map (A side),
            // unscaled because the menu runs at timeScale 0. The player
            // rig does not move; only the camera transform is borrowed
            // and ReleaseCamera restores local zero/identity, the same
            // terms spectate uses. FOV follows the player setting
            // (FirstPersonCamera still applies it) - accepted, stated.
            _orbit += Time.unscaledDeltaTime * 2.2f; // degrees, estimate
            Vector3 centre = DockyardEntry.MapOffset + new Vector3(-8f, 2f, 14f);
            float a = _orbit * Mathf.Deg2Rad;
            Vector3 at = centre + new Vector3(Mathf.Sin(a) * 26f, 13f,
                                               Mathf.Cos(a) * 26f);
            _r.Camera.transform.position = at;
            _r.Camera.transform.LookAt(centre);
            if (_viewmodelCamera == null)
            {
                Camera[] cs = _r.Camera.GetComponentsInChildren<Camera>(true);
                for (int i = 0; i < cs.Length; i++)
                    if (cs[i] != _r.Camera) _viewmodelCamera = cs[i];
            }
            if (_viewmodelCamera != null) _viewmodelCamera.enabled = false;
            _cameraTaken = true;
        }

        private void ReleaseCamera()
        {
            if (!_cameraTaken) return;
            _cameraTaken = false;
            if (_r != null && _r.Camera != null)
            {
                _r.Camera.transform.localPosition = Vector3.zero;
                _r.Camera.transform.localRotation = Quaternion.identity;
            }
            if (_viewmodelCamera != null) _viewmodelCamera.enabled = true;
        }

        private void OnApplicationQuit()
        {
            Stage5App.FlushIfDue(_r != null ? _r.Legacy : null, true);
        }
    }
}
