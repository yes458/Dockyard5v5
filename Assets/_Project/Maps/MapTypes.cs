using System;
using UnityEngine;

namespace FpsTraining.Maps
{
    /// <summary>
    /// Shared vocabulary for the original Dockyard greybox and any later
    /// map built the same way. This assembly knows nothing about weapons,
    /// bots or the player: Runtime references Maps and hands player
    /// movement in as a delegate, never the other way round.
    ///
    /// Coordinates, once for the whole module: metres, Y up, attackers
    /// south (-Z), defenders north (+Z), site A west (-X), site B east
    /// (+X). Yaw is degrees clockwise seen from above with 0 facing +Z
    /// (north), 90 facing +X, 180 facing -Z. That matches a Unity
    /// transform whose forward is +Z rotated by Quaternion.Euler(0, yaw, 0).
    /// Layout data is local to the map origin; a built instance adds one
    /// offset to everything.
    /// </summary>
    public enum TeamId
    {
        Attack = 0,
        Defense = 1,
        /// <summary>Only tactical nodes may be Both; spawns, barriers
        /// and buy zones always belong to one side.</summary>
        Both = 2
    }

    public enum SiteId
    {
        A = 0,
        B = 1
    }

    /// <summary>What a solid is made of. Every piece of map geometry
    /// carries one of these through SurfaceTag; SurfaceCatalog maps the
    /// type to decal / hit-effect references and a penetration factor.
    /// Penetration itself is not implemented in stage 1.</summary>
    public enum SurfaceType
    {
        Concrete = 0,
        Metal = 1,
        Wood = 2,
        Container = 3,
        Glass = 4,
        Ground = 5
    }

    /// <summary>The twelve named areas of Dockyard. Order is the order
    /// the debug panel and big map list them in, south to north.</summary>
    public enum MapRegion
    {
        AtkSpawn = 0,
        AtkYard = 1,
        ALong = 2,
        AShort = 3,
        SiteA = 4,
        Mid = 5,
        MidLink = 6,
        BShort = 7,
        BTunnel = 8,
        SiteB = 9,
        DefYard = 10,
        DefSpawn = 11
    }

    public enum TacticalNodeType
    {
        /// <summary>Stand here, crosshair already on the named angle.</summary>
        HoldAngle = 0,
        /// <summary>Retract point plus a separate exposed peek point.</summary>
        PeekPosition = 1,
        PlantSpot = 2,
        DefuseSpot = 3,
        /// <summary>Waypoint on a rotation route, not a fighting spot.</summary>
        RotatePath = 4,
        CoverNode = 5
    }

    /// <summary>Which world axis a choke cross-section is measured
    /// across: X for a north-south lane, Z for an east-west lane.</summary>
    public enum ChokeAxis
    {
        X = 0,
        Z = 1
    }

    public static class MapNames
    {
        // English first on purpose: the built-in font has no CJK glyphs,
        // so in-world and IMGUI text uses these unless the caller injects
        // a dynamic font. The Chinese names are data for the glue layer.
        private static readonly string[] RegionEnglish =
        {
            "ATK Spawn", "ATK Yard", "A Long", "A Short", "Site A", "Mid",
            "Mid Link", "B Short", "B Tunnel", "Site B", "DEF Yard",
            "DEF Spawn"
        };

        private static readonly string[] RegionChinese =
        {
            "进攻出生", "进攻院子", "A长道", "A短道", "A点", "中路",
            "中路连接", "B短道", "B隧道", "B点", "防守院子", "防守出生"
        };

        public static string English(MapRegion region)
        {
            return RegionEnglish[(int)region];
        }

        public static string Chinese(MapRegion region)
        {
            return RegionChinese[(int)region];
        }
    }

    /// <summary>
    /// One axis-aligned piece of net walkable ground, on a 0.5 m grid.
    /// The union of these rects IS the walkable footprint: walls are
    /// generated outside it and may never eat into it, and a doorway is
    /// simply a narrow rect in the union (named again as a ChokeDef so
    /// its clear width can be asserted). Height is not in here on
    /// purpose: ground rects are level 0, the one raised platform and
    /// its ramp are explicit separate pieces in DockyardLayout, and
    /// roofs are non-walkable slabs listed separately again. Flattening
    /// those into the union is exactly how a validator ends up green
    /// over a map nobody can walk.
    /// </summary>
    [Serializable]
    public struct MapRect
    {
        public MapRegion Region;
        public float X0;
        public float Z0;
        public float X1;
        public float Z1;

        public MapRect(MapRegion region, float x0, float z0, float x1, float z1)
        {
            Region = region;
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
        }

        public float Width { get { return X1 - X0; } }
        public float Depth { get { return Z1 - Z0; } }
        public float CenterX { get { return (X0 + X1) * 0.5f; } }
        public float CenterZ { get { return (Z0 + Z1) * 0.5f; } }

        public bool Contains(float x, float z)
        {
            return x >= X0 && x <= X1 && z >= Z0 && z <= Z1;
        }

        public Rect ToRect()
        {
            return new Rect(X0, Z0, Width, Depth);
        }
    }

