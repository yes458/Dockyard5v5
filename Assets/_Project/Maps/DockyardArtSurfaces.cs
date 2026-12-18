using System;
using UnityEngine;

namespace FpsTraining.Maps
{
    internal static partial class DockyardArt
    {
        internal sealed partial class Session
        {
            // Skins sit this far proud of a greybox solid: under the
            // 10 mm bullet-decal offset, over depth-fighting range on
            // reversed-Z hardware. Paint is higher and may swallow a
            // decal that lands exactly on a line; that is the trade,
            // stated.
            private const float Skin = 0.008f;
            private const float PaintY = 0.017f;

            private ArtBatch Flat(Material material)
            {
                ArtBatch batch = B(Low, material);
                batch.CastShadow = false;
                return batch;
            }

            private Material GroundFor(MapRegion region)
            {
                switch (region)
                {
                    case MapRegion.AtkSpawn:
                    case MapRegion.AtkYard: return Kit.GroundWarm;
                    case MapRegion.SiteA:
                    case MapRegion.ALong:
                    case MapRegion.AShort: return Kit.GroundA;
                    case MapRegion.SiteB: return Kit.GroundB;
                    case MapRegion.BTunnel: return Kit.GroundTunnel;
                    case MapRegion.DefYard:
                    case MapRegion.DefSpawn:
                    case MapRegion.BShort: return Kit.GroundCool;
                    default: return Kit.GroundLane;
                }
            }

            // ---- floors and paint ---------------------------------------

            private void Floors()
            {
                // One skin per greybox floor slab, read from the tags so
                // the art can never drift from the built footprint.
                // World-scale UVs: seams line up across slabs and
                // regions, which is what makes it one quay.
                for (int i = 0; i < Map.SurfaceTags.Count; i++)
                {
                    SurfaceTag tag = Map.SurfaceTags[i];
                    if (!tag.GeometryId.StartsWith("Floor_"))
                        continue;
                    string[] parts = tag.GeometryId.Split('_');
                    MapRegion region = (MapRegion)Enum.Parse(
                        typeof(MapRegion), parts[1]);
                    Vector3 c = tag.transform.localPosition;
                    Vector3 s = tag.transform.localScale;
                    float x0 = c.x - s.x * 0.5f, x1 = c.x + s.x * 0.5f;
                    float z0 = c.z - s.z * 0.5f, z1 = c.z + s.z * 0.5f;
                    Flat(GroundFor(region)).Top(x0, z0, x1, z1, 0.007f,
                        x0 / 6f, z0 / 6f, x1 / 6f, z1 / 6f);
                }
                GroundPaint();
            }

            private void Strip(Material material, float x0, float z0,
                float x1, float z1)
            {
                Flat(material).Top(x0, z0, x1, z1, PaintY, 0f, 0f, 1f, 1f);
            }

            private void Dashed(Material material, float x0, float z0,
                float x1, float z1, float width)
            {
                float length = Mathf.Sqrt((x1 - x0) * (x1 - x0) +
                    (z1 - z0) * (z1 - z0));
                int count = Mathf.Max(1, Mathf.FloorToInt(length / 2.4f));
                for (int i = 0; i < count; i++)
                {
                    float t0 = i / (float)count, t1 = t0 + 0.55f / count;
                    float ax = Mathf.Lerp(x0, x1, t0);
                    float az = Mathf.Lerp(z0, z1, t0);
                    float bx = Mathf.Lerp(x0, x1, t1);
                    float bz = Mathf.Lerp(z0, z1, t1);
                    Strip(material, Mathf.Min(ax, bx) - width * 0.5f,
                        Mathf.Min(az, bz) - width * 0.5f,
                        Mathf.Max(ax, bx) + width * 0.5f,
                        Mathf.Max(az, bz) + width * 0.5f);
                }
            }

            private void Ring(Material material, float cx, float cz,
                float radius, float width)
            {
                const int sides = 28;
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i / (float)sides * Mathf.PI * 2f;
                    float a1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                    Vector3 p = new Vector3(cx + Mathf.Cos(a0) * radius,
                        PaintY, cz + Mathf.Sin(a0) * radius);
                    Vector3 q = new Vector3(cx + Mathf.Cos(a1) * radius,
                        PaintY, cz + Mathf.Sin(a1) * radius);
                    Vector3 p2 = new Vector3(
                        cx + Mathf.Cos(a0) * (radius + width), PaintY,
                        cz + Mathf.Sin(a0) * (radius + width));
                    Vector3 q2 = new Vector3(
                        cx + Mathf.Cos(a1) * (radius + width), PaintY,
                        cz + Mathf.Sin(a1) * (radius + width));
                    Flat(material).Quad(p, q, q2, p2, Vector2.zero,
                        Vector2.right, Vector2.one, Vector2.up);
                }
            }

            private void DrainRun(float x0, float z0, float x1, float z1)
            {
                float length = Mathf.Max(Mathf.Abs(x1 - x0),
                    Mathf.Abs(z1 - z0));
                if (Mathf.Abs(x1 - x0) >= Mathf.Abs(z1 - z0))
                    Flat(Kit.Drain).Top(x0, z0, x1, z1, 0.013f, 0f, 0f,
                        length / 1.2f, 1f);
                else // rails along the run, not across it
                    Flat(Kit.Drain).Quad(
                        new Vector3(x0, 0.013f, z0),
                        new Vector3(x0, 0.013f, z1),
                        new Vector3(x1, 0.013f, z1),
                        new Vector3(x1, 0.013f, z0),
                        new Vector2(0f, 0f), new Vector2(length / 1.2f, 0f),
                        new Vector2(length / 1.2f, 1f), new Vector2(0f, 1f));
            }

