using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>
    /// The Vandal's ADS frame, as pure screen-space geometry: four thin
    /// gold corner runs of a wide, broken polygon about the exact centre
    /// of the screen, with a gap on every cardinal. There is deliberately
    /// no centre dot, tick or line in here. The shot is traced through
    /// the main camera's centre and the player's own crosshair already
    /// marks it, in whatever colour and shape they set; a second dot
    /// would either hide theirs or double it, so the frame only ever
    /// surrounds their crosshair and never touches it.
    ///
    /// Coordinates are the HUD canvas's own 1920x1080 reference units,
    /// origin at the centre, +Y up. The CanvasScaler scales uniformly
    /// (ScaleWithScreenSize never stretches one axis), so the polygon
    /// keeps its proportions at every aspect; only how much of the height
    /// it takes moves a little away from 16:9. This is the one definition
    /// of the shape: the uGUI graphic below triangulates it, the editor
    /// capture rasterises the same segments into its PNG (a
    /// ScreenSpaceOverlay canvas cannot be rendered into the capture's
    /// render texture), and validation walks the same array. Original
    /// proportions throughout - no sprite, texture or third-party art.
    /// </summary>
    public static class VandalAdsReticleLogic
    {
        public const float ReferenceHeight = 1080f;
        // 208 x 152 reference units: about a fifth of the screen's
        // height wide and a seventh tall, wide rather than round, so
        // the middle of the picture stays empty.
        public const float HalfWidth = 104f;
        public const float HalfHeight = 76f;
        // Half the opening left on the vertical cardinal (the top and
        // bottom runs start this far from centre) and on the horizontal
        // one (the side ticks stop this far from it). The side opening
        // is the wider of the two: targets cross sideways.
        public const float CardinalGapX = 18f;
        public const float CardinalGapY = 30f;
        // Where a top run turns into its diagonal, and where the
        // diagonal meets the side. The diagonal is the polygon's cut
        // corner; the side below it is only a short tick.
        public const float ShoulderX = 68f;
        public const float SideTopY = 48f;

        public const float CoreWidth = 2.4f;
        public const float GlowWidth = 5.5f;
        public static readonly Color CoreColour = new Color(1f, 0.84f, 0.42f, 0.95f);
        public static readonly Color GlowColour = new Color(1f, 0.68f, 0.18f, 0.20f);

        // The frame belongs to the last of the gun's travel: nothing
        // while the rifle is still coming up, full just before it
        // settles, and the same curve backwards on the way out, so
        // neither end pops. Driven by the viewmodel rig's own aim blend
        // - there is no timer here to drift from the gun.
        public const float FadeStart = 0.60f;
        public const float FadeFull = 0.95f;

        public struct Segment
        {
            public Vector2 A;
            public Vector2 B;

            public Segment(Vector2 a, Vector2 b)
            {
                A = a;
                B = b;
            }
        }

        /// <summary>Twelve segments: a top run, a cut corner and a side
        /// tick per quadrant, mirrored from the constants above so the
        /// four quadrants cannot disagree.</summary>
        public static readonly Segment[] Segments = BuildSegments();

        private static Segment[] BuildSegments()
        {
            List<Segment> segments = new List<Segment>();
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    Vector2 inner = new Vector2(sx * CardinalGapX, sy * HalfHeight);
                    Vector2 shoulder = new Vector2(sx * ShoulderX, sy * HalfHeight);
                    Vector2 side = new Vector2(sx * HalfWidth, sy * SideTopY);
                    Vector2 tick = new Vector2(sx * HalfWidth, sy * CardinalGapY);
                    segments.Add(new Segment(inner, shoulder));
                    segments.Add(new Segment(shoulder, side));
                    segments.Add(new Segment(side, tick));
                }
            }
            return segments.ToArray();
        }

        /// <summary>Only the unsuppressed rifle in ordinary ADS: the
        /// catalog's one sound per weapon, the same identity the kill
        /// themes read, so the Phantom, pistols, scope and knife can
        /// never wear this frame however the catalog is ordered.</summary>
        public static bool AppliesTo(WeaponSound sound, WeaponAimMode aimMode)
        {
            return sound == WeaponSound.Rifle && aimMode == WeaponAimMode.Ads;
        }

        /// <summary>Frame opacity for one aim blend, 0 to 1, smooth at
        /// both ends. Junk in is nothing showing, never a stuck frame.</summary>
        public static float AlphaAt(float aimBlend)
        {
            if (float.IsNaN(aimBlend))
                return 0f;
            float u = Mathf.Clamp01((aimBlend - FadeStart) / (FadeFull - FadeStart));
            return u * u * (3f - 2f * u);
        }

        /// <summary>Distance from a point to one segment, in reference
        /// units. The capture's rasteriser and validation's
        /// centre-is-empty check share it with the geometry.</summary>
        public static float DistanceToSegment(Vector2 point, Segment segment)
        {
            Vector2 run = segment.B - segment.A;
            float lengthSquared = run.sqrMagnitude;
            if (lengthSquared < 0.0001f)
                return Vector2.Distance(point, segment.A);
            float u = Mathf.Clamp01(Vector2.Dot(point - segment.A, run) / lengthSquared);
            return Vector2.Distance(point, segment.A + run * u);
        }
    }

    /// <summary>
    /// The frame as uGUI geometry, in the KillBadge manner: a wide, faint
    /// pass under a thin bright one, triangulated from
    /// <see cref="VandalAdsReticleLogic.Segments"/> about the rect's
    /// centre. The HUD anchors that centre to the screen's and animates
    /// only Graphic.color's alpha, so a frame costs no triangulation and
    /// no allocation. Leave the colour's rgb white.
    /// </summary>
    public sealed class VandalAdsReticle : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            // Glow first, whole, so a corner's bright run is never
            // painted over by its neighbour's halo.
            AddPass(vh, VandalAdsReticleLogic.GlowWidth,
                VandalAdsReticleLogic.GlowColour);
            AddPass(vh, VandalAdsReticleLogic.CoreWidth,
                VandalAdsReticleLogic.CoreColour);
        }

        private static void AddPass(VertexHelper vh, float width, Color colour)
        {
            VandalAdsReticleLogic.Segment[] segments = VandalAdsReticleLogic.Segments;
            for (int i = 0; i < segments.Length; i++)
                AddSegment(vh, segments[i], width, colour);
        }

        /// <summary>One run as a quad, lengthened half a width at each
        /// end so a turn meets square instead of leaving a notch on its
        /// outside.</summary>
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
    }
}
