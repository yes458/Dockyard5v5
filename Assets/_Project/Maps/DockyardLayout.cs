using System;
using UnityEngine;

namespace FpsTraining.Maps
{
    /// <summary>A non-walkable roof slab. Roofs are never NavMesh bake
    /// sources and never sightline occluders at eye height; the ceiling
    /// height is asserted from this data instead. They live under their
    /// own root in a built instance so a top-down minimap or screenshot
    /// can hide them and actually see the warehouse floor.</summary>
    [Serializable]
    public struct RoofDef
    {
        public string Id;
        public MapRegion Region;
        public float X0;
        public float Z0;
        public float X1;
        public float Z1;

        public RoofDef(string id, MapRegion region, float x0, float z0,
            float x1, float z1)
        {
            Id = id;
            Region = region;
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
        }
    }

    /// <summary>A high warehouse window strip. Glass exists so the
    /// surface catalogue is exercised by real geometry; it is above eye
    /// height, not a bake source and not an occluder.</summary>
    [Serializable]
    public struct GlassDef
    {
        public string Id;
        public float X0;
        public float Z0;
        public float X1;
        public float Z1;
        public float Y0;
        public float Y1;

        public GlassDef(string id, float x0, float z0, float x1, float z1,
            float y0, float y1)
        {
            Id = id;
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            Y0 = y0;
            Y1 = y1;
        }
    }

    /// <summary>
    /// Dockyard as pure data: an original container-yard greybox, no
    /// borrowed map, name or artwork. Attackers south, defenders north,
    /// A west and open (long lane, raised platform, back corner), B east
    /// and closed (roofed warehouse, S-bend tunnel). Mid is deliberately
    /// not a straight street: an east lane, a cross hall and a west lane
    /// of container rows, because a straight mid measured about 74 m
    /// spawn-to-site through the link and the route table needs at
    /// least 81. That offset is the map's one structural trick and the
    /// route numbers in the stage report come from walking this data,
    /// not from the sketch that preceded it.
    ///
    /// Contract, spelled out because the plan review was right that a
    /// flat union alone can lie:
    /// - WalkableRects are level-0 net footprint on a 0.5 m grid. Walls
    ///   are built wholly outside the union, 0.5 m thick, so a 3 m lane
    ///   keeps 3 m. Two walkable areas never come closer than 2 m, so
    ///   outward walls cannot reach a neighbouring lane. The builder
    ///   only ever emits wall cells outside the union, by construction.
    /// - The only raised level is the A platform (3 m), joined by one
    ///   explicit ramp connector: low edge east, high edge west against
    ///   the platform, 7 m run for 3 m rise (about 23 degrees, inside
    ///   the 45 degree controller limit and the NavMesh slope). There
    ///   are no designed steps at all, so nothing sits at the 0.35 m
    ///   step-offset edge, and no ladder or off-mesh link in stage 1.
    /// - Roofs are non-walkable and excluded from the NavMesh bake;
    ///   ceiling underside is 4.5 m everywhere a roof exists.
    /// - Doorways are narrow union rects, named again in Chokes with a
    ///   declared width the validator re-measures. Lanes and doors are
    ///   at least 2.5 m clear; crouch cover is 1.25-1.3 m, standing
    ///   cover 2.0 m crates and 2.4 m containers.
    /// - NavMesh whitelist: floors, ramp, platform and every blocking
    ///   solid (walls, covers). Markers, triggers, barriers, roofs,
    ///   glass and signs stay out. Drop and jump links are off, so the
    ///   platform edge is not a baked shortcut.
    ///
    /// Tools/dockyard_layout_check.py parses the arrays below out of
    /// this file, so the cloud mirror and the game can never drift into
    /// two different maps. Keep one definition per line in the same
    /// shape when editing.
    /// </summary>
    public static class DockyardLayout
    {
        public const float CellSize = 0.5f;
        public const float WallThickness = 0.5f;
        public const float WallHeight = 5f;
        public const float CeilingHeight = 4.5f;
        public const float RoofSlabThickness = 0.3f;
        public const float PlatformHeight = 3f;

        // The capsule the map is sized for, matching MovementConfig as
        // read on 2026-12-16 (standing 1.8, radius 0.35, eye 1.62,
        // crouch eye 1.12, step offset 0.35, slope limit 45). Copied as
        // numbers, not referenced: Maps must not depend on Runtime, and
        // if the capsule ever changes this comment is the tripwire.
        public const float AgentRadius = 0.35f;
        public const float AgentHeight = 1.8f;
        public const float EyeHeight = 1.62f;
        public const float AgentClimb = 0.35f;
        public const float AgentSlopeDegrees = 45f;

