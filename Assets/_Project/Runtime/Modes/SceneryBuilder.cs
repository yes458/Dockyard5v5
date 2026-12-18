using UnityEngine;
using UnityEngine.Rendering;

namespace FpsTraining
{
    /// <summary>
    /// One place that knows each surface's texture scale and whether it
    /// casts a shadow, so an arena, its berms and the treeline behind them
    /// can never merge the same material at two scales. Ground, painted
    /// lines and mountains do not cast: they are what shadows fall on, and
    /// keeping them out of the shadow map is most of the scenery's cost.
    /// </summary>
    public static class Surfaces
    {
        public static MeshBuilder Grass(MeshSet s, ArenaMaterials m)
        { return s.For(m.Grass, SurfaceScale.Grass, false); }
        public static MeshBuilder Gravel(MeshSet s, ArenaMaterials m)
        { return s.For(m.Floor, SurfaceScale.Gravel, false); }
        public static MeshBuilder Earth(MeshSet s, ArenaMaterials m)
        { return s.For(m.Earth, SurfaceScale.Earth, false); }
        public static MeshBuilder Concrete(MeshSet s, ArenaMaterials m)
        { return s.For(m.Wall, SurfaceScale.Concrete); }
        public static MeshBuilder Wood(MeshSet s, ArenaMaterials m)
        { return s.For(m.Crate, SurfaceScale.Wood); }
        public static MeshBuilder Rubber(MeshSet s, ArenaMaterials m)
        { return s.For(m.Rubber, SurfaceScale.Rubber); }
        public static MeshBuilder Sandbag(MeshSet s, ArenaMaterials m)
        { return s.For(m.Sandbag, SurfaceScale.Canvas); }
        public static MeshBuilder Paint(MeshSet s, ArenaMaterials m)
        { return s.For(m.Accent, SurfaceScale.Paint, false); }
        public static MeshBuilder White(MeshSet s, ArenaMaterials m)
        { return s.For(m.WhitePaint, SurfaceScale.Paint, false); }
        public static MeshBuilder Steel(MeshSet s, ArenaMaterials m)
        { return s.For(m.Steel, SurfaceScale.Steel); }
        public static MeshBuilder Dark(MeshSet s, ArenaMaterials m)
        { return s.For(m.Vest, SurfaceScale.Fabric); }
        public static MeshBuilder Bark(MeshSet s, ArenaMaterials m)
        { return s.For(m.Bark, SurfaceScale.Bark); }
        public static MeshBuilder Foliage(MeshSet s, ArenaMaterials m)
        { return s.For(m.Foliage, SurfaceScale.Foliage); }
        public static MeshBuilder Mountain(MeshSet s, ArenaMaterials m)
        { return s.For(m.Mountain, SurfaceScale.Mountain, false); }
    }

    /// <summary>
    /// The furniture of a range, modelled into whatever mesh set is handed
    /// in: battened crates, sandbag walls, concrete blocks and pillars,
    /// shooting benches, a canopy, barrels, signs, floodlights.
    ///
    /// Visuals only. Every collider is added by the caller at the size the
    /// mode has always had, and these are fitted to it - battens finish
    /// flush with a crate's collider rather than standing proud of it, so
    /// a bullet decal lands on the wood the player can see, and a sandbag
    /// wall has a dark core just inside its bags so a shot between two of
    /// them meets something.
    /// </summary>
    public static class RangeProps
    {
        public static void Crate(MeshSet set, ArenaMaterials m, Vector3 centre, Vector3 size)
        {
            MeshBuilder wood = Surfaces.Wood(set, m);
            wood.Box(centre, size - new Vector3(0.05f, 0.05f, 0.05f));
            Vector3 h = size * 0.5f;
            // Corner battens and a frame on every face, outer surface flush
            // with the collider.
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? -1f : 1f;
                float z = (i & 2) == 0 ? -1f : 1f;
                wood.Box(centre + new Vector3(x * (h.x - 0.045f), 0f, z * (h.z - 0.045f)),
                    new Vector3(0.09f, size.y, 0.09f));
            }
            for (int i = 0; i < 2; i++)
            {
                float y = i == 0 ? -1f : 1f;
                float railY = y * (h.y - 0.05f);
                wood.Box(centre + new Vector3(0f, railY, h.z - 0.025f),
                    new Vector3(size.x, 0.10f, 0.05f));
                wood.Box(centre + new Vector3(0f, railY, -h.z + 0.025f),
                    new Vector3(size.x, 0.10f, 0.05f));
                wood.Box(centre + new Vector3(h.x - 0.025f, railY, 0f),
                    new Vector3(0.05f, 0.10f, size.z));
                wood.Box(centre + new Vector3(-h.x + 0.025f, railY, 0f),
                    new Vector3(0.05f, 0.10f, size.z));
            }
            // A diagonal on the two big faces, and steel corner straps.
            float angle = Mathf.Atan2(size.y - 0.2f, size.x - 0.2f) * Mathf.Rad2Deg;
            float length = Mathf.Sqrt(Mathf.Pow(size.x - 0.2f, 2f) +
                Mathf.Pow(size.y - 0.2f, 2f));
            for (int i = 0; i < 2; i++)
            {
                float z = i == 0 ? 1f : -1f;
                wood.Box(centre + new Vector3(0f, 0f, z * (h.z - 0.025f)),
                    new Vector3(length, 0.11f, 0.045f),
                    Quaternion.Euler(0f, 0f, z * angle));
            }
            MeshBuilder steel = Surfaces.Steel(set, m);
            steel.Box(centre + new Vector3(0f, h.y - 0.012f, 0f),
                new Vector3(size.x * 0.98f, 0.025f, 0.07f));
        }

