using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace FpsTraining.Maps
{
    public sealed class MapBuildOptions
    {
        public bool DebugMarkers;
        /// <summary>Barriers start open: a greybox you cannot walk out
        /// of is a bad first impression, and match flow will close them
        /// when it exists.</summary>
        public bool BarriersEnabled;
        /// <summary>Two shadowless point lights in the B warehouse and
        /// one in the tunnel. Scene lighting is otherwise the caller's;
        /// a roofed room with no light at all would just look broken.</summary>
        public bool InteriorLights = true;
        public bool StaticGeometry = true;
        /// <summary>Layer for roof slabs, -1 to leave the default. The
        /// map does not invent layer indices; a minimap camera that
        /// wants to cull roofs by layer passes its own here, and
        /// SetRoofsVisible works either way.</summary>
        public int RoofLayer = -1;
        /// <summary>The port art pass (DockyardArt). On everywhere the
        /// map is shown; a test can build the bare greybox to prove the
        /// art changed no tagged solid.</summary>
        public bool Art = true;
    }

    /// <summary>
    /// One built Dockyard. Everything is a child of Root and every
    /// layout coordinate is local to it, so the same build serves the
    /// origin scenes and the offset in-game map: callers go through
    /// ToWorld / ToLocal instead of adding offsets by hand and drifting.
    /// </summary>
    public sealed class MapInstance
    {
        public Transform Root;
        public Transform GeometryRoot;
        public Transform RoofsRoot;
        public Transform MarkersRoot;
        public Transform SignsRoot;
        public Transform DebugRoot;
        /// <summary>Art roots, deliberately outside Geometry and
        /// Roofs: the validator fails any untagged renderer under
        /// those, and art carries no SurfaceTag by contract. Art is
        /// low dressing a minimap may see, ArtRoofs hides with the
        /// roofs, ArtOverhead is the skyline the minimap hides.</summary>
        public Transform ArtRoot;
        public Transform ArtRoofsRoot;
        public Transform ArtOverheadRoot;

        public readonly List<SpawnPoint> Spawns = new List<SpawnPoint>();
        public readonly List<BarrierVolume> Barriers = new List<BarrierVolume>();
        public readonly List<BuyZone> BuyZones = new List<BuyZone>();
        public readonly List<PlantZone> PlantZones = new List<PlantZone>();
        public readonly List<CalloutZone> Callouts = new List<CalloutZone>();
        public readonly List<TacticalNode> Nodes = new List<TacticalNode>();
        public SpikeSpawn SpikeSpawn;

        public readonly List<SurfaceTag> SurfaceTags = new List<SurfaceTag>();
        /// <summary>Every solid's penetration annotation, stamped by
        /// the same Tag path that registers the SurfaceTag, so the
        /// two lists are the same length by construction. Spawn
        /// barriers are the one collider without one (the solver
        /// treats BarrierVolume as impenetrable outright).</summary>
        public readonly List<PenetrationSurface> PenetrationSurfaces =
            new List<PenetrationSurface>();
        /// <summary>Eye-height occluder colliders, registered by the
        /// builder so the validator never raycasts the shooting range
        /// that happens to share the scene.</summary>
        public readonly List<Collider> Occluders = new List<Collider>();

        // Runtime-created assets, listed for the Editor scene builder:
        // a scene file cannot keep references to materials, the ramp
        // mesh or the stripe texture unless they are saved as assets
        // first. Boxes share Unity's built-in cube mesh and need none.
        public readonly List<Material> GeneratedMaterials = new List<Material>();
        public readonly List<Mesh> GeneratedMeshes = new List<Mesh>();
        public readonly List<Texture2D> GeneratedTextures = new List<Texture2D>();

        public Vector3 Offset { get { return Root != null ? Root.position : Vector3.zero; } }

        /// <summary>Plan bounds of the walkable footprint, map-local.
        /// Minimap, big map and validator all read this one rectangle.</summary>
        public Rect MapBounds
        {
            get
            {
                return new Rect(DockyardLayout.BoundsX0, DockyardLayout.BoundsZ0,
                    DockyardLayout.BoundsX1 - DockyardLayout.BoundsX0,
                    DockyardLayout.BoundsZ1 - DockyardLayout.BoundsZ0);
            }
        }

        public Vector3 ToWorld(Vector3 local)
        {
            return Root != null ? Root.TransformPoint(local) : local;
        }

        public Vector3 ToLocal(Vector3 world)
        {
            return Root != null ? Root.InverseTransformPoint(world) : world;
        }

        /// <summary>World point to 0..1 map space: x east, y north.
        /// Image rows run the other way, which is the drawing code's
        /// one flip to make, stated here so nobody flips twice.</summary>
        public Vector2 WorldToMapNormalized(Vector3 world)
        {
            Vector3 local = ToLocal(world);
            Rect bounds = MapBounds;
            return new Vector2((local.x - bounds.x) / bounds.width,
                (local.z - bounds.y) / bounds.height);
        }

        public void SetDebugMarkersVisible(bool visible)
        {
            if (DebugRoot != null)
                DebugRoot.gameObject.SetActive(visible);
        }

        public bool DebugMarkersVisible
        {
            get { return DebugRoot != null && DebugRoot.gameObject.activeSelf; }
        }

        public void SetRoofsVisible(bool visible)
        {
            if (RoofsRoot != null)
                RoofsRoot.gameObject.SetActive(visible);
            // Roof skins, ceiling and trusses go with the slabs, or a
            // top-down shot with roofs hidden photographs beams.
            if (ArtRoofsRoot != null)
                ArtRoofsRoot.gameObject.SetActive(visible);
        }

        /// <summary>Switch both spawn barriers. NavMesh carving settles
        /// a frame or two later; see MapNavMesh.CarvingSettleFrames.</summary>
        public void SetBarriersEnabled(bool enabled)
        {
            for (int i = 0; i < Barriers.Count; i++)
                Barriers[i].SetBarrierEnabled(enabled);
        }

        public bool BarriersEnabled
        {
            get { return Barriers.Count > 0 && Barriers[0].BarrierEnabled; }
        }

        public CalloutZone CalloutAtWorld(Vector3 world)
        {
            Vector3 local = ToLocal(world);
            CalloutZone found = null;
            for (int i = 0; i < Callouts.Count; i++)
                if (Callouts[i].ContainsLocal(local))
                    found = Callouts[i];
            return found;
        }

        public PlantZone PlantZoneFor(SiteId site)
        {
            for (int i = 0; i < PlantZones.Count; i++)
                if (PlantZones[i].Site == site)
                    return PlantZones[i];
            return null;
        }
    }

    /// <summary>
    /// Builds the greybox from DockyardLayout and nothing else: merged
    /// floor slabs per region, perimeter walls generated outside the
    /// walkable union and merged into long runs, covers, the A platform
    /// and ramp, roofs in their own group, glass, signs, markers and
    /// debug visuals. Shared flat-colour URP Lit materials, built-in
    /// cube mesh, static flags on geometry. No lighting beyond optional
    /// interior points, no player, no NavMesh: MapNavMesh bakes what
    /// this registers, and the scene or glue layer owns sun and sky.
    ///
    /// Colour is information in a greybox, not decoration: attacker
    /// ground is warm, defender ground cool, lanes neutral, sites
    /// tinted toward their side, and the big A and B are readable from
    /// the lane exits. It is still flat blocks and says so.
    /// </summary>
    public static class DockyardBuilder
    {
        public static MapInstance Build(Transform parent, Vector3 offset,
            bool debugMarkers)
        {
            return Build(parent, offset,
                new MapBuildOptions { DebugMarkers = debugMarkers });
        }

        public static MapInstance Build(Transform parent, Vector3 offset,
            MapBuildOptions options)
        {
            if (options == null)
                options = new MapBuildOptions();
            return new Session(options).Run(parent, offset);
        }

        private sealed class Session
        {
            private readonly MapBuildOptions _options;
            private readonly MapInstance _map = new MapInstance();
            private readonly Dictionary<string, Material> _materials =
                new Dictionary<string, Material>();

            // Grid over the footprint plus a metre of margin for walls.
            private const float GridX0 = DockyardLayout.BoundsX0 - 1f;
            private const float GridZ0 = DockyardLayout.BoundsZ0 - 1f;
            private static readonly int GridX =
                Mathf.RoundToInt((DockyardLayout.BoundsX1 + 1f - GridX0) /
                                 DockyardLayout.CellSize);
            private static readonly int GridZ =
                Mathf.RoundToInt((DockyardLayout.BoundsZ1 + 1f - GridZ0) /
                                 DockyardLayout.CellSize);

            public Session(MapBuildOptions options)
            {
                _options = options;
            }

            public MapInstance Run(Transform parent, Vector3 offset)
            {
                GameObject root = new GameObject("Dockyard");
                if (parent != null)
                    root.transform.SetParent(parent, false);
                root.transform.localPosition = offset;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;
                _map.Root = root.transform;
                _map.GeometryRoot = Child(root.transform, "Geometry");
                _map.RoofsRoot = Child(root.transform, "Roofs");
                _map.MarkersRoot = Child(root.transform, "Markers");
                _map.SignsRoot = Child(root.transform, "Signs");
                _map.DebugRoot = Child(root.transform, "DebugMarkers");
                _map.ArtRoot = Child(root.transform, "Art");
                _map.ArtRoofsRoot = Child(root.transform, "ArtRoofs");
                _map.ArtOverheadRoot = Child(root.transform, "ArtOverhead");

                BuildFloorsAndWalls();
                BuildCovers();
                BuildPlatformAndRamp();
                BuildRoofsAndGlass();
                BuildSigns();
                BuildMarkers();
                BuildDebugVisuals();
                if (_options.InteriorLights)
                    BuildInteriorLights();
                // Last, and read-only over everything above: the art
                // pass dresses the tagged solids from outside their
                // roots and touches no collider, mesh or tag.
                if (_options.Art)
                    DockyardArt.Apply(_map, _options);

                _map.SetDebugMarkersVisible(_options.DebugMarkers);
                _map.SetBarriersEnabled(_options.BarriersEnabled);
                Physics.SyncTransforms();
                return _map;
            }

            private static Transform Child(Transform parent, string name)
            {
                GameObject go = new GameObject(name);
                go.transform.SetParent(parent, false);
                return go.transform;
            }

            // ---- materials -------------------------------------------

            private Material Lit(string key, Color colour, float smoothness)
            {
                Material material;
                if (_materials.TryGetValue(key, out material))
                    return material;
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                    shader = Shader.Find("Universal Render Pipeline/Unlit");
                material = new Material(shader) { name = "Dockyard " + key };
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", colour);
                material.color = colour;
                if (material.HasProperty("_Smoothness"))
                    material.SetFloat("_Smoothness", smoothness);
                if (material.HasProperty("_Metallic"))
                    material.SetFloat("_Metallic", 0f);
                _materials[key] = material;
                _map.GeneratedMaterials.Add(material);
                return material;
            }

            private Material Transparent(string key, Color colour, Texture2D texture)
            {
                Material material;
                if (_materials.TryGetValue(key, out material))
                    return material;
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                material = new Material(shader) { name = "Dockyard " + key };
                if (texture != null && material.HasProperty("_BaseMap"))
                    material.SetTexture("_BaseMap", texture);
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", colour);
                material.color = colour;
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.SetFloat("_Cull", (float)CullMode.Off);
                material.SetFloat("_AlphaClip", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.DisableKeyword("_ALPHATEST_ON");
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = (int)RenderQueue.Transparent + 10;
                _materials[key] = material;
                _map.GeneratedMaterials.Add(material);
                return material;
            }

            private Material FloorMaterial(MapRegion region)
            {
                switch (region)
                {
                    case MapRegion.AtkSpawn: return Lit("FloorAtkSpawn", new Color(0.62f, 0.50f, 0.40f), 0.05f);
                    case MapRegion.AtkYard: return Lit("FloorAtkYard", new Color(0.58f, 0.52f, 0.45f), 0.05f);
                    case MapRegion.SiteA: return Lit("FloorSiteA", new Color(0.66f, 0.58f, 0.46f), 0.05f);
                    case MapRegion.SiteB: return Lit("FloorSiteB", new Color(0.42f, 0.47f, 0.54f), 0.15f);
                    case MapRegion.DefYard: return Lit("FloorDefYard", new Color(0.47f, 0.52f, 0.58f), 0.05f);
                    case MapRegion.DefSpawn: return Lit("FloorDefSpawn", new Color(0.40f, 0.48f, 0.60f), 0.05f);
                    case MapRegion.BTunnel: return Lit("FloorTunnel", new Color(0.38f, 0.40f, 0.44f), 0.1f);
                    case MapRegion.Mid:
                    case MapRegion.MidLink: return Lit("FloorMid", new Color(0.52f, 0.52f, 0.50f), 0.05f);
                    default: return Lit("FloorLane", new Color(0.55f, 0.54f, 0.50f), 0.05f);
                }
            }

            // ---- boxes ------------------------------------------------

            private GameObject Box(Transform parent, string name, Vector3 centre,
                Vector3 size, Material material, bool collider)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name;
                go.transform.SetParent(parent, false);
                go.transform.localPosition = centre;
                go.transform.localScale = size;
                go.GetComponent<Renderer>().sharedMaterial = material;
                if (!collider)
                {
                    Collider box = go.GetComponent<Collider>();
                    if (Application.isPlaying)
                        UnityEngine.Object.Destroy(box);
                    else
                        UnityEngine.Object.DestroyImmediate(box);
                }
                return go;
            }

            private void Tag(GameObject go, string id, SurfaceType surface,
                bool navMesh, bool occluder, bool forbiddenWall = false)
            {
                SurfaceTag tag = go.AddComponent<SurfaceTag>();
                tag.GeometryId = id;
                tag.Surface = surface;
                tag.IncludeInNavMesh = navMesh;
                tag.BlocksSight = occluder;
                _map.SurfaceTags.Add(tag);
                // Penetration annotation rides the same path: a solid
                // cannot be tagged without being annotated, and the
                // audit (PenetrationAnnotation.Audit) fails any
                // collider that somehow is.
                _map.PenetrationSurfaces.Add(
                    PenetrationAnnotation.Stamp(go, id, surface,
                        forbiddenWall));
                if (occluder)
                {
                    Collider box = go.GetComponent<Collider>();
                    if (box != null)
                        _map.Occluders.Add(box);
                }
                if (_options.StaticGeometry)
                    go.isStatic = true;
            }

            private void Solid(Transform parent, string id, float x0, float z0,
                float x1, float z1, float y0, float y1, Material material,
                SurfaceType surface, bool navMesh, bool occluder,
                bool forbiddenWall = false)
            {
                GameObject go = Box(parent, id,
                    new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f),
                    new Vector3(x1 - x0, y1 - y0, z1 - z0), material, true);
                Tag(go, id, surface, navMesh, occluder, forbiddenWall);
            }

            // ---- floors and walls --------------------------------------

            private static float CellCenterX(int i)
            {
                return GridX0 + (i + 0.5f) * DockyardLayout.CellSize;
            }

            private static float CellCenterZ(int j)
            {
                return GridZ0 + (j + 0.5f) * DockyardLayout.CellSize;
            }

            private void BuildFloorsAndWalls()
            {
                // -1 outside, otherwise the region that owns the cell.
                // Last rect wins, matching DockyardLayout.TryRegion.
                int[,] owner = new int[GridX, GridZ];
                for (int i = 0; i < GridX; i++)
                    for (int j = 0; j < GridZ; j++)
                    {
                        MapRegion region;
                        owner[i, j] = DockyardLayout.TryRegion(
                            CellCenterX(i), CellCenterZ(j), out region)
                            ? (int)region : -1;
                    }

                // Floor slabs, greedy-merged per region, top exactly at
                // y 0. Overlaps were settled by ownership, so no two
                // slabs share a cell and nothing z-fights.
                bool[,] done = new bool[GridX, GridZ];
                int floorIndex = 0;
                for (int j = 0; j < GridZ; j++)
                    for (int i = 0; i < GridX; i++)
                    {
                        if (owner[i, j] < 0 || done[i, j])
                            continue;
                        int region = owner[i, j];
                        int x1 = i;
                        while (x1 + 1 < GridX && owner[x1 + 1, j] == region &&
                               !done[x1 + 1, j])
                            x1++;
                        int z1 = j;
                        bool grow = true;
                        while (grow && z1 + 1 < GridZ)
                        {
                            for (int x = i; x <= x1; x++)
                                if (owner[x, z1 + 1] != region || done[x, z1 + 1])
                                {
                                    grow = false;
                                    break;
                                }
                            if (grow)
                                z1++;
                        }
                        for (int x = i; x <= x1; x++)
                            for (int z = j; z <= z1; z++)
                                done[x, z] = true;
                        Solid(_map.GeometryRoot,
                            "Floor_" + (MapRegion)region + "_" + floorIndex++,
                            GridX0 + i * DockyardLayout.CellSize,
                            GridZ0 + j * DockyardLayout.CellSize,
                            GridX0 + (x1 + 1) * DockyardLayout.CellSize,
                            GridZ0 + (z1 + 1) * DockyardLayout.CellSize,
                            -0.25f, 0f, FloorMaterial((MapRegion)region),
                            SurfaceType.Ground, true, false);
                    }

                // Walls: every outside cell touching the union, corners
                // included (eight neighbours), so a convex corner is a
                // filled square and not a notch a capsule can worry at.
                // The union itself is never touched: lane widths in the
                // data are the widths in the world. Merged the same way,
                // which turns a few thousand cells into long runs.
                bool[,] wall = new bool[GridX, GridZ];
                for (int i = 0; i < GridX; i++)
                    for (int j = 0; j < GridZ; j++)
                    {
                        if (owner[i, j] >= 0)
                            continue;
                        for (int dx = -1; dx <= 1 && !wall[i, j]; dx++)
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                int x = i + dx, z = j + dz;
                                if (x >= 0 && z >= 0 && x < GridX && z < GridZ &&
                                    owner[x, z] >= 0)
                                    wall[i, j] = true;
                            }
                    }

                // Penetration class per wall cell, and the merge
                // key: interior partitions (walkable both sides
                // within 3.5 m) stay Hard concrete; the outer ring,
                // void-facing, spawn and bounds walls are
                // impenetrable. Merging across the class boundary
                // would let one annotation lie about half a run, so
                // runs merge only within their class.
                bool[,] wallInterior = new bool[GridX, GridZ];
                for (int i = 0; i < GridX; i++)
                    for (int j = 0; j < GridZ; j++)
                        if (wall[i, j])
                            wallInterior[i, j] =
                                PenetrationAnnotation
                                    .IsInteriorWallCell(
                                        CellCenterX(i),
                                        CellCenterZ(j));

                Material concrete = Lit("WallConcrete",
                    new Color(0.72f, 0.72f, 0.70f), 0.05f);
                bool[,] wallDone = new bool[GridX, GridZ];
                int wallIndex = 0;
                for (int j = 0; j < GridZ; j++)
                    for (int i = 0; i < GridX; i++)
                    {
                        if (!wall[i, j] || wallDone[i, j])
                            continue;
                        bool interior = wallInterior[i, j];
                        int x1 = i;
                        while (x1 + 1 < GridX && wall[x1 + 1, j] &&
                               !wallDone[x1 + 1, j] &&
                               wallInterior[x1 + 1, j] == interior)
                            x1++;
                        int z1 = j;
                        bool grow = true;
                        while (grow && z1 + 1 < GridZ)
                        {
                            for (int x = i; x <= x1; x++)
                                if (!wall[x, z1 + 1] ||
                                    wallDone[x, z1 + 1] ||
                                    wallInterior[x, z1 + 1] != interior)
                                {
                                    grow = false;
                                    break;
                                }
                            if (grow)
                                z1++;
                        }
                        for (int x = i; x <= x1; x++)
                            for (int z = j; z <= z1; z++)
                                wallDone[x, z] = true;
                        float wx0 = GridX0 + i * DockyardLayout.CellSize;
                        float wz0 = GridZ0 + j * DockyardLayout.CellSize;
                        float wx1 = GridX0 +
                            (x1 + 1) * DockyardLayout.CellSize;
                        float wz1 = GridZ0 +
                            (z1 + 1) * DockyardLayout.CellSize;
                        Solid(_map.GeometryRoot, "Wall_" + wallIndex++,
                            wx0, wz0, wx1, wz1,
                            0f, DockyardLayout.WallHeight, concrete,
                            SurfaceType.Concrete, true, true,
                            !interior);
                    }
            }

            private void BuildCovers()
            {
                // Container colours rotate by position in the list, so a
                // rebuild is identical and a screenshot can be compared
                // against the last one.
                Material[] containers =
                {
                    Lit("ContainerRust", new Color(0.62f, 0.30f, 0.22f), 0.25f),
                    Lit("ContainerBlue", new Color(0.22f, 0.38f, 0.55f), 0.25f),
                    Lit("ContainerGreen", new Color(0.25f, 0.45f, 0.36f), 0.25f),
                    Lit("ContainerGrey", new Color(0.48f, 0.50f, 0.52f), 0.25f),
                };
                Material wood = Lit("CratesWood", new Color(0.66f, 0.52f, 0.34f), 0.05f);
                Material metal = Lit("MetalDark", new Color(0.30f, 0.33f, 0.38f), 0.4f);
                Material concrete = Lit("CoverConcrete", new Color(0.62f, 0.62f, 0.60f), 0.05f);
                int containerIndex = 0;
                for (int i = 0; i < DockyardLayout.Covers.Length; i++)
                {
                    CoverDef cover = DockyardLayout.Covers[i];
                    Material material;
                    switch (cover.Surface)
                    {
                        case SurfaceType.Container:
                            material = containers[containerIndex++ % containers.Length];
                            break;
                        case SurfaceType.Wood: material = wood; break;
                        case SurfaceType.Metal: material = metal; break;
                        default: material = concrete; break;
                    }
                    Solid(_map.GeometryRoot, cover.Id, cover.X0, cover.Z0,
                        cover.X1, cover.Z1, cover.BaseY,
                        cover.BaseY + cover.Height, material, cover.Surface,
                        true, true);
                }
            }

            private void BuildPlatformAndRamp()
            {
                MapRect platform = DockyardLayout.PlatformRect;
                Solid(_map.GeometryRoot, "SiteAPlatform", platform.X0, platform.Z0,
                    platform.X1, platform.Z1, 0f, DockyardLayout.PlatformHeight,
                    Lit("PlatformConcrete", new Color(0.58f, 0.57f, 0.54f), 0.05f),
                    SurfaceType.Concrete, true, true);

                // The ramp is the one generated mesh: a prism whose low
                // edge is east at ground level and whose high edge meets
                // the platform exactly, south face a plain cliff triangle
                // (dropping off is allowed, climbing the side is not a
                // route). No guard rail in the greybox; the north side is
                // the site wall already.
                MapRect ramp = DockyardLayout.RampRect;
                float h = DockyardLayout.PlatformHeight;
                Vector3 a = new Vector3(ramp.X0, 0f, ramp.Z0);
                Vector3 b = new Vector3(ramp.X1, 0f, ramp.Z0);
                Vector3 c = new Vector3(ramp.X1, 0f, ramp.Z1);
                Vector3 d = new Vector3(ramp.X0, 0f, ramp.Z1);
                Vector3 e = new Vector3(ramp.X0, h, ramp.Z0);
                Vector3 f = new Vector3(ramp.X0, h, ramp.Z1);
                Mesh mesh = new Mesh { name = "Dockyard Ramp" };
                mesh.vertices = new[] { a, b, c, d, e, f };
                mesh.triangles = new[]
                {
                    // Wound so every normal points out of the prism; an
                    // inside-out ramp is invisible and bakes as nothing.
                    4, 5, 1, 5, 2, 1,   // slope, facing up and east
                    0, 4, 1,            // south cliff triangle
                    3, 2, 5,            // north triangle, against the wall
                    0, 3, 4, 3, 5, 4,   // west face, against the platform
                    0, 1, 3, 1, 2, 3,   // underside
                };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                _map.GeneratedMeshes.Add(mesh);

                GameObject go = new GameObject("SiteAPlatformRamp");
                go.transform.SetParent(_map.GeometryRoot, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial =
                    Lit("RampMetal", new Color(0.40f, 0.43f, 0.47f), 0.35f);
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                Tag(go, "SiteAPlatformRamp", SurfaceType.Metal, true, true);
            }

            private void BuildRoofsAndGlass()
            {
                Material roof = Lit("RoofDark", new Color(0.30f, 0.32f, 0.36f), 0.2f);
                for (int i = 0; i < DockyardLayout.Roofs.Length; i++)
                {
                    RoofDef def = DockyardLayout.Roofs[i];
                    // Slabs reach half a metre past the room so they sit
                    // on the walls instead of leaving a bright seam.
                    GameObject go = Box(_map.RoofsRoot, def.Id,
                        new Vector3((def.X0 + def.X1) * 0.5f,
                            DockyardLayout.CeilingHeight +
                            DockyardLayout.RoofSlabThickness * 0.5f,
                            (def.Z0 + def.Z1) * 0.5f),
                        new Vector3(def.X1 - def.X0 + 1f,
                            DockyardLayout.RoofSlabThickness,
                            def.Z1 - def.Z0 + 1f), roof, true);
                    if (_options.RoofLayer >= 0)
                        go.layer = _options.RoofLayer;
                    Tag(go, def.Id, SurfaceType.Metal, false, false);
                }

                Material glass = Transparent("Glass",
                    new Color(0.55f, 0.75f, 0.90f, 0.35f), null);
                for (int i = 0; i < DockyardLayout.Glass.Length; i++)
                {
                    GlassDef def = DockyardLayout.Glass[i];
                    Solid(_map.GeometryRoot, def.Id, def.X0, def.Z0, def.X1,
                        def.Z1, def.Y0, def.Y1, glass, SurfaceType.Glass,
                        false, false);
                }
            }

            // ---- signs -------------------------------------------------

            private void BuildSigns()
            {
                // Big site letters on the north walls, facing the lanes
                // attackers arrive from, plus the plant areas washed in
                // translucent colour with a hard border. TextMesh with
                // the built-in font: Latin only, which is all a greybox
                // sign needs, and no font asset to lose.
                Letter("A", new Vector3(-20f, 3.4f, 24.72f), 0f,
                    new Color(0.85f, 0.42f, 0.16f), 2.2f);
                Letter("B", new Vector3(20f, 3.4f, 24.72f), 0f,
                    new Color(0.20f, 0.45f, 0.80f), 2.2f);
                // Lane letters sit on the arm walls beside the mouths,
                // not floating over the openings.
                Letter("A", new Vector3(-21.5f, 3.2f, -26.08f), 0f,
                    new Color(0.85f, 0.42f, 0.16f), 1.2f);
                Letter("B", new Vector3(21f, 3.2f, -26.08f), 0f,
                    new Color(0.20f, 0.45f, 0.80f), 1.2f);

                PlantMarking(DockyardLayout.PlantZoneA,
                    new Color(0.90f, 0.50f, 0.18f, 0.07f),
                    new Color(0.85f, 0.42f, 0.16f));
                PlantMarking(DockyardLayout.PlantZoneB,
                    new Color(0.25f, 0.50f, 0.85f, 0.07f),
                    new Color(0.20f, 0.45f, 0.80f));
            }

            // The built-in font material does not depth-test (verified
            // on the laptop 2026-12-16: site letters showed through
            // every wall), and URP Unlit renders the alpha-only atlas
            // black. Text gets the DockyardText shader instead:
            // vertex colour times atlas alpha, depth-tested.
            private void ApplyFont(GameObject go, TextMesh mesh, Color colour)
            {
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null)
                    font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                if (font == null)
                    return;
                mesh.font = font;
                mesh.color = colour;
                Material material;
                if (!_materials.TryGetValue("Text", out material))
                {
                    Shader shader = Resources.Load<Shader>("Shaders/DockyardText");
                    if (shader == null)
                        shader = Shader.Find("FpsTraining/DockyardText");
                    material = new Material(shader) { name = "Dockyard Text" };
                    material.SetTexture("_MainTex", font.material.mainTexture);
                    _materials["Text"] = material;
                    _map.GeneratedMaterials.Add(material);
                }
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            private void Letter(string text, Vector3 local, float yaw,
                Color colour, float height)
            {
                GameObject go = new GameObject("Sign " + text);
                go.transform.SetParent(_map.SignsRoot, false);
                go.transform.localPosition = local;
                go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                TextMesh mesh = go.AddComponent<TextMesh>();
                ApplyFont(go, mesh, colour);
                mesh.text = text;
                mesh.fontSize = 128;
                mesh.fontStyle = FontStyle.Bold;
                mesh.color = colour;
                mesh.anchor = TextAnchor.MiddleCenter;
                mesh.alignment = TextAlignment.Center;
                // characterSize is metres per font unit at fontSize 10;
                // this keeps the asked height close at 128.
                mesh.characterSize = height * 10f / 128f;
            }

            private void PlantMarking(MapRect rect, Color wash, Color edge)
            {
                Material washMaterial = Transparent("PlantWash" + rect.Region,
                    wash, null);
                Box(_map.SignsRoot, "PlantMarking" + rect.Region,
                    new Vector3(rect.CenterX, 0.02f, rect.CenterZ),
                    new Vector3(rect.Width, 0.04f, rect.Depth), washMaterial, false);
                Material edgeMaterial = Lit("PlantEdge" + rect.Region, edge, 0.1f);
                const float t = 0.18f;
                Box(_map.SignsRoot, "PlantEdgeS",
                    new Vector3(rect.CenterX, 0.03f, rect.Z0 + t * 0.5f),
                    new Vector3(rect.Width, 0.06f, t), edgeMaterial, false);
                Box(_map.SignsRoot, "PlantEdgeN",
                    new Vector3(rect.CenterX, 0.03f, rect.Z1 - t * 0.5f),
                    new Vector3(rect.Width, 0.06f, t), edgeMaterial, false);
                Box(_map.SignsRoot, "PlantEdgeW",
                    new Vector3(rect.X0 + t * 0.5f, 0.03f, rect.CenterZ),
                    new Vector3(t, 0.06f, rect.Depth), edgeMaterial, false);
                Box(_map.SignsRoot, "PlantEdgeE",
                    new Vector3(rect.X1 - t * 0.5f, 0.03f, rect.CenterZ),
                    new Vector3(t, 0.06f, rect.Depth), edgeMaterial, false);
            }

            // ---- markers -----------------------------------------------

            private GameObject Marker(string name, Vector3 local, float yaw)
            {
                GameObject go = new GameObject(name);
                go.transform.SetParent(_map.MarkersRoot, false);
                go.transform.localPosition = local;
                go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                return go;
            }

            private static BoxCollider Trigger(GameObject go, MapRect rect)
            {
                go.transform.localPosition =
                    new Vector3(rect.CenterX, 2f, rect.CenterZ);
                BoxCollider box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                // Below the floor and above the platform, so a point
                // standing on either is plainly inside, not on a face.
                box.size = new Vector3(rect.Width, 5f, rect.Depth);
                return box;
            }

            private void BuildMarkers()
            {
                for (int i = 0; i < DockyardLayout.Spawns.Length; i++)
                {
                    SpawnDef def = DockyardLayout.Spawns[i];
                    GameObject go = Marker("Spawn_" + def.Team + "_" + def.Index,
                        new Vector3(def.X, 0f, def.Z), def.YawDegrees);
                    SpawnPoint spawn = go.AddComponent<SpawnPoint>();
                    spawn.Team = def.Team;
                    spawn.Index = def.Index;
                    spawn.YawDegrees = def.YawDegrees;
                    _map.Spawns.Add(spawn);
                }

                Barrier(TeamId.Attack, DockyardLayout.BarrierAttackCenter,
                    DockyardLayout.BarrierAttackWidth);
                Barrier(TeamId.Defense, DockyardLayout.BarrierDefenseCenter,
                    DockyardLayout.BarrierDefenseWidth);

                GameObject buyA = Marker("BuyZone_Attack", Vector3.zero, 0f);
                Trigger(buyA, DockyardLayout.BuyZoneAttack);
                BuyZone buyAttack = buyA.AddComponent<BuyZone>();
                buyAttack.Team = TeamId.Attack;
                buyAttack.LocalRect = DockyardLayout.BuyZoneAttack;
                _map.BuyZones.Add(buyAttack);

                GameObject buyD = Marker("BuyZone_Defense", Vector3.zero, 0f);
                Trigger(buyD, DockyardLayout.BuyZoneDefense);
                BuyZone buyDefense = buyD.AddComponent<BuyZone>();
                buyDefense.Team = TeamId.Defense;
                buyDefense.LocalRect = DockyardLayout.BuyZoneDefense;
                _map.BuyZones.Add(buyDefense);

                Plant(SiteId.A, DockyardLayout.PlantZoneA);
                Plant(SiteId.B, DockyardLayout.PlantZoneB);

                GameObject spike = Marker("SpikeSpawn",
                    DockyardLayout.SpikeSpawnLocal, 0f);
                _map.SpikeSpawn = spike.AddComponent<SpikeSpawn>();

                foreach (MapRegion region in Enum.GetValues(typeof(MapRegion)))
                {
                    RegionAnchor anchor = DockyardLayout.Anchor(region);
                    GameObject go = Marker("Callout_" + region,
                        new Vector3(anchor.X, 0f, anchor.Z), anchor.YawDegrees);
                    CalloutZone callout = go.AddComponent<CalloutZone>();
                    callout.Region = region;
                    callout.DisplayName = MapNames.English(region);
                    callout.DisplayNameChinese = MapNames.Chinese(region);
                    callout.LocalAnchor = new Vector3(anchor.X, 0f, anchor.Z);
                    callout.AnchorYawDegrees = anchor.YawDegrees;
                    for (int i = 0; i < DockyardLayout.WalkableRects.Length; i++)
                        if (DockyardLayout.WalkableRects[i].Region == region)
                            callout.LocalRects.Add(DockyardLayout.WalkableRects[i]);
                    _map.Callouts.Add(callout);
                }

                for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
                {
                    NodeDef def = DockyardLayout.Nodes[i];
                    GameObject go = Marker("Node_" + def.Id,
                        def.LocalPosition, def.YawDegrees);
                    TacticalNode node = go.AddComponent<TacticalNode>();
                    node.Id = def.Id;
                    node.Type = def.Type;
                    node.Region = def.Region;
                    node.Team = def.Team;
                    node.Label = MapNames.English(def.Region) + " " + def.Type;
                    node.YawDegrees = def.YawDegrees;
                    node.Hidden = def.Hidden;
                    node.LocalPeek = def.LocalPeek;
                    _map.Nodes.Add(node);
                }
            }

            private void Plant(SiteId site, MapRect rect)
            {
                GameObject go = Marker("PlantZone_" + site, Vector3.zero, 0f);
                Trigger(go, rect);
                PlantZone zone = go.AddComponent<PlantZone>();
                zone.Site = site;
                zone.LocalRect = rect;
                _map.PlantZones.Add(zone);
            }

            private void Barrier(TeamId team, Vector3 centre, float width)
            {
                // Unscaled root, scaled visual child: a NavMeshObstacle
                // or collider size read through a scaled transform is a
                // classic quiet mismatch.
                GameObject go = Marker("Barrier_" + team,
                    new Vector3(centre.x, DockyardLayout.BarrierHeight * 0.5f,
                        centre.z), 0f);
                GameObject visual = Box(go.transform, "Stripes", Vector3.zero,
                    new Vector3(width, DockyardLayout.BarrierHeight,
                        DockyardLayout.BarrierDepth),
                    BarrierMaterial(), false);
                BoxCollider box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(width, DockyardLayout.BarrierHeight,
                    DockyardLayout.BarrierDepth);
                NavMeshObstacle obstacle = go.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Box;
                obstacle.center = Vector3.zero;
                obstacle.size = box.size;
                obstacle.carving = true;
                obstacle.carveOnlyStationary = false;

                BarrierVolume barrier = go.AddComponent<BarrierVolume>();
                barrier.Team = team;
                barrier.Bind(visual.GetComponent<Renderer>(), box, obstacle);
                _map.Barriers.Add(barrier);
            }

            private Material BarrierMaterial()
            {
                // One stripe tile stretched over a 16 m gate read as
                // giant diamonds on the laptop; tile it to hazard size.
                Material material =
                    Transparent("BarrierStripes", Color.white, StripeTexture());
                if (material.HasProperty("_BaseMap"))
                    material.SetTextureScale("_BaseMap", new Vector2(10f, 2.5f));
                return material;
            }

            private Texture2D _stripes;

            private Texture2D StripeTexture()
            {
                if (_stripes != null)
                    return _stripes;
                // Diagonal hazard stripes, generated: no texture asset,
                // and the alpha is in the pixels so the wall reads as a
                // barrier you can see through, not a solid block.
                const int size = 128;
                _stripes = new Texture2D(size, size, TextureFormat.RGBA32, true)
                {
                    name = "Dockyard Barrier Stripes",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear
                };
                Color red = new Color(0.85f, 0.20f, 0.16f, 0.72f);
                Color pale = new Color(0.95f, 0.92f, 0.88f, 0.28f);
                Color[] pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        pixels[y * size + x] = ((x + y) / 16) % 2 == 0 ? red : pale;
                _stripes.SetPixels(pixels);
                _stripes.Apply();
                _map.GeneratedTextures.Add(_stripes);
                return _stripes;
            }

            private void BuildDebugVisuals()
            {
                // One switch hides all of these; the marker components
                // themselves stay, because logic may read them while the
                // spheres are off.
                for (int i = 0; i < _map.Nodes.Count; i++)
                {
                    TacticalNode node = _map.Nodes[i];
                    Sphere("Debug_" + node.Id,
                        node.transform.localPosition + Vector3.up * 0.5f,
                        node.Hidden ? 0.35f : 0.45f,
                        TacticalNode.ColourFor(node.Type));
                    if (node.Type == TacticalNodeType.PeekPosition)
                        Sphere("DebugPeek_" + node.Id,
                            node.LocalPeek + Vector3.up * 0.5f, 0.3f,
                            TacticalNode.ColourFor(node.Type));
                }
                for (int i = 0; i < _map.Spawns.Count; i++)
                {
                    SpawnPoint spawn = _map.Spawns[i];
                    Sphere("DebugSpawn_" + spawn.Team + "_" + spawn.Index,
                        spawn.transform.localPosition + Vector3.up * 0.9f, 0.5f,
                        spawn.Team == TeamId.Attack
                            ? new Color(1f, 0.55f, 0.2f)
                            : new Color(0.3f, 0.65f, 1f));
                }
                Sphere("DebugSpikeSpawn",
                    DockyardLayout.SpikeSpawnLocal + Vector3.up * 0.4f, 0.55f,
                    new Color(1f, 0.85f, 0.2f));
                for (int i = 0; i < _map.Callouts.Count; i++)
                {
                    CalloutZone callout = _map.Callouts[i];
                    GameObject go = new GameObject("DebugCallout_" + callout.Region);
                    go.transform.SetParent(_map.DebugRoot, false);
                    go.transform.localPosition =
                        callout.LocalAnchor + Vector3.up * 2.6f;
                    go.transform.localRotation = Quaternion.Euler(0f,
                        callout.AnchorYawDegrees, 0f);
                    TextMesh mesh = go.AddComponent<TextMesh>();
                    ApplyFont(go, mesh, new Color(0.1f, 0.1f, 0.12f));
                    mesh.text = callout.DisplayName;
                    mesh.fontSize = 96;
                    mesh.fontStyle = FontStyle.Bold;
                    mesh.color = new Color(0.1f, 0.1f, 0.12f);
                    mesh.anchor = TextAnchor.MiddleCenter;
                    mesh.alignment = TextAlignment.Center;
                    mesh.characterSize = 0.55f * 10f / 96f;
                }
            }

            private void Sphere(string name, Vector3 local, float diameter,
                Color colour)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = name;
                go.transform.SetParent(_map.DebugRoot, false);
                go.transform.localPosition = local;
                go.transform.localScale = Vector3.one * diameter;
                Collider ball = go.GetComponent<Collider>();
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(ball);
                else
                    UnityEngine.Object.DestroyImmediate(ball);
                go.GetComponent<Renderer>().sharedMaterial =
                    Lit("Debug" + colour, colour, 0.2f);
            }

            private void BuildInteriorLights()
            {
                PointLight("WarehouseLightW", new Vector3(16f, 4f, 17f));
                PointLight("WarehouseLightE", new Vector3(24f, 4f, 17f));
                PointLight("TunnelLight", new Vector3(22f, 4f, -4f));
            }

            private void PointLight(string name, Vector3 local)
            {
                GameObject go = new GameObject(name);
                go.transform.SetParent(_map.SignsRoot, false);
                go.transform.localPosition = local;
                Light light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 20f; // tunnel ends, same three lights
                light.intensity = 5f; // 2.2 read murky in the laptop capture
                light.color = new Color(1f, 0.94f, 0.84f);
                light.shadows = LightShadows.None;
            }
        }
    }
}
