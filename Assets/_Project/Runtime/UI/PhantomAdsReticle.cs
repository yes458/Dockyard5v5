using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>
    /// The Phantom's ADS arch, as pure screen-space geometry: a thin
    /// rose-violet horseshoe about the exact centre of the screen -
    /// flatter across the top than a circle, drawing in as it comes
    /// down the sides, and open across the whole bottom - with a small
    /// diamond at the crown, a slightly larger one at each lower end,
    /// a tiny star on the centre itself and a fine stem dropping from
    /// under that star toward the top of the rifle.
    ///
    /// The centre is the one deliberate difference from the Vandal's
    /// empty frame, and it is handled by coincidence, not competition:
    /// the arch is centred on (0,0), the centre star is centred on
    /// (0,0), and the shot is traced through the main camera's centre,
    /// so there is only ever one centre on screen. The HUD builds this
    /// under the player's crosshair and never reads, hides or moves
    /// that crosshair, so their own mark is always the top thing there;
    /// the star is small and dimmer than the arch, and the stem starts
    /// a clear gap below it, so neither can smear the middle.
    ///
    /// Coordinates are the HUD canvas's own 1920x1080 reference units,
    /// origin at the centre, +Y up, sized off the height alone: the
    /// CanvasScaler scales uniformly, so the arch keeps its proportions
    /// at every aspect and no width was ever inferred from a cropped
    /// picture. This is the one definition of the shape: the uGUI
    /// graphic below triangulates it, the editor capture rasterises the
    /// same segments and stars into its PNG, and validation walks the
    /// same arrays. Original proportions throughout - no sprite,
    /// texture or third-party art, and the colours are kept well under
    /// the blown-out glow a dark-scene reference shows, because a halo
    /// that bright would eat the target it surrounds.
    /// </summary>
    public static class PhantomAdsReticleLogic
    {
        public const float ReferenceHeight = 1080f;
        // 224 wide and 122 from centre to crown in reference units,
        // enlarged 2026-12-15 (v7): crown to the lower ends is
        // 122 * (1 + sin 50) = 216 units, a fifth of the 1080
        // reference height - the share the player's picture gives
        // the arch, where the v6 166 read as a small ring over a
        // trinket. Still open across the bottom and thin, so it is
        // an arch over the rifle, not a scope.
        public const float HalfWidth = 112f;
        public const float CrownY = 122f;
        // The horseshoe, in three numbers. The arch runs from 50
        // degrees below the horizontal on one side, over the top, to
        // 50 below on the other, so the bottom 80 degrees are simply
        // not there. Above the centre the height is a fractional power
        // of the sine, which lifts the shoulders and flattens the
        // crown; below it the width draws in by SideDrawIn at the ends,
        // which is what makes it a horseshoe rather than an ellipse
        // with a piece missing.
        public const float EndAngleDegrees = 50f;
        public const float CrownFlatten = 0.82f;
        public const float SideDrawIn = 0.16f;
        public const int ArcSegments = 40;

        // The stem: a gap under the centre star, then a fine run down
        // to just short of where the rifle's ears project at rest
        // (about -109 in these units through the overlay lens). Screen
        // geometry and a 3D gun can never be welded - sway, bob and
        // kick move the gun alone - so the stem stops short on purpose
        // and points at the gun rather than claiming to touch it.
        public const float StemGapY = -14f;
        public const float StemBottomY = -100f;

        public const float CoreWidth = 3f;
        public const float GlowWidth = 11f;
        public static readonly Color CoreColour = new Color(0.98f, 0.62f, 1f, 0.92f);
        public static readonly Color GlowColour = new Color(0.78f, 0.25f, 1f, 0.30f);
        public static readonly Color StarColour = new Color(1f, 0.82f, 1f, 0.95f);
        // Dimmer than the rest: it sits under the player's crosshair.
        public static readonly Color CentreStarColour = new Color(0.98f, 0.70f, 1f, 0.75f);

        // The same late travel as the Vandal frame, driven by the same
        // viewmodel aim blend: nothing while the rifle is still coming
        // up, full just before it settles, the same curve back out.
        public const float FadeStart = 0.60f;
        public const float FadeFull = 0.95f;

        public struct Star
        {
            public Vector2 Centre;
            public float Radius;

            public Star(Vector2 centre, float radius)
            {
                Centre = centre;
                Radius = radius;
            }
        }

        /// <summary>The arch's own runs plus the stem last, in the
        /// Vandal frame's segment type so the capture's rasteriser and
        /// the distance check serve both shapes.</summary>
        public static readonly VandalAdsReticleLogic.Segment[] Segments =
            BuildSegments();

        /// <summary>Crown, the two lower ends (no smaller than the
        /// crown), and the centre last.</summary>
        public static readonly Star[] Stars = BuildStars();

        /// <summary>One point of the horseshoe. Angle 0 is to the
        /// right, 90 the crown; the arch itself runs -50 to 230.</summary>
        public static Vector2 ArcPoint(float angleDegrees)
        {
            float a = angleDegrees * Mathf.Deg2Rad;
            float sin = Mathf.Sin(a);
            float cos = Mathf.Cos(a);
            float x = HalfWidth * cos *
                (1f - SideDrawIn * Mathf.Clamp01(-sin));
            float y = sin >= 0f
                ? CrownY * Mathf.Pow(sin, CrownFlatten)
                : CrownY * sin;
            return new Vector2(x, y);
        }

        private static VandalAdsReticleLogic.Segment[] BuildSegments()
        {
            List<VandalAdsReticleLogic.Segment> segments =
                new List<VandalAdsReticleLogic.Segment>();
            float from = -EndAngleDegrees;
            float to = 180f + EndAngleDegrees;
            for (int i = 0; i < ArcSegments; i++)
            {
                float a0 = Mathf.Lerp(from, to, (float)i / ArcSegments);
                float a1 = Mathf.Lerp(from, to, (float)(i + 1) / ArcSegments);
                segments.Add(new VandalAdsReticleLogic.Segment(
                    ArcPoint(a0), ArcPoint(a1)));
            }
            segments.Add(new VandalAdsReticleLogic.Segment(
                new Vector2(0f, StemGapY), new Vector2(0f, StemBottomY)));
            return segments.ToArray();
        }

        private static Star[] BuildStars()
        {
            return new[]
            {
                new Star(ArcPoint(90f), 13f),
                new Star(ArcPoint(-EndAngleDegrees), 16f),
                new Star(ArcPoint(180f + EndAngleDegrees), 16f),
                new Star(Vector2.zero, 6.5f)
            };
        }

        /// <summary>A four-point sparkle as eight points, long points
        /// on the cardinals and a pinched waist between them. The
        /// graphic fans these and the capture tests pixels against
        /// them, so the two stars are the same star.</summary>
        public static Vector2[] StarPoints(Star star)
        {
            Vector2[] points = new Vector2[8];
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                float r = (i % 2 == 0) ? star.Radius : star.Radius * 0.26f;
                points[i] = star.Centre +
                    new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            }
            return points;
        }

        /// <summary>Only the suppressed rifle in ordinary ADS: the
        /// catalog's one sound per weapon, the same identity the kill
        /// themes and the Vandal frame read. Rifle and suppressed rifle
        /// are different values, so the gold frame and this arch can
        /// never both apply to one gun.</summary>
        public static bool AppliesTo(WeaponSound sound, WeaponAimMode aimMode)
        {
            return sound == WeaponSound.SuppressedRifle &&
                   aimMode == WeaponAimMode.Ads;
        }

        /// <summary>Arch opacity for one aim blend, 0 to 1, smooth at
        /// both ends. Junk in is nothing showing, never a stuck arch.</summary>
        public static float AlphaAt(float aimBlend)
        {
            if (float.IsNaN(aimBlend))
                return 0f;
            float u = Mathf.Clamp01((aimBlend - FadeStart) / (FadeFull - FadeStart));
            return u * u * (3f - 2f * u);
        }
    }

    /// <summary>
    /// The arch as uGUI geometry, in the Vandal frame's manner: a wide
    /// faint pass under a thin bright one, the stars fanned over both,
    /// all from <see cref="PhantomAdsReticleLogic"/> about the rect's
    /// centre. The HUD anchors that centre to the screen's and animates
    /// only Graphic.color's alpha. Leave the colour's rgb white.
    /// </summary>
    public sealed class PhantomAdsReticle : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            AddPass(vh, PhantomAdsReticleLogic.GlowWidth,
                PhantomAdsReticleLogic.GlowColour);
            AddPass(vh, PhantomAdsReticleLogic.CoreWidth,
                PhantomAdsReticleLogic.CoreColour);
            PhantomAdsReticleLogic.Star[] stars = PhantomAdsReticleLogic.Stars;
            for (int i = 0; i < stars.Length; i++)
                AddStar(vh, stars[i], i == stars.Length - 1
                    ? PhantomAdsReticleLogic.CentreStarColour
                    : PhantomAdsReticleLogic.StarColour);
        }

        private static void AddPass(VertexHelper vh, float width, Color colour)
        {
            VandalAdsReticleLogic.Segment[] segments =
                PhantomAdsReticleLogic.Segments;
            for (int i = 0; i < segments.Length; i++)
                AddSegment(vh, segments[i], width, colour);
        }

        /// <summary>One run as a quad, lengthened half a width at each
        /// end so the arch's forty short runs meet without notches.</summary>
        private static void AddSegment(VertexHelper vh,
            VandalAdsReticleLogic.Segment segment, float width, Color colour)
        {
            Vector2 run = segment.B - segment.A;
            if (run.sqrMagnitude < 0.0001f)
                return;
            Vector2 along = run.normalized;
            Vector2 across = new Vector2(-along.y, along.x) * (width * 0.5f);
            Vector2 a = segment.A - along * (width * 0.5f);
            Vector2 b = segment.B + along * (width * 0.5f);
            int first = vh.currentVertCount;
            vh.AddVert(a - across, colour, Vector2.zero);
            vh.AddVert(a + across, colour, Vector2.zero);
            vh.AddVert(b + across, colour, Vector2.zero);
            vh.AddVert(b - across, colour, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first, first + 2, first + 3);
        }

        private static void AddStar(VertexHelper vh,
            PhantomAdsReticleLogic.Star star, Color colour)
        {
            Vector2[] points = PhantomAdsReticleLogic.StarPoints(star);
            int first = vh.currentVertCount;
            vh.AddVert(star.Centre, colour, Vector2.zero);
            for (int i = 0; i < points.Length; i++)
                vh.AddVert(points[i], colour, Vector2.zero);
            for (int i = 0; i < points.Length; i++)
                vh.AddTriangle(first, first + 1 + i,
                    first + 1 + (i + 1) % points.Length);
        }
    }
}
