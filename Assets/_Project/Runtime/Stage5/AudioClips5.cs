using System;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// The stage-5D clips the game did not have yet, all synthesised
    /// here in the same way EffectsPool and SpikeAudio already work:
    /// seeded filtered noise and plain tones, rendered once at startup
    /// (preloaded - a footstep never waits on an oscillator), no
    /// sampled, third-party or copied audio anywhere. Existing clips
    /// stay with their owners (own guns, kills, knife, device); this
    /// file only adds: footsteps per surface, the far layer of every
    /// gun, dry click, armour hit, remote reload, UI click / buy /
    /// refuse, round cues, and the port bed (wind, distant machinery,
    /// a gull). Short mono 22.05 kHz except the loops; the whole set
    /// is well under a megabyte of samples.
    /// </summary>
    public sealed class AudioClips5
    {
        private const int Rate = 22050;

        /// <summary>[surface * 2 + foot], two feet so a run is not a
        /// metronome. Landing reuses the step heavier and lower, as the
        /// player's own steps always did.</summary>
        public readonly AudioClip[] Footsteps;
        /// <summary>Indexed by WeaponSound: the dull body a shot keeps
        /// after distance has taken the crack off it.</summary>
        public readonly AudioClip[] FarShots;
        public readonly AudioClip DryClick, ArmorHit, RemoteReload;
        public readonly AudioClip UiClick, UiBuy, UiRefuse;
        public readonly AudioClip RoundStart, RoundWin, RoundLose;
        public readonly AudioClip Wind, Machinery, Gull;

        public AudioClips5()
        {
            Footsteps = new AudioClip[6 * 2];
            for (int s = 0; s < 6; s++)
                for (int foot = 0; foot < 2; foot++)
                    Footsteps[s * 2 + foot] = MakeFootstep(
                        (SurfaceType)s, foot);

            FarShots = new AudioClip[6];
            // Same families as EffectsPool's near clips, low-passed hard
            // and stretched: suppressed guns nearly vanish, the sniper
            // still rolls. The knife has no far layer worth hearing, so
            // its slot is a very quiet whoosh body rather than a null
            // every caller must remember to check.
            FarShots[(int)WeaponSound.Rifle] =
                MakeFarShot("FarRifle", 41001, 0.35f, 70f, 0.05f, 0.8f);
            FarShots[(int)WeaponSound.SuppressedRifle] =
                MakeFarShot("FarSuppressedRifle", 41002, 0.20f, 110f, 0.04f, 0.35f);
            FarShots[(int)WeaponSound.Revolver] =
                MakeFarShot("FarRevolver", 41003, 0.45f, 58f, 0.045f, 0.9f);
            FarShots[(int)WeaponSound.SuppressedPistol] =
                MakeFarShot("FarSuppressedPistol", 41004, 0.16f, 130f, 0.04f, 0.3f);
            FarShots[(int)WeaponSound.Sniper] =
                MakeFarShot("FarSniper", 41005, 0.70f, 45f, 0.035f, 1f);
            FarShots[(int)WeaponSound.Knife] =
                MakeFarShot("FarKnife", 41006, 0.14f, 200f, 0.03f, 0.12f);

            // Empty trigger: a dry mechanical tick, no tone in it.
            DryClick = Make("DryClick", 0.05f, Noise(42001, 0.5f, 160f, 0.7f));
            // Armour hit: brighter and more metallic than the body
            // hitmarker (1500 Hz) and below the headshot (2200 Hz), with
            // an inharmonic partial so it reads as plate, not flesh.
            ArmorHit = Make("ArmorHit", 0.09f, t =>
                (Mathf.Sin(2f * Mathf.PI * 1850f * t) +
                 0.6f * Mathf.Sin(2f * Mathf.PI * 2760f * t) +
                 0.3f * Mathf.Sin(2f * Mathf.PI * 4310f * t)) *
                0.28f * Mathf.Exp(-t * 55f) * Mathf.Min(1f, t * 600f));
            // Somebody else's reload: two dull clunks, no crack.
            RemoteReload = Make("RemoteReload", 0.34f, t =>
            {
                float a = Clunk(t, 0f, 210f);
                float b = Clunk(t, 0.19f, 160f);
                return (a + b) * 0.7f;
            });

            UiClick = Make("UiClick", 0.06f, t =>
                Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.25f *
                Mathf.Exp(-t * 70f) * Mathf.Min(1f, t * 800f));
            UiBuy = MakeNotes("UiBuy", new[] { 660f, 990f }, 0.07f, 0.30f);
            UiRefuse = Make("UiRefuse", 0.16f, t =>
                (Mathf.Sin(2f * Mathf.PI * 165f * t) +
                 0.4f * Mathf.Sin(2f * Mathf.PI * 172f * t)) * 0.30f *
                Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.16f)));

            // Short original cues, plain intervals, nothing quoted.
            RoundStart = MakeNotes("RoundStart5",
                new[] { 392f, 587f }, 0.11f, 0.32f);
            RoundWin = MakeNotes("RoundWin5",
                new[] { 523f, 659f, 784f }, 0.12f, 0.32f);
            RoundLose = MakeNotes("RoundLose5",
                new[] { 392f, 330f, 262f }, 0.14f, 0.32f);

            Wind = MakeWind();
            Machinery = MakeMachinery();
            Gull = MakeGull();
        }

        public AudioClip Footstep(SurfaceType surface, int foot)
        {
            int s = Mathf.Clamp((int)surface, 0, 5);
            return Footsteps[s * 2 + (foot & 1)];
        }

        // ---- synthesis ---------------------------------------------------

        private static AudioClip Make(string name, float seconds,
            Func<float, float> sample)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds * Rate));
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
                data[i] = Mathf.Clamp(sample(i / (float)Rate), -1f, 1f);
            AudioClip clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static Func<float, float> Noise(int seed, float filter,
            float decay, float level)
        {
            System.Random rng = new System.Random(seed);
            float low = 0f;
            return t =>
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (white - low) * filter;
                return low * level * Mathf.Exp(-t * decay) *
                       Mathf.Min(1f, t * 900f);
            };
        }

        private static float Clunk(float t, float at, float hz)
        {
            float x = t - at;
            if (x < 0f) return 0f;
            return Mathf.Sin(2f * Mathf.PI * hz * x) * Mathf.Exp(-x * 45f) *
                   Mathf.Min(1f, x * 500f);
        }

        private static AudioClip MakeNotes(string name, float[] notes,
            float noteSeconds, float level)
        {
            float total = noteSeconds * notes.Length + 0.18f;
            return Make(name, total, t =>
            {
                float v = 0f;
                for (int i = 0; i < notes.Length; i++)
                {
                    float x = t - i * noteSeconds;
                    if (x < 0f) continue;
                    v += (Mathf.Sin(2f * Mathf.PI * notes[i] * x) +
                          0.25f * Mathf.Sin(4f * Mathf.PI * notes[i] * x)) *
                         Mathf.Exp(-x * 9f) * Mathf.Min(1f, x * 250f);
                }
                return v * level;
            });
        }

        /// <summary>One shoe on one surface. The recipe differs where
        /// ears actually tell surfaces apart: metal and container ring,
        /// wood knocks, glass ticks bright, ground is all scuff,
        /// concrete is the plain thud the game already had.</summary>
        private static AudioClip MakeFootstep(SurfaceType surface, int foot)
        {
            int seed = 43000 + (int)surface * 131 + foot * 17;
            System.Random rng = new System.Random(seed);
            float low = 0f;
            float thumpHz, filter, scuffLevel, thumpLevel;
            float ringHz = 0f, ringLevel = 0f, ringDecay = 60f;
            switch (surface)
            {
                case SurfaceType.Metal:
                    thumpHz = 92f; filter = 0.20f; scuffLevel = 0.5f;
                    thumpLevel = 0.35f; ringHz = 620f; ringLevel = 0.22f;
                    ringDecay = 35f; break;
                case SurfaceType.Container:
                    thumpHz = 66f; filter = 0.12f; scuffLevel = 0.55f;
                    thumpLevel = 0.5f; ringHz = 240f; ringLevel = 0.28f;
                    ringDecay = 22f; break;
                case SurfaceType.Wood:
                    thumpHz = 130f; filter = 0.16f; scuffLevel = 0.45f;
                    thumpLevel = 0.55f; ringHz = 340f; ringLevel = 0.15f;
                    ringDecay = 70f; break;
                case SurfaceType.Glass:
                    thumpHz = 80f; filter = 0.45f; scuffLevel = 0.4f;
                    thumpLevel = 0.25f; ringHz = 2400f; ringLevel = 0.12f;
                    ringDecay = 90f; break;
                case SurfaceType.Ground:
                    thumpHz = 58f; filter = 0.05f; scuffLevel = 0.8f;
                    thumpLevel = 0.35f; break;
                default: // Concrete
                    thumpHz = 72f; filter = 0.08f; scuffLevel = 0.7f;
                    thumpLevel = 0.45f; break;
            }
            if (foot == 1) { thumpHz *= 0.9f; ringHz *= 0.94f; }
            return Make("Step" + surface + foot, 0.16f, t =>
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (white - low) * filter;
                float attack = Mathf.Clamp01(t / 0.004f);
                float v = low * scuffLevel * Mathf.Exp(-t * 50f) +
                    Mathf.Sin(2f * Mathf.PI * thumpHz * t) * thumpLevel *
                        Mathf.Exp(-t * 36f);
                if (ringHz > 0f)
                    v += Mathf.Sin(2f * Mathf.PI * ringHz * t) * ringLevel *
                         Mathf.Exp(-t * ringDecay);
                return v * attack;
            });
        }

        private static AudioClip MakeFarShot(string name, int seed,
            float seconds, float thumpHz, float filter, float level)
        {
            System.Random rng = new System.Random(seed);
            float low = 0f;
            return Make(name, seconds, t =>
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (white - low) * filter;
                // Soft attack: distance already ate the transient.
                float attack = Mathf.Clamp01(t / 0.012f);
                return (low * 2.2f * Mathf.Exp(-t * 10f) +
                        Mathf.Sin(2f * Mathf.PI * thumpHz * t) * 0.55f *
                            Mathf.Exp(-t * 8f)) * level * attack;
            });
        }

        /// <summary>Loopable beds: the tail is crossfaded into the head
        /// so the seam is not a click every few seconds.</summary>
        private static AudioClip MakeLoop(string name, float seconds,
            Func<float, float> sample)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds * Rate));
            int fade = Rate / 2;
            float[] data = new float[n + fade];
            for (int i = 0; i < data.Length; i++)
                data[i] = Mathf.Clamp(sample(i / (float)Rate), -1f, 1f);
            float[] loop = new float[n];
            Array.Copy(data, loop, n);
            for (int i = 0; i < fade && i < n; i++)
            {
                float k = i / (float)fade;
                loop[i] = loop[i] * k + data[n + i] * (1f - k);
            }
            AudioClip clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(loop, 0);
            return clip;
        }

        private static AudioClip MakeWind()
        {
            System.Random rng = new System.Random(44001);
            float low = 0f;
            return MakeLoop("PortWind", 6f, t =>
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (white - low) * 0.012f;
                float gust = 0.65f + 0.35f *
                    Mathf.Sin(2f * Mathf.PI * 0.11f * t + 1.3f) *
                    Mathf.Sin(2f * Mathf.PI * 0.043f * t);
                return low * 2.6f * gust;
            });
        }

        private static AudioClip MakeMachinery()
        {
            System.Random rng = new System.Random(44002);
            float low = 0f;
            // A distant crane hum: low partials that swell and settle,
            // no rhythm a footstep could hide inside.
            return MakeLoop("PortMachinery", 8f, t =>
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low += (white - low) * 0.004f;
                float swell = 0.55f + 0.45f *
                    Mathf.Sin(2f * Mathf.PI * 0.07f * t);
                return (Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.5f +
                        Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.18f +
                        low * 1.4f) * swell;
            });
        }

        private static AudioClip MakeGull()
        {
            // Two short falling cries, plain sine with a rough edge.
            return Make("PortGull", 0.7f, t =>
            {
                float v = 0f;
                for (int i = 0; i < 2; i++)
                {
                    float x = t - i * 0.30f;
                    if (x < 0f || x > 0.22f) continue;
                    float hz = Mathf.Lerp(2350f, 1650f, x / 0.22f);
                    float env = Mathf.Sin(Mathf.PI * x / 0.22f);
                    v += (Mathf.Sin(2f * Mathf.PI * hz * x) +
                          0.35f * Mathf.Sin(2f * Mathf.PI * hz * 2.02f * x)) *
                         env * (0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 55f * x));
                }
                return v * 0.5f;
            });
        }
    }
}
