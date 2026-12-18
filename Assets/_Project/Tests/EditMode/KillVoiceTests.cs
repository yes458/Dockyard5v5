using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The 2026-12-16 rework's point, asserted from the rendered
    /// samples: the six kill voices are six instruments, not one
    /// synthesiser retuned. (The version before ran one recipe plus a
    /// shared pentatonic beat layer on roots inside one octave, and
    /// the player heard it correctly as the same sound.) Features are
    /// measured, never read from the Spec table: zero-crossing rate,
    /// high-pass and low-pass energy shares, time to fall 20 dB and
    /// duration. The cloud mirror (Tools/kill_audio_check.py, which
    /// parses the Spec table out of KillAudio.cs) measured spectral
    /// centroids of 101..1472 Hz and a smallest pairwise feature
    /// distance of 0.88 in the scaling below; the floor here is 0.55,
    /// so a retune that walks two weapons back together fails a test
    /// before it reaches a player's ear. Beat counts stay
    /// KillBeatTests' job; this file only proves the voices differ
    /// and stay inside their stated peaks.
    /// </summary>
    public sealed class KillVoiceTests
    {
        private struct Features
        {
            public float ZeroCrossingHz;
            public float HighShare;
            public float LowShare;
            public float MidShare;
            public float Decay20Db;
            public float Seconds;
        }

        private static Features Measure(float[] x)
        {
            float rms = KillSynth.Rms(x);
            int crossings = 0;
            double high = 0.0;
            for (int i = 1; i < x.Length; i++)
            {
                if (x[i - 1] * x[i] < 0f)
                    crossings++;
                double edge = x[i] - x[i - 1];
                high += edge * edge;
            }
            Features f;
            f.ZeroCrossingHz = crossings * (float)KillSynth.SampleRate /
                (2f * (x.Length - 1));
            f.HighShare = Mathf.Sqrt((float)(high / (x.Length - 1))) / rms;
            f.LowShare = MovingAverageRms(x, 64) / rms;
            f.MidShare = MovingAverageRms(x, 8) / rms;
            f.Seconds = x.Length / (float)KillSynth.SampleRate;
            int frame = KillSynth.SampleRate / 100;
            int frames = x.Length / frame;
            float[] frameRms = new float[frames];
            float loudest = 0f;
            for (int i = 0; i < frames; i++)
            {
                double sum = 0.0;
                for (int j = i * frame; j < (i + 1) * frame; j++)
                    sum += (double)x[j] * x[j];
                frameRms[i] = Mathf.Sqrt((float)(sum / frame));
                loudest = Mathf.Max(loudest, frameRms[i]);
            }
            f.Decay20Db = f.Seconds;
            for (int i = 0; i < frames; i++)
                if (frameRms[i] < loudest * 0.1f)
                {
                    f.Decay20Db = i * 0.01f;
                    break;
                }
            return f;
        }

        private static float MovingAverageRms(float[] x, int width)
        {
            double sum = 0.0;
            double total = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                sum += x[i];
                if (i >= width)
                    sum -= x[i - width];
                double mean = sum / Mathf.Min(i + 1, width);
                total += mean * mean;
            }
            return Mathf.Sqrt((float)(total / x.Length));
        }

        private static float Distance(Features a, Features b)
        {
            float[] va = Vector(a);
            float[] vb = Vector(b);
            double sum = 0.0;
            for (int i = 0; i < va.Length; i++)
                sum += (va[i] - vb[i]) * (va[i] - vb[i]);
            return Mathf.Sqrt((float)sum);
        }

        private static float[] Vector(Features f)
        {
            return new[]
            {
                Mathf.Log(Mathf.Max(f.ZeroCrossingHz, 1f) / 100f, 2f),
                f.HighShare * 8f, f.LowShare * 2f, f.MidShare * 2f,
                f.Decay20Db * 3f, f.Seconds * 1.5f
            };
        }

        [Test]
        public void SixVoicesMeasureAsSixInstruments()
        {
            Features[] features = new Features[KillThemes.Count];
            for (int t = 0; t < KillThemes.Count; t++)
                features[t] = Measure(KillSynth.Render((KillTheme)t, false, 1));
            for (int a = 0; a < KillThemes.Count; a++)
            for (int b = a + 1; b < KillThemes.Count; b++)
                Assert.Greater(Distance(features[a], features[b]), 0.55f,
                    (KillTheme)a + " vs " + (KillTheme)b + " feature distance");

            Features vandal = features[(int)KillTheme.Vandal];
            Features phantom = features[(int)KillTheme.Phantom];
            Features op = features[(int)KillTheme.Operator];
            Features ghost = features[(int)KillTheme.Ghost];
            Features sheriff = features[(int)KillTheme.Sheriff];
            Features knife = features[(int)KillTheme.Knife];

            // Each family, in the measurement that names it.
            Assert.Greater(knife.ZeroCrossingHz, sheriff.ZeroCrossingHz * 2.5f,
                "the blade lives in the highs");
            Assert.Less(phantom.LowShare, 0.15f, "crystal carries no sub");
            Assert.Greater(phantom.Decay20Db, 0.42f, "crystal rings longest of the light guns");
            Assert.Greater(op.LowShare, 0.75f, "the pulse is mostly sub");
            Assert.Greater(op.Seconds, sheriff.Seconds, "the pulse is the longest clip");
            Assert.Less(ghost.Decay20Db, 0.22f, "the puff is over at once");
            Assert.Less(ghost.Seconds, 0.4f, "the puff is the shortest clip");
            Assert.Less(vandal.ZeroCrossingHz, ghost.ZeroCrossingHz,
                "FM metal sits below the puff");
            Assert.Greater(sheriff.Decay20Db, vandal.Decay20Db,
                "the bell outrings the clank");
        }

        [Test]
        public void RegistersAndLaddersAreNotShared()
        {
            float lowest = float.MaxValue;
            float highest = 0f;
            for (int t = 0; t < KillThemes.Count; t++)
            {
                lowest = Mathf.Min(lowest, KillSynth.MelodyRoot((KillTheme)t));
                highest = Mathf.Max(highest, KillSynth.MelodyRoot((KillTheme)t));
            }
            Assert.Greater(highest / lowest, 4f,
                "roots spread over more than two octaves, not one register");
            // No two ladders identical: compare the interval pattern,
            // which is what a chain actually sings.
            for (int a = 0; a < KillThemes.Count; a++)
            for (int b = a + 1; b < KillThemes.Count; b++)
            {
                bool same = true;
                for (int level = 2; level <= 4; level++)
                    if (Mathf.Abs(KillSynth.MelodyFrequency((KillTheme)a, level) /
                            KillSynth.MelodyRoot((KillTheme)a) -
                            KillSynth.MelodyFrequency((KillTheme)b, level) /
                            KillSynth.MelodyRoot((KillTheme)b)) > 0.01f)
                        same = false;
                Assert.IsFalse(same, (KillTheme)a + " and " + (KillTheme)b +
                    " climb different ladders");
            }
        }

        [Test]
        public void EveryClipInsideItsStatedPeak()
        {
            for (int t = 0; t < KillThemes.Count; t++)
            for (int level = 1; level <= KillStreakLogic.MaxLevel; level++)
            for (int variant = 0; variant < 2; variant++)
            {
                float[] x = KillSynth.Render((KillTheme)t, variant == 1, level);
                Assert.LessOrEqual(KillSynth.Peak(x), 0.7701f,
                    (KillTheme)t + " level " + level + " never clips");
                Assert.AreEqual(KillSynth.TargetPeak((KillTheme)t, variant == 1, level),
                    KillSynth.Peak(x), 0.001f, "stated peak, not an accident");
            }
        }
    }
}