            /// <summary>Corner brackets of a painted container bay.</summary>
            private void Bay(float x0, float z0, float x1, float z1,
                Material material)
            {
                const float a = 1.1f, w = 0.12f;
                Strip(material, x0, z0, x0 + a, z0 + w);
                Strip(material, x0, z0, x0 + w, z0 + a);
                Strip(material, x1 - a, z0, x1, z0 + w);
                Strip(material, x1 - w, z0, x1, z0 + a);
                Strip(material, x0, z1 - w, x0 + a, z1);
                Strip(material, x0, z1 - a, x0 + w, z1);
                Strip(material, x1 - a, z1 - w, x1, z1);
                Strip(material, x1 - w, z1 - a, x1, z1);
            }

            private void GroundPaint()
            {
                Material yellow = Kit.Yellow, white = Kit.White;
                // Safety lines inset from the lane walls, drains at the
                // foot of the long ones. All paint: nothing here is
                // taller than 17 mm or looks like it stops a bullet.
                Strip(yellow, -27.55f, -25f, -27.42f, 8f);   // A Long
                Strip(yellow, -24.08f, -25f, -23.95f, 8f);
                DrainRun(-27.95f, -24f, -27.68f, 7f);
                Strip(yellow, -15.55f, -3f, -15.42f, 8f);    // A Short
                Strip(yellow, -13.58f, -3f, -13.45f, 8f);
                Strip(Kit.Blue, 14.45f, -3f, 14.58f, 8f);    // B Short
                Strip(Kit.Blue, 16.42f, -3f, 16.55f, 8f);
                Strip(Kit.Teal, -15f, -3.55f, 16f, -3.42f);  // Mid Link
                Strip(Kit.Teal, -15f, -1.08f, 16f, -0.95f);
                Dashed(white, -14f, -2.25f, 15f, -2.25f, 0.13f);
                DrainRun(-14f, -3.95f, 15f, -3.68f);
                // Tunnel guide lines, teal like its wall band.
                Strip(Kit.Teal, 23.95f, -25f, 24.08f, -14f);
                Strip(Kit.Teal, 25.92f, -25f, 26.05f, -14f);
                Strip(Kit.Teal, 20.95f, -9f, 21.08f, 0f);
                Strip(Kit.Teal, 22.92f, -9f, 23.05f, 0f);
                Strip(Kit.Teal, 24.95f, 5f, 25.08f, 8.5f);
                Strip(Kit.Teal, 26.92f, 5f, 27.05f, 8.5f);
                DrainRun(20.58f, -9f, 20.85f, 0f);
                // Yard traffic: dashed spines, container bays, spawn pads.
                Dashed(white, 0f, -46f, 0f, -40f, 0.14f);
                Dashed(white, -12f, -35.5f, 12f, -35.5f, 0.14f);
                Dashed(white, -26f, -28f, 25f, -28f, 0.14f);
                Dashed(white, -18f, 29.5f, 18f, 29.5f, 0.14f);
                Dashed(white, 0f, 39f, 0f, 49f, 0.14f);
                Bay(-12.4f, -39.4f, -7.6f, -36.6f, white);
                Bay(7.6f, -39.4f, 12.4f, -36.6f, white);
                Bay(-3.4f, -30.4f, 3.4f, -26.8f, yellow);
                Bay(-13.4f, 30.1f, -7.6f, 33.4f, white);
                Bay(7.6f, 30.1f, 13.4f, 33.4f, white);
                Bay(-26.9f, 12.6f, -22.1f, 15.4f, Kit.Orange);
                Bay(14.6f, 19.6f, 21.4f, 22.4f, Kit.Blue);
                DrainRun(-12f, -26.35f, 4f, -26.08f);
                DrainRun(-18f, 37.65f, 18f, 37.92f);
                DrainRun(12.08f, 10f, 12.35f, 24f);
                // Spawn pads and site centres: rings, not decals with
                // text at head height.
                Ring(Kit.Orange, 0f, -43f, 2.6f, 0.16f);
                Ring(Kit.Blue, 0f, 46f, 2.6f, 0.16f);
                Ring(Kit.Orange, -19f, 17.5f, 1.5f, 0.13f);
                Ring(Kit.Blue, 19.5f, 17.5f, 1.5f, 0.13f);
                // Threshold bands where a lane becomes a site.
                Strip(Kit.Orange, -28f, 8.55f, -23.5f, 8.95f);
                Strip(Kit.Orange, -16f, 8.55f, -13f, 8.95f);
                Strip(Kit.Blue, 14f, 8.55f, 17f, 8.95f);
                Strip(Kit.Blue, 24.5f, 8.55f, 27.5f, 8.95f);
                Strip(Kit.Teal, 5f, -21.2f, 8f, -20.8f);
                Strip(Kit.Teal, 0f, 8.8f, 3f, 9.2f);
            }

            // ---- walls ----------------------------------------------------

            private Material WallFor(MapRegion region)
            {
                switch (region)
                {
                    case MapRegion.SiteB: return Kit.WarehouseWall;
                    case MapRegion.BTunnel: return Kit.TunnelWall;
                    case MapRegion.AtkSpawn:
                    case MapRegion.AtkYard:
                    case MapRegion.ALong:
                    case MapRegion.AShort:
                    case MapRegion.SiteA: return Kit.WallWarm;
                    case MapRegion.DefYard:
                    case MapRegion.DefSpawn:
                    case MapRegion.BShort: return Kit.WallCool;
                    default: return Kit.WallNeutral;
                }
            }

            private Material StripeFor(MapRegion region)
            {
                switch (region)
                {
                    case MapRegion.SiteB:
                    case MapRegion.BTunnel: return null; // band is painted in
                    case MapRegion.Mid:
                    case MapRegion.MidLink: return Kit.Teal;
                    case MapRegion.DefYard:
                    case MapRegion.DefSpawn:
                    case MapRegion.BShort: return Kit.Blue;
                    default: return Kit.Orange;
                }
            }

