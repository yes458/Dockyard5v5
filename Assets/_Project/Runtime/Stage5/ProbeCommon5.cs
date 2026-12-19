using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// The one door every stage-5 probe comes through (benchmark,
    /// fight perf, smoke, fairness), on the 5-0 review terms: a probe
    /// without a sandbox save path REFUSES TO START. There is no
    /// fallback to persistentDataPath anywhere in this file, and the
    /// refusal happens before any match, map or log exists - not as an
    /// exception halfway through a flow. Stage 4 already had the
    /// accident this prevents (batch settings written into the human
    /// setup, the person dropped in the empty range), so isolation is
    /// checked by SaveStore.TryResolveSandboxRoot, never assumed from
    /// a flag name.
    ///
    /// Command line, shared by all four probes:
    ///   -stage5Sandbox &lt;dir&gt;   required; every save, log and report
    ///                            of the run lives under it
    /// Exit codes: 0 pass, 2 refused / could not start, 3 ran and failed.
    /// A refused run writes nothing anywhere (it has nowhere legal to
    /// write) and says so on the console only.
    /// </summary>
    public static class ProbeArgs5
    {
        public const string SandboxFlag = "-stage5Sandbox";
        public const int ExitPass = 0;
        public const int ExitRefused = 2;
        public const int ExitFailed = 3;

        /// <summary>Every probe/batch entry flag, stage-5 and legacy.
        /// Boot services consult this BEFORE touching any save root:
        /// a probe flag without a valid sandbox must refuse without
        /// initializing the human log, settings or resolution rollback
        /// (code review 2026-12-17 - the per-probe Start gates ran too
        /// late, after HudAndPause.Awake had already loaded human
        /// services). Adding a probe flag means adding it here.</summary>
        private static readonly string[] AllProbeFlags =
        {
            "-stage5Benchmark", "-stage5FightPerf", "-stage5Smoke",
            "-stage5Fairness", "-humanEntry5", "-humanEntryProbe",
            "-stage6Capture", "-updateMenuCapture", "-outlineCapture",
            "-matchCapture", "-matchPerf", "-matchFast", "-matchClick",
            "-spikeCapture", "-spikeBot", "-spikePerf", "-tacticalBatch",
            "-tacticalPerf", "-tacticalCapture", "-tacticalFair",
            "-botPerf", "-dockyardPerf", "-dockyardCapture",
            "-movementCapture"
        };

        private static int _probeRun = -1;

        public static bool AnyProbeRun()
        {
            if (_probeRun < 0)
            {
                _probeRun = 0;
                for (int i = 0; i < AllProbeFlags.Length; i++)
                    if (Has(AllProbeFlags[i])) { _probeRun = 1; break; }
            }
            return _probeRun == 1;
        }

        public static bool Has(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (args[i] == flag) return true;
            return false;
        }

        public static string Value(string flag, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == flag) return args[i + 1];
            return fallback;
        }

        public static float Float(string flag, float fallback)
        {
            float value;
            return float.TryParse(Value(flag, ""), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) ? value : fallback;
        }

        public static int Int(string flag, int fallback)
        {
            int value;
            return int.TryParse(Value(flag, ""), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value) ? value : fallback;
        }

        /// <summary>Resolve the sandbox or refuse. On success the game
        /// log is pointed under the sandbox too, so a probe exception
        /// cannot land in the human log directory either.</summary>
        public static bool TryGate(string probeName, out string root)
        {
            string error;
            if (!SaveStore.TryResolveSandboxRoot(Value(SandboxFlag, ""),
                    out root, out error))
            {
                Debug.LogError("[" + probeName + "] REFUSED: " + error +
                    ". Pass " + SandboxFlag + " <dir> outside the human " +
                    "save root. Nothing was started and nothing written.");
                root = "";
                return false;
            }
            // A different root already established is a refusal, not
            // a silent keep: writes routed through Stage5App would
            // land in the other root (review 2026-12-17).
            if (!string.IsNullOrEmpty(Stage5App.SandboxRoot) &&
                !string.Equals(Stage5App.SandboxRoot, root,
                    StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogError("[" + probeName + "] REFUSED: sandbox " +
                    root + " does not match the root already in use " +
                    Stage5App.SandboxRoot + ".");
                root = "";
                return false;
            }
            Stage5App.SandboxRoot = root;
            GameLog.Initialize(Path.Combine(root, "Logs"));
            return true;
        }

        /// <summary>Self-bootstrap for a probe component: no scene
        /// wiring, no RangeSceneBuilder edit, and a probe that was not
        /// asked for does not exist in the scene at all. The object is
        /// DontDestroyOnLoad because the game is one procedural scene
        /// today, but a probe must not die if that ever changes.</summary>
        public static void Bootstrap<T>(string flagA, string flagB)
            where T : MonoBehaviour
        {
            if (!Has(flagA) && (flagB == null || !Has(flagB))) return;
            GameObject go = new GameObject(typeof(T).Name);
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<T>();
        }

        /// <summary>Wait for the real systems to exist. Probes boot after
        /// scene load, but ModeManager/MatchMode configure each other in
        /// Awake/Start order this file does not own; polling with a real
        /// timeout beats assuming an order and then photographing a menu.
        /// Yields until both are found or the timeout passes; the caller
        /// checks the out values through the holder.</summary>
        public sealed class Systems
        {
            public ModeManager Modes;
            public MatchMode Match;
            public DockyardEntry Dockyard;
            public bool Ready
            {
                get { return Modes != null && Match != null; }
            }
        }

        public static IEnumerator WaitForSystems(Systems systems,
            float timeoutSeconds)
        {
            float waited = 0f;
            while (waited < timeoutSeconds)
            {
                if (systems.Modes == null)
                    systems.Modes =
                        UnityEngine.Object.FindObjectOfType<ModeManager>();
                if (systems.Match == null)
                    systems.Match =
                        UnityEngine.Object.FindObjectOfType<MatchMode>();
                if (systems.Dockyard == null)
                    systems.Dockyard =
                        UnityEngine.Object.FindObjectOfType<DockyardEntry>();
                if (systems.Ready) yield break;
                yield return null;
                waited += Time.unscaledDeltaTime;
            }
        }

        /// <summary>Write one report under the sandbox, atomically, and
        /// log where it went. Returns the path, or "" with the error in
        /// the console - a probe whose report did not land has failed,
        /// whatever its numbers said.</summary>
        public static string WriteReport(string root, string fileName,
            string contents)
        {
            string path = Path.Combine(root, fileName);
            string error;
            if (!SaveStore.WriteAtomic(path, contents, out error))
            {
                Debug.LogError("[Probe5] report write failed for " + path +
                               ": " + error);
                return "";
            }
            Debug.Log("[Probe5] written to " + path);
            return path;
        }

        public static string JsonEscape(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Replace("\\", "\\\\").Replace("\"", "\\\"")
                       .Replace("\r", " ").Replace("\n", " ");
        }

        /// <summary>The machine actually measured, in every report. The
        /// design targets (1080p medium, GTX 1060 class 144 fps, RTX
        /// 2060 class 1% low at or above 120 fps) are TARGETS; the test
        /// laptop is neither card, and no report from these probes may
        /// be read as those cards' numbers.</summary>
        public static string MachineJson()
        {
            return "\"machine\": {\"os\": \"" +
                JsonEscape(SystemInfo.operatingSystem) +
                "\", \"cpu\": \"" + JsonEscape(SystemInfo.processorType) +
                "\", \"cpuCount\": " + SystemInfo.processorCount +
                ", \"gpu\": \"" + JsonEscape(SystemInfo.graphicsDeviceName) +
                "\", \"gpuMemoryMb\": " + SystemInfo.graphicsMemorySize +
                ", \"systemMemoryMb\": " + SystemInfo.systemMemorySize +
                ", \"unity\": \"" + JsonEscape(Application.unityVersion) +
                "\", \"version\": \"" + JsonEscape(Application.version) +
                "\", \"developmentBuild\": " +
                (Debug.isDebugBuild ? "true" : "false") +
                ", \"width\": " + Screen.width +
                ", \"height\": " + Screen.height +
                ", \"fullScreen\": " + (Screen.fullScreen ? "true" : "false") +
                ", \"quality\": \"" + JsonEscape(
                    QualitySettings.names[QualitySettings.GetQualityLevel()]) +
                "\", \"vSyncCount\": " + QualitySettings.vSyncCount +
                ", \"targetFrameRate\": " + Application.targetFrameRate + "}";
        }

        public const string DesignTargetNote =
            "design targets only: 1080p medium GTX 1060 class 144 fps, " +
            "RTX 2060 class 1% low >= 120 fps. This report measured the " +
            "machine named in it and proves nothing about those cards; " +
            "same-machine before/after comparison is the honest use.";
    }
}
