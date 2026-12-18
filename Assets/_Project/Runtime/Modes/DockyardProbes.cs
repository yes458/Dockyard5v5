using System;
using System.Collections;
using System.IO;
using System.Reflection;
using FpsTraining.Maps;
using FpsTraining.Stage5;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.Profiling;

namespace FpsTraining
{
    /// <summary>
    /// The Dockyard build probes, on BotPerfProbe's terms: a real
    /// rendered player, never batchmode numbers dressed as rendering.
    ///
    ///   FpsTrainingStage4.exe -dockyardPerf
    ///   FpsTrainingStage4.exe -dockyardPerf -dockyardPerfSeconds 20
    ///   FpsTrainingStage4.exe -dockyardCapture
    ///     [-dockyardCaptureOutput &lt;dir&gt;]
    ///
    /// Perf enters the greybox, stands the player on the A platform,
    /// warms up past the countdown and the first-entry build, then
    /// samples every rendered frame while the view turns one slow
    /// circle, so culling sees the whole map and not one kind wall.
    /// The scenario is labelled for what it is - Dockyard geometry plus
    /// the player, no bots, the range scenery still in the scene - and
    /// proves nothing about a 5v5. GC honesty is the bot probe's:
    /// collections and heap movement, because a release Mono player
    /// has no per-frame allocated-bytes counter.
    ///
    /// Capture exists for the two pictures a RenderTexture cannot
    /// take: the IMGUI big map and test panel, which only exist on a
    /// real screen (measured in earlier rounds - batchmode has none
    /// and WaitForEndOfFrame never resumes there; this is a player, so
    /// both are fine here). The world matrix is the PlayMode
    /// DockyardRuntimeCapture, the route earlier rounds verified.
    /// The panel and big map are opened by reflection on MapDebugUi's
    /// private state, loudly: the keys are the public door and a probe
    /// cannot press them, and a renamed field must fail the run, not
    /// photograph a plain corridor and call it a big map.
    /// </summary>
    public sealed class DockyardProbes : MonoBehaviour
    {
        private DockyardEntry _entry;
        private string _sandbox;
        private FirstPersonCamera _look;
        private float _warmup = 2.5f;
        private float _sample = 10f;
        private float _elapsed;
        private float[] _frames;
        private int _frameCount;
        private long _heapAtStart;
        private long _monoAtStart;
        private int _collectionsAtStart;
        private bool _sampling;
        private bool _skipNextFrame;
        private bool _done;
        private bool _perf;
        private ProfilerRecorder _drawCalls;
        private ProfilerRecorder _setPassCalls;
        private ProfilerRecorder _triangles;
        private long _maxDrawCalls = -1;
        private long _maxSetPassCalls = -1;
        private long _maxTriangles = -1;

        public static bool PerfRequested { get { return HasFlag("-dockyardPerf"); } }
        public static bool CaptureRequested { get { return HasFlag("-dockyardCapture"); } }

        private static bool HasFlag(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (args[i] == flag)
                    return true;
            return false;
        }

        internal static string CommandLineValue(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == flag)
                    return args[i + 1];
            return null;
        }

        public void Begin(DockyardEntry entry)
        {
            if (!ProbeArgs5.TryGate("DockyardProbe", out _sandbox))
            { Application.Quit(ProbeArgs5.ExitRefused); return; }
            _entry = entry;
            _look = FindObjectOfType<FirstPersonCamera>();
            _perf = PerfRequested;
            if (_perf)
            {
                _sample = Mathf.Max(1f, BotPerfProbe.CommandLineFloat(
                    "-dockyardPerfSeconds", 10f));
                _warmup = Mathf.Max(0.5f, BotPerfProbe.CommandLineFloat(
                    "-dockyardPerfWarmup", 2.5f));
                _frames = new float[1 << 15];
                _entry.Enter();
                // On the platform, where the site, the Long and the mid
                // roofs are all in some part of the turn.
                _entry.Teleport(_entry.Map.ToWorld(
                    new Vector3(-24.5f, DockyardLayout.PlatformHeight + 0.05f,
                        20.5f)), 135f);
                Debug.Log("[DockyardPerf] geometry + player, no bots; " +
                    "warm-up " + _warmup + " s, sampling " + _sample + " s.");
            }
            else
            {
                StartCoroutine(CaptureUi());
            }
        }