            private void Walls()
            {
                // Generic skin and coping on every wall solid first, so
                // exteriors and the voids read as precast too; the
                // region faces below sit 4 mm proud of it where a
                // player actually stands.
                for (int i = 0; i < Map.SurfaceTags.Count; i++)
                {
                    SurfaceTag tag = Map.SurfaceTags[i];
                    if (!tag.GeometryId.StartsWith("Wall_"))
                        continue;
                    Vector3 c = tag.transform.localPosition;
                    Vector3 s = tag.transform.localScale;
                    float x0 = c.x - s.x * 0.5f, x1 = c.x + s.x * 0.5f;
                    float z0 = c.z - s.z * 0.5f, z1 = c.z + s.z * 0.5f;
                    float h = DockyardLayout.WallHeight;
                    ArtBatch b = B(Low, Kit.WallNeutral);
                    b.MinusZ(z0 - 0.004f, x0, x1, 0f, h, x0 / 6f, x1 / 6f, 0f, 1f);
                    b.PlusZ(z1 + 0.004f, x0, x1, 0f, h, -x1 / 6f, -x0 / 6f, 0f, 1f);
                    b.PlusX(x1 + 0.004f, z0, z1, 0f, h, z0 / 6f, z1 / 6f, 0f, 1f);
                    b.MinusX(x0 - 0.004f, z0, z1, 0f, h, -z1 / 6f, -z0 / 6f, 0f, 1f);
                    B(Low, Kit.Coping).Box(x0 - 0.05f, h - 0.05f, z0 - 0.05f,
                        x1 + 0.05f, h + 0.07f, z1 + 0.05f);
                }
                RegionWallFaces();
            }

            /// <summary>
            /// The faces a player sees, derived from the walkable grid
            /// exactly as the builder derives the walls: every boundary
            /// between a walkable cell and the outside is a wall face,
            /// owned by the walkable cell's region, merged into runs.
            /// Door jambs come out of the same rule, so no doorway can
            /// be dressed shut by a hand-placed panel.
            /// </summary>
            private void RegionWallFaces()
            {
                float gx0 = DockyardLayout.BoundsX0 - 1f;
                float gz0 = DockyardLayout.BoundsZ0 - 1f;
                float cell = DockyardLayout.CellSize;
                int nx = Mathf.RoundToInt(
                    (DockyardLayout.BoundsX1 + 1f - gx0) / cell);
                int nz = Mathf.RoundToInt(
                    (DockyardLayout.BoundsZ1 + 1f - gz0) / cell);
                int[,] owner = new int[nx, nz];
                for (int i = 0; i < nx; i++)
                    for (int j = 0; j < nz; j++)
                    {
                        MapRegion region;
                        owner[i, j] = DockyardLayout.TryRegion(
                            gx0 + (i + 0.5f) * cell,
                            gz0 + (j + 0.5f) * cell, out region)
                            ? (int)region : -1;
                    }
                Func<int, int, int> at = delegate(int i, int j)
                {
                    return i < 0 || j < 0 || i >= nx || j >= nz
                        ? -1 : owner[i, j];
                };

                // Vertical boundaries (x constant), runs along z.
                for (int i = 0; i <= nx; i++)
                {
                    int j = 0;
                    while (j < nz)
                    {
                        int west = at(i - 1, j), east = at(i, j);
                        int region = east >= 0 && west < 0 ? east
                            : west >= 0 && east < 0 ? west : -1;
                        if (region < 0) { j++; continue; }
                        bool facesEast = east >= 0;
                        int j1 = j;
                        while (j1 + 1 < nz)
                        {
                            int w = at(i - 1, j1 + 1), e = at(i, j1 + 1);
                            int r = e >= 0 && w < 0 ? e
                                : w >= 0 && e < 0 ? w : -1;
                            if (r != region || (e >= 0) != facesEast)
                                break;
                            j1++;
                        }
                        float x = gx0 + i * cell;
                        float z0 = gz0 + j * cell;
                        float z1 = gz0 + (j1 + 1) * cell;
                        WallFace((MapRegion)region, facesEast ? 0 : 1,
                            x, z0, z1);
                        j = j1 + 1;
                    }
                }
                // Horizontal boundaries (z constant), runs along x.
                for (int j = 0; j <= nz; j++)
                {
                    int i = 0;
                    while (i < nx)
                    {
                        int south = at(i, j - 1), north = at(i, j);
                        int region = north >= 0 && south < 0 ? north
                            : south >= 0 && north < 0 ? south : -1;
                        if (region < 0) { i++; continue; }
                        bool facesNorth = north >= 0;
                        int i1 = i;
                        while (i1 + 1 < nx)
                        {
                            int s = at(i1 + 1, j - 1), n = at(i1 + 1, j);
                            int r = n >= 0 && s < 0 ? n
                                : s >= 0 && n < 0 ? s : -1;
                            if (r != region || (n >= 0) != facesNorth)
                                break;
                            i1++;
                        }
                        float z = gz0 + j * cell;
                        float x0 = gx0 + i * cell;
                        float x1 = gx0 + (i1 + 1) * cell;
                        WallFace((MapRegion)region, facesNorth ? 2 : 3,
                            z, x0, x1);
                        i = i1 + 1;
                    }
                }
            }

            /// <summary>Direction: 0 looks +X, 1 -X, 2 +Z, 3 -Z. Line
            /// is the constant coordinate, a..b the run.</summary>
            private void WallFace(MapRegion region, int dir, float line,
                float a, float b)
            {
                float h = DockyardLayout.WallHeight;
                Face(B(Low, WallFor(region)), dir, line, a, b, 0f, h,
                    Skin, 0f, 1f, 6f);
                Material stripe = StripeFor(region);
                if (stripe != null && b - a >= 1f)
                    Face(B(Low, stripe), dir, line, a, b, 3.55f, 3.80f,
                        Skin + 0.005f, 0f, 1f, 6f);
            }

