using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The spread cone's own random source: xorshift32, seeded from the
    /// settings, never UnityEngine.Random. Two runs with the same seed
    /// draw the same sequence shot for shot, which is what makes a
    /// calibration-wall spray repeatable and the EditMode tests exact
    /// instead of statistical hand-waving. Nothing else in the game draws
    /// from it, so a bot's decision or a target's spawn can never shift
    /// the next bullet. Plain integer arithmetic: no allocation, no
    /// strings, safe on the 128 Hz firing path.
    /// </summary>
    public sealed class SeededRandom
    {
        private uint _state;

        public int Seed { get; private set; }

        public SeededRandom(int seed)
        {
            Reseed(seed);
        }

        /// <summary>Restart the sequence. Seed 0 is legal input (a settings
        /// field can hold it) but a zero xorshift state is a fixed point, so
        /// it is mapped to a fixed non-zero constant rather than refused.</summary>
        public void Reseed(int seed)
        {
            Seed = seed;
            _state = unchecked((uint)seed);
            if (_state == 0u)
                _state = 0x9E3779B9u;
            // A few warm-up turns so neighbouring seeds (12345, 12346) do
            // not open with visibly neighbouring first draws.
            for (int i = 0; i < 4; i++)
                NextUInt();
        }

        public uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>[0, 1). 24 bits, exactly representable in a float.</summary>
        public float NextFloat()
        {
            return (NextUInt() >> 8) * (1f / 16777216f);
        }

        /// <summary>Uniform over the unit disc, not uniform in radius: the
        /// square root is what keeps the cone from bunching at the centre,
        /// so a thousand first shots cover the disc evenly and a hit-rate
        /// computed from areas matches the shots. Magnitude is at most 1
        /// by construction, which is the cone guarantee the tests lock.</summary>
        public Vector2 InsideUnitCircle()
        {
            float radius = Mathf.Sqrt(NextFloat());
            float angle = NextFloat() * Mathf.PI * 2f;
            return new Vector2(Mathf.Cos(angle) * radius,
                Mathf.Sin(angle) * radius);
        }

        /// <summary>The same two draws with the radius raised to a
        /// power instead of square-rooted: radius = u^exponent. An
        /// exponent of 0.5 is the area-uniform disc above; anything
        /// larger pulls the draw toward the centre (1, the shipped
        /// stationary value, has mean radius 0.5 and half its shots
        /// inside half the radius, against the uniform disc's 2/3 and
        /// a quarter). Magnitude is at most 1 for any positive
        /// exponent, so the cone guarantee holds either way, and the
        /// draw count never changes with the distribution, so a seeded
        /// sequence stays shot-for-shot repeatable.</summary>
        public Vector2 InsideUnitCircleBiased(float radialExponent)
        {
            float radius = Mathf.Pow(NextFloat(),
                Mathf.Max(0.01f, radialExponent));
            float angle = NextFloat() * Mathf.PI * 2f;
            return new Vector2(Mathf.Cos(angle) * radius,
                Mathf.Sin(angle) * radius);
        }
    }
}