        /// <summary>Rifle run speed, the route-timing yardstick. A knife
        /// is 6.75 m/s and a human also accelerates and corners, so
        /// metres / 5.4 is an ideal, labelled as one everywhere.</summary>
        public const float RunSpeed = 5.4f;

        public const float MinLaneWidth = 2.5f;
        public const float MaxSightline = 50f;
        public const float MaxALongSightline = 55f;

        // Footprint bounds of the union, for grids, bakes and the big map.
        public const float BoundsX0 = -29f;
        public const float BoundsZ0 = -47f;
        public const float BoundsX1 = 28f;
        public const float BoundsZ1 = 50f;

        /// <summary>Raised level of site A. Its footprint is inside the
        /// SiteA ground rect; the solid below it blocks ground movement
        /// and the top is walkable only through the ramp.</summary>
        public static readonly MapRect PlatformRect =
            new MapRect(MapRegion.SiteA, -29f, 19f, -23f, 25f);

        /// <summary>Ramp connector: low edge at X1 (east, ground), high
        /// edge at X0 (west, platform top), 2.5 m wide, 7 m run.</summary>
        public static readonly MapRect RampRect =
            new MapRect(MapRegion.SiteA, -23f, 22.5f, -16f, 25f);

        public static readonly RoofDef[] Roofs =
        {
            new RoofDef("SiteBWarehouseRoof", MapRegion.SiteB, 12f, 9f, 28f, 25f),
            new RoofDef("BTunnelRoofS", MapRegion.BTunnel, 23.5f, -26f, 26.5f, -13f),
            new RoofDef("BTunnelRoofJogS", MapRegion.BTunnel, 20.5f, -13f, 26.5f, -10f),
            new RoofDef("BTunnelRoofM", MapRegion.BTunnel, 20.5f, -10f, 23.5f, 1f),
            new RoofDef("BTunnelRoofJogN", MapRegion.BTunnel, 20.5f, 1f, 27.5f, 4f),
            new RoofDef("BTunnelRoofN", MapRegion.BTunnel, 24.5f, 4f, 27.5f, 9f),
        };

        public static readonly GlassDef[] Glass =
        {
            new GlassDef("SiteBGlassE1", 27.7f, 12f, 28f, 16f, 3.2f, 4.2f),
            new GlassDef("SiteBGlassE2", 27.7f, 18f, 28f, 22f, 3.2f, 4.2f),
            new GlassDef("SiteBGlassW1", 12f, 11f, 12.3f, 15f, 3.2f, 4.2f),
            new GlassDef("SiteBGlassW2", 12f, 20f, 12.3f, 24f, 3.2f, 4.2f),
        };

        public static readonly MapRect[] WalkableRects =
        {
            new MapRect(MapRegion.AtkSpawn, -8f, -47f, 8f, -39f),
            new MapRect(MapRegion.AtkYard, -13f, -39f, 13f, -27f),
            new MapRect(MapRegion.AtkYard, -28f, -30f, -13f, -26f),
            new MapRect(MapRegion.AtkYard, 13f, -30f, 27f, -26f),
            new MapRect(MapRegion.ALong, -28f, -26f, -23.5f, 9f),
            new MapRect(MapRegion.AShort, -16f, -4f, -13f, 9f),
            new MapRect(MapRegion.SiteA, -29f, 9f, -11f, 25f),
            new MapRect(MapRegion.Mid, 5f, -27f, 11f, -22f),
            new MapRect(MapRegion.Mid, 5f, -22f, 8f, -20f),
            new MapRect(MapRegion.Mid, 5f, -20f, 11f, -16f),
            new MapRect(MapRegion.Mid, -11f, -16f, 11f, -13f),
            new MapRect(MapRegion.Mid, -11f, -13f, -5f, -4f),
            new MapRect(MapRegion.MidLink, -16f, -4f, 17f, -0.5f),
            new MapRect(MapRegion.Mid, -3f, -0.5f, 3f, 8f),
            new MapRect(MapRegion.Mid, 0f, 8f, 3f, 10f),
            new MapRect(MapRegion.Mid, -3f, 10f, 3f, 16f),
            new MapRect(MapRegion.Mid, -3f, 16f, 5f, 19f),
            new MapRect(MapRegion.Mid, -1f, 19f, 5f, 28f),
            new MapRect(MapRegion.BShort, 14f, -4f, 17f, 9f),
            new MapRect(MapRegion.BTunnel, 23.5f, -26f, 26.5f, -13f),
            new MapRect(MapRegion.BTunnel, 20.5f, -13f, 26.5f, -10f),
            new MapRect(MapRegion.BTunnel, 20.5f, -10f, 23.5f, 1f),
            new MapRect(MapRegion.BTunnel, 20.5f, 1f, 27.5f, 4f),
            new MapRect(MapRegion.BTunnel, 24.5f, 4f, 27.5f, 9f),
            new MapRect(MapRegion.SiteB, 12f, 9f, 28f, 25f),
            new MapRect(MapRegion.DefYard, -17f, 25f, -13f, 28f),
            new MapRect(MapRegion.DefYard, 13f, 25f, 17f, 28f),
            new MapRect(MapRegion.DefYard, -19f, 28f, 19f, 38f),
            new MapRect(MapRegion.DefYard, -4f, 38f, 4f, 42f),
            new MapRect(MapRegion.DefSpawn, -8f, 42f, 8f, 50f),
        };