            private static void Face(ArtBatch batch, int dir, float line,
                float a, float b, float y0, float y1, float proud,
                float v0, float v1, float tile)
            {
                switch (dir)
                {
                    case 0:
                        batch.PlusX(line + proud, a, b, y0, y1,
                            a / tile, b / tile, v0, v1); break;
                    case 1:
                        batch.MinusX(line - proud, a, b, y0, y1,
                            -b / tile, -a / tile, v0, v1); break;
                    case 2:
                        batch.PlusZ(line + proud, a, b, y0, y1,
                            -b / tile, -a / tile, v0, v1); break;
                    default:
                        batch.MinusZ(line - proud, a, b, y0, y1,
                            a / tile, b / tile, v0, v1); break;
                }
            }

            // ---- covers ---------------------------------------------------

            /// <summary>Container dressing shared by the greybox covers
            /// and the backdrop stacks: corrugated sides with a painted
            /// code, locking-rod doors on the ends, corner posts and
            /// rails standing at most 3 cm proud of the box.</summary>
            internal void Container(int root, float x0, float z0, float x1,
                float z1, float y0, float height, int livery)
            {
                float y1 = y0 + height;
                bool alongX = x1 - x0 >= z1 - z0;
                ArtBatch side = B(root, Kit.ContainerSide[livery % 4]);
                ArtBatch door = B(root, Kit.ContainerDoor[livery % 4]);
                float o = Skin;
                if (alongX)
                {
                    side.MinusZ(z0 - o, x0, x1, y0, y1, 0f, 1f, 0f, 1f);
                    side.PlusZ(z1 + o, x0, x1, y0, y1, 0f, 1f, 0f, 1f);
                    door.PlusX(x1 + o, z0, z1, y0, y1, 0f, 1f, 0f, 1f);
                    door.MinusX(x0 - o, z0, z1, y0, y1, 0f, 1f, 0f, 1f);
                }
                else
                {
                    side.PlusX(x1 + o, z0, z1, y0, y1, 0f, 1f, 0f, 1f);
                    side.MinusX(x0 - o, z0, z1, y0, y1, 0f, 1f, 0f, 1f);
                    door.MinusZ(z0 - o, x0, x1, y0, y1, 0f, 1f, 0f, 1f);
                    door.PlusZ(z1 + o, x0, x1, y0, y1, 0f, 1f, 0f, 1f);
                }
                B(root, Kit.ContainerTop[livery % 4]).Top(x0, z0, x1, z1,
                    y1 + o, 0f, 0f, 1f, 1f);
                // Top ribs, 2 cm, so the lid is not a flat colour from
                // the platform or the overview.
                ArtBatch steel = B(root, Kit.SteelDark);
                int ribs = Mathf.Max(3, Mathf.RoundToInt(
                    (alongX ? x1 - x0 : z1 - z0) / 0.55f));
                for (int i = 1; i < ribs; i++)
                {
                    float t = i / (float)ribs;
                    if (alongX)
                    {
                        float x = Mathf.Lerp(x0, x1, t);
                        steel.Box(x - 0.035f, y1 + o, z0 + 0.08f,
                            x + 0.035f, y1 + o + 0.025f, z1 - 0.08f);
                    }
                    else
                    {
                        float z = Mathf.Lerp(z0, z1, t);
                        steel.Box(x0 + 0.08f, y1 + o, z - 0.035f,
                            x1 - 0.08f, y1 + o + 0.025f, z + 0.035f);
                    }
                }
                float p = 0.15f, proud = 0.03f;
                float[] xs = { x0 - proud, x1 - p + proud };
                float[] zs = { z0 - proud, z1 - p + proud };
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        steel.Box(xs[i], y0, zs[j], xs[i] + p, y1 + 0.03f,
                            zs[j] + p);
                        // Corner casting.
                        steel.Box(xs[i] - 0.015f, y1 - 0.02f, zs[j] - 0.015f,
                            xs[i] + p + 0.015f, y1 + 0.07f,
                            zs[j] + p + 0.015f);
                    }
                // Top and bottom rails on the long sides.
                if (alongX)
                {
                    steel.Box(x0, y1 - 0.14f, z0 - 0.025f, x1, y1, z0 + 0.05f);
                    steel.Box(x0, y1 - 0.14f, z1 - 0.05f, x1, y1, z1 + 0.025f);
                    steel.Box(x0, y0, z0 - 0.025f, x1, y0 + 0.16f, z0 + 0.05f);
                    steel.Box(x0, y0, z1 - 0.05f, x1, y0 + 0.16f, z1 + 0.025f);
                }
                else
                {
                    steel.Box(x0 - 0.025f, y1 - 0.14f, z0, x0 + 0.05f, y1, z1);
                    steel.Box(x1 - 0.05f, y1 - 0.14f, z0, x1 + 0.025f, y1, z1);
                    steel.Box(x0 - 0.025f, y0, z0, x0 + 0.05f, y0 + 0.16f, z1);
                    steel.Box(x1 - 0.05f, y0, z0, x1 + 0.025f, y0 + 0.16f, z1);
                }
            }

            private void BoxSkin(Material material, float x0, float z0,
                float x1, float z1, float y0, float y1, float tile)
            {
                ArtBatch b = B(Low, material);
                float o = Skin;
                float w = (x1 - x0) / tile, d = (z1 - z0) / tile;
                b.MinusZ(z0 - o, x0, x1, y0, y1, 0f, w, 0f, 1f);
                b.PlusZ(z1 + o, x0, x1, y0, y1, 0f, w, 0f, 1f);
                b.PlusX(x1 + o, z0, z1, y0, y1, 0f, d, 0f, 1f);
                b.MinusX(x0 - o, z0, z1, y0, y1, 0f, d, 0f, 1f);
                b.Top(x0, z0, x1, z1, y1 + o, 0f, 0f, w, d);
            }