        private void Update()
        {
            if (!_perf || _done || _entry == null)
                return;
            _elapsed += Time.unscaledDeltaTime;
            if (!_sampling)
            {
                if (_elapsed < _warmup)
                    return;
                _sampling = true;
                _elapsed = 0f;
                GC.Collect();
                _heapAtStart = GC.GetTotalMemory(false);
                _monoAtStart = Profiler.GetMonoUsedSizeLong();
                _collectionsAtStart = GC.CollectionCount(0) +
                    GC.CollectionCount(1) + GC.CollectionCount(2);
                // Render counters for the whole turn, not one lucky
                // frame. Names are the documented 2022.3 ones; a
                // counter the build does not expose stays -1 in the
                // JSON and the note says so, never a confident zero.
                _drawCalls = ProfilerRecorder.StartNew(
                    ProfilerCategory.Render, "Draw Calls Count");
                _setPassCalls = ProfilerRecorder.StartNew(
                    ProfilerCategory.Render, "SetPass Calls Count");
                _triangles = ProfilerRecorder.StartNew(
                    ProfilerCategory.Render, "Triangles Count");
                // The next delta contains this probe's own GC.Collect
                // and recorder startup (measured 938/950 ms), not the
                // map. Skip exactly that frame.
                _skipNextFrame = true;
                return;
            }
            if (_skipNextFrame) { _skipNextFrame = false; _elapsed = 0f; return; }
            if (_frameCount < _frames.Length)
                _frames[_frameCount++] = Time.unscaledDeltaTime * 1000f;
            // First samples after StartNew carry the counter total
            // since startup (measured: 63020 draw calls); skip them.
            if (_frameCount > 30)
            {
                _maxDrawCalls = Peak(_drawCalls, _maxDrawCalls);
                _maxSetPassCalls = Peak(_setPassCalls, _maxSetPassCalls);
                _maxTriangles = Peak(_triangles, _maxTriangles);
            }
            // One slow circle over the window, pitched a little down at
            // the site. SetView is a transform write, not a workload.
            if (_look != null)
                _look.SetView(135f + 360f * _elapsed / _sample, 8f);
            if (_elapsed >= _sample)
                FinishPerf();
        }

        private static long Peak(ProfilerRecorder recorder, long peak)
        {
            if (!recorder.Valid || recorder.Count == 0)
                return peak;
            return Math.Max(peak, recorder.LastValue);
        }

        private void FinishPerf()
        {
            _done = true;
            float[] sorted = new float[_frameCount];
            Array.Copy(_frames, sorted, _frameCount);
            Array.Sort(sorted);
            float total = 0f;
            for (int i = 0; i < _frameCount; i++)
                total += sorted[i];
            float mean = _frameCount > 0 ? total / _frameCount : 0f;
            float p99 = _frameCount > 0
                ? sorted[Mathf.Min(_frameCount - 1,
                    Mathf.FloorToInt(_frameCount * 0.99f))] : 0f;
            float worst = _frameCount > 0 ? sorted[_frameCount - 1] : 0f;
            int collections = GC.CollectionCount(0) + GC.CollectionCount(1) +
                GC.CollectionCount(2) - _collectionsAtStart;
            MapInstance map = _entry.Map;
            int renderers = map != null
                ? map.Root.GetComponentsInChildren<Renderer>(true).Length : -1;
            string json = string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{{\n  \"scenario\": \"Dockyard art pass + player, no bots, range scenery still in scene, A platform one slow turn\",\n" +
                "  \"sampleSeconds\": {0:0.###},\n  \"frames\": {1},\n" +
                "  \"meanFrameMs\": {2:0.###},\n  \"p99FrameMs\": {3:0.###},\n" +
                "  \"worstFrameMs\": {4:0.###},\n  \"meanFps\": {5:0.#},\n" +
                "  \"gcCollections\": {6},\n  \"gcHeapDeltaBytes\": {7},\n" +
                "  \"profilerMonoDeltaBytes\": {8},\n" +
                "  \"mapRenderers\": {9},\n  \"navMeshSources\": {10},\n" +
                "  \"resolution\": \"{11}x{12}\",\n  \"fullScreen\": {13},\n" +
                "  \"qualityLevel\": {14},\n  \"graphicsTier\": {15},\n" +
                "  \"vSyncCount\": {16},\n  \"targetFrameRate\": {17},\n" +
                "  \"lazyBuildMs\": {18},\n" +
                "  \"drawCallsMax\": {19},\n  \"setPassCallsMax\": {20},\n" +
                "  \"trianglesMax\": {21},\n" +
                "  \"note\": \"no bots and no match flow; not a 5v5 number. Counters are whole-scene peaks over the turn (range scenery, shadows and post included), -1 means the build does not expose that counter, not zero. Release Mono has no per-frame allocated-bytes counter; collections and heap delta are the real numbers\"\n}}\n",
                _sample, _frameCount, mean, p99, worst,
                mean > 0f ? 1000f / mean : 0f, collections,
                GC.GetTotalMemory(false) - _heapAtStart,
                Profiler.GetMonoUsedSizeLong() - _monoAtStart,
                renderers,
                _entry.NavMesh != null ? _entry.NavMesh.SourceCount : -1,
                Screen.width, Screen.height,
                Screen.fullScreen ? "true" : "false",
                QualitySettings.GetQualityLevel(),
                _entry.Settings != null ? _entry.Settings.GraphicsQuality : -1,
                QualitySettings.vSyncCount, Application.targetFrameRate,
                _entry.BuildMilliseconds, _maxDrawCalls, _maxSetPassCalls,
                _maxTriangles);
            _drawCalls.Dispose();
            _setPassCalls.Dispose();
            _triangles.Dispose();
            string path = Path.Combine(_sandbox,
                "dockyard-perf.json");
            try
            {
                File.WriteAllText(path, json);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[DockyardPerf] Could not write " + path +
                    ": " + exception.Message);
            }
            Debug.Log("[DockyardPerf] " + json +
                "[DockyardPerf] written to " + path);
            Application.Quit();
        }

