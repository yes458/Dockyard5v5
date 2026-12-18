using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The kill feedback, proved out of the rendered samples
    /// rather than out of the constants that made them: a blind onset
    /// detector (it is never told the level or the beat times) must find
    /// 1,1,1,1,5 - one beat for levels one to four, five only for the
    /// finisher, the player's 2026-12-16 correction - on every theme
    /// and both variants, and the onsets it finds must sit on the stated
    /// spacing. The detector works on the first difference of the clip -
    /// a simple high-pass - because a struck beat is an edge and the
    /// themes' low thumps are not: a broadband RMS detector counts the
    /// Operator's 65 Hz sub beating against its own body as extra beats
    /// (measured while this was tuned), which says something about the
    /// detector and nothing about what a player hears. Broadband
    /// audibility is asserted separately: every finisher beat's first
    /// 30 ms must stand well clear of the 30 ms gap before it.
    ///
    /// The streak clock is re-asserted here too, because the count is
    /// only honest if the level is: five-second window refreshed per
    /// kill, the deadline itself expired, and the kill after five
    /// starting a new streak at one beat again. The badge timeline is walked
    /// as pure functions: pulses on the beats, the finisher's burst,
    /// sweep and settle inside the HUD's one lifetime.
    /// </summary>
    public sealed class KillBeatTests
    {
        private const float FrameSeconds = 0.006f;

        /// <summary>Blind onset times: 6 ms frames of high-passed RMS, an
        /// onset where a frame stands at least 1.9x over the quietest of
        /// the three frames before it and at least a fifth of the clip's
        /// loudest frame, at least 72 ms after the last one. The clip's
        /// first frame is the kill itself. Thresholds are the detector's,
        /// fixed here; measured beat ratios when this was tuned were 4x
        /// and up, so 1.9 is not a threshold bent to pass.</summary>
        private static List<float> Onsets(float[] samples)
        {
            int frame = Mathf.RoundToInt(KillSynth.SampleRate * FrameSeconds);
            int frames = samples.Length / frame;
            float[] rms = new float[frames];
            float previous = 0f;
            float loudest = 0f;
            for (int f = 0; f < frames; f++)
            {
                double sum = 0.0;
                for (int i = f * frame; i < (f + 1) * frame; i++)
                {
                    float edge = samples[i] - previous;
                    previous = samples[i];
                    sum += (double)edge * edge;
                }
                rms[f] = Mathf.Sqrt((float)(sum / frame));
                loudest = Mathf.Max(loudest, rms[f]);
            }
            List<float> onsets = new List<float> { 0f };
            int last = 0;
            for (int f = 3; f < frames; f++)
            {
                if (f - last < 12)
                    continue;
                float valley = Mathf.Min(rms[f - 3],
                    Mathf.Min(rms[f - 2], rms[f - 1]));
                if (rms[f] >= 1.9f * Mathf.Max(valley, 1e-9f) &&
                    rms[f] >= 0.20f * loudest)
                {
                    onsets.Add(f * FrameSeconds);
                    last = f;
                }
            }
            return onsets;
        }

        private static float WindowRms(float[] samples, float from, float to)
        {
            int a = Mathf.Clamp(Mathf.RoundToInt(from * KillSynth.SampleRate),
                0, samples.Length);
            int b = Mathf.Clamp(Mathf.RoundToInt(to * KillSynth.SampleRate),
                a, samples.Length);
            if (b <= a)
                return 0f;
            double sum = 0.0;
            for (int i = a; i < b; i++)
                sum += (double)samples[i] * samples[i];
            return Mathf.Sqrt((float)(sum / (b - a)));
        }

        [Test]
        public void BlindOnsetsAreOneOneOneOneFiveOnEveryTheme()
        {
            for (int t = 0; t < KillThemes.Count; t++)
            {
                KillTheme theme = (KillTheme)t;
                for (int level = 1; level <= KillStreakLogic.MaxLevel; level++)
                for (int variant = 0; variant < 2; variant++)
                {
                    float[] samples = KillSynth.Render(theme, variant == 1, level);
                    // The detector seeds the kill at zero, so the first
                    // beat's audibility is asserted outright: the quietest
                    // opening in the cloud mirror of the 2026-12-16
                    // six-voice synth was 0.127 RMS (knife finisher,
                    // whose counted beats decay fast on purpose).
                    Assert.Greater(WindowRms(samples, 0f, 0.030f), 0.12f,
                        theme + " level " + level + " first beat audible");
                    List<float> onsets = Onsets(samples);
                    string what = theme + " level " + level +
                        (variant == 1 ? " variant" : "");
                    Assert.AreEqual(KillSynth.BeatCount(level), onsets.Count,
                        what + ": blind onsets at " +
                        string.Join(", ", onsets.ConvertAll(
                            o => o.ToString("0.000")).ToArray()));
                    for (int beat = 0; beat < KillSynth.BeatCount(level); beat++)
                        Assert.AreEqual(KillSynth.BeatTimeSeconds(level, beat),
                            onsets[beat], 0.012f,
                            what + " beat " + (beat + 1) + " on the spacing");
                }
            }
        }

        [Test]
        public void FinisherBeatsStandClearOfTheGapBeforeThem()
        {
            // Broadband, no high-pass to hide behind: the 30 ms after a
            // finisher beat against the 30 ms before it. The weakest
            // case in the cloud mirror of the six-voice synth was the
            // Phantom's second beat over its own crystal ring, about
            // 2.75x; the rest were 3x and up.
            // Levels one to four have no second beat to clear a gap for,
            // which the blind test above is the one to prove.
            for (int t = 0; t < KillThemes.Count; t++)
            {
                KillTheme theme = (KillTheme)t;
                int level = KillStreakLogic.MaxLevel;
                for (int variant = 0; variant < 2; variant++)
                {
                    float[] samples = KillSynth.Render(theme, variant == 1, level);
                    for (int beat = 1; beat < KillSynth.BeatCount(level); beat++)
                    {
                        float at = KillSynth.BeatTimeSeconds(level, beat);
                        float gap = WindowRms(samples, at - 0.030f, at);
                        float struck = WindowRms(samples, at, at + 0.030f);
                        Assert.Greater(struck, gap * 1.45f,
                            theme + " level " + level + " beat " + (beat + 1) +
                            ": struck " + struck + " over gap " + gap);
                    }
                }
            }
        }

        [Test]
        public void CountFitsTheClipAndNeverOutstaysIt()
        {
            Assert.AreEqual(0.115f, KillSynth.BeatSpacingSeconds, 0.0001f);
            for (int t = 0; t < KillThemes.Count; t++)
            {
                KillTheme theme = (KillTheme)t;
                for (int level = 1; level <= KillStreakLogic.MaxLevel; level++)
                {
                    Assert.AreEqual(level >= KillStreakLogic.MaxLevel ? 5 : 1,
                        KillSynth.BeatCount(level));
                    float last = KillSynth.BeatTimeSeconds(level,
                        KillSynth.BeatCount(level) - 1);
                    Assert.AreEqual((KillSynth.BeatCount(level) - 1) * 0.115f,
                        last, 0.0001f);
                    // A beat index a single-beat level does not have clamps
                    // to the kill, so a capture or a badge asking for the
                    // level's last beat can never be sent into a count
                    // that is not playing.
                    if (level < KillStreakLogic.MaxLevel)
                        Assert.AreEqual(0f,
                            KillSynth.BeatTimeSeconds(level, level - 1));
                    float duration = KillSynth.DurationSeconds(theme, level);
                    if (KillSynth.BeatCount(level) > 1)
                        Assert.GreaterOrEqual(duration - last,
                            KillSynth.BeatTailSeconds - 0.0001f,
                            theme + " level " + level + " tail after the count");
                    // The count is over inside the badge's life and no clip
                    // runs past the Operator's 1.12 s; the next kill ducks
                    // the tail either way.
                    Assert.Less(last, KillBadgeLogic.Seconds);
                    Assert.LessOrEqual(duration, 1.121f, theme + " level " + level);
                    if (level > 1)
                        Assert.Greater(duration,
                            KillSynth.DurationSeconds(theme, level - 1));
                }
            }
            // Junk levels clamp instead of counting to nine, and the
            // whole table in one line, so nobody has to derive it.
            Assert.AreEqual(1, KillSynth.BeatCount(0));
            Assert.AreEqual(5, KillSynth.BeatCount(9));
            int[] expected = { 1, 1, 1, 1, 5 };
            for (int level = 1; level <= 5; level++)
                Assert.AreEqual(expected[level - 1], KillSynth.BeatCount(level));
        }

        [Test]
        public void StreakClockStillDecidesTheCount()
        {
            KillStreakState state = default(KillStreakState);
            Assert.AreEqual(1, KillStreakLogic.RegisterKill(ref state, 10.0));
            Assert.AreEqual(2, KillStreakLogic.RegisterKill(ref state, 14.5));
            // Exactly at the refreshed deadline the window is already shut.
            Assert.AreEqual(1, KillStreakLogic.RegisterKill(ref state, 19.5));
            for (int level = 2; level <= 5; level++)
                Assert.AreEqual(level,
                    KillStreakLogic.RegisterKill(ref state, 20.0 + level * 0.5));
            // The kill after five, well inside the window, is a new
            // streak: level one, one beat, not a sixth anything.
            Assert.AreEqual(1, KillStreakLogic.RegisterKill(ref state, 23.0));
            Assert.AreEqual(2, KillStreakLogic.RegisterKill(ref state, 23.5));
            KillStreakLogic.ApplyBoundary(ref state, KillStreakBoundary.Death);
            Assert.AreEqual(1, KillStreakLogic.RegisterKill(ref state, 24.0));
        }

        [Test]
        public void BadgePulsesLandOnTheBeats()
        {
            // One pulse per beat actually struck: levels one to four
            // pulse once, the finisher five times. The badge's draw loop
            // must iterate KillSynth.BeatCount(level), not the level.
            for (int level = 1; level <= KillStreakLogic.MaxLevel; level++)
            for (int beat = 0; beat < KillSynth.BeatCount(level); beat++)
            {
                float at = KillSynth.BeatTimeSeconds(level, beat);
                Assert.AreEqual(-1f,
                    KillBadgeLogic.PulseProgressAt(at - 0.001f, beat),
                    "no pulse before beat " + (beat + 1));
                Assert.Greater(KillBadgeLogic.PulseAlphaAt(at + 0.01f, beat, level),
                    0.2f, "pulse lit on beat " + (beat + 1));
                Assert.Greater(KillBadgeLogic.PulseRadiusAt(at + 0.20f, beat, level),
                    KillBadgeLogic.PulseRadiusAt(at + 0.02f, beat, level),
                    "pulse expands");
                Assert.AreEqual(0f,
                    KillBadgeLogic.PulseAlphaAt(at + KillBadgeLogic.PulseSeconds,
                        beat, level), 0.0001f, "pulse dies");
            }
            // Five's last ring is the widest thing the badge draws, and
            // still a banner ellipse under the reticle, not a hoop over it.
            float fifth = KillBadgeLogic.PulseRadiusAt(
                KillBadgeLogic.FinisherBurstSeconds + 0.29f, 4, 5);
            Assert.Greater(fifth, KillBadgeLogic.PulseRadiusAt(0.29f, 0, 4));
            Assert.LessOrEqual(fifth, 128f);
        }

        [Test]
        public void FinisherCeremonyRunsInsideTheBadgeLife()
        {
            // Shards: in from wide, caught on the halo, drawn back at the end.
            Assert.AreEqual(168f, KillBadgeLogic.ShardRadiusAt(0f), 0.01f);
            Assert.Less(KillBadgeLogic.ShardRadiusAt(0.20f), 84f);
            Assert.AreEqual(84f, KillBadgeLogic.ShardRadiusAt(0.50f), 0.01f);
            Assert.Less(KillBadgeLogic.ShardRadiusAt(KillBadgeLogic.Seconds), 84f);
            // Halo: five only, turning the whole time.
            Assert.AreEqual(0f, KillBadgeLogic.HaloAlphaAt(0.5f, 4));
            Assert.Greater(KillBadgeLogic.HaloAlphaAt(0.5f, 5), 0.9f);
            Assert.Greater(KillBadgeLogic.HaloAngleAt(0.8f),
                KillBadgeLogic.HaloAngleAt(0.3f));
            Assert.AreEqual(0f,
                KillBadgeLogic.HaloAlphaAt(KillBadgeLogic.Seconds, 5));
            // Burst and core flash fire on the fifth beat, not before.
            Assert.AreEqual(4f * KillSynth.BeatSpacingSeconds,
                KillBadgeLogic.FinisherBurstSeconds, 0.0001f);
            Assert.AreEqual(-1f, KillBadgeLogic.BurstProgressAt(0.45f));
            Assert.GreaterOrEqual(KillBadgeLogic.BurstProgressAt(0.46f), 0f);
            Assert.AreEqual(0f, KillBadgeLogic.CoreFlashAt(0.45f));
            Assert.Greater(KillBadgeLogic.CoreFlashAt(0.47f), 0.8f);
            Assert.AreEqual(-1f,
                KillBadgeLogic.BurstProgressAt(KillBadgeLogic.Seconds));
            // The shine crosses once, after the burst, and is gone.
            Assert.AreEqual(2f, KillBadgeLogic.SweepAt(0.40f));
            Assert.AreEqual(0f, KillBadgeLogic.SweepAt(
                KillBadgeLogic.SweepStartSeconds +
                KillBadgeLogic.SweepSeconds * 0.5f), 0.01f);
            Assert.AreEqual(2f, KillBadgeLogic.SweepAt(0.90f));
        }
    }
}