    /// <summary>A solid box that blocks movement: container, crates,
    /// pillar, low wall. BaseY is 0 for everything on the ground and the
    /// platform height for the one crate up there. Covers are NavMesh
    /// bake sources (a bake that only sees floors paths straight through
    /// containers) and sightline occluders.</summary>
    [Serializable]
    public struct CoverDef
    {
        public string Id;
        public float X0;
        public float Z0;
        public float X1;
        public float Z1;
        public float Height;
        public SurfaceType Surface;
        public float BaseY;

        public CoverDef(string id, float x0, float z0, float x1, float z1,
            float height, SurfaceType surface, float baseY)
        {
            Id = id;
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            Height = height;
            Surface = surface;
            BaseY = baseY;
        }

        public bool Contains(float x, float z)
        {
            return x >= X0 && x <= X1 && z >= Z0 && z <= Z1;
        }
    }

    /// <summary>
    /// A named cross-section where the map is deliberately narrow: a
    /// lane, a doorway, the ramp. DeclaredWidth is the design width;
    /// the validator measures the actual contiguous clear run through
    /// the centre from the rect and cover data and fails below 2.5 m,
    /// so a cover nudged into a doorway cannot pass unnoticed.
    /// </summary>
    [Serializable]
    public struct ChokeDef
    {
        public string Id;
        public float X;
        public float Z;
        public ChokeAxis Axis;
        public float DeclaredWidth;

        public ChokeDef(string id, float x, float z, ChokeAxis axis,
            float declaredWidth)
        {
            Id = id;
            X = x;
            Z = z;
            Axis = axis;
            DeclaredWidth = declaredWidth;
        }
    }

    [Serializable]
    public struct SpawnDef
    {
        public TeamId Team;
        public int Index;
        public float X;
        public float Z;
        public float YawDegrees;

        public SpawnDef(TeamId team, int index, float x, float z, float yawDegrees)
        {
            Team = team;
            Index = index;
            X = x;
            Z = z;
            YawDegrees = yawDegrees;
        }
    }

    /// <summary>
    /// One tactical node as data. Position is where the body stands
    /// (Y is the floor height there, 3 on the A platform); a
    /// PeekPosition also carries the exposed point it peeks to, and for
    /// every other type the peek point repeats the position. Hidden
    /// marks the concealed plant spot each site must have.
    /// </summary>
    [Serializable]
    public struct NodeDef
    {
        public string Id;
        public TacticalNodeType Type;
        public MapRegion Region;
        public TeamId Team;
        public float X;
        public float Y;
        public float Z;
        public float YawDegrees;
        public bool Hidden;
        public float PeekX;
        public float PeekZ;

        public NodeDef(string id, TacticalNodeType type, MapRegion region,
            TeamId team, float x, float y, float z, float yawDegrees,
            bool hidden, float peekX, float peekZ)
        {
            Id = id;
            Type = type;
            Region = region;
            Team = team;
            X = x;
            Y = y;
            Z = z;
            YawDegrees = yawDegrees;
            Hidden = hidden;
            PeekX = peekX;
            PeekZ = peekZ;
        }

        public Vector3 LocalPosition { get { return new Vector3(X, Y, Z); } }
        public Vector3 LocalPeek { get { return new Vector3(PeekX, Y, PeekZ); } }
    }

    /// <summary>A named ground point routes are measured between. Route
    /// endpoints are these IDs and nothing else, so a timing can always
    /// be traced back to one coordinate.</summary>
    [Serializable]
    public struct PointDef
    {
        public string Id;
        public float X;
        public float Z;

        public PointDef(string id, float x, float z)
        {
            Id = id;
            X = x;
            Z = z;
        }

        public Vector3 Local { get { return new Vector3(X, 0f, Z); } }
    }

    /// <summary>
    /// One timed route. ViaId is empty for a plain shortest path; the
    /// mid routes name the Mid Link midpoint and are measured as two
    /// legs forced through it, because the unforced shortest path
    /// would just take Long or the tunnel and prove nothing about mid.
    /// Seconds are ideal constant-speed time at rifle run speed
    /// (metres / 5.4): no acceleration, no cornering, and a knife in
    /// hand is faster again. Human timings belong in a playtest report,
    /// not in these numbers.
    /// </summary>
    [Serializable]
    public struct RouteDef
    {
        public string Id;
        public string FromId;
        public string ToId;
        public string ViaId;
        public float MinSeconds;
        public float MaxSeconds;

        public RouteDef(string id, string fromId, string toId, string viaId,
            float minSeconds, float maxSeconds)
        {
            Id = id;
            FromId = fromId;
            ToId = toId;
            ViaId = viaId;
            MinSeconds = minSeconds;
            MaxSeconds = maxSeconds;
        }
    }

    /// <summary>Where the debug panel drops you for a region, and where
    /// the big map prints its name. One per region.</summary>
    [Serializable]
    public struct RegionAnchor
    {
        public MapRegion Region;
        public float X;
        public float Z;
        public float YawDegrees;

        public RegionAnchor(MapRegion region, float x, float z, float yawDegrees)
        {
            Region = region;
            X = x;
            Z = z;
            YawDegrees = yawDegrees;
        }
    }
}
