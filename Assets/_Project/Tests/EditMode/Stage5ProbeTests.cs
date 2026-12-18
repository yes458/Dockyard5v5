using System.Collections.Generic;
using FpsTraining.Stage5;
using NUnit.Framework;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The part of the stage-5 probes EditMode can honestly judge: the
    /// frame-time maths, the memory-growth verdict and the watchdog.
    /// Nothing here proves a frame rate, a leak-free match or a fair
    /// minimap in the scene - Benchmark5, Smoke5 and FairnessProbes5 in
    /// a real window own those, and these tests exist so their reports
    /// cannot be wrong in the arithmetic.
    /// </summary>
    public sealed class Stage5ProbeTests
    {
        private static List<float> Frames(float ms, int count)
        {
            List<float> frames = new List<float>();
            for (int i = 0; i < count; i++) frames.Add(ms);
            return frames;
        }

        [Test]
        public void EmptyFramesReportZeroNotAConfidentRate()
        {
            FrameStats5 stats = FrameStats5.From(new List<float>());
            Assert.AreEqual(0, stats.Frames);
            Assert.AreEqual(0f, stats.AverageFps);
            Assert.AreEqual(0, FrameStats5.From(null).Frames);
        }

        [Test]
        public void AverageFpsComesFromMeanFrameTime()
        {
            // 99 frames at 10 ms and one 1010 ms spike: mean 20 ms, so
            // 50 fps. The mean of per-frame fps would say about 99 and
            // hide the spike entirely.
            List<float> frames = Frames(10f, 99);
            frames.Add(1010f);
            FrameStats5 stats = FrameStats5.From(frames);
            Assert.AreEqual(100, stats.Frames);
            Assert.AreEqual(20f, stats.MeanMs, 0.01f);
            Assert.AreEqual(50f, stats.AverageFps, 0.1f);
            Assert.AreEqual(1010f, stats.WorstMs, 0.01f,
                "the worst frame is kept, never trimmed");
            Assert.AreEqual(10f, stats.P50Ms, 0.01f);
        }

        [Test]
        public void OnePercentLowIsTheSlowestFramesMean()
        {
            // 1000 frames: 990 at 5 ms, 9 at 20 ms, 1 at 100 ms.
            // Slowest 1% = 10 frames, mean (9*20 + 100) / 10 = 28 ms.
            // Slowest 0.1% = 1 frame, 100 ms.
            List<float> frames = Frames(5f, 990);
            frames.AddRange(Frames(20f, 9));
            frames.Add(100f);
            FrameStats5 stats = FrameStats5.From(frames);
            Assert.AreEqual(28f, stats.OnePercentLowMs, 0.01f);
            Assert.AreEqual(1000f / 28f, stats.OnePercentLowFps, 0.1f);
            Assert.AreEqual(100f, stats.PointOnePercentLowMs, 0.01f);
            Assert.AreEqual(10f, stats.PointOnePercentLowFps, 0.01f);
            Assert.AreEqual(5f, stats.P99Ms, 0.01f,
                "nearest-rank p99 of 1000 is frame 990, still a 5 ms " +
                "frame - exactly why the slowest-1% mean is reported " +
                "beside it");
            Assert.Less(stats.OnePercentLowFps, stats.AverageFps);
        }

        [Test]
        public void SmallSamplesStillJudgeTheirSlowestFrame()
        {
            // Fewer than 100 frames: the slowest 1% is at least one
            // frame, never an empty set dividing by zero.
            FrameStats5 stats = FrameStats5.From(
                new List<float> { 5f, 5f, 50f });
            Assert.AreEqual(50f, stats.OnePercentLowMs, 0.01f);
            Assert.AreEqual(50f, stats.PointOnePercentLowMs, 0.01f);
        }

        [Test]
        public void PercentilesAreFramesThatHappened()
        {
            float[] sorted = { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f };
            Assert.AreEqual(5f, FrameStats5.Percentile(sorted, 0.5f));
            Assert.AreEqual(10f, FrameStats5.Percentile(sorted, 0.99f));
            Assert.AreEqual(1f, FrameStats5.Percentile(sorted, 0f));
            Assert.AreEqual(0f, FrameStats5.Percentile(new float[0], 0.5f));
        }

        [Test]
        public void HistogramBucketsEveryFrameOnce()
        {
            List<float> frames = new List<float>
                { 2f, 5f, 7f, 10f, 15f, 20f, 40f, 80f, 80f };
            FrameStats5 stats = FrameStats5.From(frames);
            Assert.AreEqual(FrameStats5.HistogramEdgesMs.Length + 1,
                stats.Histogram.Length);
            int total = 0;
            for (int i = 0; i < stats.Histogram.Length; i++)
                total += stats.Histogram[i];
            Assert.AreEqual(frames.Count, total);
            Assert.AreEqual(1, stats.Histogram[0], "under 4 ms");
            Assert.AreEqual(2, stats.Histogram[stats.Histogram.Length - 1],
                "50 ms and over keeps both spikes");
            // An edge value belongs to the slower bucket.
            FrameStats5 edge = FrameStats5.From(new List<float> { 4f });
            Assert.AreEqual(0, edge.Histogram[0]);
            Assert.AreEqual(1, edge.Histogram[1]);
        }

        [Test]
        public void MemoryGrowthSkipsTheColdFirstCycle()
        {
            // Cycle one builds the map and pools; flat after that is not
            // a leak, and the baseline must not be the cold start.
            List<long> heap = new List<long>
                { 50, 200, 202, 201, 203, 202, 204, 203, 202, 205 };
            MemoryGrowth5.Verdict verdict =
                MemoryGrowth5.Judge(heap, 32, 1);
            Assert.IsTrue(verdict.Pass, verdict.Reason);
            Assert.AreEqual(1, verdict.BaselineIndex);
            Assert.AreEqual(5, verdict.GrowthBytes);
        }

        [Test]
        public void MemoryGrowthCatchesSteadyRetention()
        {
            List<long> heap = new List<long>();
            for (int i = 0; i < 10; i++) heap.Add(200 + i * 20);
            MemoryGrowth5.Verdict verdict =
                MemoryGrowth5.Judge(heap, 32, 1);
            Assert.IsFalse(verdict.Pass);
            Assert.AreEqual(160, verdict.GrowthBytes);
            Assert.AreEqual(380, verdict.PeakBytes);
        }

        [Test]
        public void MemoryPeakInsideACycleIsNotRetention()
        {
            List<long> heap = new List<long> { 50, 200, 900, 205 };
            MemoryGrowth5.Verdict verdict =
                MemoryGrowth5.Judge(heap, 32, 1);
            Assert.IsTrue(verdict.Pass, verdict.Reason);
            Assert.AreEqual(900, verdict.PeakBytes,
                "the peak is reported even though it is not judged");
        }

        [Test]
        public void MemoryGrowthRefusesToJudgeNothing()
        {
            Assert.IsFalse(MemoryGrowth5.Judge(new List<long>(), 32, 1).Pass);
            Assert.IsFalse(MemoryGrowth5.Judge(null, 32, 1).Pass);
            Assert.IsFalse(MemoryGrowth5.Judge(
                new List<long> { 50, 200 }, 32, 1).Pass,
                "one sample after warmup cannot show growth");
        }

        [Test]
        public void WatchdogExpiresOnlyWithoutProgress()
        {
            Watchdog5 watchdog = new Watchdog5(60f);
            Assert.IsFalse(watchdog.Expired(1000f), "unarmed");
            watchdog.Arm(100f, "match 0");
            Assert.IsTrue(watchdog.Armed);
            Assert.IsFalse(watchdog.Expired(159f));
            Assert.IsTrue(watchdog.Expired(161f));
            watchdog.Beat(150f);
            Assert.IsFalse(watchdog.Expired(161f),
                "progress earns a fresh window");
            Assert.AreEqual(11f, watchdog.Elapsed(161f), 0.01f);
            watchdog.Disarm();
            Assert.IsFalse(watchdog.Expired(10000f));
        }
    }
}
