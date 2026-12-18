using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The six kill sounds, synthesised here - no sample of anything,
    /// from any game or anywhere else, and nothing extracted,
    /// transcribed or imitated from a reference video.
    ///
    /// Reworked 2026-12-16 after the player said every gun's kill
    /// sound had come to sound the same. He was right, and the code
    /// said why (the theme index itself was correct all the way from
    /// WeaponController through EffectsPool): all six ran one recipe -
    /// filtered-noise transient, falling sub thump, a partial body, an
    /// octave-and-fifth tail - and then a shared Beats layer struck
    /// the same pentatonic ladder (0,4,7,9,12) with the same decays
    /// and gains on roots inside one octave (294..587 Hz) at a gain
    /// that matched or covered the body under it. The part the ear
    /// tracks, the struck note, was the same instrument six times;
    /// the differences sat in a bed underneath, and peak normalisation
    /// to 0.46..0.74 finished levelling them.
    ///
    /// Now there is no bed and no shared instrument. One struck voice
    /// per beat, and the voice is a different synthesis family per
    /// weapon, in its own register, on its own ladder (every ladder
    /// still ends on the octave, neighbours at least two semitones
    /// apart):
    ///   Vandal   - low FM metal: a 165 Hz carrier bent by a 1.414x
    ///              modulator whose index collapses as it rings,
    ///              inharmonic clank partials, a real sub thump and a
    ///              dull noise crack. Minor ladder.
    ///   Phantom  - crystal: a clean 659 Hz sine and near-harmonic
    ///              partials with a slightly detuned twin for shimmer,
    ///              no sub at all, the longest ring of the light guns.
    ///   Operator - deep pulse: 65 Hz sub under a 131 Hz body and a
    ///              sine sweeping 1400 -&gt; 220 Hz, the longest and
    ///              lowest clip, because the next shot is a bolt away.
    ///   Ghost    - suppressed puff: band noise and one muted 330 Hz
    ///              sine with a soft 3.5 ms attack, over in a third of
    ///              a second, almost nothing above 700 Hz.
    ///   Sheriff  - struck bell: classic inharmonic bell partials
    ///              (hum at 0.5x, 1.19x, 1.56x, 2.74x...) on 466 Hz
    ///              with a bright tick, a long clean ring.
    ///   Knife    - blade shing: a weak fundamental and the energy in
    ///              2.76x/4.07x/5.43x partials around 1.6-3.2 kHz over
    ///              high-passed slice noise; the heavy attack drops
    ///              the whole voice and adds thock instead of ping.
    /// A headshot sharpens the weapon's own voice (its transient and
    /// one high partial of its own note), never a shared ping, and it
    /// lands on the beat, so it cannot add a beat.
    ///
    /// The count is the player's rule of 2026-12-16, unchanged: levels
    /// one to four are ONE struck beat each, on that level's ladder
    /// note and a little brighter each level, and only five is five
    /// beats, 115 ms apart (our spacing, not read off any video), the
    /// first four decaying faster so real gaps fall between them and
    /// the fifth ringing whole. The 5.0 s streak window lives in
    /// KillStreakLogic and is untouched.
    ///
    /// Evidence, honestly: the reference videos were re-analysed
    /// 2026-12-16 (onsets and spectra only; no audio enters the game)
    /// and they still establish no kill sound. The knife clip is a
    /// continuous loud mix (median 10 ms RMS 0.50) and shows no hit
    /// or kill at all, the Vandal onsets are 90%+ sub-150 Hz energy,
    /// and the Phantom, Sheriff and Operator onsets are broadband
    /// transients in which no kill sound can be separated from the
    /// rest of the mix. So no beat count, pitch, timbre or decay
    /// here is read off a video; the families above are designed from
    /// the weapons' own materials (black-gold metal, crystal, energy
    /// pulse, suppressed, gold bell, blade) and synthesised here.
    /// Full table: Tools/kill-audio-rework-2026-12-16.md.
    ///
    /// Every clip is normalised to a stated peak at or under 0.77, so
    /// nothing can clip. The kill is tonal and still ringing after the
    /// shot's noise crack (80-350 ms, mostly gone in the first 50 ms)
    /// has decayed, which is what keeps it audible over its own gun
    /// without out-shouting it. Noise is a small xorshift of our own,
    /// seeded per theme: identical on every machine, and the cloud
    /// check (Tools/kill_audio_check.py) parses the Spec table below
    /// out of this file and renders the same clips in Python, so the
    /// audition files cannot drift from the game.
    /// </summary>
    public static class KillSynth
    {
        public const int SampleRate = 44100;

        // One row per weapon. A zero gain switches that layer off:
        // Phantom has no sub, only Vandal has FM, only Operator
        // sweeps. NoiseSource: 0 low-passed, 1 high-passed (raw minus
        // low-pass), 2 band-ish (low-pass minus slow). Decays are
        // exponential rates per second, per partial, so a bell's hum
        // can outlive its tick by design instead of by formula.
        // Tools/kill_audio_check.py parses these rows; keep the field
        // names and one Spec per theme.
        private struct Spec
        {
            public float Seconds;
            public float Peak;
            public float Root;
            public uint Seed;
            public int[] Ladder;
            public float Attack;
            public float SubFrequency;
            public float SubGain;
            public float SubDecay;
            public float SubDrop;
            public float NoiseGain;
            public float NoiseFilter;
            public float NoiseDecay;
            public int NoiseSource;
            public float FmRatio;
            public float FmIndex;
            public float FmDecay;
            public float FmBodyDecay;
            public float FmGain;
            public float SweepFrom;
            public float SweepTo;
            public float SweepRate;
            public float SweepDecay;
            public float SweepGain;
            public float PingRatio;
            public float PingGain;
            public float PingDecay;
            public float[] Ratios;
            public float[] Gains;
            public float[] Decays;
        }

        private static Spec SpecFor(KillTheme theme)
        {
            switch (theme)
            {
                case KillTheme.Phantom:
                    // Crystal: clean sine, detuned twin, no sub, long ring.
                    return new Spec
                    {
                        Seconds = 0.78f, Peak = 0.60f, Root = 659.25f,
                        Seed = 0x9E3779B1u, Ladder = new[] { 0, 4, 7, 9, 12 },
                        Attack = 0.0012f,
                        SubFrequency = 0f, SubGain = 0f, SubDecay = 1f, SubDrop = 0f,
                        NoiseGain = 0.10f, NoiseFilter = 0.5f, NoiseDecay = 400f, NoiseSource = 1,
                        FmRatio = 0f, FmIndex = 0f, FmDecay = 1f, FmBodyDecay = 1f, FmGain = 0f,
                        SweepFrom = 0f, SweepTo = 0f, SweepRate = 1f, SweepDecay = 1f, SweepGain = 0f,
                        PingRatio = 3f, PingGain = 0.16f, PingDecay = 12f,
                        Ratios = new[] { 1f, 1.003f, 2f, 3.01f, 4.16f },
                        Gains = new[] { 0.65f, 0.18f, 0.28f, 0.10f, 0.06f },
                        Decays = new[] { 4.5f, 4.5f, 6f, 9f, 13f }
                    };
                case KillTheme.Operator:
                    // Deep pulse: sub, low body, falling energy sweep.
                    return new Spec
                    {
                        Seconds = 0.90f, Peak = 0.75f, Root = 130.81f,
                        Seed = 0x85EBCA6Bu, Ladder = new[] { 0, 2, 7, 9, 12 },
                        Attack = 0.001f,
                        SubFrequency = 65.4f, SubGain = 0.65f, SubDecay = 5f, SubDrop = 0.25f,
                        NoiseGain = 0.42f, NoiseFilter = 0.18f, NoiseDecay = 70f, NoiseSource = 0,
                        FmRatio = 0f, FmIndex = 0f, FmDecay = 1f, FmBodyDecay = 1f, FmGain = 0f,
                        SweepFrom = 1400f, SweepTo = 220f, SweepRate = 13f, SweepDecay = 7.5f, SweepGain = 0.50f,
                        PingRatio = 9f, PingGain = 0.14f, PingDecay = 14f,
                        Ratios = new[] { 1f, 2f, 3f },
                        Gains = new[] { 0.45f, 0.22f, 0.10f },
                        Decays = new[] { 5f, 8f, 14f }
                    };
                case KillTheme.Ghost:
                    // Suppressed puff: soft attack, band noise, muted sine.
                    return new Spec
                    {
                        Seconds = 0.34f, Peak = 0.55f, Root = 329.63f,
                        Seed = 0xC2B2AE35u, Ladder = new[] { 0, 3, 5, 10, 12 },
                        Attack = 0.0035f,
                        SubFrequency = 82.4f, SubGain = 0.25f, SubDecay = 20f, SubDrop = 0.2f,
                        NoiseGain = 0.70f, NoiseFilter = 0.12f, NoiseDecay = 55f, NoiseSource = 2,
                        FmRatio = 0f, FmIndex = 0f, FmDecay = 1f, FmBodyDecay = 1f, FmGain = 0f,
                        SweepFrom = 0f, SweepTo = 0f, SweepRate = 1f, SweepDecay = 1f, SweepGain = 0f,
                        PingRatio = 4f, PingGain = 0.12f, PingDecay = 20f,
                        Ratios = new[] { 1f, 2f, 3f },
                        Gains = new[] { 0.62f, 0.14f, 0.03f },
                        Decays = new[] { 16f, 24f, 35f }
                    };
                case KillTheme.Sheriff:
                    // Struck bell: hum under the root, inharmonic ring.
                    return new Spec
                    {
                        Seconds = 0.80f, Peak = 0.68f, Root = 466.16f,
                        Seed = 0x27D4EB2Fu, Ladder = new[] { 0, 4, 7, 10, 12 },
                        Attack = 0.0006f,
                        SubFrequency = 116.5f, SubGain = 0.20f, SubDecay = 10f, SubDrop = 0.15f,
                        NoiseGain = 0.20f, NoiseFilter = 0.6f, NoiseDecay = 500f, NoiseSource = 1,
                        FmRatio = 0f, FmIndex = 0f, FmDecay = 1f, FmBodyDecay = 1f, FmGain = 0f,
                        SweepFrom = 0f, SweepTo = 0f, SweepRate = 1f, SweepDecay = 1f, SweepGain = 0f,
                        PingRatio = 4.5f, PingGain = 0.15f, PingDecay = 18f,
                        Ratios = new[] { 0.5f, 1f, 1.19f, 1.56f, 2f, 2.74f, 3.76f, 5.4f },
                        Gains = new[] { 0.30f, 0.55f, 0.28f, 0.22f, 0.26f, 0.14f, 0.08f, 0.04f },
                        Decays = new[] { 5f, 5.5f, 8f, 10f, 7f, 14f, 20f, 30f }
                    };
                case KillTheme.Knife:
                    // Blade shing: weak fundamental, energy in the highs.
                    return new Spec
                    {
                        Seconds = 0.55f, Peak = 0.68f, Root = 587.33f,
                        Seed = 0x165667B1u, Ladder = new[] { 0, 2, 5, 9, 12 },
                        Attack = 0.0006f,
                        SubFrequency = 147f, SubGain = 0.12f, SubDecay = 18f, SubDrop = 0.2f,
                        NoiseGain = 0.24f, NoiseFilter = 0.5f, NoiseDecay = 70f, NoiseSource = 1,
                        FmRatio = 0f, FmIndex = 0f, FmDecay = 1f, FmBodyDecay = 1f, FmGain = 0f,
                        SweepFrom = 0f, SweepTo = 0f, SweepRate = 1f, SweepDecay = 1f, SweepGain = 0f,
                        PingRatio = 0f, PingGain = 0f, PingDecay = 1f,
                        Ratios = new[] { 1f, 2.76f, 4.07f, 5.43f, 7.1f },
                        Gains = new[] { 0.22f, 0.46f, 0.30f, 0.17f, 0.07f },
                        Decays = new[] { 8f, 8.5f, 13f, 20f, 32f }
                    };
                default:
                    // Vandal: FM metal clank over a thump, minor ladder.
                    return new Spec
                    {
                        Seconds = 0.62f, Peak = 0.70f, Root = 164.81f,
                        Seed = 0x9FB21C65u, Ladder = new[] { 0, 3, 7, 10, 12 },
                        Attack = 0.0008f,
                        SubFrequency = 82.4f, SubGain = 0.50f, SubDecay = 9f, SubDrop = 0.35f,
                        NoiseGain = 0.55f, NoiseFilter = 0.25f, NoiseDecay = 120f, NoiseSource = 0,
                        FmRatio = 1.414f, FmIndex = 6f, FmDecay = 16f, FmBodyDecay = 7f, FmGain = 0.70f,
                        SweepFrom = 0f, SweepTo = 0f, SweepRate = 1f, SweepDecay = 1f, SweepGain = 0f,
                        PingRatio = 11f, PingGain = 0.20f, PingDecay = 16f,
                        Ratios = new[] { 2.76f, 4.07f, 5.43f, 7.9f },
                        Gains = new[] { 0.25f, 0.17f, 0.10f, 0.05f },
                        Decays = new[] { 13f, 19f, 27f, 38f }
                    };
            }
        }

        /// <summary>Seconds between counted beats, our own spacing:
        /// long enough that five tally cleanly, short enough that the
        /// fifth lands 0.46 s after the kill, inside the badge's life.
        /// The next kill ducks whatever tail is left (EffectsPool).</summary>
        public const float BeatSpacingSeconds = 0.115f;

        /// <summary>Tail kept after the last counted beat, so the final
        /// note rings out instead of being cut by a short theme's own
        /// length (the Ghost's whole clip is 0.34 s).</summary>
        public const float BeatTailSeconds = 0.42f;

        /// <summary>Beats in a level's clip: one for levels one to
        /// four, five only for five. Junk levels clamp first, so 0 is
        /// one beat and 9 is the finisher's five, never nine.</summary>
        public static int BeatCount(int level)
        {
            return KillStreakLogic.ClampLevel(level) >=
                KillStreakLogic.MaxLevel ? KillStreakLogic.MaxLevel : 1;
        }

        /// <summary>When beat <paramref name="beat"/> (0-based) of a level
        /// lands, seconds from the kill. Beat zero is the kill.</summary>
        public static float BeatTimeSeconds(int level, int beat)
        {
            return Mathf.Clamp(beat, 0, BeatCount(level) - 1) * BeatSpacingSeconds;
        }

        public static float DurationSeconds(KillTheme theme, int level = 1)
        {
            level = KillStreakLogic.ClampLevel(level);
            float themed = SpecFor(theme).Seconds +
                KillStreakLogic.SpecForLevel(level).ExtraSeconds;
            int beats = BeatCount(level);
            float counted = beats > 1
                ? (beats - 1) * BeatSpacingSeconds + BeatTailSeconds
                : 0f;
            return Mathf.Max(themed, counted);
        }

        /// <summary>The peak a clip is normalised to. The variant and
        /// each level are a touch louder, capped at 0.77; the pool
        /// ducks older kill voices, so this is the peak of the newest
        /// kill, not of a pile of them.</summary>
        public static float TargetPeak(KillTheme theme, bool variant, int level = 1)
        {
            return Mathf.Min(0.77f, SpecFor(theme).Peak + (variant ? 0.04f : 0f) +
                (KillStreakLogic.ClampLevel(level) - 1) * 0.015f);
        }

        /// <summary>The register each theme climbs from. These are the
        /// voices' own roots now, spread over more than two octaves
        /// (131..659 Hz), not one shared melody register.</summary>
        public static float MelodyRoot(KillTheme theme)
        {
            return SpecFor(theme).Root;
        }

        /// <summary>The level's main note, Hz, on the theme's own
        /// ladder. Level five is the octave on every ladder.</summary>
        public static float MelodyFrequency(KillTheme theme, int level)
        {
            Spec spec = SpecFor(theme);
            return spec.Root * Mathf.Pow(2f,
                spec.Ladder[KillStreakLogic.ClampLevel(level) - 1] / 12f);
        }

        public static float Peak(float[] samples)
        {
            float peak = 0f;
            if (samples != null)
                for (int i = 0; i < samples.Length; i++)
                    peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
            return peak;
        }

        public static float Rms(float[] samples)
        {
            if (samples == null || samples.Length == 0)
                return 0f;
            double sum = 0.0;
            for (int i = 0; i < samples.Length; i++)
                sum += (double)samples[i] * samples[i];
            return (float)Math.Sqrt(sum / samples.Length);
        }

        /// <summary>One kill clip. variant is the headshot for a gun and
        /// the heavy attack for the knife. Pure: same theme, variant and
        /// level, same samples, which is what lets validation and the
        /// cloud check measure it.</summary>
        public static float[] Render(KillTheme theme, bool variant, int level = 1)
        {
            Spec spec = SpecFor(theme);
            level = KillStreakLogic.ClampLevel(level);
            float seconds = DurationSeconds(theme, level);
            int length = Mathf.Max(1, Mathf.RoundToInt(SampleRate * seconds));
            float[] samples = new float[length];
            uint state = spec.Seed ^ (variant ? 0x5BD1E995u : 0u);
            float lowPass = 0f;
            float slowPass = 0f;
            int beats = BeatCount(level);

            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float raw = NextNoise(ref state);
                lowPass += (raw - lowPass) * spec.NoiseFilter;
                slowPass += (raw - slowPass) * 0.045f;
                float noise = spec.NoiseSource == 1 ? raw - lowPass
                    : spec.NoiseSource == 2 ? lowPass - slowPass : lowPass;

                float value = 0f;
                for (int beat = 0; beat < beats; beat++)
                {
                    float u = t - beat * BeatSpacingSeconds;
                    if (u < 0f)
                        break;
                    bool last = beat == beats - 1;
                    // One beat sings the level's note; the finisher
                    // climbs the theme's ladder a note per beat. The
                    // counted beats decay faster so the gaps stay gaps;
                    // the fifth rings a little longer than a lone kill.
                    int step = beats == 1 ? level - 1 : beat;
                    float decayScale = !last ? 2.2f
                        : level == KillStreakLogic.MaxLevel ? 0.85f : 1f;
                    float gain = !last ? 0.98f + beat * 0.03f
                        : level == KillStreakLogic.MaxLevel ? 1.10f : 1f;
                    value += Voice(theme, spec, variant, step, u,
                        decayScale, noise) * gain;
                }

                // Last 18 ms to zero, whatever the decays left behind.
                float remaining = seconds - t;
                float fade = remaining < 0.018f
                    ? 0.5f - 0.5f * Mathf.Cos(Mathf.Clamp01(remaining / 0.018f) * Mathf.PI)
                    : 1f;
                samples[i] = value * fade;
            }
            Normalize(samples, TargetPeak(theme, variant, level));
            return samples;
        }

        /// <summary>One struck beat of one weapon, u seconds after the
        /// strike. Every layer starts on the strike and only decays -
        /// no delayed tail can be heard (or counted by the blind test)
        /// as an extra beat. Higher ladder steps are a little brighter
        /// (upper partials and FM index up), so a chain climbs in pitch
        /// and edge without counting itself out loud.</summary>
        private static float Voice(KillTheme theme, Spec spec, bool variant,
            int step, float u, float decayScale, float noise)
        {
            bool knife = theme == KillTheme.Knife;
            float note = spec.Root * Mathf.Pow(2f, spec.Ladder[step] / 12f);
            if (knife && variant)
                note *= 0.78f; // the heavy swing lands lower, not brighter
            float bright = 1f + 0.12f * step;
            float value = 0f;

            for (int p = 0; p < spec.Ratios.Length; p++)
                value += Mathf.Sin(2f * Mathf.PI * note * spec.Ratios[p] * u) *
                    Mathf.Exp(-u * spec.Decays[p] * decayScale) * spec.Gains[p] *
                    (spec.Ratios[p] > 1.5f ? bright : 1f);

            if (spec.FmGain > 0f)
                value += Mathf.Sin(2f * Mathf.PI * note * u +
                        spec.FmIndex * bright *
                        Mathf.Exp(-u * spec.FmDecay * decayScale) *
                        Mathf.Sin(2f * Mathf.PI * note * spec.FmRatio * u)) *
                    Mathf.Exp(-u * spec.FmBodyDecay * decayScale) * spec.FmGain;

            if (spec.SubGain > 0f)
            {
                // Pitch falling by SubDrop as it decays; the phase is
                // the closed-form integral, so the voice stays stateless.
                float frequency = spec.SubFrequency * (knife && variant ? 0.8f : 1f);
                float phase = 2f * Mathf.PI * frequency *
                    ((1f - spec.SubDrop) * u +
                     spec.SubDrop * (1f - Mathf.Exp(-6f * u)) / 6f);
                value += Mathf.Sin(phase) *
                    Mathf.Exp(-u * spec.SubDecay * decayScale) * spec.SubGain *
                    (knife && variant ? 2.2f : 1f);
            }

            if (spec.SweepGain > 0f)
            {
                float phase = 2f * Mathf.PI * (spec.SweepTo * u +
                    (spec.SweepFrom - spec.SweepTo) *
                    (1f - Mathf.Exp(-spec.SweepRate * u)) / spec.SweepRate);
                value += Mathf.Sin(phase) *
                    Mathf.Exp(-u * spec.SweepDecay * decayScale) * spec.SweepGain;
            }

            // The strike itself: this weapon's own filtered noise.
            value += noise * Mathf.Exp(-u * spec.NoiseDecay *
                    (decayScale > 1f ? 1.5f : 1f)) * spec.NoiseGain *
                (variant && !knife ? 1.3f : 1f);

            if (variant && !knife && spec.PingGain > 0f)
                value += Mathf.Sin(2f * Mathf.PI * note * spec.PingRatio * u) *
                    Mathf.Exp(-u * spec.PingDecay * decayScale) * spec.PingGain;

            return value * (1f - Mathf.Exp(-u / spec.Attack));
        }

        internal static void Normalize(float[] samples, float target)
        {
            float peak = Peak(samples);
            if (peak <= 0.0001f)
                return; // silence stays silence; validation is the one to shout
            float gain = target / peak;
            for (int i = 0; i < samples.Length; i++)
                samples[i] *= gain;
        }

        /// <summary>xorshift32, -1..1. Ours rather than System.Random so the
        /// clips are bit-identical wherever they are rendered, the cloud
        /// check included.</summary>
        internal static float NextNoise(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state >> 8) * (1f / 8388608f) - 1f;
        }
    }

    /// <summary>
    /// The claw knife's own sounds, synthesised from filtered noise and
    /// struck-metal partials - no sample of anything, and nothing taken
    /// from the reference video's audio. Each clip is pre-composed on the
    /// animation's beats (KnifeAnimationLogic) rather than triggered
    /// piecemeal, so the turn's friction and the snap cannot drift from
    /// the pose that makes them, and a switch away mid-equip leaves no
    /// timer behind to fire a clack over a rifle.
    ///
    /// The hit is separate from the swing and lands on the tick, because
    /// the cast does: the arc is presentation, the confirmation is not.
    /// A kill adds the knife theme's kill clip over the swing instead, so
    /// hit, kill and whiff are three different things to hear.
    /// </summary>
    public static class KnifeSynth
    {
        public const float EquipSeconds = 0.86f;
        public const float LightSeconds = 0.30f;
        public const float HeavySeconds = 0.60f;
        public const float HitSeconds = 0.18f;
        public const float EquipPeak = 0.52f;
        public const float LightPeak = 0.50f;
        public const float HeavyPeak = 0.58f;
        public const float HitPeak = 0.55f;

        /// <summary>Draw, hold, flip, snap: a soft whip up to the
        /// display hold, ring friction swelling through the flip with
        /// two quiet metal partials riding it, a clack on the catch
        /// at 0.68 s and a smaller settle tick behind it. Beats are
        /// KnifeAnimationLogic's, so the sound cannot drift from the
        /// pose that makes it.</summary>
        public static float[] RenderEquip()
        {
            int length = Mathf.RoundToInt(KillSynth.SampleRate * EquipSeconds);
            float[] samples = new float[length];
            uint state = 0x6C8E9CF5u;
            float lowPass = 0f;
            float slowPass = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)KillSynth.SampleRate;
                float noise = KillSynth.NextNoise(ref state);
                lowPass += (noise - lowPass) * 0.32f;
                slowPass += (noise - slowPass) * 0.035f;
                float band = lowPass - slowPass;
                float value = 0f;
                // The draw: air, opening and closing inside the whip up.
                value += band * Swell(t, 0f, KnifeAnimationLogic.EquipDrawSeconds + 0.04f) * 0.55f;
                // The turn: friction that builds with the speed of it and
                // stops dead at the snap, with the ring singing quietly
                // over it - inharmonic, and well under the noise.
                float turn = Swell(t, KnifeAnimationLogic.EquipTurnStartSeconds,
                    KnifeAnimationLogic.EquipSnapSeconds);
                value += band * turn * 0.42f;
                value += (Mathf.Sin(2f * Mathf.PI * 1975f * t) * 0.10f +
                          Mathf.Sin(2f * Mathf.PI * 2960f * t) * 0.05f) * turn;
                value += Clack(t - KnifeAnimationLogic.EquipSnapSeconds, band, 1f);
                value += Clack(t - 0.78f, band, 0.35f);
                samples[i] = value * Fade(t, EquipSeconds);
            }
            KillSynth.Normalize(samples, EquipPeak);
            return samples;
        }

        /// <summary>One light swing's air. Almost nothing through the
        /// windup, the whoosh centred on the slash itself, and the second
        /// arc a little lower and duller, the way its pose is.</summary>
        public static float[] RenderLight(bool second)
        {
            int length = Mathf.RoundToInt(KillSynth.SampleRate * LightSeconds);
            float[] samples = new float[length];
            uint state = second ? 0x2F6E2B1Du : 0x51A7C3E9u;
            float lowPass = 0f;
            float slowPass = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)KillSynth.SampleRate;
                float noise = KillSynth.NextNoise(ref state);
                // The filter opens as the blade speeds up, then closes.
                float speed = Swell(t, KnifeAnimationLogic.LightSlashStartSeconds - 0.02f,
                    KnifeAnimationLogic.LightSlashEndSeconds + 0.05f);
                lowPass += (noise - lowPass) * (0.05f + speed * (second ? 0.22f : 0.30f));
                slowPass += (noise - slowPass) * 0.03f;
                float value = (lowPass - slowPass) * speed;
                // A breath of blade tone at the fastest point, not a shing
                // on every whiff: the kill clip owns the shing.
                value += Mathf.Sin(2f * Mathf.PI * (second ? 1560f : 1760f) * t) *
                    speed * speed * 0.05f;
                samples[i] = value * Fade(t, LightSeconds);
            }
            KillSynth.Normalize(samples, LightPeak);
            return samples;
        }

        /// <summary>The heavy's wide arc: the same air, longer and
        /// lower, swelling through the centre of the sweep with a low
        /// sine falling under it and a quiet tail as the knife leaves
        /// the frame, so it weighs more without being louder in the
        /// top end.</summary>
        public static float[] RenderHeavy()
        {
            int length = Mathf.RoundToInt(KillSynth.SampleRate * HeavySeconds);
            float[] samples = new float[length];
            uint state = 0x7D3B91A5u;
            float lowPass = 0f;
            float slowPass = 0f;
            double phase = 0.0;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)KillSynth.SampleRate;
                float noise = KillSynth.NextNoise(ref state);
                float speed = Swell(t, KnifeAnimationLogic.HeavySlashStartSeconds - 0.03f,
                    KnifeAnimationLogic.HeavySlashEndSeconds + 0.09f);
                lowPass += (noise - lowPass) * (0.04f + speed * 0.18f);
                slowPass += (noise - slowPass) * 0.025f;
                float value = (lowPass - slowPass) * speed * 1.1f;
                double frequency = 150.0 - 70.0 * Math.Min(1.0,
                    Math.Max(0.0, (t - KnifeAnimationLogic.HeavySlashStartSeconds) / 0.16));
                phase += 2.0 * Math.PI * frequency / KillSynth.SampleRate;
                value += (float)Math.Sin(phase) * speed * 0.35f;
                samples[i] = value * Fade(t, HeavySeconds);
            }
            KillSynth.Normalize(samples, HeavyPeak);
            return samples;
        }

        /// <summary>A hit that did not kill: a dull thock with a short metal
        /// edge on it, immediate, deeper for the heavy. Not the gun
        /// hitmarker tick - a blade meeting a target should not sound
        /// like a bullet confirming.</summary>
        public static float[] RenderHit(bool heavy)
        {
            int length = Mathf.RoundToInt(KillSynth.SampleRate * HitSeconds);
            float[] samples = new float[length];
            uint state = heavy ? 0x19E4B6C3u : 0x43C7A15Du;
            float lowPass = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)KillSynth.SampleRate;
                float noise = KillSynth.NextNoise(ref state);
                lowPass += (noise - lowPass) * 0.14f;
                float attack = Mathf.Clamp01(t / 0.0012f);
                float value = lowPass * Mathf.Exp(-t * 60f) * 0.8f;
                value += Mathf.Sin(2f * Mathf.PI * (heavy ? 82f : 118f) * t) *
                    Mathf.Exp(-t * (heavy ? 22f : 30f)) * (heavy ? 0.75f : 0.55f);
                value += (Mathf.Sin(2f * Mathf.PI * 1318f * t) * 0.16f +
                          Mathf.Sin(2f * Mathf.PI * 2210f * t) * 0.07f) *
                    Mathf.Exp(-t * 55f);
                samples[i] = value * attack * Fade(t, HitSeconds);
            }
            KillSynth.Normalize(samples, heavy ? HitPeak + 0.05f : HitPeak);
            return samples;
        }

        /// <summary>Struck metal at an instant: a noise edge and three
        /// inharmonic partials, gone in a tenth of a second.</summary>
        private static float Clack(float t, float band, float gain)
        {
            if (t < 0f)
                return 0f;
            float attack = Mathf.Clamp01(t / 0.0008f);
            return (band * Mathf.Exp(-t * 220f) * 0.7f +
                    Mathf.Sin(2f * Mathf.PI * 1244f * t) * Mathf.Exp(-t * 42f) * 0.34f +
                    Mathf.Sin(2f * Mathf.PI * 1873f * t) * Mathf.Exp(-t * 60f) * 0.20f +
                    Mathf.Sin(2f * Mathf.PI * 2637f * t) * Mathf.Exp(-t * 85f) * 0.10f) *
                attack * gain;
        }

        /// <summary>0 outside the window, a raised sine inside it.</summary>
        private static float Swell(float t, float from, float to)
        {
            if (t <= from || t >= to)
                return 0f;
            float u = (t - from) / (to - from);
            float sine = Mathf.Sin(u * Mathf.PI);
            return sine * sine * (3f - 2f * sine);
        }

        private static float Fade(float t, float seconds)
        {
            float remaining = seconds - t;
            return remaining < 0.018f
                ? 0.5f - 0.5f * Mathf.Cos(Mathf.Clamp01(remaining / 0.018f) * Mathf.PI)
                : 1f;
        }
    }
}