            private void Covers()
            {
                int container = 0;
                for (int i = 0; i < DockyardLayout.Covers.Length; i++)
                {
                    CoverDef c = DockyardLayout.Covers[i];
                    float y1 = c.BaseY + c.Height;
                    switch (c.Surface)
                    {
                        case SurfaceType.Container:
                            Container(Low, c.X0, c.Z0, c.X1, c.Z1,
                                c.BaseY, c.Height, container++);
                            break;
                        case SurfaceType.Wood:
                            BoxSkin(Kit.Crate, c.X0, c.Z0, c.X1, c.Z1,
                                c.BaseY, y1, 1.6f);
                            // Pallet shadow line at the foot.
                            B(Low, Kit.SteelDark).Box(c.X0 + 0.04f, c.BaseY,
                                c.Z0 + 0.04f, c.X1 - 0.04f, c.BaseY + 0.09f,
                                c.Z1 - 0.04f);
                            break;
                        case SurfaceType.Metal:
                            if (c.Height > 3f) // warehouse columns
                                BoxSkin(Kit.Column, c.X0, c.Z0, c.X1, c.Z1,
                                    c.BaseY, y1, 0.6f);
                            else
                                BoxSkin(Kit.MetalCrate, c.X0, c.Z0, c.X1,
                                    c.Z1, c.BaseY, y1, 1.6f);
                            break;
                        default: // the one concrete low wall
                            BoxSkin(Kit.ConcretePale, c.X0, c.Z0, c.X1,
                                c.Z1, c.BaseY, y1, 2f);
                            B(Low, Kit.Hazard).Box(c.X0 - 0.01f, y1 - 0.14f,
                                c.Z0 - 0.01f, c.X1 + 0.01f, y1 + 0.01f,
                                c.Z1 + 0.01f, 0.5f);
                            break;
                    }
                }
            }

            // ---- A platform and ramp ---------------------------------------

            private void PlatformAndRamp()
            {
                MapRect p = DockyardLayout.PlatformRect;
                float h = DockyardLayout.PlatformHeight;
                // South and east faces are the ones fought over: precast
                // with recessed dark bays, steel columns 4 cm proud and
                // a steel fascia under the deck. The west and north
                // sides are walls already.
                ArtBatch wall = B(Low, Kit.WallWarm);
                wall.MinusZ(p.Z0 - Skin, p.X0, p.X1, 0f, h,
                    p.X0 / 6f, p.X1 / 6f, 0f, h / 5f);
                wall.PlusX(p.X1 + Skin, p.Z0, p.Z1, 0f, h,
                    p.Z0 / 6f, p.Z1 / 6f, 0f, h / 5f);
                ArtBatch steel = B(Low, Kit.SteelDark);
                ArtBatch mid = B(Low, Kit.Steel);
                for (int i = 0; i < 3; i++)
                {
                    float x = p.X0 + 0.7f + i * 2f;
                    steel.Box(x, 0.25f, p.Z0 - 0.02f, x + 1.3f, 2.35f,
                        p.Z0 + 0.01f);
                    mid.Box(x + 1.45f, 0f, p.Z0 - 0.04f, x + 1.75f, h,
                        p.Z0 + 0.02f);
                }
                for (int i = 0; i < 2; i++)
                {
                    float z = p.Z0 + 0.5f + i * 1.7f;
                    steel.Box(p.X1 - 0.01f, 0.25f, z, p.X1 + 0.02f, 2.35f,
                        z + 1.1f);
                }
                mid.Box(p.X0, h - 0.32f, p.Z0 - 0.045f, p.X1 + 0.045f, h,
                    p.Z0 + 0.05f);
                mid.Box(p.X1 - 0.05f, h - 0.32f, p.Z0, p.X1 + 0.045f, h, p.Z1);
                // Deck, hazard edges on the drop sides, toe boards only
                // against the walls. No railing anywhere: the greybox
                // drops are the drops.
                B(Low, Kit.Deck).Top(p.X0, p.Z0, p.X1, p.Z1, h + 0.008f,
                    p.X0 / 2.4f, p.Z0 / 2.4f, p.X1 / 2.4f, p.Z1 / 2.4f);
                ArtBatch hazard = B(Low, Kit.Hazard);
                hazard.Top(p.X0, p.Z0, p.X1, p.Z0 + 0.28f, h + 0.016f,
                    0f, 0f, (p.X1 - p.X0) / 0.56f, 0.5f);
                hazard.Top(p.X1 - 0.28f, p.Z0, p.X1, 22.5f, h + 0.016f,
                    0f, 0f, 0.5f, (22.5f - p.Z0) / 0.56f);
                steel.Box(p.X0 + 0.02f, h, p.Z0, p.X0 + 0.10f, h + 0.14f, p.Z1);
                steel.Box(p.X0, h, p.Z1 - 0.10f, p.X1, h + 0.14f, p.Z1 - 0.02f);

                // Ramp: deck skin lifted along the slope normal, hazard
                // cheeks, a steel cliff face with stringers.
                MapRect r = DockyardLayout.RampRect;
                Vector3 n = new Vector3(0.394f, 0.919f, 0f) * 0.012f;
                Vector3 hi0 = new Vector3(r.X0, h, r.Z0) + n;
                Vector3 hi1 = new Vector3(r.X0, h, r.Z1) + n;
                Vector3 lo0 = new Vector3(r.X1, 0f, r.Z0) + n;
                Vector3 lo1 = new Vector3(r.X1, 0f, r.Z1) + n;
                B(Low, Kit.Deck).Quad(hi0, hi1, lo1, lo0,
                    new Vector2(0f, 0f), new Vector2(0f, 1f),
                    new Vector2(3.2f, 1f), new Vector2(3.2f, 0f));
                Vector3 lift = new Vector3(0.394f, 0.919f, 0f) * 0.010f;
                hazard.Quad(hi0 + lift, hi0 + lift + new Vector3(0f, 0f, 0.24f),
                    lo0 + lift + new Vector3(0f, 0f, 0.24f), lo0 + lift,
                    Vector2.zero, Vector2.up, new Vector2(8f, 1f),
                    new Vector2(8f, 0f));
                // South cliff triangle, 1 cm proud, with two stringers.
                mid.Quad(new Vector3(r.X1, 0f, r.Z0 - 0.01f),
                    new Vector3(r.X0, 0f, r.Z0 - 0.01f),
                    new Vector3(r.X0, h, r.Z0 - 0.01f),
                    new Vector3(r.X0, h, r.Z0 - 0.01f),
                    Vector2.zero, Vector2.right, Vector2.one, Vector2.one);
                steel.Beam(new Vector3(r.X0, h - 0.15f, r.Z0 - 0.05f),
                    new Vector3(r.X1, 0.12f, r.Z0 - 0.05f), 0.14f);
                for (int i = 1; i <= 3; i++)
                {
                    float x = Mathf.Lerp(r.X0, r.X1, i / 4f);
                    float y = h * (r.X1 - x) / (r.X1 - r.X0);
                    steel.Box(x - 0.07f, 0f, r.Z0 - 0.06f, x + 0.07f, y,
                        r.Z0 + 0.02f);
                }
            }

