using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>
    /// The badge's timing, pure so validation can walk it: a fast pop with
    /// a little overshoot, a hold long enough to read the emblem and the
    /// level, then a fade. A new kill restarts the clock on the new badge -
    /// badges are never queued, because a banner shown late is a lie about
    /// which kill it belongs to.
    /// </summary>
    public static class KillBadgeLogic
    {
        public const float Seconds = 1.05f;
        public const float FlashSeconds = 0.28f;
        private const float FadeStart = 0.78f;

        /// <summary>0.72 up through a 1.08 overshoot at 0.11 s, settled at
        /// 1 by 0.20 s, and a slight shrink as it fades.</summary>
        public static float ScaleAt(float age)
        {
            if (age <= 0f)
                return 0.72f;
            if (age < 0.11f)
            {
                float u = age / 0.11f;
                return Mathf.Lerp(0.72f, 1.08f, 1f - (1f - u) * (1f - u));
            }
            if (age < 0.20f)
                return Mathf.Lerp(1.08f, 1f, (age - 0.11f) / 0.09f);
            if (age < FadeStart)
                return 1f;
            return Mathf.Lerp(1f, 0.96f,
                Mathf.Clamp01((age - FadeStart) / (Seconds - FadeStart)));
        }

        public static float AlphaAt(float age)
        {
            if (age < 0f || age >= Seconds)
                return 0f;
            if (age < 0.05f)
                return age / 0.05f;
            if (age < FadeStart)
                return 1f;
            float u = (age - FadeStart) / (Seconds - FadeStart);
            return 1f - u * u;
        }

        /// <summary>Pixels the badge rises as it lands, 1080p units.</summary>
        public static float RiseAt(float age)
        {
            float u = Mathf.Clamp01(age / 0.16f);
            return Mathf.Lerp(-10f, 0f, 1f - (1f - u) * (1f - u));
        }

        public static float FlashScaleAt(float age)
        {
            float u = Mathf.Clamp01(age / FlashSeconds);
            return Mathf.Lerp(0.72f, 1.55f, 1f - (1f - u) * (1f - u) * (1f - u));
        }

        public static float FlashAlphaAt(float age)
        {
            if (age < 0f || age >= FlashSeconds)
                return 0f;
            float u = age / FlashSeconds;
            return (1f - u) * (1f - u) * 0.9f;
        }

        // ---- The counted animation -------------------------------------------
        // The badge moves on the same clock as the sound: one ring pulse
        // per counted beat, so what is heard is what is seen, and at five
        // the full ceremony - shards converging in, two counter-rotating
        // halo arcs, a spark burst and core flash on the fifth beat, a
        // shine sweeping the emblem, then everything settling as the HUD
        // fades the whole badge out. All of it inside the same 1.05 s and
        // the same low banner slot (the HUD puts the badge 168 px up from
        // the bottom at 1080p; the widest spark reaches about 350 px, the
        // reticle sits at 540), so five is a celebration under the fight,
        // never over it. Original geometry, like the emblems: no banner,
        // finisher or icon from any other game is traced or imitated.
        // Pure functions of age, so KillBeatTests can walk the timeline
        // and the capture tool can pose any frame of it.

        /// <summary>When the fifth beat lands and the burst fires.</summary>
        public const float FinisherBurstSeconds = KillSynth.BeatSpacingSeconds * 4f;
        /// <summary>One beat pulse's life: a little over two spacings, so
        /// pulses overlap as ripples without piling up.</summary>
        public const float PulseSeconds = 0.30f;
        public const float SweepStartSeconds = 0.50f;
        public const float SweepSeconds = 0.24f;
        public const int FinisherShards = 10;
        public const int FinisherSparks = 26;

        /// <summary>Progress 0..1 of one beat's pulse, -1 before it lands
        /// or after it dies.</summary>
        public static float PulseProgressAt(float age, int beat)
        {
            float u = (age - beat * KillSynth.BeatSpacingSeconds) / PulseSeconds;
            return u < 0f || u >= 1f ? -1f : u;
        }

        /// <summary>Pulse ring radius, 1080p units: out of the emblem,
        /// easing as it grows, the fifth beat's ring the widest.</summary>
        public static float PulseRadiusAt(float age, int beat, int level)
        {
            float u = PulseProgressAt(age, beat);
            if (u < 0f)
                return 0f;
            float reach = beat == KillStreakLogic.MaxLevel - 1 ? 128f
                : 92f + level * 4f;
            return Mathf.Lerp(46f, reach, 1f - (1f - u) * (1f - u));
        }

        public static float PulseAlphaAt(float age, int beat, int level)
        {
            float u = PulseProgressAt(age, beat);
            if (u < 0f)
                return 0f;
            float strength = level >= KillStreakLogic.MaxLevel ? 0.85f
                : 0.34f + level * 0.09f;
            return strength * (1f - u) * (1f - u);
        }

        /// <summary>How far the finisher's converging shards sit from the
        /// emblem centre: thrown in from 168, caught on the halo at 84 by
        /// 0.20 s with a small overshoot inward, then held while they
        /// orbit, and drawn back in as the badge settles after 0.88 s.</summary>
        public static float ShardRadiusAt(float age)
        {
            if (age <= 0f)
                return 168f;
            if (age < 0.20f)
            {
                float u = age / 0.20f;
                float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                return Mathf.Lerp(168f, 80f, ease);
            }
            if (age < 0.30f)
                return Mathf.Lerp(80f, 84f, (age - 0.20f) / 0.10f);
            if (age < 0.88f)
                return 84f;
            return Mathf.Lerp(84f, 62f,
                Mathf.Clamp01((age - 0.88f) / (Seconds - 0.88f)));
        }

        /// <summary>Halo rotation, degrees: a fast spin while the shards
        /// arrive, settling to a slow turn - integrated here as two
        /// straight pieces so it stays a pure function of age.</summary>
        public static float HaloAngleAt(float age)
        {
            if (age <= 0f)
                return 0f;
            if (age < 0.30f)
                return age * 420f;
            return 126f + (age - 0.30f) * 95f;
        }

        /// <summary>The rotating arcs and shards: five only, in by the
        /// second beat, gone into the HUD's fade.</summary>
        public static float HaloAlphaAt(float age, int level)
        {
            if (level < KillStreakLogic.MaxLevel || age < 0f || age >= Seconds)
                return 0f;
            if (age < 0.10f)
                return age / 0.10f;
            if (age < 0.88f)
                return 1f;
            return 1f - Mathf.Clamp01((age - 0.88f) / (Seconds - 0.88f)) * 0.7f;
        }

        /// <summary>Spark burst progress 0..1 from the fifth beat, -1
        /// outside it. Sparks are out and fading inside half a second.</summary>
        public static float BurstProgressAt(float age)
        {
            float u = (age - FinisherBurstSeconds) / 0.52f;
            return u < 0f || u >= 1f ? -1f : u;
        }

        /// <summary>The core flash on the fifth beat, 0..1 strength.</summary>
        public static float CoreFlashAt(float age)
        {
            float u = (age - FinisherBurstSeconds) / 0.22f;
            if (u < 0f || u >= 1f)
                return 0f;
            return (1f - u) * (1f - u);
        }

        /// <summary>Shine sweep position across the emblem, -1..1, or 2
        /// when no sweep is running.</summary>
        public static float SweepAt(float age)
        {
            float u = (age - SweepStartSeconds) / SweepSeconds;
            return u < 0f || u > 1f ? 2f : Mathf.Lerp(-1f, 1f, u);
        }
    }

    /// <summary>
    /// The kill badge: one original emblem per weapon, drawn as uGUI
    /// geometry in the HistoryChart manner - no sprite asset, no text, no
    /// emoji, and nothing traced from another game's banner. Black-and-gold
    /// shield with a red ember for the Vandal, silver frame and violet
    /// crystal for the Phantom, a white-and-blue pulse ring for the
    /// Operator, a quiet deep-violet drop and crescent for the Ghost, a
    /// white-and-gold geometric star for the Sheriff, a gold-spined curved
    /// blade over a blue-white slash for the knife. The streak level
    /// grows the badge rather than numbering it, and every level changes
    /// the silhouette, not just a detail: one is the emblem with a tick
    /// each side, two adds a wing pair and a low arc, three a second pair
    /// and side arcs that nearly close, four three pairs inside a closed
    /// double ring with cardinal spikes, five four wider pairs, a
    /// segmented halo, a five-spike crown, converging rays and a lit star
    /// core in the middle of the emblem. (The old badge capped wings at
    /// three pairs, so four and five differed by a halo and the player
    /// read the whole ladder as three.) A row of pips on a dark bar under
    /// the emblem is always the level, counted at a glance. A headshot
    /// wears the same red-and-gold marker on every theme.
    ///
    /// All sixty badges (six themes, five levels, headshot or not) are
    /// triangulated once when the HUD is built; a kill only picks one, so
    /// the hot path allocates nothing and the mesh rebuild is a copy.
    /// Geometry is in 1080p units about the rect's centre, level five's wings to
    /// +/-158, its crown to +100 and the headshot marker to +90, and the canvas scaler carries
    /// it to every resolution as vector shapes, crisp at all of them.
    /// Leave Graphic.color's rgb white: the HUD animates only its alpha.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class KillBadge : MaskableGraphic
    {
        private const float Ey = 8f; // emblem centre; the pips sit below it

        internal sealed class Geometry
        {
            public Vector2[] Vertices;
            public Color[] Colours;
            public int[] Triangles;
        }

        private static Geometry[] _badges;
        private int _index;
        private KillTheme _theme;
        private int _level = 1;
        private float _age = 100f;
        private bool _ageLocked; // the capture tool posing one frame
        private float _shownAt;
        private float _shownDelta;

        /// <summary>Build every badge up front. Called by the HUD at
        /// startup, so the first kill of a session costs no more than the
        /// fiftieth.</summary>
        public static void Prebuild()
        {
            if (_badges != null)
                return;
            _badges = new Geometry[KillThemes.Count * KillStreakLogic.MaxLevel * 2];
            for (int theme = 0; theme < KillThemes.Count; theme++)
                for (int level = 1; level <= KillStreakLogic.MaxLevel; level++)
                    for (int head = 0; head < 2; head++)
                        _badges[Index((KillTheme)theme, level, head == 1)] =
                            Build((KillTheme)theme, level, head == 1);
        }

        public static int BadgeCount
        {
            get { return KillThemes.Count * KillStreakLogic.MaxLevel * 2; }
        }

        /// <summary>Vertices in one prebuilt badge, for validation: every
        /// combination must actually have been drawn.</summary>
        public static int VertexCount(KillTheme theme, int level, bool headshot)
        {
            Prebuild();
            return _badges[Index(theme, level, headshot)].Vertices.Length;
        }

        /// <summary>What one prebuilt badge measures, for validation: the
        /// vertex count, the drawn bounds, and a checksum over every
        /// quantised vertex and colour. Five levels must differ in all
        /// three - a vertex count alone would pass a badge that only grew
        /// a pip.</summary>
        public struct Signature
        {
            public int Vertices;
            public float MinX;
            public float MaxX;
            public float MinY;
            public float MaxY;
            public long Checksum;
        }

        public static Signature SignatureFor(KillTheme theme, int level, bool headshot)
        {
            Prebuild();
            Geometry geometry = _badges[Index(theme, level, headshot)];
            Signature signature = new Signature
            {
                Vertices = geometry.Vertices.Length,
                MinX = float.MaxValue, MaxX = float.MinValue,
                MinY = float.MaxValue, MaxY = float.MinValue
            };
            long hash = 1469598103934665603L;
            for (int i = 0; i < geometry.Vertices.Length; i++)
            {
                Vector2 v = geometry.Vertices[i];
                signature.MinX = Mathf.Min(signature.MinX, v.x);
                signature.MaxX = Mathf.Max(signature.MaxX, v.x);
                signature.MinY = Mathf.Min(signature.MinY, v.y);
                signature.MaxY = Mathf.Max(signature.MaxY, v.y);
                Color c = geometry.Colours[i];
                hash = (hash ^ Mathf.RoundToInt(v.x * 8f)) * 1099511628211L;
                hash = (hash ^ Mathf.RoundToInt(v.y * 8f)) * 1099511628211L;
                hash = (hash ^ Mathf.RoundToInt(c.r * 255f) * 3 +
                        Mathf.RoundToInt(c.g * 255f) * 5 +
                        Mathf.RoundToInt(c.b * 255f) * 7 +
                        Mathf.RoundToInt(c.a * 255f) * 11) * 1099511628211L;
            }
            signature.Checksum = hash;
            return signature;
        }

        private static int Index(KillTheme theme, int level, bool headshot)
        {
            return ((int)theme * KillStreakLogic.MaxLevel +
                    KillStreakLogic.ClampLevel(level) - 1) * 2 + (headshot ? 1 : 0);
        }

        public void Show(KillTheme theme, int level, bool headshot)
        {
            Prebuild();
            _index = Index(theme, level, headshot);
            _theme = theme;
            _level = KillStreakLogic.ClampLevel(level);
            _age = 0f;
            _ageLocked = false;
            _shownAt = Time.time;
            _shownDelta = Time.deltaTime;
            SetVerticesDirty();
        }

        /// <summary>Pose the counted animation at one age and hold it
        /// there: the capture tool's handle, so a screenshot sequence is
        /// the real geometry at stated times, not whatever frame a
        /// batchmode render happened to land on. Show() unlocks.</summary>
        public void SetAnimationAge(float age)
        {
            _age = age;
            _ageLocked = true;
            SetVerticesDirty();
        }

        public float AnimationAge { get { return _age; } }

        // The HUD owns the badge's scale, rise, alpha and lifetime; the
        // counted overlay is this component's own, on the same scaled
        // clock, so no HUD change was needed to animate it. A mesh
        // rebuild per visible frame only: the static emblem is a copy
        // and the overlay a few hundred vertices written straight into
        // the VertexHelper, no lists or arrays of ours per frame.
        private void Update()
        {
            if (_ageLocked || _age >= KillBadgeLogic.Seconds)
                return;
            // Off the clock, not accumulated: the HUD advances its own
            // age by this frame's delta in the same call that shows the
            // badge, so the overlay carries that first delta too and
            // the two ages agree whichever Update runs first.
            _age = Time.time - _shownAt + _shownDelta;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_badges == null)
                return;
            DrawPulsesAndHalo(vh);
            Geometry geometry = _badges[_index];
            int first = vh.currentVertCount;
            for (int i = 0; i < geometry.Vertices.Length; i++)
                vh.AddVert(geometry.Vertices[i], geometry.Colours[i], Vector2.zero);
            for (int i = 0; i < geometry.Triangles.Length; i += 3)
                vh.AddTriangle(first + geometry.Triangles[i],
                    first + geometry.Triangles[i + 1],
                    first + geometry.Triangles[i + 2]);
            DrawBurstAndSweep(vh);
        }

        // ---- The counted overlay, written per frame -----------------------------

        private void DrawPulsesAndHalo(VertexHelper vh)
        {
            if (_age < 0f || _age >= KillBadgeLogic.Seconds)
                return;
            KillThemeSpec t = KillThemes.Spec(_theme);
            for (int beat = 0; beat < KillSynth.BeatCount(_level); beat++)
            {
                float alpha = KillBadgeLogic.PulseAlphaAt(_age, beat, _level);
                if (alpha <= 0.004f)
                    continue;
                float r = KillBadgeLogic.PulseRadiusAt(_age, beat, _level);
                bool fifth = beat == KillStreakLogic.MaxLevel - 1;
                Ring(vh, r, r + (fifth ? 4.5f : 3f),
                    WithAlpha(fifth ? t.Bright : t.Accent, alpha), 0f, 360f);
                Ring(vh, r - 7f, r - 5.5f, WithAlpha(t.Glow, alpha * 0.55f),
                    0f, 360f);
            }
            float halo = KillBadgeLogic.HaloAlphaAt(_age, _level);
            if (halo <= 0.004f)
                return;
            float angle = KillBadgeLogic.HaloAngleAt(_age);
            // Two counter-rotating segmented arcs, clear of the static
            // halo so the motion reads against it.
            for (int i = 0; i < 5; i++)
            {
                float from = angle + i * 72f;
                Ring(vh, 90f, 94f, WithAlpha(t.Bright, 0.9f * halo),
                    from, from + 42f);
                float back = -angle * 0.7f + i * 72f + 30f;
                Ring(vh, 98f, 100.5f, WithAlpha(t.Accent, 0.65f * halo),
                    back, back + 26f);
            }
            // The converging shards, tangent diamonds orbiting with the
            // halo, every other one bright.
            float radius = KillBadgeLogic.ShardRadiusAt(_age);
            for (int i = 0; i < KillBadgeLogic.FinisherShards; i++)
            {
                float a = (angle * 0.55f + i * 36f + 12f) * Mathf.Deg2Rad;
                float x = Mathf.Cos(a) * radius;
                float y = Ey + Mathf.Sin(a) * radius * 0.82f;
                float size = i % 2 == 0 ? 9f : 6f;
                Diamond(vh, x, y, size * 0.42f, size,
                    WithAlpha(i % 2 == 0 ? t.Bright : t.Accent, halo));
            }
        }

        private void DrawBurstAndSweep(VertexHelper vh)
        {
            if (_level < KillStreakLogic.MaxLevel || _age < 0f ||
                _age >= KillBadgeLogic.Seconds)
                return;
            KillThemeSpec t = KillThemes.Spec(_theme);
            float core = KillBadgeLogic.CoreFlashAt(_age);
            if (core > 0.004f)
            {
                Glow(vh, 0f, Ey, 74f, 56f, WithAlpha(t.Bright, core * 0.75f));
                Glow(vh, 0f, Ey, 34f, 27f,
                    new Color(1f, 1f, 1f, core * 0.85f));
            }
            float burst = KillBadgeLogic.BurstProgressAt(_age);
            if (burst >= 0f)
            {
                // Deterministic sparks: a fixed golden-angle fan with
                // hashed speeds, eased out and drooping a little, each a
                // short streak along its own travel. No Random, so the
                // capture poses the same burst the player gets.
                float ease = 1f - (1f - burst) * (1f - burst);
                for (int i = 0; i < KillBadgeLogic.FinisherSparks; i++)
                {
                    float hash = ((i * 2654435761u) >> 9 & 1023u) / 1023f;
                    float a = (i * 137.508f + 18f) * Mathf.Deg2Rad;
                    float reach = (86f + hash * 82f) * ease;
                    float x = Mathf.Cos(a) * reach;
                    float y = Ey + Mathf.Sin(a) * reach * 0.66f -
                        burst * burst * 20f;
                    float alpha = (1f - burst) * (0.55f + hash * 0.45f);
                    float tail = 7f + hash * 9f;
                    Streak(vh, x - Mathf.Cos(a) * tail,
                        y - Mathf.Sin(a) * tail * 0.66f, x, y,
                        i % 3 == 0 ? 3.2f : 2f,
                        WithAlpha(i % 3 == 0 ? t.Bright : t.Accent, alpha));
                }
            }
            float sweep = KillBadgeLogic.SweepAt(_age);
            if (sweep <= 1f)
            {
                // A slanted shine crossing the emblem: three bands, the
                // middle brightest, shortened toward the edges so it
                // stays on the badge instead of ruling a line over the
                // scene.
                float x = sweep * 118f;
                float half = 52f * (1f - sweep * sweep * 0.55f);
                float fade = 1f - sweep * sweep;
                Band(vh, x, half, 17f, WithAlpha(t.Bright, 0.20f * fade));
                Band(vh, x, half, 7f, new Color(1f, 1f, 1f, 0.42f * fade));
            }
        }

        private static void Ring(VertexHelper vh, float inner, float outer,
            Color colour, float fromDegrees, float toDegrees)
        {
            int segments = Mathf.Max(3,
                Mathf.RoundToInt(64f * Mathf.Abs(toDegrees - fromDegrees) / 360f));
            int first = vh.currentVertCount;
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Lerp(fromDegrees, toDegrees,
                    i / (float)segments) * Mathf.Deg2Rad;
                float cos = Mathf.Cos(a);
                float sin = Mathf.Sin(a) * 0.82f; // banner ellipse, not a hoop
                vh.AddVert(new Vector2(cos * inner, Ey + sin * inner),
                    colour, Vector2.zero);
                vh.AddVert(new Vector2(cos * outer, Ey + sin * outer),
                    colour, Vector2.zero);
            }
            for (int i = 0; i < segments; i++)
            {
                int a = first + i * 2;
                vh.AddTriangle(a, a + 1, a + 3);
                vh.AddTriangle(a + 3, a + 2, a);
            }
        }

        private static void Diamond(VertexHelper vh, float x, float y,
            float w, float h, Color colour)
        {
            int first = vh.currentVertCount;
            vh.AddVert(new Vector2(x, y + h), colour, Vector2.zero);
            vh.AddVert(new Vector2(x + w, y), colour, Vector2.zero);
            vh.AddVert(new Vector2(x, y - h), colour, Vector2.zero);
            vh.AddVert(new Vector2(x - w, y), colour, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first + 2, first + 3, first);
        }

        private static void Glow(VertexHelper vh, float x, float y,
            float rx, float ry, Color colour)
        {
            const int segments = 36;
            int centre = vh.currentVertCount;
            vh.AddVert(new Vector2(x, y), colour, Vector2.zero);
            Color rim = colour;
            rim.a = 0f;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                vh.AddVert(new Vector2(x + Mathf.Cos(a) * rx,
                    y + Mathf.Sin(a) * ry), rim, Vector2.zero);
            }
            for (int i = 0; i < segments; i++)
                vh.AddTriangle(centre, centre + 1 + i,
                    centre + 1 + (i + 1) % segments);
        }

        private static void Streak(VertexHelper vh, float x0, float y0,
            float x1, float y1, float width, Color colour)
        {
            Vector2 direction = new Vector2(x1 - x0, y1 - y0);
            if (direction.sqrMagnitude < 0.0001f)
                return;
            Vector2 normal = new Vector2(-direction.y, direction.x).normalized *
                (width * 0.5f);
            int first = vh.currentVertCount;
            vh.AddVert(new Vector2(x0, y0) - normal, colour, Vector2.zero);
            vh.AddVert(new Vector2(x0, y0) + normal, colour, Vector2.zero);
            vh.AddVert(new Vector2(x1, y1) + normal, colour, Vector2.zero);
            vh.AddVert(new Vector2(x1, y1) - normal, colour, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first + 2, first + 3, first);
        }

        private static void Band(VertexHelper vh, float x, float half,
            float width, Color colour)
        {
            // Slanted about 18 degrees, alpha carried by the colour.
            float lean = half * 0.32f;
            int first = vh.currentVertCount;
            vh.AddVert(new Vector2(x - width - lean, Ey - half), colour, Vector2.zero);
            vh.AddVert(new Vector2(x + width - lean, Ey - half), colour, Vector2.zero);
            vh.AddVert(new Vector2(x + width + lean, Ey + half), colour, Vector2.zero);
            vh.AddVert(new Vector2(x - width + lean, Ey + half), colour, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first + 2, first + 3, first);
        }

        // ---- The badges, built once ---------------------------------------------

        private static Geometry Build(KillTheme theme, int level, bool headshot)
        {
            KillThemeSpec t = KillThemes.Spec(theme);
            Builder d = new Builder();
            // A dark breath behind the emblem first, so silver and white
            // themes still read against sky and pale walls, then the
            // theme's own glow, brighter as the streak climbs.
            KillLevelSpec spec = KillStreakLogic.SpecForLevel(level);
            d.GlowEllipse(0f, Ey, 108f + level * 10f, 70f + level * 4f,
                new Color(0.03f, 0.03f, 0.06f, 0.42f));
            d.GlowEllipse(0f, Ey, 92f + level * 11f, 60f + level * 5f,
                WithAlpha(t.Glow, 0.30f + (level - 1) * 0.08f));
            Rays(d, t, spec);
            Wings(d, t, level, spec);
            RingTier(d, t, spec);
            Crown(d, t, spec);
            switch (theme)
            {
                case KillTheme.Phantom: Phantom(d, t); break;
                case KillTheme.Operator: Operator(d, t); break;
                case KillTheme.Ghost: Ghost(d, t); break;
                case KillTheme.Sheriff: Sheriff(d, t); break;
                case KillTheme.Knife: Knife(d, t); break;
                default: Vandal(d, t); break;
            }
            Centre(d, t, spec);
            if (headshot)
                Headshot(d);
            Pips(d, t, level, spec);
            return d.Finish();
        }

        private static Color WithAlpha(Color colour, float alpha)
        {
            colour.a = alpha;
            return colour;
        }

        // Wing layouts per level: tip x, tip height over the emblem
        // centre, root height. Written out rather than fanned by formula
        // because one pair should sit in the middle, not at the top of a
        // fan built for four, and five's blades sweep wider and higher
        // than four's as well as outnumbering them.
        private static readonly float[][] WingLayouts =
        {
            null,
            new[] { 120f, 24f, 8f },
            new[] { 132f, 42f, 20f, 116f, 0f, -6f },
            new[] { 142f, 50f, 24f, 130f, 16f, 4f, 112f, -16f, -14f },
            new[]
            {
                158f, 60f, 30f, 148f, 30f, 13f, 134f, -2f, -3f,
                116f, -32f, -18f
            }
        };

        private static void Wings(Builder d, KillThemeSpec t, int level,
            KillLevelSpec spec)
        {
            if (spec.WingPairs == 0)
            {
                for (int s = -1; s <= 1; s += 2)
                    d.Poly(new[]
                    {
                        new Vector2(s * 48f, Ey + 6f), new Vector2(s * 72f, Ey + 12f),
                        new Vector2(s * 76f, Ey + 8f), new Vector2(s * 50f, Ey - 2f)
                    }, WithAlpha(t.Accent, 0.85f));
                return;
            }
            float[] layout = WingLayouts[level - 1];
            for (int i = 0; i < spec.WingPairs; i++)
            {
                float tipX = layout[i * 3];
                float tipY = Ey + layout[i * 3 + 1];
                float y0 = Ey + layout[i * 3 + 2];
                Vector2[] blade =
                {
                    new Vector2(42f, y0 - 8f), new Vector2(58f, y0 + 5f),
                    new Vector2(tipX, tipY), new Vector2(tipX - 12f, tipY - 10f),
                    new Vector2(62f, y0 - 10f)
                };
                Color colour = i % 2 == 0 ? t.Accent : t.Primary;
                Color shadow = new Color(0.04f, 0.04f, 0.07f, 0.55f);
                d.Poly(Shifted(blade, -3f), shadow);
                d.Poly(Shifted(Mirrored(blade), -3f), shadow);
                d.Poly(blade, colour);
                d.Poly(Mirrored(blade), colour);
                Vector2[] shine =
                {
                    new Vector2(56f, y0 + 1f), new Vector2(tipX - 8f, tipY - 3f),
                    new Vector2(tipX - 15f, tipY - 7f), new Vector2(60f, y0 - 3f)
                };
                d.Poly(shine, WithAlpha(t.Bright, 0.55f));
                d.Poly(Mirrored(shine), WithAlpha(t.Bright, 0.55f));
            }
        }

        /// <summary>The ring ladder: nothing, a low arc the emblem sits in,
        /// side arcs that nearly close with a gem in each gap, a closed
        /// double ring, then a segmented halo standing clear of a thin
        /// ring. Drawn over the wing roots, under the emblem.</summary>
        private static void RingTier(Builder d, KillThemeSpec t, KillLevelSpec spec)
        {
            float r = spec.RingRadius;
            switch (spec.RingTier)
            {
                case 1:
                    d.Ring(0f, Ey, r, r + 3.5f, WithAlpha(t.Accent, 0.95f), 200f, 340f);
                    d.Diamond(0f, Ey - r - 2f, 5f, 7f, t.Accent);
                    break;
                case 2:
                    d.Ring(0f, Ey, r, r + 4f, WithAlpha(t.Accent, 0.95f), -68f, 68f);
                    d.Ring(0f, Ey, r, r + 4f, WithAlpha(t.Accent, 0.95f), 112f, 248f);
                    d.Diamond(0f, Ey + r + 4f, 6f, 9f, t.Bright);
                    d.Diamond(0f, Ey - r - 4f, 6f, 9f, t.Bright);
                    break;
                case 3:
                    d.Ring(0f, Ey, r + 6f, r + 8f, WithAlpha(t.Primary, 0.9f), 0f, 360f);
                    d.Ring(0f, Ey, r, r + 4.5f, WithAlpha(t.Bright, 0.95f), 0f, 360f);
                    for (int i = 0; i < 4; i++)
                    {
                        float angle = i * Mathf.PI * 0.5f;
                        float x = Mathf.Cos(angle);
                        float y = Mathf.Sin(angle);
                        // Cardinal spikes, point out, on the closed ring.
                        d.Poly(new[]
                        {
                            new Vector2(x * (r + 20f), Ey + y * (r + 20f)),
                            new Vector2(x * (r + 2f) - y * 7f, Ey + y * (r + 2f) + x * 7f),
                            new Vector2(x * (r + 2f) + y * 7f, Ey + y * (r + 2f) - x * 7f)
                        }, t.Accent);
                        d.Circle(x * (r + 2f), Ey + y * (r + 2f), 4f, t.Bright);
                    }
                    break;
                case 4:
                    d.Ring(0f, Ey, 61f, 63.5f, WithAlpha(t.Bright, 0.9f), 0f, 360f);
                    for (int i = 0; i < 8; i++)
                        d.Ring(0f, Ey, r, r + 5f,
                            WithAlpha(i % 2 == 0 ? t.Bright : t.Accent, 0.95f),
                            i * 45f + 6f, i * 45f + 39f);
                    break;
            }
        }

        /// <summary>Five's crown: five spikes over the halo, tallest in the
        /// middle, on a band. Behind the headshot marker when both show,
        /// and wider than it, so neither hides the other.</summary>
        private static void Crown(Builder d, KillThemeSpec t, KillLevelSpec spec)
        {
            if (spec.CrownSpikes == 0)
                return;
            float[] heights = { 17f, 25f, 33f, 25f, 17f };
            for (int i = 0; i < spec.CrownSpikes; i++)
            {
                float x = (i - 2) * 23f;
                float baseY = Ey + 60f - Mathf.Abs(i - 2) * 5f;
                d.Poly(new[]
                {
                    new Vector2(x, baseY + heights[i]),
                    new Vector2(x + 8f, baseY), new Vector2(x - 8f, baseY)
                }, t.Accent);
                d.Poly(new[]
                {
                    new Vector2(x, baseY + heights[i]),
                    new Vector2(x + 3.5f, baseY + 2f), new Vector2(x - 1f, baseY + 2f)
                }, WithAlpha(t.Bright, 0.85f));
                d.Diamond(x, baseY + heights[i] + 5f, 3.5f, 5.5f, t.Bright);
            }
            d.Ring(0f, Ey, 57f, 62f, WithAlpha(t.Primary, 0.9f), 38f, 142f);
        }

        /// <summary>Converging rays behind everything: four short ones at
        /// four (the diagonals its ring spikes leave), eight long ones at
        /// five, so the finisher reads as light gathering in.</summary>
        private static void Rays(Builder d, KillThemeSpec t, KillLevelSpec spec)
        {
            if (spec.Rays == 0)
                return;
            bool five = spec.Rays > 4;
            for (int i = 0; i < spec.Rays; i++)
            {
                float angle = (five ? i * 45f + 22.5f : i * 90f + 45f) * Mathf.Deg2Rad;
                float x = Mathf.Cos(angle);
                float y = Mathf.Sin(angle);
                float inner = five ? 78f : 74f;
                float outer = five ? 112f : 94f;
                d.Line(x * inner, Ey + y * inner * 0.82f,
                    x * outer, Ey + y * outer * 0.82f, five ? 4.5f : 3.5f,
                    WithAlpha(t.Bright, five ? 0.75f : 0.55f));
            }
        }

        /// <summary>The middle of the emblem changes too: a gem at three, a
        /// bright gem in a ring at four, a lit eight-point star core at
        /// five. Small enough that the weapon's own emblem still reads
        /// around it.</summary>
        private static void Centre(Builder d, KillThemeSpec t, KillLevelSpec spec)
        {
            if (spec.CentreTier == 1)
            {
                d.Diamond(0f, Ey, 6.5f, 9f, WithAlpha(t.Dark, 0.85f));
                d.Diamond(0f, Ey, 4.5f, 7f, t.Bright);
            }
            else if (spec.CentreTier == 2)
            {
                d.Ring(0f, Ey, 13f, 15.5f, WithAlpha(t.Bright, 0.9f), 0f, 360f);
                d.Diamond(0f, Ey, 8f, 11f, WithAlpha(t.Dark, 0.9f));
                d.Diamond(0f, Ey, 6f, 9f, t.Bright);
                d.Diamond(0f, Ey, 2.8f, 4.5f, t.Primary);
            }
            else if (spec.CentreTier == 3)
            {
                d.GlowEllipse(0f, Ey, 34f, 34f, WithAlpha(t.Bright, 0.55f));
                Vector2[] star = new Vector2[16];
                for (int i = 0; i < star.Length; i++)
                {
                    float angle = (90f + i * 22.5f) * Mathf.Deg2Rad;
                    float radius = i % 2 == 0 ? 21f : 8.5f;
                    star[i] = new Vector2(Mathf.Cos(angle) * radius,
                        Ey + Mathf.Sin(angle) * radius);
                }
                d.Poly(Scaled(star, 0f, Ey, 1.18f), WithAlpha(t.Dark, 0.9f));
                d.Poly(star, t.Bright);
                d.Diamond(0f, Ey, 6f, 8.5f, t.Primary);
                d.Circle(0f, Ey, 3f, t.Bright);
            }
        }

        /// <summary>The count, always: level diamonds on a dark bar sized to
        /// them, bigger as the level climbs and bright at five, so the
        /// number survives a glance at any theme.</summary>
        private static void Pips(Builder d, KillThemeSpec t, int level,
            KillLevelSpec spec)
        {
            float spacing = 17f;
            float half = (level - 1) * spacing * 0.5f + 13f;
            d.Poly(new[]
            {
                new Vector2(-half, -44f), new Vector2(half, -44f),
                new Vector2(half - 6f, -64f), new Vector2(-half + 6f, -64f)
            }, new Color(0.04f, 0.04f, 0.07f, 0.78f));
            d.Line(-half, -44f, half, -44f, 2f, WithAlpha(t.Accent, 0.8f));
            for (int i = 0; i < level; i++)
            {
                float x = (i - (level - 1) * 0.5f) * spacing;
                float k = spec.PipScale * (level == 5 && i == 2 ? 1.25f : 1f);
                d.Diamond(x, -54f, 6.5f * k, 8.5f * k, WithAlpha(t.Dark, 0.9f));
                d.Diamond(x, -54f, 4.8f * k, 6.8f * k,
                    level < KillStreakLogic.MaxLevel ? t.Accent : t.Bright);
            }
        }

        private static void Headshot(Builder d)
        {
            float y = Ey + 66f;
            d.Diamond(0f, y, 13f, 16f, new Color(0.45f, 0.03f, 0.02f));
            d.Diamond(0f, y, 10f, 13f, new Color(0.92f, 0.12f, 0.08f));
            d.Diamond(0f, y, 4.5f, 7f, new Color(1f, 0.85f, 0.4f));
            for (int s = -1; s <= 1; s += 2)
                d.Poly(new[]
                {
                    new Vector2(s * 16f, y - 4f), new Vector2(s * 34f, y + 6f),
                    new Vector2(s * 36f, y + 1f), new Vector2(s * 18f, y - 10f)
                }, new Color(0.92f, 0.12f, 0.08f));
        }

        private static void Vandal(Builder d, KillThemeSpec t)
        {
            Vector2[] shield =
            {
                new Vector2(0f, Ey + 52f), new Vector2(34f, Ey + 38f),
                new Vector2(38f, Ey + 6f), new Vector2(26f, Ey - 30f),
                new Vector2(0f, Ey - 50f), new Vector2(-26f, Ey - 30f),
                new Vector2(-38f, Ey + 6f), new Vector2(-34f, Ey + 38f)
            };
            d.Poly(Scaled(shield, 0f, Ey, 1.10f), t.Accent);
            d.Poly(shield, t.Plate);
            d.Poly(Scaled(shield, 0f, Ey, 0.86f), t.Dark);
            Vector2[] flame =
            {
                new Vector2(0f, Ey + 38f), new Vector2(9f, Ey + 16f),
                new Vector2(16f, Ey + 20f), new Vector2(13f, Ey - 2f),
                new Vector2(18f, Ey - 6f), new Vector2(8f, Ey - 26f),
                new Vector2(0f, Ey - 34f), new Vector2(-8f, Ey - 26f),
                new Vector2(-18f, Ey - 6f), new Vector2(-13f, Ey - 2f),
                new Vector2(-16f, Ey + 20f), new Vector2(-9f, Ey + 16f)
            };
            d.Poly(flame, t.Primary);
            d.Poly(Scaled(flame, 0f, Ey - 2f, 0.62f), new Color(1f, 0.45f, 0.10f));
            d.Poly(Scaled(flame, 0f, Ey - 6f, 0.34f), t.Bright);
            d.Circle(0f, Ey + 46f, 2.6f, t.Accent);
            d.Circle(30f, Ey + 30f, 2.6f, t.Accent);
            d.Circle(-30f, Ey + 30f, 2.6f, t.Accent);
            d.Circle(22f, Ey - 26f, 2.6f, t.Accent);
            d.Circle(-22f, Ey - 26f, 2.6f, t.Accent);
            d.Line(-30f, Ey + 2f, -19f, Ey - 4f, 2f, WithAlpha(t.Primary, 0.8f));
            d.Line(30f, Ey + 8f, 20f, Ey + 2f, 2f, WithAlpha(t.Primary, 0.8f));
        }

        private static void Phantom(Builder d, KillThemeSpec t)
        {
            Vector2[] frame =
            {
                new Vector2(0f, Ey + 54f), new Vector2(30f, Ey + 34f),
                new Vector2(30f, Ey - 18f), new Vector2(0f, Ey - 46f),
                new Vector2(-30f, Ey - 18f), new Vector2(-30f, Ey + 34f)
            };
            d.Poly(Scaled(frame, 0f, Ey, 1.12f), t.Primary);
            d.Poly(frame, t.Plate);
            d.Poly(Scaled(frame, 0f, Ey, 0.84f), t.Dark);
            Vector2 top = new Vector2(0f, Ey + 40f);
            Vector2 bottom = new Vector2(0f, Ey - 36f);
            Vector2 left = new Vector2(-15f, Ey + 8f);
            Vector2 right = new Vector2(15f, Ey + 8f);
            Vector2 centre = new Vector2(0f, Ey + 8f);
            d.Poly(new[] { top, right, centre }, new Color(0.68f, 0.45f, 1f));
            d.Poly(new[] { top, centre, left }, new Color(0.45f, 0.24f, 0.88f));
            d.Poly(new[] { left, centre, bottom }, new Color(0.35f, 0.18f, 0.75f));
            d.Poly(new[] { centre, right, bottom }, new Color(0.58f, 0.36f, 0.98f));
            d.Poly(new[] { top, new Vector2(5f, Ey + 8f), centre },
                WithAlpha(t.Bright, 0.85f));
            d.Line(0f, Ey + 40f, 0f, Ey - 36f, 1.6f, WithAlpha(t.Bright, 0.7f));
            d.Ring(0f, Ey, 46f, 48.5f, WithAlpha(t.Accent, 0.9f), 115f, 205f);
            d.Ring(0f, Ey, 46f, 48.5f, WithAlpha(t.Accent, 0.9f), 295f, 385f);
            d.Circle(-40f, Ey + 26f, 3.2f, t.Bright);
            d.Circle(40f, Ey - 24f, 3.2f, t.Bright);
        }

        private static void Operator(Builder d, KillThemeSpec t)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                d.Poly(new[]
                {
                    new Vector2(s * 40f, Ey + 4f), new Vector2(s * 78f, Ey + 4f),
                    new Vector2(s * 86f, Ey), new Vector2(s * 78f, Ey - 4f),
                    new Vector2(s * 40f, Ey - 4f)
                }, WithAlpha(t.Accent, 0.9f));
                d.Poly(new[]
                {
                    new Vector2(s * 42f, Ey + 14f), new Vector2(s * 64f, Ey + 14f),
                    new Vector2(s * 58f, Ey + 9f), new Vector2(s * 42f, Ey + 9f)
                }, WithAlpha(t.Primary, 0.75f));
                d.Poly(new[]
                {
                    new Vector2(s * 42f, Ey - 14f), new Vector2(s * 64f, Ey - 14f),
                    new Vector2(s * 58f, Ey - 9f), new Vector2(s * 42f, Ey - 9f)
                }, WithAlpha(t.Primary, 0.75f));
            }
            d.Circle(0f, Ey, 47f, t.Primary);
            d.Circle(0f, Ey, 43f, t.Plate);
            d.Circle(0f, Ey, 36f, t.Dark);
            d.Ring(0f, Ey, 29f, 32f, t.Accent, 0f, 360f);
            for (int i = 0; i < 4; i++)
            {
                float angle = i * Mathf.PI * 0.5f;
                float x = Mathf.Cos(angle);
                float y = Mathf.Sin(angle);
                d.Line(x * 33f, Ey + y * 33f, x * 42f, Ey + y * 42f, 4.5f, t.Primary);
            }
            d.Circle(0f, Ey, 19f, WithAlpha(t.Primary, 0.55f));
            d.Circle(0f, Ey, 13f, t.Primary);
            d.Circle(0f, Ey, 7.5f, t.Accent);
            d.Circle(0f, Ey, 3.6f, t.Bright);
            d.Ring(0f, Ey, 50f, 52f, WithAlpha(t.Accent, 0.8f), 35f, 145f);
            d.Ring(0f, Ey, 50f, 52f, WithAlpha(t.Accent, 0.8f), 215f, 325f);
        }

        private static void Ghost(Builder d, KillThemeSpec t)
        {
            // A drop, narrow at the top: quiet next to the other five, on
            // purpose, and with no mark borrowed off a blurry reference.
            Vector2[] drop = new Vector2[48];
            for (int i = 0; i < drop.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / drop.Length;
                float sin = Mathf.Sin(angle);
                float narrow = 1f - 0.34f * Mathf.Max(0f, sin) * Mathf.Max(0f, sin);
                drop[i] = new Vector2(Mathf.Cos(angle) * 30f * narrow,
                    Ey + sin * 42f + (sin > 0f ? 6f * sin : 0f));
            }
            d.Poly(Scaled(drop, 0f, Ey, 1.12f), WithAlpha(t.Primary, 0.95f));
            d.Poly(drop, t.Plate);
            d.Poly(Scaled(drop, 0f, Ey, 0.84f), t.Dark);
            d.Circle(-3f, Ey + 2f, 17f, t.Accent);
            d.Circle(5f, Ey + 7f, 15f, t.Dark); // the bite that makes the crescent
            d.Circle(12f, Ey - 14f, 3f, t.Bright);
            float[] dots = { 40f, 54f, 66f, 76f };
            float[] fades = { 0.9f, 0.6f, 0.35f, 0.18f };
            for (int i = 0; i < dots.Length; i++)
            {
                d.Circle(dots[i], Ey - 2f, 3.4f - i * 0.5f, WithAlpha(t.Accent, fades[i]));
                d.Circle(-dots[i], Ey - 2f, 3.4f - i * 0.5f, WithAlpha(t.Accent, fades[i]));
            }
        }

        private static void Sheriff(Builder d, KillThemeSpec t)
        {
            Vector2[] star = new Vector2[16];
            for (int i = 0; i < star.Length; i++)
            {
                float angle = (90f + i * 22.5f) * Mathf.Deg2Rad;
                float radius = i % 2 != 0 ? 24f : (i / 2) % 2 == 0 ? 52f : 40f;
                star[i] = new Vector2(Mathf.Cos(angle) * radius,
                    Ey + Mathf.Sin(angle) * radius);
            }
            d.Poly(Scaled(star, 0f, Ey, 1.08f), t.Primary);
            d.Poly(star, t.Plate);
            Vector2[] inner = new Vector2[16];
            for (int i = 0; i < inner.Length; i++)
            {
                float angle = (112.5f + i * 22.5f) * Mathf.Deg2Rad;
                float radius = i % 2 == 0 ? 30f : 17f;
                inner[i] = new Vector2(Mathf.Cos(angle) * radius,
                    Ey + Mathf.Sin(angle) * radius);
            }
            d.Poly(inner, WithAlpha(t.Accent, 0.9f));
            Vector2[] hex = new Vector2[6];
            for (int i = 0; i < hex.Length; i++)
            {
                float angle = (90f + i * 60f) * Mathf.Deg2Rad;
                hex[i] = new Vector2(Mathf.Cos(angle) * 17f,
                    Ey + Mathf.Sin(angle) * 17f);
            }
            d.Poly(hex, t.Dark);
            d.Poly(Scaled(hex, 0f, Ey, 0.72f), t.Primary);
            d.Diamond(0f, Ey, 6f, 9f, t.Bright);
            for (int i = 0; i < 4; i++)
            {
                float angle = (45f + i * 90f) * Mathf.Deg2Rad;
                d.Circle(Mathf.Cos(angle) * 44f, Ey + Mathf.Sin(angle) * 44f,
                    2.6f, t.Primary);
            }
        }

        private static void Knife(Builder d, KillThemeSpec t)
        {
            Vector2[] plate =
            {
                new Vector2(0f, Ey + 50f), new Vector2(44f, Ey + 8f),
                new Vector2(0f, Ey - 44f), new Vector2(-44f, Ey + 8f)
            };
            d.Poly(Scaled(plate, 0f, Ey, 1.10f), t.Primary);
            d.Poly(plate, t.Plate);
            d.Poly(Scaled(plate, 0f, Ey, 0.85f), t.Dark);
            d.Line(-56f, Ey - 30f, 56f, Ey + 40f, 4.5f, WithAlpha(t.Accent, 0.85f));
            d.Line(-56f, Ey - 30f, 56f, Ey + 40f, 2f, WithAlpha(t.Bright, 0.95f));
            Vector2[] spine =
            {
                new Vector2(42f, Ey + 46f), new Vector2(28f, Ey + 24f),
                new Vector2(12f, Ey + 4f), new Vector2(-4f, Ey - 12f),
                new Vector2(-16f, Ey - 20f)
            };
            d.Poly(Joined(spine, new[]
            {
                new Vector2(0f, Ey - 30f), new Vector2(16f, Ey - 14f),
                new Vector2(28f, Ey + 4f), new Vector2(36f, Ey + 22f)
            }), new Color(0.72f, 0.80f, 1f));
            d.Poly(Joined(spine, new[]
            {
                new Vector2(-10f, Ey - 25f), new Vector2(3f, Ey - 18f),
                new Vector2(19f, Ey - 2f), new Vector2(32f, Ey + 17f)
            }), new Color(0.94f, 0.96f, 1f));
            for (int i = 0; i < spine.Length - 1; i++)
                d.Line(spine[i].x, spine[i].y, spine[i + 1].x, spine[i + 1].y,
                    3.4f, t.Primary);
            d.Line(-20f, Ey - 14f, -2f, Ey - 34f, 5.5f, t.Primary);
            d.Line(-12f, Ey - 24f, -30f, Ey - 38f, 9f, new Color(0.42f, 0.28f, 0.10f));
            d.Line(-18f, Ey - 26f, -13f, Ey - 33f, 2.4f, t.Primary);
            d.Line(-24f, Ey - 31f, -19f, Ey - 38f, 2.4f, t.Primary);
            d.Circle(-31f, Ey - 39f, 4.6f, t.Primary);
            d.Diamond(44f, Ey + 50f, 4f, 7f, t.Bright);
        }

        private static Vector2[] Scaled(Vector2[] points, float cx, float cy, float k)
        {
            Vector2[] result = new Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
                result[i] = new Vector2(cx + (points[i].x - cx) * k,
                    cy + (points[i].y - cy) * k);
            return result;
        }

        private static Vector2[] Mirrored(Vector2[] points)
        {
            Vector2[] result = new Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 p = points[points.Length - 1 - i];
                result[i] = new Vector2(-p.x, p.y);
            }
            return result;
        }

        private static Vector2[] Shifted(Vector2[] points, float dy)
        {
            Vector2[] result = new Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
                result[i] = new Vector2(points[i].x, points[i].y + dy);
            return result;
        }

        private static Vector2[] Joined(Vector2[] a, Vector2[] b)
        {
            Vector2[] result = new Vector2[a.Length + b.Length];
            a.CopyTo(result, 0);
            b.CopyTo(result, a.Length);
            return result;
        }

        /// <summary>
        /// Startup-only geometry building: lists, ear clipping for the
        /// concave emblems (flame, star, blade), and the primitives the
        /// cloud-side preview mirrors in Python, so what was looked at
        /// before shipping is what is drawn here.
        /// </summary>
        internal sealed class Builder
        {
            private readonly List<Vector2> _vertices = new List<Vector2>();
            private readonly List<Color> _colours = new List<Color>();
            private readonly List<int> _triangles = new List<int>();

            public Geometry Finish()
            {
                return new Geometry
                {
                    Vertices = _vertices.ToArray(),
                    Colours = _colours.ToArray(),
                    Triangles = _triangles.ToArray()
                };
            }

            private int Add(Vector2 point, Color colour)
            {
                _vertices.Add(point);
                _colours.Add(colour);
                return _vertices.Count - 1;
            }

            private void Triangle(int a, int b, int c)
            {
                _triangles.Add(a);
                _triangles.Add(b);
                _triangles.Add(c);
            }

            public void Poly(Vector2[] points, Color colour)
            {
                if (points == null || points.Length < 3)
                    return;
                int[] ids = new int[points.Length];
                for (int i = 0; i < points.Length; i++)
                    ids[i] = Add(points[i], colour);

                List<int> order = new List<int>();
                for (int i = 0; i < points.Length; i++)
                    order.Add(i);
                if (SignedArea(points) < 0f)
                    order.Reverse();

                // Ear clipping, once per badge at startup. The guard is for
                // a degenerate polygon, not for speed: the worst here is
                // the Ghost's 48-point drop.
                int guard = points.Length * points.Length + 16;
                while (order.Count > 3 && guard-- > 0)
                {
                    bool clipped = false;
                    for (int i = 0; i < order.Count; i++)
                    {
                        int a = order[(i + order.Count - 1) % order.Count];
                        int b = order[i];
                        int c = order[(i + 1) % order.Count];
                        if (Cross(points[a], points[b], points[c]) <= 0f)
                            continue; // reflex or straight: not an ear
                        bool empty = true;
                        for (int j = 0; j < order.Count && empty; j++)
                        {
                            int p = order[j];
                            if (p != a && p != b && p != c &&
                                Inside(points[p], points[a], points[b], points[c]))
                                empty = false;
                        }
                        if (!empty)
                            continue;
                        Triangle(ids[a], ids[b], ids[c]);
                        order.RemoveAt(i);
                        clipped = true;
                        break;
                    }
                    if (!clipped)
                        break;
                }
                if (order.Count == 3)
                    Triangle(ids[order[0]], ids[order[1]], ids[order[2]]);
            }

            private static float SignedArea(Vector2[] points)
            {
                float area = 0f;
                for (int i = 0; i < points.Length; i++)
                {
                    Vector2 a = points[i];
                    Vector2 b = points[(i + 1) % points.Length];
                    area += a.x * b.y - b.x * a.y;
                }
                return area * 0.5f;
            }

            private static float Cross(Vector2 a, Vector2 b, Vector2 c)
            {
                return (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
            }

            private static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
            {
                return Cross(a, b, p) > 0f && Cross(b, c, p) > 0f &&
                       Cross(c, a, p) > 0f;
            }

            public void Circle(float x, float y, float radius, Color colour)
            {
                const int segments = 40;
                int centre = Add(new Vector2(x, y), colour);
                int first = _vertices.Count;
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    Add(new Vector2(x + Mathf.Cos(angle) * radius,
                        y + Mathf.Sin(angle) * radius), colour);
                }
                for (int i = 0; i < segments; i++)
                    Triangle(centre, first + i, first + (i + 1) % segments);
            }

            /// <summary>A fan whose rim is transparent: vertex interpolation
            /// does the falloff, so the glow has no edge and no texture.</summary>
            public void GlowEllipse(float x, float y, float rx, float ry, Color colour)
            {
                const int segments = 48;
                int centre = Add(new Vector2(x, y), colour);
                Color rim = colour;
                rim.a = 0f;
                int first = _vertices.Count;
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    Add(new Vector2(x + Mathf.Cos(angle) * rx,
                        y + Mathf.Sin(angle) * ry), rim);
                }
                for (int i = 0; i < segments; i++)
                    Triangle(centre, first + i, first + (i + 1) % segments);
            }

            public void Ring(float x, float y, float inner, float outer, Color colour,
                float fromDegrees, float toDegrees)
            {
                int segments = Mathf.Max(3,
                    Mathf.RoundToInt(64f * Mathf.Abs(toDegrees - fromDegrees) / 360f));
                int first = _vertices.Count;
                for (int i = 0; i <= segments; i++)
                {
                    float angle = Mathf.Lerp(fromDegrees, toDegrees,
                        i / (float)segments) * Mathf.Deg2Rad;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    Add(new Vector2(x + cos * inner, y + sin * inner), colour);
                    Add(new Vector2(x + cos * outer, y + sin * outer), colour);
                }
                for (int i = 0; i < segments; i++)
                {
                    int a = first + i * 2;
                    Triangle(a, a + 1, a + 3);
                    Triangle(a + 3, a + 2, a);
                }
            }

            public void Line(float x0, float y0, float x1, float y1, float width,
                Color colour)
            {
                Vector2 direction = new Vector2(x1 - x0, y1 - y0);
                if (direction.sqrMagnitude < 0.0001f)
                    return;
                Vector2 normal = new Vector2(-direction.y, direction.x).normalized *
                    (width * 0.5f);
                Vector2 a = new Vector2(x0, y0);
                Vector2 b = new Vector2(x1, y1);
                Poly(new[] { a - normal, a + normal, b + normal, b - normal }, colour);
            }

            public void Diamond(float x, float y, float w, float h, Color colour)
            {
                Poly(new[]
                {
                    new Vector2(x, y + h), new Vector2(x + w, y),
                    new Vector2(x, y - h), new Vector2(x - w, y)
                }, colour);
            }
        }

        /// <summary>The entrance flash's geometry: a thin ring and four
        /// sparks, white, tinted and scaled by the HUD, its own graphic
        /// so it can expand while the emblem settles.</summary>
        internal static Geometry FlashGeometry()
        {
            Builder d = new Builder();
            d.Ring(0f, Ey, 56f, 59f, Color.white, 0f, 360f);
            d.Ring(0f, Ey, 66f, 67.5f, new Color(1f, 1f, 1f, 0.55f), 0f, 360f);
            for (int i = 0; i < 4; i++)
            {
                float angle = (45f + i * 90f) * Mathf.Deg2Rad;
                float x = Mathf.Cos(angle);
                float y = Mathf.Sin(angle);
                d.Line(x * 62f, Ey + y * 62f, x * 82f, Ey + y * 82f, 3.5f, Color.white);
            }
            return d.Finish();
        }

        internal static void Populate(VertexHelper vh, Geometry geometry)
        {
            vh.Clear();
            for (int i = 0; i < geometry.Vertices.Length; i++)
                vh.AddVert(geometry.Vertices[i], geometry.Colours[i], Vector2.zero);
            for (int i = 0; i < geometry.Triangles.Length; i += 3)
                vh.AddTriangle(geometry.Triangles[i], geometry.Triangles[i + 1],
                    geometry.Triangles[i + 2]);
        }
    }

    /// <summary>The ring that flashes out of the badge as it lands. The HUD
    /// tints it with the theme and animates scale and alpha; the mesh is
    /// built once and never changes.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class KillBadgeFlash : MaskableGraphic
    {
        private static KillBadge.Geometry _geometry;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            if (_geometry == null)
                _geometry = KillBadge.FlashGeometry();
            KillBadge.Populate(vh, _geometry);
        }
    }
}