        // ---- IMGUI capture, real screen only --------------------------------

        private IEnumerator CaptureUi()
        {
            string output = CommandLineValue("-dockyardCaptureOutput");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(_sandbox,
                    "DockyardCapture");
            Directory.CreateDirectory(output);
            // The player's own resolution and window mode, untouched:
            // a probe must not rearrange somebody's display settings.
            // The menu first, while it is still the menu: the button
            // name is evidence, and last round's picture is not.
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot(Path.Combine(output,
                "dockyard-main-menu.png"));
            _entry.Enter();
            // Past the countdown, settled on the attacker spawn.
            yield return new WaitForSecondsRealtime(1.4f);

            MapDebugUi ui = _entry.DebugUi;
            SetPrivate(ui, "_bigMapOpen", true);
            yield return Shot(Path.Combine(output, "dockyard-big-map.png"));
            SetPrivate(ui, "_bigMapOpen", false);

            // Through the panel's own method, so UI focus, route lines
            // and the cursor are the real ones, not a staged flag.
            InvokePrivate(ui, "SetPanel", true);
            yield return Shot(Path.Combine(output, "dockyard-test-panel.png"));
            InvokePrivate(ui, "SetPanel", false);

            SetPrivate(ui, "_performanceOpen", true);
            yield return Shot(Path.Combine(output,
                "dockyard-performance-overlay.png"));
            SetPrivate(ui, "_performanceOpen", false);

            Debug.Log("[DockyardCapture] IMGUI shots in " + output +
                " (main menu, big map, test panel, performance overlay).");
            Application.Quit();
        }

        private static IEnumerator Shot(string path)
        {
            // A player build, so end of frame is a real place; the
            // batchmode captures are the ones that must never wait here.
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            // CaptureScreenshot writes at the end of the frame it was
            // asked in; give it frames before the state changes.
            yield return null;
            yield return null;
            Debug.Log("[DockyardCapture] " + path + " exists=" +
                File.Exists(path));
        }

        private static void SetPrivate(object owner, string field, bool value)
        {
            FieldInfo found = owner.GetType().GetField(field,
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (found == null)
                throw new InvalidOperationException(owner.GetType().Name +
                    " has no private field " + field +
                    "; the capture probe and MapDebugUi have drifted.");
            found.SetValue(owner, value);
        }

        private static void InvokePrivate(object owner, string method, bool value)
        {
            MethodInfo found = owner.GetType().GetMethod(method,
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (found == null)
                throw new InvalidOperationException(owner.GetType().Name +
                    " has no private " + method + "(); the capture probe " +
                    "and MapDebugUi have drifted.");
            found.Invoke(owner, new object[] { value });
        }
    }
}
