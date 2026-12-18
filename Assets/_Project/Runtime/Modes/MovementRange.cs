using System;
using System.Globalization;
using System.Text;
using System.Collections.Generic;
using FpsTraining.Maps;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>
    /// The original movement test range (2026-12-16): one geometry
    /// source for the exe's lazy copy west of the arenas and the real
    /// Movement_Range scene at the origin, so the two doors can never
    /// drift into two different ranges. Local metres, spawn south
    /// (-Z) looking north, floor top exactly y 0:
    ///
    /// - centre: a flat 50 m lane, a bold line and a floor label every
    ///   5 m, and a quiet 5 m grid over the whole slab;
    /// - west, south to north: platforms 0.3 / 0.5 / 0.75 / 1 / 1.25 /
    ///   1.5 m, ramps 20 / 30 / 45 / 50 degrees to the same 2.2 m top
    ///   (the 50 is there to be slid off, not climbed), a 0.2 m-rise
    ///   staircase and a 3.2 m ladder tower;
    /// - east: 1 / 2 / 3 / 4 m gaps between 1 m run-ups and landings
    ///   at the same height, a 1.4 m crouch tunnel and a 1.0 m door.
    ///
    /// Every number a player is asked to judge is on a sign or painted
    /// on the floor, and every solid is exactly the size its sign says:
    /// paint, signs, posts and the ladder's rails and rungs carry no
    /// collider at all (the ladder visuals are also on Ignore Raycast),
    /// so nothing decorative can stop a capsule, a step probe or a
    /// climb. The ladder itself is the core contract's data-only
    /// LadderVolume: centre line on the tower's south face, outward
    /// -Z, top exit on the tower roof.
    ///
    /// Materials are generated and listed, Dockyard's way, because a
    /// scene file cannot keep a runtime material; boxes are Unity's
    /// built-in cube (ramps included, rotated), so there are no
    /// generated meshes or textures to persist. Lettering is a
    /// world-space canvas in the game's dynamic OS font, as the range
    /// distance boards already do; MovementRangeLabels re-applies that
    /// font when a saved scene wakes, because an OS font is not an
    /// asset a scene can hold.
    /// </summary>
    public static class MovementRangeLayout
    {
        public const float BoundsX = 28f;
        public const float BoundsZ = 30f;
        public static readonly Vector3 Spawn = new Vector3(0f, 0.05f, -26f);

        // The measured lane: 0 m at z -25, 50 m at z 25.
        public const float LaneStartZ = -25f;
        public const float LaneEndZ = 25f;
        public const float LaneHalfWidth = 3f;
        public const float MarkSpacing = 5f;

        public static readonly float[] PlatformHeights =
            { 0.3f, 0.5f, 0.75f, 1f, 1.25f, 1.5f };
        public static readonly float[] PlatformX =
            { -24.5f, -21.1f, -17.7f, -14.3f, -10.9f, -7.5f };
        public const float PlatformZ = -16f;
        public const float PlatformWidth = 2.6f;
        public const float PlatformDepth = 3f;

        public static readonly float[] RampDegrees = { 20f, 30f, 45f, 50f };
        public static readonly float[] RampX = { -22.5f, -17.5f, -12.5f, -7.5f };
        public const float RampToeZ = -6f;
        public const float RampTopHeight = 2.2f;
        public const float RampWidth = 3.2f;
        public const float RampPlatformDepth = 2.6f;

        /// <summary>Horizontal run of a ramp, toe to top edge.</summary>
        public static float RampRun(float degrees)
        {
            return RampTopHeight / Mathf.Tan(degrees * Mathf.Deg2Rad);
        }

        public static readonly float[] GapWidths = { 1f, 2f, 3f, 4f };
        public static readonly float[] GapX = { 8f, 13f, 18f, 23f };
        public const float GapLaneWidth = 3f;
        public const float GapTopHeight = 1f;
        public const float GapRampToeZ = -26f;
        public const float GapRunUpStartZ = -22f;
        /// <summary>The takeoff edge; the landing starts one gap north.</summary>
        public const float GapTakeoffZ = -10f;
        public const float GapLandingDepth = 5f;

        public const float StairsX = -19f;
        public const float StairsWidth = 3.4f;
        public const float StairsStartZ = 8f;
        public const int StairSteps = 12;
        public const float StairRise = 0.2f;
        public const float StairTread = 0.4f;
        public const float StairsTopHeight = StairSteps * StairRise; // 2.4
        public const float StairsPlatformDepth = 3.2f;

        public const float LadderX = -9f;
        /// <summary>The tower's south face, and the ladder centre line.</summary>
        public const float LadderFaceZ = 11f;
        public const float LadderTopHeight = 3.2f;
        public const float LadderTowerWidth = 5f;
        public const float LadderTowerDepth = 4.5f;
        public static readonly Vector3 LadderTopExit =
            new Vector3(LadderX, LadderTopHeight, LadderFaceZ + 0.65f);

        public const float TunnelX = 18f;
        public const float TunnelStartZ = 6f;
        public const float TunnelEndZ = 13f;
        public const float TunnelClearHeight = 1.4f;
        public const float TunnelClearWidth = 2.4f;

        public const float DoorX = 18f;
        public const float DoorWallZ = 20f;
        public const float DoorWidth = 1f;
        public const float DoorClearHeight = 2.4f;
        public const float DoorWallHeight = 3.2f;
        public const float DoorWallWestX = 6f;
    }

    /// <summary>One built range. Coordinates are local to Root; callers
    /// go through ToWorld / ToLocal instead of adding offsets by hand.</summary>
    public sealed class MovementRangeInstance
    {
        public Transform Root;
        public LadderVolume Ladder;
        public readonly List<Material> GeneratedMaterials = new List<Material>();

        public Vector3 Offset { get { return Root != null ? Root.position : Vector3.zero; } }

        public Vector3 ToWorld(Vector3 local)
        {
            return Root != null ? Root.TransformPoint(local) : local;
        }

        public Vector3 ToLocal(Vector3 world)
        {
            return Root != null ? Root.InverseTransformPoint(world) : world;
        }
    }


    public static class MovementRangeBuilder
    {
        public static MovementRangeInstance Build(Transform parent, Vector3 offset)
        {
            return new Builder().Build(parent, offset);
        }

        private sealed class Builder
        {
            private readonly MovementRangeInstance _range = new MovementRangeInstance();
            private readonly Dictionary<string, Material> _materials =
                new Dictionary<string, Material>();
            private Transform _geometry;
            private Transform _paint;
            private Transform _signs;

            private Material Floor { get { return Lit("Floor", new Color(0.47f, 0.48f, 0.46f), 0.05f); } }
            private Material Lane { get { return Lit("Lane", new Color(0.15f, 0.18f, 0.21f), 0.1f); } }
            private Material Wall { get { return Lit("Wall", new Color(0.34f, 0.38f, 0.43f), 0.08f); } }
            private Material Concrete { get { return Lit("Concrete", new Color(0.57f, 0.58f, 0.55f), 0.08f); } }
            private Material Teal { get { return Lit("Teal", new Color(0.02f, 0.44f, 0.41f), 0.2f); } }
            private Material Orange { get { return Lit("Orange", new Color(0.84f, 0.37f, 0.07f), 0.2f); } }
            private Material Blue { get { return Lit("Blue", new Color(0.11f, 0.31f, 0.60f), 0.2f); } }
            private Material Yellow { get { return Lit("Yellow", new Color(0.88f, 0.66f, 0.09f), 0.2f); } }
            private Material Red { get { return Lit("Red", new Color(0.66f, 0.11f, 0.09f), 0.2f); } }
            private Material SignBoard { get { return Lit("Sign", new Color(0.05f, 0.07f, 0.09f), 0.25f); } }
            private Material Steel { get { return Lit("Steel", new Color(0.24f, 0.27f, 0.31f), 0.5f); } }
            private Material PaintWhite { get { return Lit("Paint", new Color(0.84f, 0.85f, 0.81f), 0.1f); } }
            private Material Grid { get { return Lit("Grid", new Color(0.37f, 0.38f, 0.37f), 0.05f); } }

            public MovementRangeInstance Build(Transform parent, Vector3 offset)
            {
                GameObject root = new GameObject("Movement_Range");
                if (parent != null)
                    root.transform.SetParent(parent, false);
                root.transform.localPosition = offset;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;
                root.AddComponent<MovementRangeLabels>();
                _range.Root = root.transform;
                _geometry = Child(root.transform, "Geometry");
                _paint = Child(root.transform, "Paint");
                _signs = Child(root.transform, "Signs");

                BuildSlabAndLane();
                BuildPlatforms();
                BuildRamps();
                BuildGaps();
                BuildStairs();
                BuildLadder();
                BuildTunnel();
                BuildDoor();
                FeelTestRange.Build(root.transform);
                // The name on the north wall, over the end of the lane.
                Sign("Title", "移动测试场", new Vector3(0f, 3.1f,
                    MovementRangeLayout.BoundsZ - 0.15f), 6.4f, 1.1f, false);
                Physics.SyncTransforms();
                return _range;
            }

            private static Transform Child(Transform parent, string name)
            {
                GameObject go = new GameObject(name);
                go.transform.SetParent(parent, false);
                return go.transform;
            }

            // ---- stations -------------------------------------------------

            private void BuildSlabAndLane()
            {
                float x = MovementRangeLayout.BoundsX;
                float z = MovementRangeLayout.BoundsZ;
                Solid("Floor", new Vector3(0f, -0.25f, 0f),
                    new Vector3(x * 2f + 1.2f, 0.5f, z * 2f + 1.2f),
                    Floor, SurfaceType.Concrete);
                // Perimeter, inner faces on the bounds, 4 m: higher than
                // the ladder roof plus a jump is not the claim - the
                // tower stands 15 m from the nearest wall, so nothing
                // here can be left except by a menu.
                Solid("WallWest", new Vector3(-x - 0.3f, 2f, 0f),
                    new Vector3(0.6f, 4f, z * 2f + 1.2f), Wall, SurfaceType.Concrete);
                Solid("WallEast", new Vector3(x + 0.3f, 2f, 0f),
                    new Vector3(0.6f, 4f, z * 2f + 1.2f), Wall, SurfaceType.Concrete);
                Solid("WallSouth", new Vector3(0f, 2f, -z - 0.3f),
                    new Vector3(x * 2f, 4f, 0.6f), Wall, SurfaceType.Concrete);
                Solid("WallNorth", new Vector3(0f, 2f, z + 0.3f),
                    new Vector3(x * 2f, 4f, 0.6f), Wall, SurfaceType.Concrete);
                Visual("CopingWest", new Vector3(-x - 0.3f, 4.06f, 0f),
                    new Vector3(0.72f, 0.12f, z * 2f + 1.2f), Teal);
                Visual("CopingEast", new Vector3(x + 0.3f, 4.06f, 0f),
                    new Vector3(0.72f, 0.12f, z * 2f + 1.2f), Teal);
                Visual("CopingSouth", new Vector3(0f, 4.06f, -z - 0.3f),
                    new Vector3(x * 2f, 0.12f, 0.72f), Teal);
                Visual("CopingNorth", new Vector3(0f, 4.06f, z + 0.3f),
                    new Vector3(x * 2f, 0.12f, 0.72f), Teal);

                // The quiet 5 m grid over the whole slab, then the lane
                // over it. Paint sits a few millimetres proud and has no
                // collider, so the floor the motor feels is one plane.
                for (float at = -25f; at <= 25.01f; at += MovementRangeLayout.MarkSpacing)
                {
                    Visual("GridX", new Vector3(at, 0.005f, 0f),
                        new Vector3(0.06f, 0.01f, z * 2f), Grid);
                    Visual("GridZ", new Vector3(0f, 0.006f, at),
                        new Vector3(x * 2f, 0.01f, 0.06f), Grid);
                }
                Visual("LaneSurface", new Vector3(0f, 0.009f, 0f),
                    new Vector3(MovementRangeLayout.LaneHalfWidth * 2f, 0.012f, 54f), Lane);
                Visual("LaneEdgeWest",
                    new Vector3(-MovementRangeLayout.LaneHalfWidth, 0.016f, 0f),
                    new Vector3(0.1f, 0.012f, 54f), Teal);
                Visual("LaneEdgeEast",
                    new Vector3(MovementRangeLayout.LaneHalfWidth, 0.016f, 0f),
                    new Vector3(0.1f, 0.012f, 54f), Teal);
                for (int i = 0; i <= 10; i++)
                {
                    float metres = i * MovementRangeLayout.MarkSpacing;
                    float lineZ = MovementRangeLayout.LaneStartZ + metres;
                    Visual("LaneLine " + metres.ToString("0") + "m",
                        new Vector3(0f, 0.018f, lineZ),
                        new Vector3(MovementRangeLayout.LaneHalfWidth * 2f, 0.012f,
                            i == 0 || i == 10 ? 0.22f : 0.12f),
                        i == 0 ? Orange : PaintWhite);
                    FloorText(metres.ToString("0") + " m",
                        new Vector3(4.3f, 0.02f, lineZ), 1.7f, 0.62f,
                        new Color(0.10f, 0.12f, 0.14f));
                }
                FloorText("直道 · 每 5 m", new Vector3(0f, 0.02f, -27.4f),
                    3.4f, 0.7f, new Color(0.10f, 0.12f, 0.14f));
            }

            private void BuildPlatforms()
            {
                for (int i = 0; i < MovementRangeLayout.PlatformHeights.Length; i++)
                {
                    float height = MovementRangeLayout.PlatformHeights[i];
                    float x = MovementRangeLayout.PlatformX[i];
                    string label = height.ToString("0.##") + " m";
                    Solid("Platform " + label,
                        new Vector3(x, height * 0.5f, MovementRangeLayout.PlatformZ),
                        new Vector3(MovementRangeLayout.PlatformWidth, height,
                            MovementRangeLayout.PlatformDepth),
                        Concrete, SurfaceType.Concrete);
                    // A coloured cap and front stripe, paint only: the
                    // collider top is the signed height exactly.
                    Visual("PlatformCap " + label,
                        new Vector3(x, height + 0.004f, MovementRangeLayout.PlatformZ),
                        new Vector3(MovementRangeLayout.PlatformWidth - 0.16f, 0.008f,
                            MovementRangeLayout.PlatformDepth - 0.16f),
                        height <= 0.4f ? Teal : height <= 1f ? Blue : Orange);
                    Sign("PlatformSign " + label, label,
                        new Vector3(x, 2.45f, MovementRangeLayout.PlatformZ + 2.3f),
                        2f, 0.78f, true);
                }
                FloorText("平台高度", new Vector3(-16f, 0.02f, -19.6f),
                    3.6f, 0.8f, new Color(0.10f, 0.12f, 0.14f));
            }

            private void BuildRamps()
            {
                for (int i = 0; i < MovementRangeLayout.RampDegrees.Length; i++)
                {
                    float degrees = MovementRangeLayout.RampDegrees[i];
                    float x = MovementRangeLayout.RampX[i];
                    float run = MovementRangeLayout.RampRun(degrees);
                    float topZ = MovementRangeLayout.RampToeZ + run;
                    bool steep = degrees > 45f;
                    RampNorth("Ramp " + degrees.ToString("0"), x,
                        MovementRangeLayout.RampToeZ, run,
                        MovementRangeLayout.RampTopHeight,
                        MovementRangeLayout.RampWidth,
                        steep ? Red : Concrete, SurfaceType.Concrete);
                    Solid("RampPlatform " + degrees.ToString("0"),
                        new Vector3(x, MovementRangeLayout.RampTopHeight * 0.5f,
                            topZ + MovementRangeLayout.RampPlatformDepth * 0.5f),
                        new Vector3(MovementRangeLayout.RampWidth,
                            MovementRangeLayout.RampTopHeight,
                            MovementRangeLayout.RampPlatformDepth),
                        Concrete, SurfaceType.Concrete);
                    Visual("RampCap " + degrees.ToString("0"),
                        new Vector3(x, MovementRangeLayout.RampTopHeight + 0.004f,
                            topZ + MovementRangeLayout.RampPlatformDepth * 0.5f),
                        new Vector3(MovementRangeLayout.RampWidth - 0.16f, 0.008f,
                            MovementRangeLayout.RampPlatformDepth - 0.16f),
                        steep ? Red : Teal);
                    Sign("RampSign " + degrees.ToString("0"),
                        degrees.ToString("0") + "°" + (steep ? " 滑" : ""),
                        new Vector3(x, 3.55f,
                            topZ + MovementRangeLayout.RampPlatformDepth + 0.7f),
                        2.1f, 0.82f, true);
                }
            }

            private void BuildGaps()
            {
                for (int i = 0; i < MovementRangeLayout.GapWidths.Length; i++)
                {
                    float gap = MovementRangeLayout.GapWidths[i];
                    float x = MovementRangeLayout.GapX[i];
                    string label = gap.ToString("0") + " m";
                    // Access ramp, run-up and landing all at one height,
                    // so the gap is the only variable. The 4 m is past a
                    // rifle's plain jump (5.4 m/s for about 0.7 s) and
                    // is the knife / crouch-jump question, signed as such.
                    RampNorth("GapRamp " + label, x,
                        MovementRangeLayout.GapRampToeZ,
                        MovementRangeLayout.GapRunUpStartZ
                            - MovementRangeLayout.GapRampToeZ,
                        MovementRangeLayout.GapTopHeight,
                        MovementRangeLayout.GapLaneWidth,
                        Concrete, SurfaceType.Concrete);
                    float runUpDepth = MovementRangeLayout.GapTakeoffZ
                        - MovementRangeLayout.GapRunUpStartZ;
                    Solid("GapRunUp " + label,
                        new Vector3(x, MovementRangeLayout.GapTopHeight * 0.5f,
                            MovementRangeLayout.GapRunUpStartZ + runUpDepth * 0.5f),
                        new Vector3(MovementRangeLayout.GapLaneWidth,
                            MovementRangeLayout.GapTopHeight, runUpDepth),
                        Concrete, SurfaceType.Concrete);
                    float landingZ = MovementRangeLayout.GapTakeoffZ + gap;
                    Solid("GapLanding " + label,
                        new Vector3(x, MovementRangeLayout.GapTopHeight * 0.5f,
                            landingZ + MovementRangeLayout.GapLandingDepth * 0.5f),
                        new Vector3(MovementRangeLayout.GapLaneWidth,
                            MovementRangeLayout.GapTopHeight,
                            MovementRangeLayout.GapLandingDepth),
                        Concrete, SurfaceType.Concrete);
                    // Takeoff and landing edges in orange, so the gap is
                    // measured between two lines a runner can see.
                    Visual("GapTakeoffEdge " + label,
                        new Vector3(x, MovementRangeLayout.GapTopHeight + 0.006f,
                            MovementRangeLayout.GapTakeoffZ - 0.11f),
                        new Vector3(MovementRangeLayout.GapLaneWidth, 0.012f, 0.22f),
                        Orange);
                    Visual("GapLandingEdge " + label,
                        new Vector3(x, MovementRangeLayout.GapTopHeight + 0.006f,
                            landingZ + 0.11f),
                        new Vector3(MovementRangeLayout.GapLaneWidth, 0.012f, 0.22f),
                        Orange);
                    FloorText("沟 " + label,
                        new Vector3(x, MovementRangeLayout.GapTopHeight + 0.02f,
                            MovementRangeLayout.GapTakeoffZ - 2.2f),
                        2.4f, 0.8f, new Color(0.10f, 0.12f, 0.14f));
                    Sign("GapSign " + label,
                        gap >= 4f ? "沟 4 m · 刀" : "沟 " + label,
                        new Vector3(x, 2.5f,
                            landingZ + MovementRangeLayout.GapLandingDepth + 0.7f),
                        2.5f, 0.8f, true);
                }
            }

            private void BuildStairs()
            {
                for (int i = 0; i < MovementRangeLayout.StairSteps; i++)
                {
                    float top = (i + 1) * MovementRangeLayout.StairRise;
                    Solid("Stair " + (i + 1),
                        new Vector3(MovementRangeLayout.StairsX, top * 0.5f,
                            MovementRangeLayout.StairsStartZ
                                + (i + 0.5f) * MovementRangeLayout.StairTread),
                        new Vector3(MovementRangeLayout.StairsWidth, top,
                            MovementRangeLayout.StairTread),
                        Concrete, SurfaceType.Concrete);
                    Visual("StairNosing " + (i + 1),
                        new Vector3(MovementRangeLayout.StairsX, top + 0.004f,
                            MovementRangeLayout.StairsStartZ
                                + i * MovementRangeLayout.StairTread + 0.05f),
                        new Vector3(MovementRangeLayout.StairsWidth - 0.12f,
                            0.008f, 0.1f), Yellow);
                }
                float topZ = MovementRangeLayout.StairsStartZ
                    + MovementRangeLayout.StairSteps * MovementRangeLayout.StairTread;
                Solid("StairsPlatform",
                    new Vector3(MovementRangeLayout.StairsX,
                        MovementRangeLayout.StairsTopHeight * 0.5f,
                        topZ + MovementRangeLayout.StairsPlatformDepth * 0.5f),
                    new Vector3(MovementRangeLayout.StairsWidth,
                        MovementRangeLayout.StairsTopHeight,
                        MovementRangeLayout.StairsPlatformDepth),
                    Concrete, SurfaceType.Concrete);
                Sign("StairsSign", "楼梯 0.2 m/级",
                    new Vector3(MovementRangeLayout.StairsX, 3.7f,
                        topZ + MovementRangeLayout.StairsPlatformDepth + 0.7f),
                    3.6f, 0.85f, true);
            }

            private void BuildLadder()
            {
                Solid("LadderTower",
                    new Vector3(MovementRangeLayout.LadderX,
                        MovementRangeLayout.LadderTopHeight * 0.5f,
                        MovementRangeLayout.LadderFaceZ
                            + MovementRangeLayout.LadderTowerDepth * 0.5f),
                    new Vector3(MovementRangeLayout.LadderTowerWidth,
                        MovementRangeLayout.LadderTopHeight,
                        MovementRangeLayout.LadderTowerDepth),
                    Concrete, SurfaceType.Concrete);
                Visual("LadderRoofCap",
                    new Vector3(MovementRangeLayout.LadderX,
                        MovementRangeLayout.LadderTopHeight + 0.004f,
                        MovementRangeLayout.LadderFaceZ
                            + MovementRangeLayout.LadderTowerDepth * 0.5f),
                    new Vector3(MovementRangeLayout.LadderTowerWidth - 0.16f, 0.008f,
                        MovementRangeLayout.LadderTowerDepth - 0.16f), Blue);

                // Rails and rungs are a picture of a ladder, never a
                // solid: no colliders, Ignore Raycast, so the motor's
                // climb line (a radius plus skin off the face) meets
                // nothing of its own ladder, and a shot passes too.
                Transform visuals = Child(_signs, "LadderVisuals");
                float railZ = MovementRangeLayout.LadderFaceZ - 0.18f;
                for (int side = -1; side <= 1; side += 2)
                {
                    GameObject rail = Box(visuals, "LadderRail",
                        new Vector3(MovementRangeLayout.LadderX + side * 0.32f,
                            MovementRangeLayout.LadderTopHeight * 0.5f + 0.25f, railZ),
                        new Vector3(0.06f, MovementRangeLayout.LadderTopHeight + 0.5f,
                            0.06f), Yellow, false);
                    rail.layer = GameLayers.IgnoreRaycast;
                }
                for (float y = 0.32f; y < MovementRangeLayout.LadderTopHeight; y += 0.36f)
                {
                    GameObject rung = Box(visuals, "LadderRung",
                        new Vector3(MovementRangeLayout.LadderX, y, railZ),
                        new Vector3(0.64f, 0.05f, 0.05f), Yellow, false);
                    rung.layer = GameLayers.IgnoreRaycast;
                }

                GameObject volume = new GameObject("LadderVolume");
                volume.transform.SetParent(_geometry, false);
                volume.transform.localPosition = new Vector3(
                    MovementRangeLayout.LadderX, 0f, MovementRangeLayout.LadderFaceZ);
                _range.Ladder = volume.AddComponent<LadderVolume>();
                // World space, as the contract states: the exe copy is
                // offset and the scene copy is not, and neither may
                // hand the motor the other one's ladder.
                _range.Ladder.Configure(
                    _range.ToWorld(new Vector3(MovementRangeLayout.LadderX, 0f,
                        MovementRangeLayout.LadderFaceZ)),
                    MovementRangeLayout.LadderTopHeight,
                    new Vector3(0f, 0f, -1f), 0.35f,
                    _range.ToWorld(MovementRangeLayout.LadderTopExit));
                Sign("LadderSign", "梯子 3.2 m · W/F",
                    new Vector3(MovementRangeLayout.LadderX, 4.45f,
                        MovementRangeLayout.LadderFaceZ
                            + MovementRangeLayout.LadderTowerDepth + 0.7f),
                    4f, 0.9f, true);
            }

            private void BuildTunnel()
            {
                float depth = MovementRangeLayout.TunnelEndZ
                    - MovementRangeLayout.TunnelStartZ;
                float centreZ = (MovementRangeLayout.TunnelStartZ
                    + MovementRangeLayout.TunnelEndZ) * 0.5f;
                float wallTop = MovementRangeLayout.TunnelClearHeight + 0.4f;
                for (int side = -1; side <= 1; side += 2)
                    Solid(side < 0 ? "TunnelWallWest" : "TunnelWallEast",
                        new Vector3(MovementRangeLayout.TunnelX
                                + side * (MovementRangeLayout.TunnelClearWidth * 0.5f + 0.2f),
                            wallTop * 0.5f, centreZ),
                        new Vector3(0.4f, wallTop, depth),
                        Concrete, SurfaceType.Concrete);
                // The underside is the signed 1.4 m exactly: a 1.3 m
                // crouched capsule passes, a 1.8 m standing one does not,
                // and the ceiling keeps the crouch until the far end.
                Solid("TunnelCeiling",
                    new Vector3(MovementRangeLayout.TunnelX,
                        MovementRangeLayout.TunnelClearHeight + 0.2f, centreZ),
                    new Vector3(MovementRangeLayout.TunnelClearWidth + 0.8f,
                        0.4f, depth),
                    Concrete, SurfaceType.Concrete);
                Visual("TunnelMouthBand",
                    new Vector3(MovementRangeLayout.TunnelX,
                        MovementRangeLayout.TunnelClearHeight + 0.2f,
                        MovementRangeLayout.TunnelStartZ - 0.04f),
                    new Vector3(MovementRangeLayout.TunnelClearWidth + 0.8f,
                        0.4f, 0.08f), Orange);
                Sign("TunnelSign", "矮通道 1.4 m",
                    new Vector3(MovementRangeLayout.TunnelX, 2.7f,
                        MovementRangeLayout.TunnelStartZ - 0.3f),
                    3.6f, 0.85f, true);
            }

            private void BuildDoor()
            {
                float west = MovementRangeLayout.DoorWallWestX;
                float doorWest = MovementRangeLayout.DoorX
                    - MovementRangeLayout.DoorWidth * 0.5f;
                float doorEast = MovementRangeLayout.DoorX
                    + MovementRangeLayout.DoorWidth * 0.5f;
                float east = MovementRangeLayout.BoundsX;
                float height = MovementRangeLayout.DoorWallHeight;
                Solid("DoorWallWest",
                    new Vector3((west + doorWest) * 0.5f, height * 0.5f,
                        MovementRangeLayout.DoorWallZ),
                    new Vector3(doorWest - west, height, 0.4f),
                    Wall, SurfaceType.Concrete);
                Solid("DoorWallEast",
                    new Vector3((doorEast + east) * 0.5f, height * 0.5f,
                        MovementRangeLayout.DoorWallZ),
                    new Vector3(east - doorEast, height, 0.4f),
                    Wall, SurfaceType.Concrete);
                float lintel = height - MovementRangeLayout.DoorClearHeight;
                Solid("DoorLintel",
                    new Vector3(MovementRangeLayout.DoorX,
                        MovementRangeLayout.DoorClearHeight + lintel * 0.5f,
                        MovementRangeLayout.DoorWallZ),
                    new Vector3(MovementRangeLayout.DoorWidth, lintel, 0.4f),
                    Wall, SurfaceType.Concrete);
                // Trim beside the opening, never in it: the clear width
                // between the two wall colliders is the signed 1.0 m.
                for (int side = -1; side <= 1; side += 2)
                    Visual("DoorTrim",
                        new Vector3(MovementRangeLayout.DoorX
                                + side * (MovementRangeLayout.DoorWidth * 0.5f + 0.07f),
                            MovementRangeLayout.DoorClearHeight * 0.5f,
                            MovementRangeLayout.DoorWallZ - 0.23f),
                        new Vector3(0.14f, MovementRangeLayout.DoorClearHeight, 0.06f),
                        Orange);
                Sign("DoorSign", "窄门 1.0 m",
                    new Vector3(MovementRangeLayout.DoorX,
                        MovementRangeLayout.DoorClearHeight + 0.4f,
                        MovementRangeLayout.DoorWallZ - 0.28f),
                    3f, 0.72f, false);
            }

            // ---- pieces ---------------------------------------------------

            /// <summary>A ramp rising north: the top surface runs from
            /// (toeZ, y 0) to (toeZ + run, height) exactly, so the angle
            /// a CapsuleCast meets is atan(height / run), not a picture
            /// of it. A rotated box sunk half its thickness under that
            /// surface; the toe below the slab and the end face behind
            /// the top platform are both out of the way.</summary>
            private void RampNorth(string name, float x, float toeZ, float run,
                float height, float width, Material material, SurfaceType surface)
            {
                const float thickness = 0.4f;
                float degrees = Mathf.Atan2(height, run) * Mathf.Rad2Deg;
                float slope = Mathf.Sqrt(run * run + height * height);
                float radians = degrees * Mathf.Deg2Rad;
                Vector3 normal = new Vector3(0f, Mathf.Cos(radians),
                    -Mathf.Sin(radians));
                Vector3 surfaceCentre = new Vector3(x, height * 0.5f,
                    toeZ + run * 0.5f);
                GameObject go = Box(_geometry, name,
                    surfaceCentre - normal * (thickness * 0.5f),
                    new Vector3(width, thickness, slope), material, true);
                // Negative X pitch raises +Z (positive looks down).
                go.transform.localRotation = Quaternion.Euler(-degrees, 0f, 0f);
                Tag(go, name, surface);
            }

            private GameObject Solid(string name, Vector3 centre, Vector3 size,
                Material material, SurfaceType surface)
            {
                GameObject go = Box(_geometry, name, centre, size, material, true);
                Tag(go, name, surface);
                return go;
            }

            private GameObject Visual(string name, Vector3 centre, Vector3 size,
                Material material)
            {
                return Box(_paint, name, centre, size, material, false);
            }

            private static void Tag(GameObject go, string id, SurfaceType surface)
            {
                SurfaceTag tag = go.AddComponent<SurfaceTag>();
                tag.Surface = surface;
                tag.GeometryId = id;
                tag.IncludeInNavMesh = false; // no bake here, and none pretended
                tag.BlocksSight = false;
                go.isStatic = true;
            }

            private static GameObject Box(Transform parent, string name,
                Vector3 centre, Vector3 size, Material material, bool collider)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name;
                go.transform.SetParent(parent, false);
                go.transform.localPosition = centre;
                go.transform.localScale = size;
                go.GetComponent<Renderer>().sharedMaterial = material;
                if (!collider)
                {
                    // Immediate even playing: Destroy is end-of-frame,
                    // and a hand-ticked motor (or a player entering the
                    // frame the range is built) met paint and ladder
                    // rungs as solids - measured 2026-12-16.
                    UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
                }
                return go;
            }

            /// <summary>An upright sign facing the spawn (a canvas is
            /// read from its -Z side, so identity faces south), on posts
            /// when it stands alone. No collider anywhere: a sign behind
            /// a platform must not catch the jump it is labelling.</summary>
            private void Sign(string name, string content, Vector3 centre,
                float width, float height, bool posts)
            {
                if (posts)
                    for (int side = -1; side <= 1; side += 2)
                        Box(_signs, name + "Post",
                            new Vector3(centre.x + side * (width * 0.5f - 0.18f),
                                centre.y * 0.5f, centre.z + 0.06f),
                            new Vector3(0.07f, centre.y, 0.07f), Steel, false);
                Box(_signs, name + "Board", centre,
                    new Vector3(width, height, 0.07f), SignBoard, false);
                Text3D(name, content, centre + new Vector3(0f, 0f, -0.055f),
                    Quaternion.identity, width - 0.12f, height - 0.08f, Color.white);
            }

            private void FloorText(string content, Vector3 at, float width,
                float height, Color colour)
            {
                // Flat, readable walking north, the distance pad's way.
                Text3D("FloorText " + content, content, at,
                    Quaternion.Euler(90f, 0f, 0f), width, height, colour);
            }

            private void Text3D(string name, string content, Vector3 at,
                Quaternion rotation, float width, float height, Color colour)
            {
                GameObject go = new GameObject(name);
                go.transform.SetParent(_signs, false);
                Canvas canvas = go.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                RectTransform rect = go.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(width * 1000f, height * 1000f);
                go.transform.localPosition = at;
                go.transform.localRotation = rotation;
                go.transform.localScale = Vector3.one * 0.001f;

                GameObject label = new GameObject("Label");
                label.transform.SetParent(go.transform, false);
                RectTransform labelRect = label.AddComponent<RectTransform>();
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = Vector2.zero;
                labelRect.offsetMax = Vector2.zero;
                Text text = label.AddComponent<Text>();
                text.font = UiFont.Load();
                // Rasterised large and fitted down, so a long Chinese
                // label shrinks onto its board instead of spilling off it.
                // Best-fit with wrapping wraps BEFORE it shrinks
                // (measured 2026-12-16: the ladder sign's W/F fell to
                // a second line behind the tower, the 4 m gap sign
                // wrapped too), so the size is also capped by the
                // board's width over the label's rough glyph units.
                float units = 0f;
                foreach (char c in content)
                    units += c > 127 ? 1f : c == ' ' ? 0.32f : 0.58f;
                text.fontSize = Mathf.RoundToInt(Mathf.Min(height * 720f,
                    width * 920f / Mathf.Max(1f, units)));
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 32;
                text.resizeTextMaxSize = text.fontSize;
                text.fontStyle = FontStyle.Bold;
                text.color = colour;
                text.alignment = TextAnchor.MiddleCenter;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.raycastTarget = false;
                text.text = content;
            }

            private Material Lit(string key, Color colour, float smoothness)
            {
                Material material;
                if (_materials.TryGetValue(key, out material))
                    return material;
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                    shader = Shader.Find("Universal Render Pipeline/Unlit");
                material = new Material(shader) { name = "Movement Range " + key };
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", colour);
                material.color = colour;
                if (material.HasProperty("_Smoothness"))
                    material.SetFloat("_Smoothness", smoothness);
                if (material.HasProperty("_Metallic"))
                    material.SetFloat("_Metallic", 0f);
                _materials[key] = material;
                _range.GeneratedMaterials.Add(material);
                return material;
            }
        }
    }

    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16, level0 corrupted).
    /// <summary>
    /// The exe door into the movement range, on the calibration wall's
    /// and Dockyard's terms: a main-menu button, geometry built lazily
    /// on first entry and cached for the run, and a plain range session
    /// underneath - eighteen unarmed targets 100 m east, no player
    /// health, no armed bot, the six registered modes and history
    /// untouched. The real Movement_Range scene is the same builder at
    /// the origin with a fly rig; this copy is the one judged on foot.
    ///
    /// Offset x -100, checked against the project as found 2026-12-16:
    /// the range's west treelines stand about x -29 to -39, the west
    /// ridge toe is at x -150, and everything else (arenas, calibration
    /// wall at 400, bot range, Dockyard at 771-828) is east, so the
    /// range at x -128..-72 touches nothing. Fog (75-330 m, sized for
    /// arenas) is off for the visit and restored exactly, as Dockyard
    /// does: this slab's diagonal is past 75 m and a hazed far sign
    /// would defeat the point. No second sun and no Volume.
    ///
    /// The debug panel (F4) is a readout, never a focus: no cursor, no
    /// ControlsLocked, the guns stay live. Its deceleration timer runs
    /// in FixedUpdate at -30, after the player's tick at -40, from the
    /// first tick the motor reports a deceleration tier - the motor's
    /// own verdict, not a guess from rendered frames. F8 runs the
    /// one-click stop test on a probe motor and prints it in the panel
    /// and the log; F5 stands the player back at the spawn. Tool keys
    /// are fixed and only read here, the calibration wall's caveat
    /// included: a game action rebound onto one does both things.
    /// </summary>
    [DefaultExecutionOrder(-30)]
    public sealed class MovementRange : MonoBehaviour
    {
        public static readonly Vector3 RangeOffset = new Vector3(-100f, 0f, 0f);

        [SerializeField] private ModeManager _modes;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private FirstPersonCamera _look;

        private MovementRangeInstance _instance;
        private bool _active;
        private bool _panelOn = true;
        private GameObject _panelRoot;
        private Text _panelText;
        private float _panelTimer;
        private MovementStopResult[] _results;
        private string _status = "F8 一键减速测试（全速→急停 / 松键 / 松键+静步）";

        private bool _decelRunning;
        private float _decelElapsed;
        private float _decelStartRatio;
        private float _decelHigh = -1f;
        private float _decelLow = -1f;
        private DecelerationMode _decelMode;
        private float _lastDecelSeconds = -1f;
        private float _lastDecelStart;
        private float _lastDecelHigh = -1f;
        private float _lastDecelLow = -1f;
        private DecelerationMode _lastDecelMode;
        private float _lastRatio;

        private bool _fogSaved;
        private bool _fogWasOn;
        private FogMode _fogMode;
        private Color _fogColour;
        private float _fogStart;
        private float _fogEnd;

        public bool IsActive { get { return _active; } }
        public MovementRangeInstance Instance { get { return _instance; } }
        public bool PanelVisible { get { return _panelOn; } }
        public MovementStopResult[] LastResults { get { return _results; } }
        public long BuildMilliseconds { get; private set; }

        public void Configure(ModeManager modes, PlayerMotor motor,
            FirstPersonCamera look)
        {
            _modes = modes;
            _motor = motor;
            _look = look;
        }

        private void Awake()
        {
            BuildPanel();
            _panelRoot.SetActive(false);
        }

        private void Start()
        {
            // Not Awake, for the bot probe's measured reason: by Start
            // every Awake has run and a mode can really be started. The
            // other probes keep the floor if flags are mixed.
            if (BotPerfProbe.Requested || DockyardProbes.PerfRequested
                    || DockyardProbes.CaptureRequested)
                return;
            if (MovementRangeProbes.CaptureRequested)
                gameObject.AddComponent<MovementRangeProbes>().Begin(this);
        }

        /// <summary>Menu button: start a range session if none is
        /// running, build on first entry, stand the player at the 0 m
        /// end of the lane facing the stations.</summary>
        public void Enter()
        {
            if (_modes == null || _motor == null || _look == null)
            {
                Debug.LogError("[MovementRange] Entry is not configured; " +
                    "RangeSceneBuilder wires modes, motor and look.");
                return;
            }
            if (_modes.Phase == ModePhase.Menu
                    || _modes.Phase == ModePhase.Results)
                _modes.StartMode(TrainingModeId.Range);
            EnsureBuilt();
            _active = true;
            _panelOn = true;
            _decelRunning = false;
            _lastRatio = 0f;
            PushFog();
            TeleportLocal(MovementRangeLayout.Spawn, 0f, 0f);
            Debug.Log("[MovementRange] Entered at offset " + RangeOffset +
                "; F4 panel, F8 one-click stop test, F5 spawn. " +
                "Plain range session underneath (18 unarmed targets, " +
                "no armed bots).");
        }

        private void EnsureBuilt()
        {
            if (_instance != null)
                return;
            System.Diagnostics.Stopwatch clock =
                System.Diagnostics.Stopwatch.StartNew();
            _instance = MovementRangeBuilder.Build(null, RangeOffset);
            clock.Stop();
            BuildMilliseconds = clock.ElapsedMilliseconds;
            Debug.Log("[MovementRange] Lazy build " + BuildMilliseconds +
                " ms (geometry, paint, signs).");
        }

        public void TeleportLocal(Vector3 local, float yawDegrees,
            float pitchDegrees)
        {
            EnsureBuilt();
            _motor.Teleport(_instance.ToWorld(local));
            _look.SetView(yawDegrees, pitchDegrees);
            _decelRunning = false;
            _lastRatio = 0f;
        }

        public void SetPanelVisible(bool visible)
        {
            _panelOn = visible;
            _panelTimer = 0f;
        }

        /// <summary>F8: all three stops from the current weapon's full
        /// run, in the panel and the log. Synchronous probe ticks, so
        /// the player, the session and the clock are untouched.</summary>
        public MovementStopResult[] RunStopTest()
        {
            EnsureBuilt();
            MovementConfig config = _motor.Config;
            _results = MovementStopProbe.RunAll(config,
                _instance.ToWorld(new Vector3(0f, 0.02f, -14f)),
                _motor.CurrentRunSpeed);
            StringBuilder log = new StringBuilder();
            log.Append("[MovementRange] Stop test, run speed ")
                .Append(_motor.CurrentRunSpeed.ToString("0.00",
                    CultureInfo.InvariantCulture))
                .Append(" m/s, 128 Hz tick-sampled (analytic table under each):");
            bool all = true;
            for (int i = 0; i < _results.Length; i++)
            {
                log.Append('\n').Append(MovementStopProbe.Line(_results[i], config));
                all = all && _results[i].Completed;
            }
            _status = all ? "减速测试完成 · F8 重测（换枪按新跑速）"
                : "减速测试未完成，看日志";
            if (all)
                Debug.Log(log.ToString());
            else
                Debug.LogError(log.ToString());
            _panelTimer = 0f;
            return _results;
        }

        public void Leave()
        {
            if (!_active)
                return;
            _active = false;
            _decelRunning = false;
            if (_panelRoot != null)
                _panelRoot.SetActive(false);
            PopFog();
        }

        private void Update()
        {
            if (!_active || _modes == null || _instance == null)
                return;
            // Leaving by any door, as the calibration wall and Dockyard
            // do it: menu, results, or a restart that put the player
            // back in an arena. The walls are 4 m, so outside the slab
            // plus a margin can only mean a teleport out.
            Vector3 local = _instance.ToLocal(_motor.SimulationPosition);
            if (_modes.Phase == ModePhase.Menu
                    || _modes.Phase == ModePhase.Results
                    || Mathf.Abs(local.x) > MovementRangeLayout.BoundsX + 12f
                    || Mathf.Abs(local.z) > MovementRangeLayout.BoundsZ + 12f)
            {
                Leave();
                return;
            }
            bool playing = _modes.Phase == ModePhase.Playing;
            if (_panelRoot.activeSelf != (playing && _panelOn))
                _panelRoot.SetActive(playing && _panelOn);
            if (!playing)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && !GameState.ControlsLocked)
            {
                if (keyboard.f4Key.wasPressedThisFrame)
                    SetPanelVisible(!_panelOn);
                else if (keyboard.f8Key.wasPressedThisFrame)
                    RunStopTest();
                else if (keyboard.f5Key.wasPressedThisFrame)
                    TeleportLocal(MovementRangeLayout.Spawn, 0f, 0f);
            }

            if (!_panelOn)
                return;
            _panelTimer -= Time.unscaledDeltaTime;
            if (_panelTimer <= 0f)
            {
                _panelTimer = 0.05f; // 20 Hz: a stop is over in 0.16 s
                _panelText.text = PanelLines();
            }
        }

        private void FixedUpdate()
        {
            if (!_active || _modes == null || GameState.IsPaused
                    || _modes.Phase != ModePhase.Playing)
                return;
            KinematicMotor motor = _motor.Motor;
            MovementConfig config = motor.Config;
            float ratio = motor.SpeedRatio;
            if (motor.DecelerationTier != DecelerationTier.None)
            {
                if (!_decelRunning)
                {
                    _decelRunning = true;
                    _decelElapsed = 0f;
                    _decelStartRatio = _lastRatio;
                    _decelMode = motor.LastDecelerationMode;
                    _decelHigh = -1f;
                    _decelLow = -1f;
                }
                _decelElapsed += Time.fixedDeltaTime;
                if (_decelHigh < 0f
                        && _decelStartRatio > config.DecelerationBandHighRatio
                        && ratio <= config.DecelerationBandHighRatio)
                    _decelHigh = _decelElapsed;
                if (_decelLow < 0f
                        && _decelStartRatio > config.DecelerationBandLowRatio
                        && ratio <= config.DecelerationBandLowRatio)
                    _decelLow = _decelElapsed;
            }
            else if (_decelRunning)
            {
                _decelRunning = false;
                _lastDecelSeconds = _decelElapsed;
                _lastDecelStart = _decelStartRatio;
                _lastDecelHigh = _decelHigh;
                _lastDecelLow = _decelLow;
                _lastDecelMode = _decelMode;
            }
            _lastRatio = ratio;
        }

        // ---- panel --------------------------------------------------------

        private string PanelLines()
        {
            KinematicMotor motor = _motor.Motor;
            MovementConfig config = motor.Config;
            Vector3 local = _instance.ToLocal(motor.SimulationPosition);
            StringBuilder text = new StringBuilder();
            text.Append(string.Format(CultureInfo.InvariantCulture,
                "移动测试场 · F4 面板 · F5 回出生\n" +
                "速度 {0:0.00} m/s（跑速 {1:0.00}）· r {2:0.000}\n" +
                "状态 {3} · 误差系数 {4:0.000}（r≤{5:0.00} 为 0）\n" +
                "减速档 {6} · 方式 {7} · tagging ×{8:0.00}\n" +
                "垂直 {9:+0.00;-0.00;0.00} m/s · 滞空 {10:0.000}s · 胶囊 {11:0.00} m\n" +
                "地面 {12} · 可开火 {13} · 位置 {14:0.0}, {15:0.0}, {16:0.0}\n",
                motor.HorizontalSpeed, motor.CurrentRunSpeed, motor.SpeedRatio,
                StateName(motor.State), motor.MovementErrorCoefficient,
                config.ErrorFreeSpeedRatio, TierName(motor.DecelerationTier),
                MovementStopProbe.ModeName(motor.LastDecelerationMode),
                motor.TaggingMultiplier, motor.VerticalVelocity,
                motor.IsAirborne ? motor.AirTime : motor.LastAirTime,
                motor.CapsuleHeight, motor.GroundSurface,
                motor.CanFire ? "是" : "否（梯子/锁）",
                local.x, local.y, local.z));
            text.Append(DecelLine(config)).Append('\n');
            text.Append(_status);
            if (_results != null)
                for (int i = 0; i < _results.Length; i++)
                    text.Append('\n').Append(
                        MovementStopProbe.Line(_results[i], config));
            text.Append("\n西 平台/斜坡/楼梯/梯子 · 东 沟/矮通道/窄门");
            return text.ToString();
        }

        private string DecelLine(MovementConfig config)
        {
            if (_decelRunning)
                return string.Format(CultureInfo.InvariantCulture,
                    "减速计时 {0:0.000}s 进行中（{1}，起点 r {2:0.000}{3}）",
                    _decelElapsed, MovementStopProbe.ModeName(_decelMode),
                    _decelStartRatio, Crossings(config, _decelHigh, _decelLow));
            if (_lastDecelSeconds < 0f)
                return "减速计时 —（跑起来再急停/松键）";
            return string.Format(CultureInfo.InvariantCulture,
                "减速计时 上次 {0:0.000}s（{1}，起点 r {2:0.000}{3}）",
                _lastDecelSeconds, MovementStopProbe.ModeName(_lastDecelMode),
                _lastDecelStart, Crossings(config, _lastDecelHigh, _lastDecelLow));
        }

        private static string Crossings(MovementConfig config, float high,
            float low)
        {
            string text = "";
            if (high >= 0f)
                text += string.Format(CultureInfo.InvariantCulture,
                    "，r{0:0.00} {1:0.000}s", config.DecelerationBandHighRatio, high);
            if (low >= 0f)
                text += string.Format(CultureInfo.InvariantCulture,
                    "，r{0:0.00} {1:0.000}s", config.DecelerationBandLowRatio, low);
            return text;
        }

        private static string StateName(MovementState state)
        {
            switch (state)
            {
                case MovementState.Walking: return "静步";
                case MovementState.Crouching: return "蹲";
                case MovementState.Airborne: return "空中";
                case MovementState.Ladder: return "梯子";
                default: return "站立/奔跑";
            }
        }

        private static string TierName(DecelerationTier tier)
        {
            switch (tier)
            {
                case DecelerationTier.High: return "高";
                case DecelerationTier.Mid: return "中";
                case DecelerationTier.Low: return "低";
                default: return "—";
            }
        }

        private void BuildPanel()
        {
            GameObject canvasGo = new GameObject("Movement Range Canvas");
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            Stage5.Ui5.RegisterScaler(scaler); // stage 5: one scaler rule

            GameObject panel = new GameObject("MovementRangePanel");
            panel.transform.SetParent(canvasGo.transform, false);
            Image image = panel.AddComponent<Image>();
            image.color = new Color(0.04f, 0.05f, 0.08f, 0.84f);
            image.raycastTarget = false;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-16f, -16f);
            // Measured on the exe screenshot 2026-12-16: 650x500 at 19
            // wrapped the release+walk line's tail and lost the last line.
            rect.sizeDelta = new Vector2(700f, 545f);
            _panelRoot = panel;

            GameObject textGo = new GameObject("MovementRangeLines");
            textGo.transform.SetParent(panel.transform, false);
            _panelText = textGo.AddComponent<Text>();
            _panelText.font = UiFont.Load();
            _panelText.fontSize = 18;
            _panelText.color = Color.white;
            _panelText.alignment = TextAnchor.UpperLeft;
            _panelText.lineSpacing = 1.35f;
            _panelText.raycastTarget = false;
            RectTransform textRect = _panelText.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(16f, 12f);
            textRect.offsetMax = new Vector2(-12f, -12f);
        }

        // ---- fog ----------------------------------------------------------

        private void PushFog()
        {
            if (!_fogSaved)
            {
                _fogSaved = true;
                _fogWasOn = RenderSettings.fog;
                _fogMode = RenderSettings.fogMode;
                _fogColour = RenderSettings.fogColor;
                _fogStart = RenderSettings.fogStartDistance;
                _fogEnd = RenderSettings.fogEndDistance;
            }
            RenderSettings.fog = false;
        }

        private void PopFog()
        {
            if (!_fogSaved)
                return;
            _fogSaved = false;
            RenderSettings.fog = _fogWasOn;
            RenderSettings.fogMode = _fogMode;
            RenderSettings.fogColor = _fogColour;
            RenderSettings.fogStartDistance = _fogStart;
            RenderSettings.fogEndDistance = _fogEnd;
        }
    }
}