        public static void ConcreteBlock(MeshSet set, ArenaMaterials m, Vector3 centre,
            Vector3 size)
        {
            MeshBuilder concrete = Surfaces.Concrete(set, m);
            float cap = Mathf.Min(0.12f, size.y * 0.25f);
            concrete.Box(centre - new Vector3(0f, cap * 0.5f, 0f),
                new Vector3(size.x, size.y - cap, size.z));
            // A chamfered top: the edge a real precast block has, and the
            // highlight that stops it reading as a grey box.
            concrete.TaperedBox(centre + new Vector3(0f, size.y * 0.5f - cap * 0.5f, 0f),
                new Vector2(size.x, size.z),
                new Vector2(size.x - cap * 1.4f, size.z - cap * 1.4f), cap);
        }

        public static void Pillar(MeshSet set, ArenaMaterials m, Vector3 centre, Vector3 size)
        {
            ConcreteBlock(set, m, centre, size);
            // Painted band at eye height, so the corner is still the thing
            // the eye finds first.
            Surfaces.Paint(set, m).Box(new Vector3(centre.x, 1.55f, centre.z),
                new Vector3(size.x + 0.012f, 0.34f, size.z + 0.012f));
            Surfaces.White(set, m).Box(new Vector3(centre.x, 1.34f, centre.z),
                new Vector3(size.x + 0.012f, 0.07f, size.z + 0.012f));
        }