            /// <summary>Floodlight pole with a two-head bar. Callers put
            /// these outside the walkable union or in dead corners.</summary>
            internal void Lamp(float x, float z, float baseY, float height,
                float yawDegrees)
            {
                ArtBatch steel = B(High, Kit.SteelDark);
                steel.Tube(new Vector3(x, baseY, z),
                    new Vector3(x, baseY + height, z), 0.07f, 8);
                steel.Box(x - 0.22f, baseY, z - 0.22f, x + 0.22f,
                    baseY + 0.35f, z + 0.22f);
                float yaw = yawDegrees * Mathf.Deg2Rad;
                Vector3 right = new Vector3(Mathf.Cos(yaw), 0f,
                    -Mathf.Sin(yaw));
                Vector3 top = new Vector3(x, baseY + height, z);
                steel.Beam(top - right * 0.85f, top + right * 0.85f, 0.08f);
                for (int i = -1; i <= 1; i += 2)
                {
                    Vector3 head = top + right * (0.5f * i) +
                        new Vector3(0f, -0.12f, 0f);
                    B(High, Kit.Steel).BoxC(head, new Vector3(0.55f, 0.28f,
                        0.22f));
                    B(High, Kit.LampGlow).BoxC(
                        head + new Vector3(0f, -0.10f, 0f),
                        new Vector3(0.46f, 0.06f, 0.16f));
                }
            }

            // ---- roofs and interiors ----------------------------------------

            private void RoofsAndInteriors()
            {
                float ceiling = DockyardLayout.CeilingHeight;
                float top = ceiling + DockyardLayout.RoofSlabThickness;
                for (int i = 0; i < DockyardLayout.Roofs.Length; i++)
                {
                    RoofDef d = DockyardLayout.Roofs[i];
                    float x0 = d.X0 - 0.5f, x1 = d.X1 + 0.5f;
                    float z0 = d.Z0 - 0.5f, z1 = d.Z1 + 0.5f;
                    B(Roof, Kit.Roof).CastShadow = false;
                    B(Roof, Kit.Roof).Top(x0, z0, x1, z1, top + 0.008f,
                        x0 / 3f, z0 / 3f, x1 / 3f, z1 / 3f);
                    B(Roof, Kit.SteelDark).Box(x0 - 0.04f, top - 0.10f,
                        z0 - 0.04f, x1 + 0.04f, top + 0.02f, z0 + 0.06f);
                    B(Roof, Kit.SteelDark).Box(x0 - 0.04f, top - 0.10f,
                        z1 - 0.06f, x1 + 0.04f, top + 0.02f, z1 + 0.04f);
                    // Pale ceiling: two point lights bounce off this in
                    // the player's eye, if not in the renderer's.
                    B(Roof, d.Region == MapRegion.SiteB
                            ? Kit.Ceiling : Kit.Ceiling)
                        .Bottom(d.X0, d.Z0, d.X1, d.Z1, ceiling - 0.01f,
                            0f, 0f, 1f, 1f);
                }
                WarehouseRoof(top);
                WarehouseInterior(ceiling);
                TunnelInterior(ceiling);
                GlassDressing();
            }

            private void WarehouseRoof(float top)
            {
                // Skylight strips, vents and plant boxes above the 5 m
                // walls, so the B roof has a skyline from A.
                for (int i = 0; i < 3; i++)
                {
                    float z = 12.5f + i * 4.5f;
                    B(Roof, Kit.SteelDark).Box(14f, top, z - 0.7f, 26f,
                        top + 0.22f, z + 0.7f);
                    B(Roof, Kit.WindowGlow).Top(14.2f, z - 0.55f, 25.8f,
                        z + 0.55f, top + 0.23f, 0f, 0f, 1f, 1f);
                }
                float[] vents = { 15f, 20f, 25f };
                for (int i = 0; i < vents.Length; i++)
                {
                    B(Roof, Kit.Steel).Tube(
                        new Vector3(vents[i], top, 23.5f),
                        new Vector3(vents[i], top + 1.1f, 23.5f), 0.32f, 10);
                    B(Roof, Kit.SteelDark).Box(vents[i] - 0.45f, top + 1.1f,
                        23.05f, vents[i] + 0.45f, top + 1.28f, 23.95f);
                }
                B(Roof, Kit.SteelPale).Box(16f, top, 9.8f, 19.5f, top + 1.15f,
                    11.4f);
                B(Roof, Kit.SteelDark).Box(16.3f, top + 1.15f, 10.1f, 19.2f,
                    top + 1.30f, 11.1f);
                B(Roof, Kit.SteelPale).Box(21f, top, 9.8f, 23.6f, top + 0.9f,
                    11.2f);
            }

