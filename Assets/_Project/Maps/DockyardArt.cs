using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FpsTraining.Maps
{
    /// <summary>
    /// The Dockyard art pass: an original container port dressed over
    /// the frozen greybox, and nothing else. The contract, in one
    /// place because every later edit has to keep it:
    ///
    /// - Art never touches a collider, a MeshFilter the NavMesh bake
    ///   reads, a SurfaceTag, an occluder registration or the layout
    ///   data. MapNavMesh collects sources only from SurfaceTags with
    ///   IncludeInNavMesh; the validator's sightlines only count the
    ///   builder's registered occluders; its SURFACES item fails any
    ///   untagged renderer under Geometry or Roofs. So every art
    ///   renderer lives under three new roots (Art, ArtRoofs,
    ///   ArtOverhead), carries no Collider, no SurfaceTag and no
    ///   NavMeshObstacle, and the 165 tagged solids / 159 geometry
    ///   renderers / 6 roofs stay exactly the greybox numbers.
    /// - Skins sit 7 mm proud of the solid they dress. That is under
    ///   the 10 mm the weapon code puts a bullet decal in front of a
    ///   hit, so decals still land on the visible surface, and it is
    ///   far too thin to change a silhouette or a lane. Wall dressing
    ///   below 2.2 m stays within 4 cm of the wall; pipes and cable
    ///   trays run at 2.6 m or higher; nothing that looks like cover
    ///   stands in walkable ground without the greybox collider that
    ///   was already there. The A platform gets a hazard edge and a
    ///   12 cm toe board on its wall sides only - no railing, because
    ///   a railing you can walk through is a lie about where you can
    ///   drop.
    /// - Everything is map-local under the map root, so the Editor
    ///   scenes at the origin and the exe copy at x 800 get the same
    ///   port. Backdrop pieces keep clear of the walkable union by
    ///   test, not by eyeball (ClearOfWalkable), and the west skyline
    ///   stops at local x -50: in the exe that is world 750, the edge
    ///   of the range ground, east of the ridge toe at 725 and clear
    ///   of the calibration wall
    ///   at 400 and the bot arena.
    /// - Performance is merged meshes, not thousands of props: one
    ///   hand-built mesh per material per root, shared procedural
    ///   textures, no MaterialPropertyBlock (it would take the
    ///   renderers out of the SRP Batcher), no vertex colours (URP Lit
    ///   does not read them and the project's vertex-colour shader
    ///   neither casts nor receives shadows). Runtime static batching
    ///   does not run on a lazily built map, which is why the merging
    ///   is done here; the static flags still match the builder's
    ///   StaticGeometry option for the Editor scenes. No new lights:
    ///   URP Forward caps additional lights per object (four by
    ///   default) and a whole-map merged mesh already sees the three
    ///   interior points, so interior brightness comes from paler
    ///   surfaces and emissive fixtures, not a fourth and fifth light
    ///   that would be dropped per mesh. No Volume, fog or ambient
    ///   edits: the range's sun, trilight ambient and GraphicsApplier
    ///   bloom/SMAA tiers are the map's too.
    /// - ArtRoofs toggles with the roofs (roof skins, ceiling, beams,
    ///   warehouse and tunnel fixtures), so a top-down shot with roofs
    ///   hidden still sees the floors. ArtOverhead (cranes, ship, sea,
    ///   container stacks in the voids, lamp poles) is what the
    ///   minimap render hides beside the roofs; the map bounds and
    ///   coordinate mapping do not move.
    ///
    /// All artwork is generated in DockyardArtTextures: clean
    /// low-saturation geometry, warm attacker / cool defender, A warm
    /// and B cool, no borrowed name, logo or texture.
    /// </summary>
    internal static partial class DockyardArt
    {
        public static void Apply(MapInstance map, MapBuildOptions options)
        {
            new Session(map, options).Run();
        }

        internal sealed partial class Session
        {
            internal readonly MapInstance Map;
            internal readonly MapBuildOptions Options;
            internal readonly DockyardArtKit Kit;

            // One batch per material per root. Roots: 0 low art that a
            // minimap may see, 1 roof art that hides with the roofs,
            // 2 overhead/backdrop the minimap hides.
            internal const int Low = 0;
            internal const int Roof = 1;
            internal const int High = 2;
            private readonly Dictionary<string, ArtBatch>[] _batches =
            {
                new Dictionary<string, ArtBatch>(),
                new Dictionary<string, ArtBatch>(),
                new Dictionary<string, ArtBatch>()
            };
            private Material _textMaterial;

            internal Session(MapInstance map, MapBuildOptions options)
            {
                Map = map;
                Options = options;
                Kit = new DockyardArtKit(map);
            }

            internal ArtBatch B(int root, Material material)
            {
                ArtBatch batch;
                if (!_batches[root].TryGetValue(material.name, out batch))
                {
                    batch = new ArtBatch(material);
                    _batches[root][material.name] = batch;
                }
                return batch;
            }

            internal void Run()
            {
                Floors();
                Walls();
                Covers();
                PlatformAndRamp();
                RoofsAndInteriors();
                WallDressing();
                Scenery();
                Signs();
                Finish();
            }

            private void Finish()
            {
                Transform[] roots =
                    { Map.ArtRoot, Map.ArtRoofsRoot, Map.ArtOverheadRoot };
                string[] names = { "Art", "ArtRoofs", "ArtOverhead" };
                for (int r = 0; r < roots.Length; r++)
                    foreach (KeyValuePair<string, ArtBatch> pair in _batches[r])
                    {
                        ArtBatch batch = pair.Value;
                        if (batch.TriangleCount == 0)
                            continue;
                        Mesh mesh = batch.ToMesh(
                            "Dockyard " + names[r] + " " +
                            batch.Material.name.Replace("Dockyard ", ""));
                        Map.GeneratedMeshes.Add(mesh);
                        GameObject go = new GameObject(mesh.name);
                        go.transform.SetParent(roots[r], false);
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                        renderer.sharedMaterial = batch.Material;
                        // Low art is skins and paint over solids that
                        // already cast: casting again from 8 mm proud
                        // buys shadow acne and a whole-map shadow draw.
                        // The skyline casts for real.
                        renderer.shadowCastingMode =
                            r != Low && batch.CastShadow
                            ? ShadowCastingMode.On : ShadowCastingMode.Off;
                        renderer.receiveShadows = true;
                        if (Options.StaticGeometry)
                            go.isStatic = true;
                    }
            }

            /// <summary>High wall text on the depth-tested DockyardText
            /// shader (the built-in font material shows through walls,
            /// measured on the greybox). Callers keep strong text above
            /// the 1.2-1.9 m head line.</summary>
            internal void Text(int root, string text, Vector3 local,
                float yaw, Color colour, float height)
            {
                Transform parent = root == Low ? Map.ArtRoot
                    : root == Roof ? Map.ArtRoofsRoot : Map.ArtOverheadRoot;
                GameObject go = new GameObject("ArtSign " + text);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = local;
                go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                TextMesh mesh = go.AddComponent<TextMesh>();
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null)
                    font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                if (font != null)
                {
                    mesh.font = font;
                    if (_textMaterial == null)
                    {
                        Shader shader = Resources.Load<Shader>("Shaders/DockyardText");
                        if (shader == null)
                            shader = Shader.Find("FpsTraining/DockyardText");
                        if (shader == null)
                        {
                            // No depth-tested text shader, no sign:
                            // better missing than through walls.
                            Object.DestroyImmediate(go);
                            return;
                        }
                        _textMaterial = new Material(shader)
                            { name = "Dockyard Art Text" };
                        _textMaterial.SetTexture("_MainTex",
                            font.material.mainTexture);
                        Map.GeneratedMaterials.Add(_textMaterial);
                    }
                    go.GetComponent<MeshRenderer>().sharedMaterial = _textMaterial;
                }
                mesh.text = text;
                mesh.fontSize = 128;
                mesh.fontStyle = FontStyle.Bold;
                mesh.color = colour;
                mesh.anchor = TextAnchor.MiddleCenter;
                mesh.alignment = TextAlignment.Center;
                mesh.characterSize = height * 10f / 128f;
                if (Options.StaticGeometry)
                    go.isStatic = true;
            }

            /// <summary>True when a plan rectangle, grown by the margin,
            /// touches no walkable rect. Backdrop stacks and poles are
            /// admitted through this, so a layout edit cannot quietly
            /// put a container stack in a lane.</summary>
            internal static bool ClearOfWalkable(float x0, float z0,
                float x1, float z1, float margin)
            {
                for (int i = 0; i < DockyardLayout.WalkableRects.Length; i++)
                {
                    MapRect r = DockyardLayout.WalkableRects[i];
                    if (x0 - margin < r.X1 && x1 + margin > r.X0 &&
                        z0 - margin < r.Z1 && z1 + margin > r.Z0)
                        return false;
                }
                return true;
            }
        }
    }

    /// <summary>
    /// One merged mesh under construction: quads, boxes and tubes in
    /// map-local metres. Face helpers take uLeft/uRight as seen by a
    /// viewer of that face, so painted codes and doors are never
    /// mirrored; world-scale callers pass a signed coordinate (for a
    /// north face, -x) so seams stay on the metre grid without
    /// mirroring the texture. Winding is counter-clockwise from the
    /// front and the normal is computed from the quad, so a helper
    /// cannot disagree with itself.
    /// </summary>
    internal sealed class ArtBatch
    {
        public readonly Material Material;
        public bool CastShadow = true;
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Vector3> _n = new List<Vector3>();
        private readonly List<Vector2> _uv = new List<Vector2>();
        private readonly List<int> _t = new List<int>();

        public ArtBatch(Material material) { Material = material; }
        public int TriangleCount { get { return _t.Count / 3; } }

        public Mesh ToMesh(string name)
        {
            Mesh mesh = new Mesh { name = name };
            // Whole-map batches can pass 65535 vertices in a later
            // edit; 32-bit indices cost nothing here and remove the
            // silent-truncation class of bug.
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_v);
            mesh.SetNormals(_n);
            mesh.SetUVs(0, _uv);
            mesh.SetTriangles(_t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            normal = normal.sqrMagnitude > 0.0000001f
                ? normal.normalized : Vector3.up;
            int i = _v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
            for (int k = 0; k < 4; k++)
                _n.Add(normal);
            _uv.Add(ua); _uv.Add(ub); _uv.Add(uc); _uv.Add(ud);
            _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
            _t.Add(i); _t.Add(i + 2); _t.Add(i + 3);
        }

        public void Top(float x0, float z0, float x1, float z1, float y,
            float u0, float v0, float u1, float v1)
        {
            Quad(new Vector3(x0, y, z0), new Vector3(x0, y, z1),
                new Vector3(x1, y, z1), new Vector3(x1, y, z0),
                new Vector2(u0, v0), new Vector2(u0, v1),
                new Vector2(u1, v1), new Vector2(u1, v0));
        }

        public void Bottom(float x0, float z0, float x1, float z1, float y,
            float u0, float v0, float u1, float v1)
        {
            Quad(new Vector3(x0, y, z1), new Vector3(x0, y, z0),
                new Vector3(x1, y, z0), new Vector3(x1, y, z1),
                new Vector2(u0, v1), new Vector2(u0, v0),
                new Vector2(u1, v0), new Vector2(u1, v1));
        }

        // Face looking south (-Z): the viewer's left is x0.
        public void MinusZ(float z, float x0, float x1, float y0, float y1,
            float uL, float uR, float v0, float v1)
        {
            Quad(new Vector3(x1, y0, z), new Vector3(x0, y0, z),
                new Vector3(x0, y1, z), new Vector3(x1, y1, z),
                new Vector2(uR, v0), new Vector2(uL, v0),
                new Vector2(uL, v1), new Vector2(uR, v1));
        }

        // Face looking north (+Z): the viewer's left is x1.
        public void PlusZ(float z, float x0, float x1, float y0, float y1,
            float uL, float uR, float v0, float v1)
        {
            Quad(new Vector3(x0, y0, z), new Vector3(x1, y0, z),
                new Vector3(x1, y1, z), new Vector3(x0, y1, z),
                new Vector2(uR, v0), new Vector2(uL, v0),
                new Vector2(uL, v1), new Vector2(uR, v1));
        }

        // Face looking east (+X): the viewer's left is z0.
        public void PlusX(float x, float z0, float z1, float y0, float y1,
            float uL, float uR, float v0, float v1)
        {
            Quad(new Vector3(x, y0, z1), new Vector3(x, y0, z0),
                new Vector3(x, y1, z0), new Vector3(x, y1, z1),
                new Vector2(uR, v0), new Vector2(uL, v0),
                new Vector2(uL, v1), new Vector2(uR, v1));
        }

        // Face looking west (-X): the viewer's left is z1.
        public void MinusX(float x, float z0, float z1, float y0, float y1,
            float uL, float uR, float v0, float v1)
        {
            Quad(new Vector3(x, y0, z0), new Vector3(x, y0, z1),
                new Vector3(x, y1, z1), new Vector3(x, y1, z0),
                new Vector2(uR, v0), new Vector2(uL, v0),
                new Vector2(uL, v1), new Vector2(uR, v1));
        }

        /// <summary>Closed box, one texture tile per face unless a
        /// metres-per-tile scale is given (then u runs by face width).</summary>
        public void Box(float x0, float y0, float z0, float x1, float y1,
            float z1)
        {
            Box(x0, y0, z0, x1, y1, z1, 0f);
        }

        public void Box(float x0, float y0, float z0, float x1, float y1,
            float z1, float tile)
        {
            float w = tile > 0f ? (x1 - x0) / tile : 1f;
            float d = tile > 0f ? (z1 - z0) / tile : 1f;
            float h = tile > 0f ? (y1 - y0) / tile : 1f;
            MinusZ(z0, x0, x1, y0, y1, 0f, w, 0f, h);
            PlusZ(z1, x0, x1, y0, y1, 0f, w, 0f, h);
            PlusX(x1, z0, z1, y0, y1, 0f, d, 0f, h);
            MinusX(x0, z0, z1, y0, y1, 0f, d, 0f, h);
            Top(x0, z0, x1, z1, y1, 0f, 0f, w, d);
            Bottom(x0, z0, x1, z1, y0, 0f, 0f, w, d);
        }

        public void BoxC(Vector3 centre, Vector3 size)
        {
            Box(centre.x - size.x * 0.5f, centre.y - size.y * 0.5f,
                centre.z - size.z * 0.5f, centre.x + size.x * 0.5f,
                centre.y + size.y * 0.5f, centre.z + size.z * 0.5f);
        }

        /// <summary>Open-ended tube between two points (poles, pipes,
        /// cables, crane lattice). Ends are hidden inside joints or
        /// small enough not to read; caps would double the cost of
        /// every lattice member for nothing.</summary>
        public void Tube(Vector3 a, Vector3 b, float radius, int sides)
        {
            Vector3 dir = (b - a).normalized;
            if (dir.sqrMagnitude < 0.5f)
                return;
            Vector3 seed = Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 u = Vector3.Cross(dir, seed).normalized;
            Vector3 v = Vector3.Cross(dir, u).normalized;
            float length = Vector3.Distance(a, b);
            for (int i = 0; i < sides; i++)
            {
                float t0 = i / (float)sides * Mathf.PI * 2f;
                float t1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                Vector3 o0 = (u * Mathf.Cos(t0) + v * Mathf.Sin(t0)) * radius;
                Vector3 o1 = (u * Mathf.Cos(t1) + v * Mathf.Sin(t1)) * radius;
                // Wound so the computed normal points away from the
                // axis for the basis above (checked in the cloud
                // mirror, Tools/dockyard_beautify_check.py).
                Quad(a + o0, a + o1, b + o1, b + o0,
                    new Vector2(i / (float)sides, 0f),
                    new Vector2((i + 1) / (float)sides, 0f),
                    new Vector2((i + 1) / (float)sides, length),
                    new Vector2(i / (float)sides, length));
            }
        }

        /// <summary>Beam between two points as a square tube: crane
        /// lattice and bracing read better square than round.</summary>
        public void Beam(Vector3 a, Vector3 b, float thickness)
        {
            Tube(a, b, thickness * 0.72f, 4);
        }
    }
}