        /// <summary>Stacked bags in courses, alternating joints, each one a
        /// slightly different squash. Runs along the longer side.</summary>
        public static void SandbagWall(MeshSet set, ArenaMaterials m, Vector3 centre,
            Vector3 size, int seed)
        {
            bool alongX = size.x >= size.z;
            float length = alongX ? size.x : size.z;
            float depth = alongX ? size.z : size.x;
            Surfaces.Dark(set, m).Box(centre,
                new Vector3(size.x - 0.05f, size.y - 0.04f, size.z - 0.05f));

            MeshBuilder bags = Surfaces.Sandbag(set, m);
            const float course = 0.155f;
            const float bagLength = 0.56f;
            int rows = Mathf.Max(1, Mathf.RoundToInt(size.y / course));
            int perRow = Mathf.Max(1, Mathf.RoundToInt(length / bagLength));
            for (int row = 0; row < rows; row++)
            {
                float y = centre.y - size.y * 0.5f + (row + 0.5f) * size.y / rows;
                float offset = row % 2 == 0 ? 0f : bagLength * 0.5f;
                for (int i = 0; i < perRow; i++)
                {
                    float along = -length * 0.5f + (i + 0.5f) * length / perRow + offset;
                    if (along > length * 0.5f - 0.12f)
                        along -= length / perRow;
                    float wobble = MeshBuilder.Hash(seed + row * 17, i) - 0.5f;
                    Vector3 radii = new Vector3(bagLength * 0.52f, course * 0.58f,
                        depth * 0.52f);
                    Vector3 at = centre + new Vector3(along, y - centre.y, wobble * 0.03f);
                    if (!alongX)
                    {
                        radii = new Vector3(radii.z, radii.y, radii.x);
                        at = centre + new Vector3(wobble * 0.03f, y - centre.y, along);
                    }
                    bags.Ellipsoid(at, radii, Quaternion.Euler(0f, wobble * 7f, 0f),
                        10, 6, 0f, seed + row * 31 + i);
                }
            }
            // Timber walers holding the face, the way a built wall has.
            MeshBuilder wood = Surfaces.Wood(set, m);
            int posts = Mathf.Max(2, Mathf.RoundToInt(length / 1.5f) + 1);
            for (int i = 0; i < posts; i++)
            {
                float along = -length * 0.5f + length * i / (posts - 1);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 at = alongX
                        ? centre + new Vector3(along, 0f, side * (depth * 0.5f + 0.01f))
                        : centre + new Vector3(side * (depth * 0.5f + 0.01f), 0f, along);
                    wood.Box(at, new Vector3(0.09f, size.y + 0.06f, 0.09f));
                }
            }
        }

        /// <summary>A shooting bench: timber top on steel legs, with a stool
        /// and an ammunition box. Behind the firing point, never in a lane.</summary>
        public static void Bench(MeshSet set, ArenaMaterials m, Vector3 centre, int seed)
        {
            MeshBuilder wood = Surfaces.Wood(set, m);
            MeshBuilder steel = Surfaces.Steel(set, m);
            wood.Box(centre + new Vector3(0f, 0.90f, 0f), new Vector3(1.7f, 0.07f, 0.75f));
            wood.Box(centre + new Vector3(0f, 0.82f, 0.30f), new Vector3(1.7f, 0.10f, 0.06f));
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? -0.76f : 0.76f;
                float z = (i & 2) == 0 ? -0.30f : 0.30f;
                steel.Box(centre + new Vector3(x, 0.44f, z), new Vector3(0.07f, 0.88f, 0.07f));
            }
            steel.Box(centre + new Vector3(0f, 0.18f, -0.30f), new Vector3(1.52f, 0.05f, 0.05f));
            wood.Cylinder(centre + new Vector3(0.35f, 0.52f, -0.85f),
                centre + new Vector3(0.35f, 0.58f, -0.85f), 0.19f, 0.19f, 12);
            steel.Cylinder(centre + new Vector3(0.35f, 0.02f, -0.85f),
                centre + new Vector3(0.35f, 0.52f, -0.85f), 0.035f, 0.035f, 8);
            // Ammunition box and a spotting scope on a little tripod.
            Surfaces.Dark(set, m).Box(centre + new Vector3(-0.55f, 1.04f, 0.05f),
                new Vector3(0.34f, 0.20f, 0.18f), Quaternion.Euler(0f, 12f, 0f));
            steel.Box(centre + new Vector3(-0.55f, 1.16f, 0.05f),
                new Vector3(0.20f, 0.03f, 0.05f), Quaternion.Euler(0f, 12f, 0f));
            if (MeshBuilder.Hash(seed, 3) > 0.35f)
            {
                Vector3 scope = centre + new Vector3(0.62f, 1.22f, 0.10f);
                Surfaces.Dark(set, m).Cylinder(scope + new Vector3(0f, 0f, -0.16f),
                    scope + new Vector3(0f, 0.03f, 0.18f), 0.045f, 0.058f, 10);
                for (int i = 0; i < 3; i++)
                {
                    float a = i * 2.1f;
                    steel.Cylinder(scope - new Vector3(0f, 0.04f, 0f),
                        centre + new Vector3(0.62f + Mathf.Cos(a) * 0.16f, 0.94f,
                            0.10f + Mathf.Sin(a) * 0.16f), 0.012f, 0.012f, 5);
                }
            }
        }

        /// <summary>Posts, beams and a corrugated roof over the firing
        /// points. The roof is 3.1 m up and behind the spawn, so it shades
        /// the benches and never a sightline.</summary>
        public static void Canopy(MeshSet set, ArenaMaterials m, Vector3 centre,
            float width, float depth)
        {
            MeshBuilder steel = Surfaces.Steel(set, m);
            MeshBuilder wood = Surfaces.Wood(set, m);
            int posts = Mathf.Max(2, Mathf.RoundToInt(width / 4f) + 1);
            for (int i = 0; i < posts; i++)
            {
                float x = -width * 0.5f + width * i / (posts - 1);
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = side * (depth * 0.5f - 0.25f);
                    float top = side > 0 ? 3.25f : 2.95f;
                    wood.Box(centre + new Vector3(x, top * 0.5f, z),
                        new Vector3(0.14f, top, 0.14f));
                    Surfaces.Concrete(set, m).Box(centre + new Vector3(x, 0.14f, z),
                        new Vector3(0.36f, 0.28f, 0.36f));
                }
                wood.Box(centre + new Vector3(x, 3.12f, 0f),
                    new Vector3(0.10f, 0.14f, depth), Quaternion.Euler(-4.5f, 0f, 0f));
            }
            wood.Box(centre + new Vector3(0f, 3.28f, depth * 0.5f - 0.25f),
                new Vector3(width + 0.4f, 0.16f, 0.12f));
            wood.Box(centre + new Vector3(0f, 2.98f, -depth * 0.5f + 0.25f),
                new Vector3(width + 0.4f, 0.16f, 0.12f));
            // Roof sheet in strips, so the corrugation catches the sun in
            // bands instead of being one flat slab.
            int strips = Mathf.RoundToInt((width + 0.8f) / 0.55f);
            for (int i = 0; i < strips; i++)
            {
                float x = -(width + 0.8f) * 0.5f + (i + 0.5f) * (width + 0.8f) / strips;
                float lift = i % 2 == 0 ? 0.018f : -0.018f;
                steel.Box(centre + new Vector3(x, 3.22f + lift, 0f),
                    new Vector3((width + 0.8f) / strips + 0.02f, 0.035f, depth + 0.7f),
                    Quaternion.Euler(-4.5f, 0f, 0f));
            }
        }

        public static void Barrel(MeshSet set, ArenaMaterials m, Vector3 centre, bool painted)
        {
            MeshBuilder body = painted ? Surfaces.Paint(set, m) : Surfaces.Steel(set, m);
            body.Cylinder(centre, centre + Vector3.up * 0.90f, 0.30f, 0.30f, 14);
            MeshBuilder steel = Surfaces.Steel(set, m);
            for (int i = 0; i < 3; i++)
            {
                float y = 0.16f + i * 0.30f;
                steel.Cylinder(centre + Vector3.up * y, centre + Vector3.up * (y + 0.045f),
                    0.315f, 0.315f, 14);
            }
        }

        public static void TyreStack(MeshSet set, ArenaMaterials m, Vector3 centre, int tyres)
        {
            MeshBuilder rubber = Surfaces.Rubber(set, m);
            for (int i = 0; i < tyres; i++)
            {
                float y = 0.13f + i * 0.245f;
                float shift = (MeshBuilder.Hash(91, i) - 0.5f) * 0.07f;
                // A squashed ring of a tyre: fat ellipsoid with a dark hub
                // sunk into it reads correctly at range distance.
                rubber.Ellipsoid(centre + new Vector3(shift, y, shift * 0.5f),
                    new Vector3(0.36f, 0.13f, 0.36f), 14, 6);
                Surfaces.Dark(set, m).Cylinder(
                    centre + new Vector3(shift, y + 0.05f, shift * 0.5f),
                    centre + new Vector3(shift, y + 0.13f, shift * 0.5f), 0.19f, 0.19f, 12);
            }
        }

        /// <summary>A range sign: posts, a pale board, an orange band and a
        /// target roundel. No lettering - generated text would be mush at
        /// this size, and a roundel says it anyway.</summary>
        public static void Sign(MeshSet set, ArenaMaterials m, Vector3 centre, float facing)
        {
            Quaternion turn = Quaternion.Euler(0f, facing, 0f);
            MeshBuilder wood = Surfaces.Wood(set, m);
            for (int side = -1; side <= 1; side += 2)
                wood.Box(centre + turn * new Vector3(0.55f * side, 0.85f, -0.05f),
                    new Vector3(0.09f, 1.7f, 0.09f), turn);
            Surfaces.White(set, m).Box(centre + turn * new Vector3(0f, 1.55f, 0f),
                new Vector3(1.5f, 0.85f, 0.05f), turn);
            Surfaces.Paint(set, m).Box(centre + turn * new Vector3(0f, 1.86f, 0.035f),
                new Vector3(1.5f, 0.22f, 0.02f), turn);
            Surfaces.Dark(set, m).Cylinder(centre + turn * new Vector3(-0.42f, 1.42f, 0.03f),
                centre + turn * new Vector3(-0.42f, 1.42f, 0.055f), 0.20f, 0.20f, 16);
            Surfaces.Paint(set, m).Cylinder(centre + turn * new Vector3(-0.42f, 1.42f, 0.05f),
                centre + turn * new Vector3(-0.42f, 1.42f, 0.07f), 0.10f, 0.10f, 14);
            for (int i = 0; i < 3; i++)
                Surfaces.Dark(set, m).Box(
                    centre + turn * new Vector3(0.22f, 1.58f - i * 0.16f, 0.035f),
                    new Vector3(0.72f - i * 0.12f, 0.055f, 0.02f), turn);
        }

        public static void Floodlight(MeshSet set, ArenaMaterials m, Vector3 centre,
            float facing)
        {
            MeshBuilder steel = Surfaces.Steel(set, m);
            Quaternion turn = Quaternion.Euler(0f, facing, 0f);
            steel.Cylinder(centre, centre + Vector3.up * 8.4f, 0.14f, 0.09f, 10);
            Surfaces.Concrete(set, m).Cylinder(centre - Vector3.up * 0.1f,
                centre + Vector3.up * 0.35f, 0.42f, 0.36f, 10);
            steel.Box(centre + turn * new Vector3(0f, 8.35f, 0.25f),
                new Vector3(1.7f, 0.09f, 0.09f), turn);
            for (int i = -1; i <= 1; i++)
            {
                Vector3 at = centre + turn * new Vector3(0.62f * i, 8.55f, 0.38f);
                Surfaces.Dark(set, m).Box(at, new Vector3(0.46f, 0.30f, 0.16f),
                    turn * Quaternion.Euler(24f, 0f, 0f));
                Surfaces.White(set, m).Box(at + turn * new Vector3(0f, -0.03f, 0.09f),
                    new Vector3(0.38f, 0.22f, 0.02f), turn * Quaternion.Euler(24f, 0f, 0f));
            }
        }

        /// <summary>The red flag that says the range is live, on a pole at
        /// the backstop corner. Static, but modelled with a wave in it.</summary>
        public static void RangeFlag(MeshSet set, ArenaMaterials m, Vector3 centre)
        {
            Surfaces.Steel(set, m).Cylinder(centre, centre + Vector3.up * 5.4f,
                0.045f, 0.03f, 8);
            MeshBuilder cloth = set.For(m.TargetBody, SurfaceScale.Fabric);
            const int segments = 7;
            for (int i = 0; i < segments; i++)
            {
                float x0 = i * 0.24f;
                float x1 = (i + 1) * 0.24f;
                Vector3 a = centre + new Vector3(x0, 5.35f - i * 0.035f,
                    Mathf.Sin(i * 1.2f) * 0.11f);
                Vector3 b = centre + new Vector3(x1, 5.35f - (i + 1) * 0.035f,
                    Mathf.Sin((i + 1) * 1.2f) * 0.11f);
                // Both faces, because a flag is seen from both sides and
                // the material is not double-sided.
                cloth.Quad(a, b, b - Vector3.up * 0.92f, a - Vector3.up * 0.92f,
                    new Vector2(x0, 1f), new Vector2(x1, 1f),
                    new Vector2(x1, 0f), new Vector2(x0, 0f));
                cloth.Quad(b, a, a - Vector3.up * 0.92f, b - Vector3.up * 0.92f,
                    new Vector2(x1, 1f), new Vector2(x0, 1f),
                    new Vector2(x0, 0f), new Vector2(x1, 0f));
            }
        }
    }

    /// <summary>
    /// Everything outside the walls: grass to the horizon, treelines round
    /// each arena, rolling hills, hazy ridges, floodlights, flags and a
    /// cloud dome. The five arenas are 80 m apart on one scene, so this is
    /// built as one shooting complex rather than five dioramas - berms and
    /// trees fill the gaps, and what a player sees over a side wall is the
    /// next bay's treeline, which is what a real complex looks like.
    ///
    /// Training comes first in every number here. Nothing has a collider,
    /// nothing stands inside an arena, the trees are far enough out that
    /// their shadows fall on berms and grass, and the sun is high and
    /// behind the firing point so targets are lit from the front. Trees are
    /// chunked per arena so frustum culling still works; the ridges and the
    /// ground are a few thousand triangles between them and always drawn.
    /// </summary>
    public static class SceneryBuilder
    {
        /// <summary>Counts from the last build, for validation and the log.</summary>
        public static int TreeCount { get; private set; }
        public static int TriangleCount { get; private set; }
        public static int RendererCount { get; private set; }

        public static void Build(Transform parent, ArenaMaterials m)
        {
            TreeCount = 0;
            TriangleCount = 0;
            RendererCount = 0;

            MeshSet ground = new MeshSet();
            // One grass field under the whole complex, textured in world
            // coordinates, with worn earth where vehicles would go.
            Surfaces.Grass(ground, m).Plane(new Vector3(230f, -0.07f, 0f),
                new Vector2(1040f, 560f));
            MeshBuilder earth = Surfaces.Earth(ground, m);
            for (int i = 0; i < 46; i++)
            {
                float x = -90f + MeshBuilder.Hash(410, i) * 700f;
                float z = (MeshBuilder.Hash(411, i) - 0.5f) * 240f;
                if (Mathf.Abs(z) < 46f)
                    z += z < 0f ? -46f : 46f;
                earth.Disc(new Vector3(x, -0.045f, z),
                    new Vector2(6f + MeshBuilder.Hash(412, i) * 14f,
                        4f + MeshBuilder.Hash(413, i) * 9f), 14, 500 + i);
            }
            Finish(ground, parent, "Ground");

            MeshSet ridges = new MeshSet();
            // Near hills, green; far ridges, blue-grey rock under the fog.
            Ridge(Surfaces.Earth(ridges, m), -220f, 740f, 82f, 128f, 11f, 17, true);
            Ridge(Surfaces.Earth(ridges, m), -220f, 740f, -88f, -134f, 10f, 23, true);
            Ridge(Surfaces.Mountain(ridges, m), -260f, 780f, 150f, 235f, 58f, 31, true);
            Ridge(Surfaces.Mountain(ridges, m), -260f, 780f, -158f, -242f, 52f, 37, true);
            Ridge(Surfaces.Mountain(ridges, m), -240f, 240f, -150f, -235f, 50f, 41, false);
            // East of the bot arena (x 480, wall at 506) and the
            // calibration wall: the old toe at 470 stood inside the
            // bot range once it was built there - real captures showed
            // the ridge crossing the firing line.
            Ridge(Surfaces.Mountain(ridges, m), -240f, 240f, 640f, 725f, 54f, 43, false);
            Finish(ridges, parent, "Hills");

            ArenaBounds[] all = ArenaLayout.All;
            for (int i = 0; i < all.Length; i++)
                AroundArena(parent, m, all[i], i);
            // The bot range gets the same treelines and furniture;
            // its side rows sit 38 m out, clear of the calibration
            // wall at x 400.
            AroundArena(parent, m, ArenaLayout.Bot, all.Length);

            Clouds(parent, m);
            Debug.Log("[Stage4] Scenery: " + TreeCount + " trees, " + TriangleCount +
                      " triangles, " + RendererCount + " renderers.");
        }

        private static void Finish(MeshSet set, Transform parent, string name)
        {
            TriangleCount += set.TriangleCount;
            RendererCount += set.Build(parent, name).Count;
        }

        // ---- Round one arena --------------------------------------------------

        private static void AroundArena(Transform parent, ArenaMaterials m,
            ArenaBounds b, int index)
        {
            MeshSet set = new MeshSet();
            int seed = 1000 + index * 137;
            Vector3 c = b.Centre;

            // Treelines: three or four ragged rows behind the backstop and
            // the spawn berm, two in the gap at each side. Rows get taller
            // and thinner with distance, which is most of the depth.
            float[] backRows = { 14f, 21f, 30f, 42f };
            for (int row = 0; row < backRows.Length; row++)
            {
                Row(set, m, c.x - 39f, c.x + 39f, c.z + b.MaxZ + backRows[row],
                    5.5f + row * 1.6f, seed + row * 19, true);
                Row(set, m, c.x - 39f, c.x + 39f, c.z + b.MinZ - backRows[row] - 2f,
                    5.5f + row * 1.6f, seed + 300 + row * 19, true);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                for (int row = 0; row < 2; row++)
                {
                    float x = c.x + side * (b.HalfWidth + 12f + row * 7f);
                    if (Mathf.Abs(x - c.x) > 38.5f)
                        continue;
                    Row(set, m, c.z + b.MinZ - 6f, c.z + b.MaxZ + 6f, x,
                        6.5f + row * 2f, seed + 600 + (side + 1) * 50 + row * 13, false);
                }
            }

            // Bushes and rocks along the berm toes, where nobody mows.
            for (int i = 0; i < 30; i++)
            {
                float t = MeshBuilder.Hash(seed + 71, i);
                bool back = i % 2 == 0;
                Vector3 at = new Vector3(c.x + (t - 0.5f) * (b.HalfWidth * 2f + 18f), 0f,
                    c.z + (back ? b.MaxZ + 11.5f + MeshBuilder.Hash(seed + 72, i) * 3f
                                : b.MinZ - 11f - MeshBuilder.Hash(seed + 72, i) * 3f));
                Bush(set, m, at, 0.7f + MeshBuilder.Hash(seed + 73, i) * 0.9f, seed + i);
            }
            for (int i = 0; i < 12; i++)
            {
                Vector3 at = new Vector3(
                    c.x + (MeshBuilder.Hash(seed + 81, i) - 0.5f) * 74f, 0f,
                    c.z + (i % 2 == 0 ? b.MaxZ + 13.5f : b.MinZ - 14f) +
                    (MeshBuilder.Hash(seed + 82, i) - 0.5f) * 4f);
                float size = 0.35f + MeshBuilder.Hash(seed + 83, i) * 0.75f;
                Surfaces.Mountain(set, m).Ellipsoid(at + Vector3.up * size * 0.4f,
                    new Vector3(size, size * 0.65f, size * 0.8f),
                    Quaternion.Euler(0f, MeshBuilder.Hash(seed + 84, i) * 180f, 0f),
                    8, 5, 0.28f, seed + 900 + i);
            }

            // The complex's own furniture, outside the walls: floodlights
            // at the corners, a live flag, signs, barrels and tyres by the
            // gate, a gravel apron behind the firing point.
            // All of it clear of the berm toes (10 m out at the spawn end,
            // 9.6 at the sides), except the flag, which stands on the
            // backstop crest where a range flag belongs.
            Surfaces.Gravel(set, m).Plane(
                new Vector3(c.x, -0.03f, c.z + b.MinZ - 13f),
                new Vector2(b.HalfWidth * 2f + 10f, 7f));
            RangeProps.Floodlight(set, m,
                new Vector3(c.x - b.HalfWidth - 11f, 0f, c.z + b.MinZ - 12f), 35f);
            RangeProps.Floodlight(set, m,
                new Vector3(c.x + b.HalfWidth + 11f, 0f, c.z + b.MinZ - 12f), -35f);
            RangeProps.RangeFlag(set, m,
                new Vector3(c.x + b.HalfWidth + 3f, ArenaLayout.BackBermHeight - 0.25f,
                    c.z + b.MaxZ + 5.6f));
            RangeProps.Sign(set, m, new Vector3(c.x - 5f, 0f, c.z + b.MinZ - 12.5f), 180f);
            RangeProps.Barrel(set, m, new Vector3(c.x + 6f, 0f, c.z + b.MinZ - 12.2f), true);
            RangeProps.Barrel(set, m, new Vector3(c.x + 6.8f, 0f, c.z + b.MinZ - 12.8f), false);
            RangeProps.TyreStack(set, m,
                new Vector3(c.x - 9f, 0f, c.z + b.MinZ - 12.4f), 4);
            RangeProps.TyreStack(set, m,
                new Vector3(c.x - 9.9f, 0f, c.z + b.MinZ - 11.7f), 3);

            Finish(set, parent, "Scenery " + index);
        }

        /// <summary>A ragged row of trees along x (or along z, at a fixed
        /// x), with gaps in it. A row with no gaps is a hedge.</summary>
        private static void Row(MeshSet set, ArenaMaterials m, float from, float to,
            float fixedCoord, float spacing, int seed, bool alongX)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt((to - from) / spacing));
            for (int i = 0; i <= count; i++)
            {
                if (MeshBuilder.Hash(seed + 5, i) < 0.14f)
                    continue;
                float along = Mathf.Lerp(from, to, (float)i / count) +
                    (MeshBuilder.Hash(seed + 6, i) - 0.5f) * spacing * 0.7f;
                float drift = (MeshBuilder.Hash(seed + 7, i) - 0.5f) * 4.5f;
                Vector3 at = alongX ? new Vector3(along, 0f, fixedCoord + drift)
                                    : new Vector3(fixedCoord + drift, 0f, along);
                float height = 8.5f + MeshBuilder.Hash(seed + 8, i) * 6f;
                if (MeshBuilder.Hash(seed + 9, i) < 0.55f)
                    Pine(set, m, at, height, seed * 3 + i * 7);
                else
                    Broadleaf(set, m, at, height * 0.82f, seed * 3 + i * 7);
                TreeCount++;
            }
        }

        private static void Pine(MeshSet set, ArenaMaterials m, Vector3 at, float height,
            int seed)
        {
            MeshBuilder bark = Surfaces.Bark(set, m);
            MeshBuilder leaves = Surfaces.Foliage(set, m);
            float lean = (MeshBuilder.Hash(seed, 1) - 0.5f) * 0.5f;
            bark.Cylinder(at - Vector3.up * 0.2f,
                at + new Vector3(lean, height * 0.62f, 0f), 0.20f, 0.09f, 7);
            // Four tiers, each narrower and drooping a little more than the
            // one above, with a leader on top.
            for (int tier = 0; tier < 4; tier++)
            {
                float t = tier / 3f;
                float y = height * (0.26f + t * 0.46f);
                float radius = height * 0.20f * (1f - t * 0.62f) + 0.35f;
                leaves.Cone(at + new Vector3(lean * t, y, 0f), radius,
                    height * 0.30f, 9, 0.20f, seed + tier * 13);
            }
            leaves.Cone(at + new Vector3(lean, height * 0.82f, 0f), height * 0.055f + 0.2f,
                height * 0.22f, 7, 0.15f, seed + 61);
        }

        private static void Broadleaf(MeshSet set, ArenaMaterials m, Vector3 at,
            float height, int seed)
        {
            MeshBuilder bark = Surfaces.Bark(set, m);
            MeshBuilder leaves = Surfaces.Foliage(set, m);
            Vector3 fork = at + new Vector3((MeshBuilder.Hash(seed, 2) - 0.5f) * 0.6f,
                height * 0.42f, 0f);
            bark.Cylinder(at - Vector3.up * 0.2f, fork, 0.26f, 0.16f, 8);
            // Branches out to the canopy blobs, so the crown is held up by
            // something when a player looks at it from the side.
            for (int i = 0; i < 4; i++)
            {
                float a = i * 1.7f + MeshBuilder.Hash(seed, 3) * 2f;
                float reach = height * (0.14f + MeshBuilder.Hash(seed + i, 4) * 0.12f);
                Vector3 blob = fork + new Vector3(Mathf.Cos(a) * reach,
                    height * (0.20f + MeshBuilder.Hash(seed + i, 5) * 0.20f),
                    Mathf.Sin(a) * reach);
                bark.Cylinder(fork, blob - Vector3.up * 0.4f, 0.10f, 0.045f, 6);
                float size = height * (0.20f + MeshBuilder.Hash(seed + i, 6) * 0.09f);
                leaves.Ellipsoid(blob, new Vector3(size, size * 0.78f, size * 0.92f),
                    Quaternion.Euler(0f, a * 40f, 0f), 10, 7, 0.24f, seed + i * 29);
            }
            leaves.Ellipsoid(fork + Vector3.up * height * 0.38f,
                new Vector3(height * 0.24f, height * 0.20f, height * 0.22f),
                Quaternion.identity, 10, 7, 0.24f, seed + 131);
        }

        private static void Bush(MeshSet set, ArenaMaterials m, Vector3 at, float size,
            int seed)
        {
            MeshBuilder leaves = Surfaces.Foliage(set, m);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 2.1f + MeshBuilder.Hash(seed, 1) * 3f;
                leaves.Ellipsoid(at + new Vector3(Mathf.Cos(a) * size * 0.45f,
                        size * (0.45f + MeshBuilder.Hash(seed + i, 2) * 0.3f),
                        Mathf.Sin(a) * size * 0.45f),
                    new Vector3(size * 0.72f, size * 0.55f, size * 0.66f),
                    Quaternion.Euler(0f, a * 30f, 0f), 8, 5, 0.30f, seed + i * 17);
            }
        }

        // ---- Hills and ridges ---------------------------------------------------

        /// <summary>
        /// One ridge: a toe, a shoulder, a crest and a back slope, with the
        /// crest height wandering on two scales so it has peaks and saddles
        /// rather than a sawtooth. Along x, or along z for the two ends of
        /// the complex. Flat shaded, a few hundred triangles, and the fog
        /// does the rest.
        /// </summary>
        private static void Ridge(MeshBuilder builder, float from, float to,
            float toe, float back, float height, int seed, bool alongX)
        {
            const float step = 13f;
            int count = Mathf.CeilToInt((to - from) / step);
            // Profile across the ridge: where, and how much of the height.
            float[] across = { 0f, 0.34f, 0.58f, 0.78f, 1f };
            float[] rise = { 0f, 0.42f, 1f, 0.72f, 0f };
            Vector3[,] points = new Vector3[count + 1, across.Length];
            for (int i = 0; i <= count; i++)
            {
                float along = from + i * step;
                float crest = height * (0.55f + 0.45f * Wander(seed, i)) +
                    height * 0.16f * (MeshBuilder.Hash(seed + 3, i) - 0.5f);
                for (int j = 0; j < across.Length; j++)
                {
                    float offset = Mathf.Lerp(toe, back, across[j]) +
                        (j == 0 || j == across.Length - 1
                            ? 0f : (MeshBuilder.Hash(seed + j * 7, i) - 0.5f) * 14f);
                    float y = crest * rise[j] *
                        (0.85f + MeshBuilder.Hash(seed + j * 11, i) * 0.3f) - 0.5f;
                    points[i, j] = alongX ? new Vector3(along, y, offset)
                                          : new Vector3(offset, y, along);
                }
            }
            // Winding has to follow which way the ridge faces, or half the
            // horizon is inside out.
            bool flip = (back > toe) == alongX;
            for (int i = 0; i < count; i++)
            {
                for (int j = 0; j < across.Length - 1; j++)
                {
                    if (flip)
                        builder.QuadPlan(points[i, j], points[i, j + 1],
                            points[i + 1, j + 1], points[i + 1, j]);
                    else
                        builder.QuadPlan(points[i, j], points[i + 1, j],
                            points[i + 1, j + 1], points[i, j + 1]);
                }
            }
        }

        /// <summary>Smooth 0..1 wandering, from hashes a few steps apart.</summary>
        private static float Wander(int seed, int i)
        {
            const int span = 5;
            int low = i / span;
            float t = (i - low * span) / (float)span;
            t = t * t * (3f - 2f * t);
            return Mathf.Lerp(MeshBuilder.Hash(seed, low),
                MeshBuilder.Hash(seed, low + 1), t);
        }

        // ---- Clouds ---------------------------------------------------------------

        /// <summary>
        /// A dome of generated cloud, following the camera in plan so it is
        /// the same sky over every arena. The procedural skybox under it
        /// owns the blue, the haze at the horizon and the sun disc, which
        /// therefore always agrees with the shadows; this only adds the
        /// weather. Transparent, no depth write, front faces culled.
        /// </summary>
        private static void Clouds(Transform parent, ArenaMaterials m)
        {
            if (m.Clouds == null)
                return;
            const int segments = 36;
            const int rings = 9;
            MeshBuilder dome = new MeshBuilder(1f);
            for (int ring = 0; ring < rings; ring++)
            {
                for (int i = 0; i < segments; i++)
                {
                    dome.Quad(DomePoint(i, ring, segments, rings),
                        DomePoint(i, ring + 1, segments, rings),
                        DomePoint(i + 1, ring + 1, segments, rings),
                        DomePoint(i + 1, ring, segments, rings),
                        new Vector2((float)i / segments, (float)ring / rings),
                        new Vector2((float)i / segments, (float)(ring + 1) / rings),
                        new Vector2((float)(i + 1) / segments, (float)(ring + 1) / rings),
                        new Vector2((float)(i + 1) / segments, (float)ring / rings));
                }
            }
            GameObject go = new GameObject("Clouds");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = dome.Build("Clouds");
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = m.Clouds;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.AddComponent<SkyFollow>();
            TriangleCount += dome.TriangleCount;
            RendererCount++;
        }

        private static Vector3 DomePoint(int i, int ring, int segments, int rings)
        {
            float phi = Mathf.Lerp(3f, 90f, (float)ring / rings) * Mathf.Deg2Rad;
            float theta = i * 2f * Mathf.PI / segments;
            return new Vector3(Mathf.Cos(theta) * Mathf.Cos(phi) * 245f,
                Mathf.Sin(phi) * 155f, Mathf.Sin(theta) * Mathf.Cos(phi) * 245f);
        }
    }

    /// <summary>Keeps the cloud dome over the player. One transform write a
    /// frame, no allocation, and the camera is found once.</summary>
    public sealed class SkyFollow : MonoBehaviour
    {
        private Transform _camera;

        private void LateUpdate()
        {
            if (_camera == null)
            {
                Camera main = Camera.main;
                if (main == null)
                    return;
                _camera = main.transform;
            }
            transform.position = new Vector3(_camera.position.x, 0f, _camera.position.z);
        }
    }
}