            private void WarehouseInterior(float ceiling)
            {
                ArtBatch steel = B(Roof, Kit.Steel);
                ArtBatch dark = B(Roof, Kit.SteelDark);
                // Roof trusses across the hall, bottom chord at 4.02 m:
                // over every sightline a standing player has, under the
                // 4.5 m ceiling.
                for (int i = 0; i < 5; i++)
                {
                    float z = 11f + i * 3f;
                    steel.Box(12.1f, 4.02f, z - 0.07f, 27.9f, 4.16f, z + 0.07f);
                    steel.Box(12.1f, ceiling - 0.16f, z - 0.07f, 27.9f,
                        ceiling - 0.04f, z + 0.07f);
                    for (int k = 0; k < 8; k++)
                    {
                        float x = 13f + k * 2f;
                        dark.Beam(new Vector3(x, 4.09f, z),
                            new Vector3(x + 1f, ceiling - 0.10f, z), 0.06f);
                        dark.Beam(new Vector3(x + 2f, 4.09f, z),
                            new Vector3(x + 1f, ceiling - 0.10f, z), 0.06f);
                    }
                    // High-bay fixtures between the trusses.
                    if (i < 4)
                        for (int k = 0; k < 3; k++)
                        {
                            float x = 15.5f + k * 4.5f;
                            float lz = z + 1.5f;
                            dark.Tube(new Vector3(x, ceiling, lz),
                                new Vector3(x, 3.98f, lz), 0.025f, 6);
                            steel.Box(x - 0.55f, 3.86f, lz - 0.18f,
                                x + 0.55f, 3.98f, lz + 0.18f);
                            B(Roof, Kit.LampGlow).Bottom(x - 0.48f,
                                lz - 0.13f, x + 0.48f, lz + 0.13f, 3.855f,
                                0f, 0f, 1f, 1f);
                        }
                }
                // Ventilation duct and a cable tray, both over 3.8 m.
                B(Roof, Kit.SteelPale).Tube(new Vector3(20f, 4.18f, 9.3f),
                    new Vector3(20f, 4.18f, 24.7f), 0.27f, 12);
                for (int i = 0; i < 6; i++)
                    dark.Box(19.68f, 4.18f, 10.5f + i * 2.6f, 20.32f,
                        ceiling, 10.62f + i * 2.6f);
                dark.Box(12.25f, 3.62f, 9.3f, 12.55f, 3.72f, 24.7f);
                B(Roof, Kit.Orange).Tube(new Vector3(12.40f, 3.80f, 9.3f),
                    new Vector3(12.40f, 3.80f, 24.7f), 0.045f, 6);
            }

            private void TunnelInterior(float ceiling)
            {
                // Each straight leg gets a pipe pair at 3.1 m, a cable
                // tray and ceiling light bars. Nothing under 2.6 m but
                // the painted wall band: the tunnel is 3 m wide and a
                // pipe at head height would own the crosshair.
                float[,] legs =
                {
                    { 25f, -25.5f, 25f, -13.5f }, { 22f, -12f, 25f, -11.5f },
                    { 22f, -9.5f, 22f, 0.5f }, { 22f, 2.5f, 26f, 2.5f },
                    { 26f, 4.5f, 26f, 8.5f }
                };
                ArtBatch steel = B(Roof, Kit.Steel);
                ArtBatch dark = B(Roof, Kit.SteelDark);
                for (int i = 0; i < legs.GetLength(0); i++)
                {
                    Vector3 a = new Vector3(legs[i, 0], 0f, legs[i, 1]);
                    Vector3 b = new Vector3(legs[i, 2], 0f, legs[i, 3]);
                    Vector3 dir = (b - a).normalized;
                    Vector3 side = new Vector3(dir.z, 0f, -dir.x);
                    Vector3 off = side * 1.18f;
                    steel.Tube(a + off + Vector3.up * 3.15f,
                        b + off + Vector3.up * 3.15f, 0.09f, 8);
                    B(Roof, Kit.Teal).Tube(a + off + Vector3.up * 2.88f,
                        b + off + Vector3.up * 2.88f, 0.055f, 8);
                    dark.Tube(a - off + Vector3.up * 3.45f,
                        b - off + Vector3.up * 3.45f, 0.04f, 6);
                    float length = Vector3.Distance(a, b);
                    int lights = Mathf.Max(1, Mathf.RoundToInt(length / 3.2f));
                    for (int k = 0; k < lights; k++)
                    {
                        Vector3 c = Vector3.Lerp(a, b,
                            (k + 0.5f) / lights);
                        steel.BoxC(c + Vector3.up * (ceiling - 0.10f),
                            new Vector3(Mathf.Abs(dir.x) * 1.5f + 0.24f,
                                0.10f, Mathf.Abs(dir.z) * 1.5f + 0.24f));
                        B(Roof, Kit.LampGlow).BoxC(
                            c + Vector3.up * (ceiling - 0.17f),
                            new Vector3(Mathf.Abs(dir.x) * 1.36f + 0.16f,
                                0.045f, Mathf.Abs(dir.z) * 1.36f + 0.16f));
                    }
                    // Pipe hangers.
                    int hangers = Mathf.Max(1, Mathf.RoundToInt(length / 2.6f));
                    for (int k = 0; k <= hangers; k++)
                    {
                        Vector3 c = Vector3.Lerp(a, b, k / (float)hangers) + off;
                        dark.Beam(c + Vector3.up * 3.15f,
                            c + Vector3.up * ceiling, 0.045f);
                    }
                }
            }

