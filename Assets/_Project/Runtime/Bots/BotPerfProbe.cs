using System;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;

namespace FpsTraining
{
    /// <summary>
    /// The fifty-bot performance probe, for a real rendered build:
    ///
    ///   FpsTrainingStage4.exe -botPerf
    ///   FpsTrainingStage4.exe -botPerf -botPerfSeconds 20 -botPerfBots 50
    ///
    /// It enters the bot range with the pool full of strafing, firing
    /// Hard bots (invulnerable, and the player effectively so, so the
    /// fight never thins out), warms up, samples every rendered frame,
    /// and writes bot-perf.json beside the history file before
    /// quitting: average and P99 frame time, GC collections and heap
    /// movement over the window, resolution, quality level and VSync.
    /// Batchmode numbers would not be rendering numbers, so this only
    /// runs in the player; the EditMode logic timing is separate and
    /// labelled as logic.
    ///
    /// GC honesty: a release Mono player exposes collections and heap
    /// size, not a true per-frame allocated-bytes counter, so the
    /// report carries both of those and the profiler's mono size when
    /// it answers, and says which is which.
    /// </summary>
    public sealed class BotPerfProbe : MonoBehaviour
    {
        private ModeManager _modes;
        private GameSettings _settings;
        private float _warmup;
        private float _sample;
        private float _elapsed;
        private float[] _frames;
        private int _frameCount;
        private long _heapAtStart;
        private long _queriesAtStart;
        private long _saturationsAtStart;
        private long _overflowAtStart;
        private long _failuresAtStart;
        private long _ticksAtStart;
        private long _monoAtStart;
        private int _collectionsAtStart;
        private bool _sampling;
        private bool _done;
        private int _bots;
        public string SandboxRoot;

        public static bool Requested
        {
            get
            {
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length; i++)
                    if (args[i] == "-botPerf")
                        return true;
                return false;
            }
        }

        public static float CommandLineFloat(string flag, float fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                float value;
                if (args[i] == flag &&
                    float.TryParse(args[i + 1],
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out value))
                    return value;
            }
            return fallback;
        }

        public void Begin(ModeManager modes, GameSettings settings,
            BotConfig config, int bots)
        {
            _modes = modes;
            _settings = settings;
            _bots = bots;
            _warmup = config != null ? config.PerfWarmupSeconds : 2f;
            _sample = CommandLineFloat("-botPerfSeconds",
                config != null ? config.PerfSampleSeconds : 10f);
            _frames = new float[1 << 15];
            Debug.Log("[BotPerf] " + bots + " bots, warm-up " + _warmup +
                " s, sampling " + _sample + " s.");
        }

        private void Update()
        {
            if (_done || _modes == null)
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
                _queriesAtStart = KinematicMotor.TotalQueries;
                _saturationsAtStart = KinematicMotor.BufferSaturations;
                _overflowAtStart = KinematicMotor.OverflowQueries;
                _failuresAtStart = KinematicMotor.SaturationFailures;
                _ticksAtStart = _modes.Bots != null ? _modes.Bots.TickCount : 0;
                return;
            }
            if (_frameCount < _frames.Length)
                _frames[_frameCount++] = Time.unscaledDeltaTime * 1000f;
            if (_elapsed >= _sample)
                Finish();
        }

        private long MotorTicks()
        {
            return _modes.Bots != null
                ? _modes.Bots.TickCount - _ticksAtStart : 0;
        }

        private void Finish()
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
            string json = string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{{\n  \"bots\": {0},\n  \"scenario\": \"bot range, strafing Hard Vandal, firing, invulnerable\",\n" +
                "  \"sampleSeconds\": {1:0.###},\n  \"frames\": {2},\n" +
                "  \"meanFrameMs\": {3:0.###},\n  \"p99FrameMs\": {4:0.###},\n" +
                "  \"worstFrameMs\": {5:0.###},\n  \"meanFps\": {6:0.#},\n" +
                "  \"gcCollections\": {7},\n  \"gcHeapDeltaBytes\": {8},\n" +
                "  \"profilerMonoDeltaBytes\": {9},\n" +
                "  \"resolution\": \"{10}x{11}\",\n  \"fullScreen\": {12},\n" +
                "  \"qualityLevel\": {13},\n  \"graphicsTier\": {14},\n" +
                "  \"vSyncCount\": {15},\n  \"targetFrameRate\": {16},\n" +
                "  \"activeBots\": {17},\n  \"botShots\": {18},\n" +
                "  \"botHitsOnPlayer\": {19},\n  \"damageToPlayer\": {20},\n" +
                "  \"motorQueries\": {21},\n  \"motorTicks\": {22},\n" +
                "  \"motorQueriesPerTick\": {23:0.##},\n  \"motorBufferSaturations\": {24},\n" +
                "  \"motorOverflowQueries\": {25},\n  \"motorSaturationFailures\": {26},\n" +
                "  \"note\": \"release Mono has no per-frame allocated-bytes counter; collections and heap delta are the real numbers; motor queries count every KinematicMotor including the player, saturations re-query into overflow buffers and only saturationFailures were answered conservatively\"\n}}\n",
                _bots, _sample, _frameCount, mean, p99, worst,
                mean > 0f ? 1000f / mean : 0f, collections,
                GC.GetTotalMemory(false) - _heapAtStart,
                Profiler.GetMonoUsedSizeLong() - _monoAtStart,
                Screen.width, Screen.height,
                Screen.fullScreen ? "true" : "false",
                QualitySettings.GetQualityLevel(),
                _settings != null ? _settings.GraphicsQuality : -1,
                QualitySettings.vSyncCount, Application.targetFrameRate,
                _modes.Bots != null ? _modes.Bots.ActiveCount : -1,
                _modes.Bots != null ? _modes.Bots.Stats.BotShots : -1,
                _modes.Bots != null ? _modes.Bots.Stats.BotHits : -1,
                _modes.Bots != null ? _modes.Bots.Stats.DamageToPlayer : -1,
                KinematicMotor.TotalQueries - _queriesAtStart,
                MotorTicks(),
                MotorTicks() > 0
                    ? (KinematicMotor.TotalQueries - _queriesAtStart) /
                        (double)MotorTicks() : 0.0,
                KinematicMotor.BufferSaturations - _saturationsAtStart,
                KinematicMotor.OverflowQueries - _overflowAtStart,
                KinematicMotor.SaturationFailures - _failuresAtStart);
            string path = Path.Combine(SandboxRoot ?? "", "bot-perf.json");
            try
            {
                File.WriteAllText(path, json);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[BotPerf] Could not write " + path + ": " +
                    exception.Message);
            }
            Debug.Log("[BotPerf] " + json + "[BotPerf] written to " + path);
            Application.Quit();
        }
    }
}
