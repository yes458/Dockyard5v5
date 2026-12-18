using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using FpsTraining.Maps;
using FpsTraining.Match;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Profiling;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Frame-time statistics, pure logic so EditMode can judge the maths
    /// without a window. Definitions are fixed here because "1% low"
    /// means three different things on three websites:
    /// - meanMs / averageFps: 1000 / mean frame time. Never the mean of
    ///   per-frame fps, which flatters every spike.
    /// - onePercentLowFps: 1000 / (mean frame time of the slowest 1% of
    ///   frames, at least one frame). 0.1% likewise. The p99/p999 frame
    ///   times are reported beside them so a reader can check.
    /// - worstMs is kept, always. A benchmark that trims its worst frame
    ///   is advertising, not measurement.
    /// Empty input reports zeros and Frames = 0; callers must fail on
    /// that rather than print a confident 0 fps.
    /// </summary>
    public sealed class FrameStats5
    {
        /// <summary>Histogram edges in ms: 144 / 120 / 90 / 60 / 30 fps
        /// boundaries plus a 4 ms floor and a 50 ms spike bucket.</summary>
        public static readonly float[] HistogramEdgesMs =
            { 4f, 6.944f, 8.333f, 11.111f, 16.667f, 33.333f, 50f };

        public int Frames;
        public float MeanMs, P50Ms, P95Ms, P99Ms, P999Ms, WorstMs, BestMs;
        public float AverageFps, OnePercentLowFps, PointOnePercentLowFps;
        public float OnePercentLowMs, PointOnePercentLowMs;
        /// <summary>Edges.Length + 1 buckets; bucket i holds frames
        /// below edge i, the last holds everything at or above 50 ms.</summary>
        public int[] Histogram = new int[HistogramEdgesMs.Length + 1];

        public static FrameStats5 From(IList<float> frameMs)
        {
            FrameStats5 stats = new FrameStats5();
            if (frameMs == null || frameMs.Count == 0) return stats;
            float[] sorted = new float[frameMs.Count];
            double total = 0.0;
            for (int i = 0; i < frameMs.Count; i++)
            {
                float ms = Mathf.Max(0f, frameMs[i]);
                sorted[i] = ms;
                total += ms;
                int bucket = HistogramEdgesMs.Length;
                for (int e = 0; e < HistogramEdgesMs.Length; e++)
                    if (ms < HistogramEdgesMs[e]) { bucket = e; break; }
                stats.Histogram[bucket]++;
            }
            Array.Sort(sorted);
            stats.Frames = sorted.Length;
            stats.MeanMs = (float)(total / sorted.Length);
            stats.BestMs = sorted[0];
            stats.WorstMs = sorted[sorted.Length - 1];
            stats.P50Ms = Percentile(sorted, 0.50f);
            stats.P95Ms = Percentile(sorted, 0.95f);
            stats.P99Ms = Percentile(sorted, 0.99f);
            stats.P999Ms = Percentile(sorted, 0.999f);
            stats.OnePercentLowMs = SlowestMean(sorted, 0.01f);
            stats.PointOnePercentLowMs = SlowestMean(sorted, 0.001f);
            stats.AverageFps = Fps(stats.MeanMs);
            stats.OnePercentLowFps = Fps(stats.OnePercentLowMs);
            stats.PointOnePercentLowFps = Fps(stats.PointOnePercentLowMs);
            return stats;
        }

        private static float Fps(float ms)
        {
            return ms > 0f ? 1000f / ms : 0f;
        }

        /// <summary>Nearest-rank percentile on an ascending array:
        /// index ceil(q * n) - 1, clamped. No interpolation, so every
        /// reported percentile is a frame that really happened.</summary>
        public static float Percentile(float[] sortedAscending, float q)
        {
            if (sortedAscending == null || sortedAscending.Length == 0)
                return 0f;
            int index = Mathf.CeilToInt(
                Mathf.Clamp01(q) * sortedAscending.Length) - 1;
            return sortedAscending[Mathf.Clamp(index, 0,
                sortedAscending.Length - 1)];
        }

        public static float SlowestMean(float[] sortedAscending,
            float fraction)
        {
            if (sortedAscending == null || sortedAscending.Length == 0)
                return 0f;
            int count = Mathf.Max(1, Mathf.CeilToInt(
                sortedAscending.Length * Mathf.Clamp01(fraction)));
            double total = 0.0;
            for (int i = sortedAscending.Length - count;
                 i < sortedAscending.Length; i++)
                total += sortedAscending[i];
            return (float)(total / count);
        }

        public string ToJson()
        {
            StringBuilder json = new StringBuilder();
            json.Append("{\"frames\": ").Append(Frames);
            Append(json, "meanMs", MeanMs);
            Append(json, "averageFps", AverageFps);
            Append(json, "onePercentLowFps", OnePercentLowFps);
            Append(json, "pointOnePercentLowFps", PointOnePercentLowFps);
            Append(json, "onePercentLowMs", OnePercentLowMs);
            Append(json, "pointOnePercentLowMs", PointOnePercentLowMs);
            Append(json, "p50Ms", P50Ms);
            Append(json, "p95Ms", P95Ms);
            Append(json, "p99Ms", P99Ms);
            Append(json, "p999Ms", P999Ms);
            Append(json, "bestMs", BestMs);
            Append(json, "worstMs", WorstMs);
            json.Append(", \"histogramEdgesMs\": [");
            for (int i = 0; i < HistogramEdgesMs.Length; i++)
            {
                if (i > 0) json.Append(", ");
                json.Append(HistogramEdgesMs[i].ToString("0.###",
                    CultureInfo.InvariantCulture));
            }
            json.Append("], \"histogram\": [");
            for (int i = 0; i < Histogram.Length; i++)
            {
                if (i > 0) json.Append(", ");
                json.Append(Histogram[i]);
            }
            json.Append("]}");
            return json.ToString();
        }

        internal static void Append(StringBuilder json, string name,
            float value)
        {
            json.Append(", \"").Append(name).Append("\": ")
                .Append(value.ToString("0.###",
                    CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// The built-in benchmark and the 5v5 fight sample, real rendered
    /// window only - batchmode numbers are never rendering numbers.
    ///
    ///   -stage5Benchmark -stage5Sandbox &lt;dir&gt;
    ///       [-stage5BenchmarkSeconds 30] [-stage5WarmupSeconds 2.5]
    ///   -stage5FightPerf -stage5Sandbox &lt;dir&gt;
    ///       [-stage5FightSeconds 15] [-stage5WarmupSeconds 2.5]
    ///
    /// No sandbox, no start (ProbeArgs5). VSync and the frame cap are
    /// lifted for the run in memory only (QualitySettings /
    /// Application, nothing persisted) and the originals are reported,
    /// because a capped benchmark measures the cap.
    ///
    /// Flight: the camera rides the REAL NavMesh polylines of the key
    /// routes (attack spawn to A, A to B rotation, B through mid back
    /// to attack spawn), feet 0.8 m over the path so cover does not
    /// fill the screen and walls are never flown through. A segment the
    /// NavMesh cannot complete fails the run by name; there is no
    /// straight-line fallback through geometry. What it measures:
    /// Dockyard geometry, art, lighting and the player, no bots. The
    /// per-frame Teleport (physics sync included) is part of the
    /// measured frame and is named in the report.
    ///
    /// Fight: a real sandboxed 5v5, ForceFight's two facing lines on
    /// the attack yard (the existing probe staging; line of sight, aim, rays,
    /// damage and death are the real systems), the idle human stood
    /// where the fight is on screen. Bots die and the fight thins -
    /// shots, kills and alive start/min/end are in the report so the
    /// window cannot pass as ten bots firing throughout unless it was.
    ///
    /// System budgets: measured where a real counter exists (AI tick ms
    /// from TacticalAiRuntime's own clock, motor collision queries,
    /// particle and audio-source counts, render counters when the build
    /// exposes them), "n/a" with the reason where none does. No number
    /// in a report is estimated into existence; the budget column
    /// itself is a design estimate and says so.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class Benchmark5 : MonoBehaviour
    {
        public const string BenchmarkFlag = "-stage5Benchmark";
        public const string FightFlag = "-stage5FightPerf";

        private string _root = "";
        private readonly List<float> _frames = new List<float>(1 << 15);
        private readonly List<string> _memoryCurve = new List<string>();
        private ParticleSystem[] _particles = new ParticleSystem[0];
        private AudioSource[] _audio = new AudioSource[0];
        private int _peakParticles, _peakPlayingAudio;
        private ProfilerRecorder _drawCalls, _setPassCalls, _triangles;
        private long _maxDrawCalls = -1, _maxSetPassCalls = -1,
            _maxTriangles = -1;
        private long _heapAtStart, _monoAtStart, _queriesAtStart;
        private int _collectionsAtStart;
        private float _nextCurveSample;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            ProbeArgs5.Bootstrap<Benchmark5>(BenchmarkFlag, FightFlag);
        }

        private void Start()
        {
            bool fight = ProbeArgs5.Has(FightFlag);
            if (!ProbeArgs5.TryGate(fight ? "Stage5FightPerf" :
                    "Stage5Benchmark", out _root))
            {
                Application.Quit(ProbeArgs5.ExitRefused);
                return;
            }
            StartCoroutine(fight ? Fight() : Fly());
        }

        // ---- shared sampling -------------------------------------------

        private static int Collections()
        {
            return GC.CollectionCount(0) + GC.CollectionCount(1) +
                   GC.CollectionCount(2);
        }

        private void BeginSampling()
        {
            GC.Collect();
            _heapAtStart = GC.GetTotalMemory(false);
            _monoAtStart = Profiler.GetMonoUsedSizeLong();
            _collectionsAtStart = Collections();
            _queriesAtStart = KinematicMotor.TotalQueries;
            _particles = FindObjectsOfType<ParticleSystem>();
            _audio = FindObjectsOfType<AudioSource>();
            _drawCalls = ProfilerRecorder.StartNew(
                ProfilerCategory.Render, "Draw Calls Count");
            _setPassCalls = ProfilerRecorder.StartNew(
                ProfilerCategory.Render, "SetPass Calls Count");
            _triangles = ProfilerRecorder.StartNew(
                ProfilerCategory.Render, "Triangles Count");
            _nextCurveSample = 0f;
        }

        private void SampleFrame(float elapsed)
        {
            _frames.Add(Time.unscaledDeltaTime * 1000f);
            // DockyardProbes measured it first: the first samples after
            // StartNew carry the counter total since startup.
            if (_frames.Count > 30)
            {
                _maxDrawCalls = Peak(_drawCalls, _maxDrawCalls);
                _maxSetPassCalls = Peak(_setPassCalls, _maxSetPassCalls);
                _maxTriangles = Peak(_triangles, _maxTriangles);
            }
            if (elapsed < _nextCurveSample) return;
            _nextCurveSample = elapsed + 0.5f;
            int particles = 0, playing = 0;
            for (int i = 0; i < _particles.Length; i++)
                if (_particles[i] != null)
                    particles += _particles[i].particleCount;
            for (int i = 0; i < _audio.Length; i++)
                if (_audio[i] != null && _audio[i].isPlaying) playing++;
            _peakParticles = Mathf.Max(_peakParticles, particles);
            _peakPlayingAudio = Mathf.Max(_peakPlayingAudio, playing);
            _memoryCurve.Add("{\"t\": " +
                elapsed.ToString("0.0", CultureInfo.InvariantCulture) +
                ", \"gcHeapBytes\": " + GC.GetTotalMemory(false) +
                ", \"monoUsedBytes\": " + Profiler.GetMonoUsedSizeLong() +
                ", \"totalAllocatedBytes\": " +
                Profiler.GetTotalAllocatedMemoryLong() +
                ", \"particles\": " + particles +
                ", \"playingAudioSources\": " + playing + "}");
        }

        private static long Peak(ProfilerRecorder recorder, long current)
        {
            if (!recorder.Valid || recorder.Count == 0) return current;
            long value = recorder.LastValue;
            return value > current ? value : current;
        }

        private void DisposeRecorders()
        {
            if (_drawCalls.Valid) _drawCalls.Dispose();
            if (_setPassCalls.Valid) _setPassCalls.Dispose();
            if (_triangles.Valid) _triangles.Dispose();
        }

        private string BudgetsJson(MatchMode match, bool fight,
            double aiMsAtStart, long aiTicksAtStart, int decisionsAtStart,
            int pathsAtStart)
        {
            StringBuilder json = new StringBuilder();
            json.Append("{\"note\": \"budgetMs values are design estimates " +
                "against a 6.944 ms 144 fps frame, not measurements; " +
                "measured fields are real counters or n/a with the reason\"");
            if (fight && match != null && match.Ai != null)
            {
                long ticks = match.Ai.AiTicks - aiTicksAtStart;
                double aiMs = match.Ai.AiMsTotal - aiMsAtStart;
                json.Append(", \"ai\": {\"budgetMsPerSimTick\": 1.0" +
                    ", \"simTicks\": " + ticks +
                    ", \"meanMsPerSimTick\": " + (ticks > 0
                        ? (aiMs / ticks).ToString("0.###",
                            CultureInfo.InvariantCulture) : "\"n/a\"") +
                    ", \"worstTickMsWholeMatch\": " +
                    match.Ai.AiMsWorst.ToString("0.###",
                        CultureInfo.InvariantCulture) +
                    ", \"decisions\": " +
                    (match.Ai.Decisions - decisionsAtStart) +
                    ", \"pathQueries\": " +
                    (match.Ai.PathQueries - pathsAtStart) +
                    ", \"source\": \"TacticalAiRuntime own clock, 128 Hz " +
                    "sim ticks, not rendered frames\"}");
            }
            else
                json.Append(", \"ai\": {\"budgetMsPerSimTick\": 1.0, " +
                    "\"measured\": \"n/a - flight benchmark has no match\"}");
            json.Append(", \"rays\": {\"budgetMs\": 1.0" +
                ", \"motorCollisionQueries\": " +
                (KinematicMotor.TotalQueries - _queriesAtStart) +
                ", \"sightAndShotRays\": \"n/a - no counter exists; " +
                "motor queries are KinematicMotor only, not all raycasts\"}");
            json.Append(", \"particles\": {\"budgetMs\": 0.5" +
                ", \"systemsAtSampleStart\": " + _particles.Length +
                ", \"peakLiveParticles\": " + _peakParticles +
                ", \"cpuMs\": \"n/a - release player, no per-system " +
                "marker read\"}");
            json.Append(", \"audio\": {\"budgetMs\": 0.3" +
                ", \"sourcesAtSampleStart\": " + _audio.Length +
                ", \"peakPlaying\": " + _peakPlayingAudio +
                ", \"cpuMs\": \"n/a - AudioSource count is not real " +
                "voice count; check AudioManager on the real machine\"}");
            json.Append(", \"ui\": {\"budgetMs\": 0.5, \"canvases\": " +
                FindObjectsOfType<Canvas>().Length +
                ", \"cpuMs\": \"n/a - measure Canvas rebuilds in a " +
                "Development build Profiler, do not mix with release " +
                "frame times\"}");
            json.Append(", \"render\": {\"peakDrawCalls\": " +
                Counter(_maxDrawCalls) + ", \"peakSetPassCalls\": " +
                Counter(_maxSetPassCalls) + ", \"peakTriangles\": " +
                Counter(_maxTriangles) + "}}");
            return json.ToString();
        }

        private static string Counter(long value)
        {
            return value < 0
                ? "\"n/a - counter not exposed by this build\""
                : value.ToString(CultureInfo.InvariantCulture);
        }

        private string ReportJson(string scenario, string extra,
            string budgets, int originalVSync, int originalCap)
        {
            FrameStats5 stats = FrameStats5.From(_frames);
            StringBuilder json = new StringBuilder();
            json.Append("{\n \"scenario\": \"")
                .Append(ProbeArgs5.JsonEscape(scenario)).Append("\",\n ");
            json.Append(ProbeArgs5.MachineJson()).Append(",\n");
            json.Append(" \"originalVSyncCount\": ").Append(originalVSync)
                .Append(", \"originalTargetFrameRate\": ").Append(originalCap)
                .Append(", \"capNote\": \"vSync and frame cap lifted in " +
                        "memory for the run only, nothing persisted\",\n");
            json.Append(" \"frameStats\": ").Append(stats.ToJson())
                .Append(",\n");
            json.Append(" \"gc\": {\"collections\": ")
                .Append(Collections() - _collectionsAtStart)
                .Append(", \"heapDeltaBytes\": ")
                .Append(GC.GetTotalMemory(false) - _heapAtStart)
                .Append(", \"monoDeltaBytes\": ")
                .Append(Profiler.GetMonoUsedSizeLong() - _monoAtStart)
                .Append(", \"note\": \"release player: collections and " +
                        "heap movement, no per-frame allocated-bytes " +
                        "counter; not a zero-GC claim\"},\n");
            json.Append(" \"memoryCurve\": [")
                .Append(string.Join(", ", _memoryCurve.ToArray()))
                .Append("],\n");
            json.Append(" \"systemBudgets\": ").Append(budgets).Append(",\n");
            if (!string.IsNullOrEmpty(extra))
                json.Append(" ").Append(extra).Append(",\n");
            json.Append(" \"designTargets\": \"")
                .Append(ProbeArgs5.JsonEscape(ProbeArgs5.DesignTargetNote))
                .Append("\"\n}\n");
            return json.ToString();
        }

        private static void LiftCaps(out int vSync, out int cap)
        {
            vSync = QualitySettings.vSyncCount;
            cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
        }

        // ---- flight ------------------------------------------------------

        private IEnumerator Fly()
        {
            ProbeArgs5.Systems systems = new ProbeArgs5.Systems();
            yield return ProbeArgs5.WaitForSystems(systems, 20f);
            if (!systems.Ready || systems.Dockyard == null)
            {
                ProbeArgs5.WriteReport(_root, "benchmark5.json",
                    "{\"error\": \"ModeManager/MatchMode/DockyardEntry " +
                    "not found within 20 s\"}\n");
                Application.Quit(ProbeArgs5.ExitFailed);
                yield break;
            }
            int vSync, cap;
            LiftCaps(out vSync, out cap);
            systems.Dockyard.Enter();
            MapInstance map = systems.Dockyard.Map;
            if (map == null)
            {
                ProbeArgs5.WriteReport(_root, "benchmark5.json",
                    "{\"error\": \"Dockyard did not build\"}\n");
                Application.Quit(ProbeArgs5.ExitFailed);
                yield break;
            }
            // Carving/barriers settle before the NavMesh is asked.
            yield return null;
            yield return null;

            string[] stops = { "AtkSpawnCenter", "SiteAEntrance",
                "SiteACenter", "SiteBCenter", "MidLinkMid",
                "AtkSpawnCenter" };
            List<Vector3> polyline = new List<Vector3>();
            List<string> failed = new List<string>();
            for (int i = 1; i < stops.Length; i++)
            {
                Vector3 from = map.ToWorld(
                    DockyardLayout.Point(stops[i - 1]).Local);
                Vector3 to = map.ToWorld(
                    DockyardLayout.Point(stops[i]).Local);
                NavMeshHit a, b;
                NavMeshPath path = new NavMeshPath();
                if (!NavMesh.SamplePosition(from, out a, 2f,
                        NavMesh.AllAreas) ||
                    !NavMesh.SamplePosition(to, out b, 2f,
                        NavMesh.AllAreas) ||
                    !NavMesh.CalculatePath(a.position, b.position,
                        NavMesh.AllAreas, path) ||
                    path.status != NavMeshPathStatus.PathComplete)
                {
                    failed.Add(stops[i - 1] + "->" + stops[i] + " (" +
                               path.status + ")");
                    continue;
                }
                Vector3[] corners = path.corners;
                for (int c = polyline.Count == 0 ? 0 : 1;
                     c < corners.Length; c++)
                    polyline.Add(corners[c] + Vector3.up * 0.8f);
            }
            if (failed.Count > 0 || polyline.Count < 2)
            {
                ProbeArgs5.WriteReport(_root, "benchmark5.json",
                    "{\"error\": \"NavMesh flight route incomplete\", " +
                    "\"failedSegments\": \"" + ProbeArgs5.JsonEscape(
                        string.Join("; ", failed.ToArray())) + "\"}\n");
                Application.Quit(ProbeArgs5.ExitFailed);
                yield break;
            }

            float length = 0f;
            for (int i = 1; i < polyline.Count; i++)
                length += Vector3.Distance(polyline[i - 1], polyline[i]);
            float seconds = Mathf.Max(5f, ProbeArgs5.Float(
                "-stage5BenchmarkSeconds", 30f));
            float warmup = Mathf.Max(0f, ProbeArgs5.Float(
                "-stage5WarmupSeconds", 2.5f));
            PlayerMotor motor = systems.Match.Motor;
            FirstPersonCamera look = systems.Match.Look;
            Place(motor, look, polyline, 0f);
            yield return new WaitForSecondsRealtime(warmup);
            BeginSampling();
            yield return null; // the GC.Collect frame is not the map

            float elapsed = 0f;
            while (elapsed < seconds)
            {
                yield return null;
                elapsed += Time.unscaledDeltaTime;
                SampleFrame(elapsed);
                Place(motor, look, polyline,
                    length * Mathf.Clamp01(elapsed / seconds));
            }
            DisposeRecorders();
            string extra = "\"route\": {\"stops\": \"" +
                string.Join(" -> ", stops) + "\", \"navMeshCorners\": " +
                polyline.Count + ", \"lengthMetres\": " +
                length.ToString("0.0", CultureInfo.InvariantCulture) +
                ", \"seconds\": " + seconds.ToString("0.0",
                    CultureInfo.InvariantCulture) +
                ", \"note\": \"real NavMesh polylines, feet 0.8 m over " +
                "the path, per-frame Teleport with physics sync inside " +
                "the measured frame; geometry and player only, no bots\"}";
            string path2 = ProbeArgs5.WriteReport(_root, "benchmark5.json",
                ReportJson("Dockyard key-route flight benchmark", extra,
                    BudgetsJson(null, false, 0, 0, 0, 0), vSync, cap));
            Application.Quit(path2.Length > 0 && _frames.Count > 0
                ? ProbeArgs5.ExitPass : ProbeArgs5.ExitFailed);
        }

        private static void Place(PlayerMotor motor,
            FirstPersonCamera look, List<Vector3> polyline, float distance)
        {
            float walked = 0f;
            for (int i = 1; i < polyline.Count; i++)
            {
                float segment = Vector3.Distance(polyline[i - 1],
                    polyline[i]);
                if (walked + segment >= distance || i == polyline.Count - 1)
                {
                    float t = segment > 0.001f
                        ? Mathf.Clamp01((distance - walked) / segment) : 0f;
                    Vector3 at = Vector3.Lerp(polyline[i - 1],
                        polyline[i], t);
                    Vector3 direction = polyline[i] - polyline[i - 1];
                    if (motor != null) motor.Teleport(at);
                    if (look != null && direction.sqrMagnitude > 0.001f)
                        look.SetView(Mathf.Atan2(direction.x,
                            direction.z) * Mathf.Rad2Deg, 5f);
                    return;
                }
                walked += segment;
            }
        }

        // ---- 5v5 fight ---------------------------------------------------

        private IEnumerator Fight()
        {
            ProbeArgs5.Systems systems = new ProbeArgs5.Systems();
            yield return ProbeArgs5.WaitForSystems(systems, 20f);
            if (!systems.Ready || !systems.Match.SetProbeSandboxRoot(_root))
            {
                ProbeArgs5.WriteReport(_root, "fight-perf5.json",
                    "{\"error\": \"systems missing or sandbox refused " +
                    "by MatchMode\"}\n");
                Application.Quit(ProbeArgs5.ExitFailed);
                yield break;
            }
            int vSync, cap;
            LiftCaps(out vSync, out cap);
            MatchMode match = systems.Match;
            MatchSettings settings = new MatchSettings
            {
                Format = MatchFormat.Short, TeamSize = 5,
                Seed = 20261217L, Side = SideChoice.Attack
            };
            if (!match.StartMatchWith(settings))
            {
                ProbeArgs5.WriteReport(_root, "fight-perf5.json",
                    "{\"error\": \"StartMatchWith refused\"}\n");
                Application.Quit(ProbeArgs5.ExitFailed);
                yield break;
            }
            match.DebugVerb("credits");
            match.DebugVerb("end-phase");
            match.ForceFight();
            // Stand the idle human where the yard is on screen; the human
            // can be shot, and whether that happened is reported.
            if (match.Map != null && match.Motor != null)
            {
                match.Motor.Teleport(match.Map.ToWorld(
                    new Vector3(10f, 0.05f, -39f)));
                if (match.Look != null) match.Look.SetView(270f, 3f);
            }
            // Count from staging, not after warmup: facing lines at
            // 8 m finish the round inside a 2.5 s warmup, and the
            // sample then measured the next buy phase with 0 shots
            // (stage5 real-machine find).
            int shotsAtStart = match.Ai.ShotsFired;
            int killsAtStart = TotalKills(match);
            yield return new WaitForSecondsRealtime(Mathf.Max(0f,
                ProbeArgs5.Float("-stage5WarmupSeconds", 0.5f)));
            int aliveAtStart = Alive(match);
            int aliveMin = aliveAtStart;
            double aiMs = match.Ai.AiMsTotal;
            long aiTicks = match.Ai.AiTicks;
            int decisions = match.Ai.Decisions;
            int paths = match.Ai.PathQueries;
            int shotsAtSampling = match.Ai.ShotsFired;
            BeginSampling();
            yield return null;

            float seconds = Mathf.Max(3f, ProbeArgs5.Float(
                "-stage5FightSeconds", 15f));
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                yield return null;
                elapsed += Time.unscaledDeltaTime;
                SampleFrame(elapsed);
                if (match.Match != null)
                    aliveMin = Mathf.Min(aliveMin, Alive(match));
            }
            DisposeRecorders();
            string extra = "\"fight\": {\"seconds\": " +
                seconds.ToString("0.0", CultureInfo.InvariantCulture) +
                ", \"botShots\": " + (match.Ai.ShotsFired - shotsAtStart) +
                ", \"kills\": " + (TotalKills(match) - killsAtStart) +
                ", \"aliveAtStart\": " + aliveAtStart +
                ", \"aliveMin\": " + aliveMin +
                ", \"aliveAtEnd\": " + Alive(match) +
                ", \"humanAliveAtEnd\": " +
                (match.Human != null && match.Human.Alive
                    ? "true" : "false") +
                ", \"phaseAtEnd\": \"" + (match.Match != null
                    ? match.Match.Phase.ToString() : "null") +
                "\", \"note\": \"ForceFight facing lines, real sight, " +
                "aim, rays, damage and death; bots die and the fight " +
                "thins, worst frame kept, not a stable-fps claim\"}";
            string written = ProbeArgs5.WriteReport(_root,
                "fight-perf5.json",
                ReportJson("Dockyard 5v5 forced-fight sample", extra,
                    BudgetsJson(match, true, aiMs, aiTicks, decisions,
                        paths), vSync, cap));
            // Gate on shots inside the sampling window, not just
            // since staging: a round finished in warmup would leave
            // the frame sample measuring the buy phase (review find).
            bool fought = match.Ai.ShotsFired - shotsAtSampling > 0;
            Application.Quit(written.Length > 0 && _frames.Count > 0 &&
                fought ? ProbeArgs5.ExitPass : ProbeArgs5.ExitFailed);
        }

        private static int Alive(MatchMode match)
        {
            if (match == null || match.Match == null) return 0;
            int alive = 0;
            for (int i = 0; i < match.Match.Players.Count; i++)
                if (match.Match.Players[i].Alive) alive++;
            return alive;
        }

        private static int TotalKills(MatchMode match)
        {
            if (match == null || match.Match == null) return 0;
            int kills = 0;
            for (int i = 0; i < match.Match.Players.Count; i++)
                kills += match.Match.Players[i].Kills;
            return kills;
        }
    }
}