            private void GlassDressing()
            {
                // The greybox glass keeps its collider and tag untouched;
                // this is a daylight pane and mullions 1 cm inside it.
                for (int i = 0; i < DockyardLayout.Glass.Length; i++)
                {
                    GlassDef g = DockyardLayout.Glass[i];
                    bool west = g.X0 < 20f;
                    float x = west ? g.X1 + 0.01f : g.X0 - 0.01f;
                    ArtBatch glow = B(Low, Kit.WindowGlow);
                    if (west)
                        glow.PlusX(x, g.Z0, g.Z1, g.Y0, g.Y1, 0f, 1f, 0f, 1f);
                    else
                        glow.MinusX(x, g.Z0, g.Z1, g.Y0, g.Y1, 0f, 1f, 0f, 1f);
                    ArtBatch dark = B(Low, Kit.SteelDark);
                    float proud = west ? 0.05f : -0.05f;
                    for (int k = 0; k <= 4; k++)
                    {
                        float z = Mathf.Lerp(g.Z0, g.Z1, k / 4f);
                        dark.Box(Mathf.Min(x, x + proud), g.Y0 - 0.04f,
                            z - 0.035f, Mathf.Max(x, x + proud),
                            g.Y1 + 0.04f, z + 0.035f);
                    }
                    dark.Box(Mathf.Min(x, x + proud), (g.Y0 + g.Y1) * 0.5f - 0.03f,
                        g.Z0, Mathf.Max(x, x + proud),
                        (g.Y0 + g.Y1) * 0.5f + 0.03f, g.Z1);
                }
            }

            // ---- wall dressing -----------------------------------------------

            /// <summary>Flat panel on a wall face, 3 cm proud at most.
            /// Direction as WallFace; the frame is a dark border box.</summary>
            private void Panel(Material material, int dir, float line,
                float a, float b, float y0, float y1, bool frame)
            {
                if (frame)
                    Face(B(Low, Kit.SteelDark), dir, line, a - 0.12f,
                        b + 0.12f, y0 - 0.10f, y1 + 0.12f, 0.020f, 0f, 1f,
                        1000f);
                ArtBatch batch = B(Low, material);
                // Texture once across the panel, not world-scale.
                switch (dir)
                {
                    case 0: batch.PlusX(line + 0.030f, a, b, y0, y1, 0f, 1f, 0f, 1f); break;
                    case 1: batch.MinusX(line - 0.030f, a, b, y0, y1, 0f, 1f, 0f, 1f); break;
                    case 2: batch.PlusZ(line + 0.030f, a, b, y0, y1, 0f, 1f, 0f, 1f); break;
                    default: batch.MinusZ(line - 0.030f, a, b, y0, y1, 0f, 1f, 0f, 1f); break;
                }
            }

            private void WallDressing()
            {
                // B warehouse: shutters and recessed racking, all flat,
                // all on wall runs checked against the openings (south
                // doors at x 14-17 and 24.5-27.5, back connector
                // x 13-17 on the north).
                Panel(Kit.Shutter, 3, 25f, 22.6f, 27.2f, 0.05f, 3.45f, true);
                Panel(Kit.Shutter, 2, 9f, 18.0f, 23.2f, 0.05f, 3.45f, true);
                Panel(Kit.Racking, 0, 12f, 19.6f, 24.6f, 0.05f, 3.1f, true);
                Panel(Kit.Racking, 1, 28f, 17.6f, 24.6f, 0.05f, 3.1f, true);
                Panel(Kit.Racking, 0, 12f, 9.7f, 15.2f, 0.05f, 3.1f, true);
                // Dock bumpers and a fire point, 4 cm.
                ArtBatch dark = B(Low, Kit.SteelDark);
                dark.Box(22.8f, 0.25f, 24.93f, 23.3f, 0.85f, 24.99f);
                dark.Box(26.5f, 0.25f, 24.93f, 27.0f, 0.85f, 24.99f);
                B(Low, Kit.Red).Box(17.3f, 0.9f, 9.01f, 17.75f, 1.75f, 9.05f);

                // A site: a shutter in the east wall, electrical
                // cabinets and a high pipe run on the north.
                Panel(Kit.Shutter, 1, -11f, 10.0f, 15.0f, 0.05f, 3.45f, true);
                Panel(Kit.MetalCrate, 1, -11f, 20.5f, 23.5f, 0.1f, 2.1f, true);
                Panel(Kit.MetalCrate, 3, -26f, -21f, -18f, 0.1f, 2.1f, true);
                B(Low, Kit.Steel).Tube(new Vector3(-28.5f, 3.05f, 24.72f),
                    new Vector3(-22.3f, 3.05f, 24.72f), 0.07f, 8);
                B(Low, Kit.Orange).Tube(new Vector3(-28.5f, 2.82f, 24.76f),
                    new Vector3(-22.3f, 2.82f, 24.76f), 0.04f, 6);
                // Yards and mid: shutters where the walls are solid,
                // checked against the lane mouths.
                Panel(Kit.Shutter, 3, -27f, -9f, -3.5f, 0.05f, 3.45f, true);
                Panel(Kit.Shutter, 2, 28f, 6f, 11.5f, 0.05f, 3.45f, true);
                Panel(Kit.Racking, 3, -0.5f, 4f, 12f, 0.05f, 3.1f, true);
                Panel(Kit.Shutter, 3, -0.5f, -12f, -7f, 0.05f, 3.45f, true);
                Panel(Kit.MetalCrate, 0, 5f, -26f, -23f, 0.1f, 2.1f, true);
                Panel(Kit.MetalCrate, 1, 5f, 19.5f, 21.8f, 0.1f, 2.1f, true);
                // Backing plates behind the greybox site letters, so the
                // A and B read at lane distance. The letters themselves
                // stay the builder's, depth-tested, never through a wall.
                B(Low, Kit.SteelDark).Box(-21.7f, 2.0f, 24.90f, -18.3f,
                    4.8f, 24.97f);
                B(Low, Kit.Orange).Box(-21.7f, 4.62f, 24.88f, -18.3f,
                    4.8f, 24.97f);
                B(Low, Kit.SteelDark).Box(18.3f, 2.0f, 24.90f, 21.7f,
                    4.8f, 24.97f);
                B(Low, Kit.Blue).Box(18.3f, 4.62f, 24.88f, 21.7f, 4.8f,
                    24.97f);
            }
        }
    }
}