        public static readonly CoverDef[] Covers =
        {
            new CoverDef("AtkYardContainerW", -12f, -39f, -8f, -37f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("AtkYardContainerE", 8f, -39f, 12f, -37f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("AtkYardContainerC", -3f, -30f, 3f, -27f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("AtkYardCrates", -2f, -34.5f, 2f, -33f, 1.25f, SurfaceType.Wood, 0f),
            new CoverDef("ALongCratesW", -28f, -12f, -26.5f, -9f, 1.25f, SurfaceType.Wood, 0f),
            new CoverDef("ALongCratesE", -25f, -1f, -23.5f, 2f, 1.25f, SurfaceType.Wood, 0f),
            new CoverDef("SiteAContainerLong", -26.5f, 13f, -22.5f, 15f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("SiteACratesC", -20f, 13.5f, -17f, 15f, 1.25f, SurfaceType.Wood, 0f),
            new CoverDef("SiteACrateTall", -17f, 13.5f, -15.5f, 15f, 2f, SurfaceType.Metal, 0f),
            new CoverDef("SiteAContainerE", -14f, 17f, -11f, 20f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("SiteABackWall", -19f, 19.2f, -16f, 20f, 1.3f, SurfaceType.Concrete, 0f),
            new CoverDef("SiteACrateWest", -29f, 17f, -27.5f, 19f, 2f, SurfaceType.Metal, 0f),
            new CoverDef("SiteAPlatformCrate", -27.5f, 22f, -25.5f, 23.5f, 1.25f, SurfaceType.Wood, 3f),
            new CoverDef("MidLowerCrates", 9f, -27f, 11f, -24.5f, 1.25f, SurfaceType.Wood, 0f),
            new CoverDef("MidWestCrates", -11f, -9.5f, -9f, -7f, 1.25f, SurfaceType.Wood, 0f),
            new CoverDef("MidNorthContainer", 1f, 12f, 3f, 15f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("MidUpperContainer", 3f, 22f, 5f, 25f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("MidLinkCrates", -6f, -4f, -4f, -3f, 1.25f, SurfaceType.Wood, 0f),
            new CoverDef("BTunnelCrateS", 24.5f, -11.5f, 26.5f, -10f, 2f, SurfaceType.Metal, 0f),
            new CoverDef("BTunnelCrateN", 20.5f, 2.5f, 22.5f, 4f, 2f, SurfaceType.Metal, 0f),
            new CoverDef("SiteBContainerE", 23f, 11.5f, 25.5f, 16.5f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("SiteBContainerBack", 15f, 20f, 21f, 22f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("SiteBCratesC", 17f, 13.5f, 20f, 15f, 1.25f, SurfaceType.Wood, 0f),
            new CoverDef("SiteBCrateTall", 20f, 13.5f, 21.5f, 15f, 2f, SurfaceType.Metal, 0f),
            new CoverDef("SiteBCratesW", 12f, 16f, 14f, 19f, 1.3f, SurfaceType.Wood, 0f),
            new CoverDef("SiteBPillarW", 15.7f, 16.7f, 16.3f, 17.3f, 4.5f, SurfaceType.Metal, 0f),
            new CoverDef("SiteBPillarE", 23.7f, 19.7f, 24.3f, 20.3f, 4.5f, SurfaceType.Metal, 0f),
            new CoverDef("DefYardContainerC", -3f, 31f, 3f, 33f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("DefYardCratesW", -14f, 35f, -10f, 36.5f, 1.25f, SurfaceType.Wood, 0f),
            new CoverDef("DefYardCratesE", 10f, 35f, 14f, 36.5f, 1.25f, SurfaceType.Wood, 0f),
            new CoverDef("DefYardContainerW", -19f, 33f, -16f, 36f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("DefYardContainerE", 16f, 33f, 19f, 36f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("DefYardContainerMW", -13f, 30.5f, -8f, 33f, 2.4f, SurfaceType.Container, 0f),
            new CoverDef("DefYardContainerME", 8f, 30.5f, 13f, 33f, 2.4f, SurfaceType.Container, 0f),
            // Wallbang design panels (PenetrationDesignPoints A1/B1):
            // thin partitions inside the sites, real cover with a real
            // measured thickness. The A office partition leaves a
            // 2.35 m corridor on its east side; the B warehouse sheet
            // leaves a 1 m west gap and the whole east side open, so
            // neither seals its site (narrow-neck check proves it).
            new CoverDef("SiteAOfficePartition", -13.5f, 12f, -13.35f, 15f, 2.4f, SurfaceType.Wood, 0f),
            new CoverDef("SiteBWarehouseSheet", 13f, 11.15f, 16f, 11.27f, 2.4f, SurfaceType.Metal, 0f),
        };

        public static readonly ChokeDef[] Chokes =
        {
            new ChokeDef("ALongLane", -25.75f, -5f, ChokeAxis.X, 4.5f),
            new ChokeDef("AShortLane", -14.5f, 2f, ChokeAxis.X, 3f),
            new ChokeDef("BShortLane", 15.5f, 2f, ChokeAxis.X, 3f),
            new ChokeDef("BTunnelSouth", 25f, -18f, ChokeAxis.X, 3f),
            new ChokeDef("BTunnelMiddle", 22f, -4f, ChokeAxis.X, 3f),
            new ChokeDef("BTunnelNorth", 26f, 6.5f, ChokeAxis.X, 3f),
            new ChokeDef("MidDoor1", 6.5f, -21f, ChokeAxis.X, 3f),
            new ChokeDef("MidDoor2", 1.5f, 9f, ChokeAxis.X, 3f),
            new ChokeDef("MidLinkLane", 10f, -2.25f, ChokeAxis.Z, 3.5f),
            new ChokeDef("MidCrossHall", 0f, -14.5f, ChokeAxis.Z, 3f),
            new ChokeDef("DefSpawnGate", 0f, 40f, ChokeAxis.X, 8f),
            new ChokeDef("ABackConnector", -15f, 26.5f, ChokeAxis.X, 4f),
            new ChokeDef("BBackConnector", 15f, 26.5f, ChokeAxis.X, 4f),
            new ChokeDef("WestArm", -20f, -28f, ChokeAxis.Z, 4f),
            new ChokeDef("EastArm", 20f, -28f, ChokeAxis.Z, 4f),
            new ChokeDef("APlatformRamp", -19.5f, 23.75f, ChokeAxis.Z, 2.5f),
        };

        public static readonly SpawnDef[] Spawns =
        {
            new SpawnDef(TeamId.Attack, 0, -4f, -43f, 0f),
            new SpawnDef(TeamId.Attack, 1, -2f, -43f, 0f),
            new SpawnDef(TeamId.Attack, 2, 0f, -43f, 0f),
            new SpawnDef(TeamId.Attack, 3, 2f, -43f, 0f),
            new SpawnDef(TeamId.Attack, 4, 4f, -43f, 0f),
            new SpawnDef(TeamId.Defense, 0, -4f, 46f, 180f),
            new SpawnDef(TeamId.Defense, 1, -2f, 46f, 180f),
            new SpawnDef(TeamId.Defense, 2, 0f, 46f, 180f),
            new SpawnDef(TeamId.Defense, 3, 2f, 46f, 180f),
            new SpawnDef(TeamId.Defense, 4, 4f, 46f, 180f),
        };

        public static readonly NodeDef[] Nodes =
        {
            new NodeDef("Hold_ALongExit", TacticalNodeType.HoldAngle, MapRegion.SiteA, TeamId.Defense, -21f, 0f, 12.5f, 234f, false, -21f, 12.5f),
            new NodeDef("Hold_AShortExit", TacticalNodeType.HoldAngle, MapRegion.SiteA, TeamId.Defense, -18f, 0f, 17.5f, 160f, false, -18f, 17.5f),
            new NodeDef("Hold_APlatform", TacticalNodeType.HoldAngle, MapRegion.SiteA, TeamId.Defense, -24.5f, 3f, 20.5f, 180f, false, -24.5f, 20.5f),
            new NodeDef("Hold_ABack", TacticalNodeType.HoldAngle, MapRegion.SiteA, TeamId.Defense, -12.5f, 0f, 23.5f, 225f, false, -12.5f, 23.5f),
            new NodeDef("Hold_BTunnelExit", TacticalNodeType.HoldAngle, MapRegion.SiteB, TeamId.Defense, 21.5f, 0f, 17.5f, 135f, false, 21.5f, 17.5f),
            new NodeDef("Hold_BShortExit", TacticalNodeType.HoldAngle, MapRegion.SiteB, TeamId.Defense, 18f, 0f, 17.5f, 190f, false, 18f, 17.5f),
            new NodeDef("Hold_BBack", TacticalNodeType.HoldAngle, MapRegion.SiteB, TeamId.Defense, 26.5f, 0f, 23.5f, 225f, false, 26.5f, 23.5f),
            new NodeDef("Hold_MidDoor2", TacticalNodeType.HoldAngle, MapRegion.Mid, TeamId.Defense, -1.5f, 0f, 13f, 170f, false, -1.5f, 13f),
            new NodeDef("Hold_MidLink", TacticalNodeType.HoldAngle, MapRegion.MidLink, TeamId.Attack, 6f, 0f, -2.25f, 270f, false, 6f, -2.25f),
            new NodeDef("Hold_ALongCrates", TacticalNodeType.HoldAngle, MapRegion.ALong, TeamId.Attack, -25.75f, 0f, -6f, 0f, false, -25.75f, -6f),
            new NodeDef("Peek_ALongCorner", TacticalNodeType.PeekPosition, MapRegion.ALong, TeamId.Attack, -24.5f, 0f, 5f, 0f, false, -26.5f, 7f),
            new NodeDef("Peek_AShortTop", TacticalNodeType.PeekPosition, MapRegion.AShort, TeamId.Attack, -14.5f, 0f, 6.5f, 0f, false, -14.5f, 9.5f),
            new NodeDef("Peek_BShortTop", TacticalNodeType.PeekPosition, MapRegion.BShort, TeamId.Attack, 15.5f, 0f, 6.5f, 0f, false, 15.5f, 9.5f),
            new NodeDef("Peek_BTunnelJogS", TacticalNodeType.PeekPosition, MapRegion.BTunnel, TeamId.Attack, 25f, 0f, -15f, 0f, false, 23f, -11.5f),
            new NodeDef("Peek_BTunnelJogN", TacticalNodeType.PeekPosition, MapRegion.BTunnel, TeamId.Attack, 22f, 0f, -1f, 0f, false, 24.5f, 2.5f),
            new NodeDef("Peek_MidDoor1", TacticalNodeType.PeekPosition, MapRegion.Mid, TeamId.Attack, 8.5f, 0f, -24f, 0f, false, 6.5f, -21f),
            new NodeDef("Peek_MidHall", TacticalNodeType.PeekPosition, MapRegion.Mid, TeamId.Attack, -8f, 0f, -14.5f, 0f, false, -8f, -11f),
            new NodeDef("Peek_ABackDoor", TacticalNodeType.PeekPosition, MapRegion.DefYard, TeamId.Defense, -15f, 0f, 29.5f, 180f, false, -15f, 26.5f),
            new NodeDef("Peek_BBackDoor", TacticalNodeType.PeekPosition, MapRegion.DefYard, TeamId.Defense, 15f, 0f, 29.5f, 180f, false, 15f, 26.5f),
            new NodeDef("Plant_AHidden", TacticalNodeType.PlantSpot, MapRegion.SiteA, TeamId.Attack, -24.5f, 0f, 16.5f, 0f, true, -24.5f, 16.5f),
            new NodeDef("Plant_ACenter", TacticalNodeType.PlantSpot, MapRegion.SiteA, TeamId.Attack, -19f, 0f, 17.5f, 0f, false, -19f, 17.5f),
            new NodeDef("Plant_ABack", TacticalNodeType.PlantSpot, MapRegion.SiteA, TeamId.Attack, -14f, 0f, 23f, 0f, false, -14f, 23f),
            new NodeDef("Plant_AEast", TacticalNodeType.PlantSpot, MapRegion.SiteA, TeamId.Attack, -14.5f, 0f, 12f, 0f, false, -14.5f, 12f),
            new NodeDef("Plant_BHidden", TacticalNodeType.PlantSpot, MapRegion.SiteB, TeamId.Attack, 18f, 0f, 23.5f, 0f, true, 18f, 23.5f),
            new NodeDef("Plant_BCenter", TacticalNodeType.PlantSpot, MapRegion.SiteB, TeamId.Attack, 19.5f, 0f, 17.5f, 0f, false, 19.5f, 17.5f),
            new NodeDef("Plant_BEast", TacticalNodeType.PlantSpot, MapRegion.SiteB, TeamId.Attack, 26.5f, 0f, 13f, 0f, false, 26.5f, 13f),
            new NodeDef("Plant_BWest", TacticalNodeType.PlantSpot, MapRegion.SiteB, TeamId.Attack, 14f, 0f, 12f, 0f, false, 14f, 12f),
            new NodeDef("Defuse_AWest", TacticalNodeType.DefuseSpot, MapRegion.SiteA, TeamId.Defense, -26f, 0f, 17.5f, 90f, false, -26f, 17.5f),
            new NodeDef("Defuse_AEast", TacticalNodeType.DefuseSpot, MapRegion.SiteA, TeamId.Defense, -15.5f, 0f, 18.5f, 270f, false, -15.5f, 18.5f),
            new NodeDef("Defuse_BWest", TacticalNodeType.DefuseSpot, MapRegion.SiteB, TeamId.Defense, 14f, 0f, 20.5f, 90f, false, 14f, 20.5f),
            new NodeDef("Defuse_BEast", TacticalNodeType.DefuseSpot, MapRegion.SiteB, TeamId.Defense, 26f, 0f, 18.5f, 270f, false, 26f, 18.5f),
            new NodeDef("Rotate_DefYardW", TacticalNodeType.RotatePath, MapRegion.DefYard, TeamId.Both, -15f, 0f, 29.5f, 90f, false, -15f, 29.5f),
            new NodeDef("Rotate_DefYardC", TacticalNodeType.RotatePath, MapRegion.DefYard, TeamId.Both, 0f, 0f, 29.5f, 90f, false, 0f, 29.5f),
            new NodeDef("Rotate_DefYardE", TacticalNodeType.RotatePath, MapRegion.DefYard, TeamId.Both, 15f, 0f, 29.5f, 90f, false, 15f, 29.5f),
            new NodeDef("Rotate_MidLinkW", TacticalNodeType.RotatePath, MapRegion.MidLink, TeamId.Both, -14.5f, 0f, -2.25f, 90f, false, -14.5f, -2.25f),
            new NodeDef("Rotate_MidLinkC", TacticalNodeType.RotatePath, MapRegion.MidLink, TeamId.Both, 0f, 0f, -2.25f, 90f, false, 0f, -2.25f),
            new NodeDef("Rotate_MidLinkE", TacticalNodeType.RotatePath, MapRegion.MidLink, TeamId.Both, 15.5f, 0f, -2.25f, 90f, false, 15.5f, -2.25f),
            new NodeDef("Rotate_AtkYard", TacticalNodeType.RotatePath, MapRegion.AtkYard, TeamId.Attack, 0f, 0f, -36.5f, 90f, false, 0f, -36.5f),
            new NodeDef("Cover_ALongW", TacticalNodeType.CoverNode, MapRegion.ALong, TeamId.Both, -26.5f, 0f, -13.5f, 0f, false, -26.5f, -13.5f),
            new NodeDef("Cover_SiteACenter", TacticalNodeType.CoverNode, MapRegion.SiteA, TeamId.Both, -18.5f, 0f, 12f, 0f, false, -18.5f, 12f),
            new NodeDef("Cover_SiteBCenter", TacticalNodeType.CoverNode, MapRegion.SiteB, TeamId.Both, 18.5f, 0f, 12f, 0f, false, 18.5f, 12f),
            new NodeDef("Cover_MidWest", TacticalNodeType.CoverNode, MapRegion.Mid, TeamId.Both, -7f, 0f, -8f, 0f, false, -7f, -8f),
            new NodeDef("Cover_MidNorth", TacticalNodeType.CoverNode, MapRegion.Mid, TeamId.Both, -1.5f, 0f, 17.5f, 180f, false, -1.5f, 17.5f),
            new NodeDef("Cover_DefYard", TacticalNodeType.CoverNode, MapRegion.DefYard, TeamId.Defense, 0f, 0f, 34.5f, 180f, false, 0f, 34.5f),
            new NodeDef("Cover_AtkYard", TacticalNodeType.CoverNode, MapRegion.AtkYard, TeamId.Attack, 0f, 0f, -31.5f, 0f, false, 0f, -31.5f),
            new NodeDef("Cover_BWarehouseW", TacticalNodeType.CoverNode, MapRegion.SiteB, TeamId.Both, 15.5f, 0f, 14f, 90f, false, 15.5f, 14f),
        };

        // Zones and one-off markers. Buy areas are generous greybox
        // rectangles (spawn plus yard for attackers, spawn plus gate
        // for defenders); tightening them is a match-flow decision,
        // not a layout fact. Barriers sit exactly on the spawn exits so
        // one switch per team seals the spawn and reachability before
        // and after is a real test, not a hope.
        public static readonly MapRect BuyZoneAttack =
            new MapRect(MapRegion.AtkYard, -13f, -47f, 13f, -27f);
        public static readonly MapRect BuyZoneDefense =
            new MapRect(MapRegion.DefYard, -12f, 36f, 12f, 50f);
        public static readonly MapRect PlantZoneA =
            new MapRect(MapRegion.SiteA, -28f, 10.5f, -13f, 24.5f);
        public static readonly MapRect PlantZoneB =
            new MapRect(MapRegion.SiteB, 13f, 10.5f, 27.5f, 24.5f);

        // Barrier centre, width across X, depth, height. Both exits run
        // north-south, so one orientation covers stage 1.
        public static readonly Vector3 BarrierAttackCenter = new Vector3(0f, 0f, -39f);
        public const float BarrierAttackWidth = 16f;
        public static readonly Vector3 BarrierDefenseCenter = new Vector3(0f, 0f, 42f);
        public const float BarrierDefenseWidth = 8f;
        public const float BarrierDepth = 0.5f;
        public const float BarrierHeight = 3.5f;

        /// <summary>Where the carried device starts. A placeholder
        /// marker only; no device logic exists in stage 1.</summary>
        public static readonly Vector3 SpikeSpawnLocal = new Vector3(0f, 0f, -45.5f);

        /// <summary>
        /// Route endpoints. Spawn centres are the middle spawn point of
        /// each team, entrances are half a metre inside the site on the
        /// main lane (Long for A, tunnel for B), site centres are open
        /// ground in the middle of each site, and MidLinkMid is the
        /// point the mid routes are forced through. The validator also
        /// reports all five spawns per team as min/max so the
        /// representative point cannot hide a slow corner spawn.
        /// </summary>
        public static readonly PointDef[] Points =
        {
            new PointDef("AtkSpawnCenter", 0f, -43f),
            new PointDef("DefSpawnCenter", 0f, 46f),
            new PointDef("SiteAEntrance", -25.75f, 9.5f),
            new PointDef("SiteBEntrance", 26f, 9.5f),
            new PointDef("SiteACenter", -20f, 17f),
            new PointDef("SiteBCenter", 20f, 17f),
            new PointDef("MidLinkMid", 0f, -2.25f),
        };

        /// <summary>Eight routes, not five: both rotation directions
        /// and both mid destinations are listed and measured on their
        /// own, even where symmetry says they should match.</summary>
        public static readonly RouteDef[] Routes =
        {
            new RouteDef("ATK_TO_A_ENTRANCE", "AtkSpawnCenter", "SiteAEntrance", "", 10f, 13f),
            new RouteDef("ATK_TO_B_ENTRANCE", "AtkSpawnCenter", "SiteBEntrance", "", 10f, 13f),
            new RouteDef("DEF_TO_A", "DefSpawnCenter", "SiteACenter", "", 6f, 9f),
            new RouteDef("DEF_TO_B", "DefSpawnCenter", "SiteBCenter", "", 6f, 9f),
            new RouteDef("A_TO_B", "SiteACenter", "SiteBCenter", "", 8f, 11f),
            new RouteDef("B_TO_A", "SiteBCenter", "SiteACenter", "", 8f, 11f),
            new RouteDef("ATK_MID_TO_A", "AtkSpawnCenter", "SiteACenter", "MidLinkMid", 15f, 20f),
            new RouteDef("ATK_MID_TO_B", "AtkSpawnCenter", "SiteBCenter", "MidLinkMid", 15f, 20f),
        };

        public static readonly RegionAnchor[] Anchors =
        {
            new RegionAnchor(MapRegion.AtkSpawn, 0f, -43f, 0f),
            new RegionAnchor(MapRegion.AtkYard, 0f, -36.5f, 0f),
            new RegionAnchor(MapRegion.ALong, -25.75f, -18f, 0f),
            new RegionAnchor(MapRegion.AShort, -14.5f, 2f, 0f),
            new RegionAnchor(MapRegion.SiteA, -20f, 17f, 0f),
            new RegionAnchor(MapRegion.Mid, -7f, -11f, 0f),
            new RegionAnchor(MapRegion.MidLink, 0f, -2.25f, 90f),
            new RegionAnchor(MapRegion.BShort, 15.5f, 2f, 0f),
            new RegionAnchor(MapRegion.BTunnel, 22f, -4f, 0f),
            new RegionAnchor(MapRegion.SiteB, 20f, 17f, 0f),
            new RegionAnchor(MapRegion.DefYard, 0f, 29.5f, 180f),
            new RegionAnchor(MapRegion.DefSpawn, 0f, 46f, 180f),
        };

        public static PointDef Point(string id)
        {
            for (int i = 0; i < Points.Length; i++)
                if (Points[i].Id == id)
                    return Points[i];
            throw new ArgumentException("Unknown Dockyard point: " + id);
        }

        public static RegionAnchor Anchor(MapRegion region)
        {
            for (int i = 0; i < Anchors.Length; i++)
                if (Anchors[i].Region == region)
                    return Anchors[i];
            throw new ArgumentException("No anchor for region " + region);
        }

        public static bool InUnion(float x, float z)
        {
            for (int i = 0; i < WalkableRects.Length; i++)
                if (WalkableRects[i].Contains(x, z))
                    return true;
            return false;
        }

        /// <summary>Region of the last rect containing the point, so a
        /// site or lane drawn over a yard wins the overlap. False when
        /// the point is outside the map.</summary>
        public static bool TryRegion(float x, float z, out MapRegion region)
        {
            region = MapRegion.AtkSpawn;
            bool found = false;
            for (int i = 0; i < WalkableRects.Length; i++)
            {
                if (!WalkableRects[i].Contains(x, z))
                    continue;
                region = WalkableRects[i].Region;
                found = true;
            }
            return found;
        }

        /// <summary>Ground-level blocking: ground covers plus the
        /// platform and ramp solids. The ramp counts as blocking here
        /// because this is the level-0 question; FloorHeightAt answers
        /// the raised one.</summary>
        public static bool IsGroundObstacle(float x, float z)
        {
            if (PlatformRect.Contains(x, z) || RampRect.Contains(x, z))
                return true;
            for (int i = 0; i < Covers.Length; i++)
                if (Covers[i].BaseY <= 0f && Covers[i].Contains(x, z))
                    return true;
            return false;
        }

        public static bool IsGroundFree(float x, float z)
        {
            return InUnion(x, z) && !IsGroundObstacle(x, z);
        }

        /// <summary>
        /// Floor height of the walkable surface at a plan point, or -1
        /// where there is none (outside, or inside a cover). Platform
        /// top and the ramp slope are real surfaces here; a ground
        /// cover is not, even though a player could jump on a crate.
        /// </summary>
        public static float FloorHeightAt(float x, float z)
        {
            if (PlatformRect.Contains(x, z))
            {
                for (int i = 0; i < Covers.Length; i++)
                    if (Covers[i].BaseY > 0f && Covers[i].Contains(x, z))
                        return -1f;
                return PlatformHeight;
            }
            if (RampRect.Contains(x, z))
            {
                float t = (RampRect.X1 - x) / RampRect.Width;
                return Mathf.Clamp01(t) * PlatformHeight;
            }
            return IsGroundFree(x, z) ? 0f : -1f;
        }

        /// <summary>
        /// Clear width of a choke, measured from the data: walk out
        /// from the centre in 0.05 m steps until the ground stops being
        /// free. The ramp choke is measured against the ramp rect
        /// itself, since the ramp is a ground obstacle by definition.
        /// Analytic enough for axis-aligned data and honest about its
        /// step; it is not a capsule sweep.
        /// </summary>
        public static float MeasureChoke(ChokeDef choke)
        {
            return Run(choke, 1f) + Run(choke, -1f);
        }

        private static float Run(ChokeDef choke, float sign)
        {
            const float step = 0.05f;
            for (float d = step; d < 20f; d += step)
            {
                float x = choke.Axis == ChokeAxis.X ? choke.X + sign * d : choke.X;
                float z = choke.Axis == ChokeAxis.X ? choke.Z : choke.Z + sign * d;
                bool free = choke.Id == "APlatformRamp"
                    ? RampRect.Contains(x, z)
                    : IsGroundFree(x, z);
                if (!free)
                    return d - step;
            }
            return 20f;
        }

        /// <summary>
        /// Whether a sightline counts as an A Long line for the 55 m
        /// exception: it must actually pass through the Long lane and
        /// both ends must be on the west side of the map. Anything else
        /// over 50 m fails, including a long diagonal that merely
        /// starts near A.
        /// </summary>
        public static bool IsALongSightline(Vector3 a, Vector3 b)
        {
            if (a.x > -18f || b.x > -18f)
                return false;
            MapRect lane = new MapRect(MapRegion.ALong, -28f, -26f, -23.5f, 9f);
            const int steps = 64;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float x = Mathf.Lerp(a.x, b.x, t);
                float z = Mathf.Lerp(a.z, b.z, t);
                if (x > lane.X0 + 0.25f && x < lane.X1 - 0.25f &&
                    z > lane.Z0 + 1f && z < lane.Z1 - 1f)
                    return true;
            }
            return false;
        }
    }
}
