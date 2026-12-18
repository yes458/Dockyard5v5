using System;
using System.Collections.Generic;
using System.IO;
using FpsTraining.Maps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// The two real Dockyard scenes, the configuration assets and the
    /// minimap, from the same DockyardBuilder the exe runs - one
    /// geometry source, three doors, no drift. Both scenes sit at the
    /// origin; only the exe's lazy copy is offset.
    ///
    /// Dockyard_Main is the map as a map: lighting, geometry, markers
    /// as components, debug visuals hidden, barriers open, a spawn
    /// camera and a disabled orthographic overview camera. No player,
    /// no debug UI, no NavMesh asset - the bake is runtime code
    /// (MapNavMesh) because the project has no AI Navigation package,
    /// so there is nothing baked to go stale and nothing to re-bake by
    /// hand after a layout edit beyond rerunning setup.
    /// Dockyard_Test adds the debug markers shown, MapDebugUi and
    /// DockyardTestBootstrap, which gathers the saved hierarchy back
    /// into a MapInstance, rebinds the barriers, bakes and flies.
    ///
    /// A scene file cannot hold a runtime material, the ramp mesh or
    /// the barrier stripes, so the builder's Generated lists are
    /// persisted under Maps/Generated and every renderer, filter and
    /// collider remapped onto the assets. Existing assets are updated
    /// in place, never deleted and recreated: GUIDs survive, the
    /// second scene reuses the first scene's assets, and a layout or
    /// colour edit lands in the same files. Boxes and spheres keep
    /// Unity's built-in meshes and need none of this.
    ///
    /// The minimap is an orthographic top-down RenderTexture covering
    /// MapBounds exactly, north up, roofs hidden (or the warehouse and
    /// tunnel are just lids), fog off, shadows and post off on that
    /// camera, the texture released after. Two files from one render
    /// setup: a labelled PNG to look at (English callout names from
    /// CalloutZone data, because the built-in font has no CJK glyphs)
    /// and an unlabelled base in Resources, because MapDebugUi draws
    /// live labels, site letters and the player over it and baked-in
    /// names would print twice. Walls stand half a metre outside
    /// MapBounds and are clipped at the image edge; that is the exact-
    /// bounds contract the big map's labels depend on, stated rather
    /// than padded away. Batchmode rendering needs a graphics device:
    /// -nographics or a blank frame throws here, loudly, instead of
    /// shipping a dark rectangle as a minimap.
    /// </summary>
    internal static class DockyardSceneBuilder
    {
        internal const string MainScenePath =
            Stage4Build.Root + "/Scenes/Dockyard_Main.unity";
        internal const string TestScenePath =
            Stage4Build.Root + "/Scenes/Dockyard_Test.unity";
        internal const string MatchConfigPath =
            Stage4Build.Root + "/Config/MatchConfig.asset";
        internal const string SurfaceCatalogPath =
            Stage4Build.Root + "/Config/SurfaceCatalog.asset";
        private const string GeneratedRoot = Stage4Build.Root + "/Maps/Generated";
        private const string MinimapPath =
            Stage4Build.Root + "/Maps/DockyardMinimap.png";
        private const string MinimapBasePath =
            Stage4Build.Root + "/Resources/Dockyard/DockyardMinimapBase.png";

        // 20 pixels per metre over the 57 x 97 m footprint.
        private const int MinimapWidth = 1140;
        private const int MinimapHeight = 1940;

        public static void BuildAll(Stage3Assets assets)
        {
            EnsureFolders();
            EnsureConfigs();
            BuildMain(assets);
            BuildTest(assets);
            AssetDatabase.SaveAssets();
            Debug.Log("[Dockyard] Scenes generated: " + MainScenePath +
                ", " + TestScenePath + "; minimap " + MinimapPath +
                " and Resources base.");
        }

        internal static SurfaceCatalog EnsureConfigs()
        {
            EnsureFolders();
            MatchConfig match = LoadOrCreate<MatchConfig>(MatchConfigPath);
            SurfaceCatalog catalog =
                LoadOrCreate<SurfaceCatalog>(SurfaceCatalogPath);
            // An edited asset is kept, a broken one is not waved through.
            List<string> problems = new List<string>();
            problems.AddRange(match.Problems());
            problems.AddRange(catalog.Problems());
            if (problems.Count > 0)
                throw new InvalidOperationException(
                    "[Dockyard] Configuration assets have problems: " +
                    string.Join("; ", problems.ToArray()));
            return catalog;
        }

        // ---- scenes ---------------------------------------------------------

        private static void BuildMain(Stage3Assets assets)
        {
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Lighting(assets);
            MapInstance map = DockyardBuilder.Build(null, Vector3.zero,
                new MapBuildOptions
                {
                    DebugMarkers = false,
                    BarriersEnabled = false,
                    InteriorLights = true,
                    StaticGeometry = true
                });
            PersistGenerated(map);
            SpawnCamera("Spawn Camera", true);
            OverviewCamera();
            // Before the save, while this map is the scene: the render
            // hides roofs and puts everything back.
            RenderMinimap(map);
            if (!EditorSceneManager.SaveScene(scene, MainScenePath))
                throw new InvalidOperationException(
                    "Could not save " + MainScenePath);
        }

        private static void BuildTest(Stage3Assets assets)
        {
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Lighting(assets);
            MapInstance map = DockyardBuilder.Build(null, Vector3.zero,
                new MapBuildOptions
                {
                    DebugMarkers = true,
                    BarriersEnabled = false,
                    InteriorLights = true,
                    StaticGeometry = true
                });
            PersistGenerated(map);
            Camera camera = SpawnCamera("Test Camera", true);
            OverviewCamera();
            GameObject rig = new GameObject("Dockyard Test Rig");
            MapDebugUi ui = rig.AddComponent<MapDebugUi>();
            rig.AddComponent<DockyardTestBootstrap>().Configure(camera, ui);
            if (!EditorSceneManager.SaveScene(scene, TestScenePath))
                throw new InvalidOperationException(
                    "Could not save " + TestScenePath);
        }

        private static void Lighting(Stage3Assets assets)
        {
            // The range's sun, ambient and skybox from the one place
            // that owns them; its fog was sized for arenas and would
            // haze a 97 m map, so these scenes have none.
            // Scene switches unload unreferenced assets; the skybox
            // is the only Stage3Assets entry these scenes need.
            if (assets.Skybox == null)
                assets.Skybox = SceneTextures.Skybox();
            RangeSceneBuilder.BuildLighting(assets);
            RenderSettings.fog = false;
        }

        private static Camera SpawnCamera(string name, bool main)
        {
            GameObject go = new GameObject(name);
            if (main)
                go.tag = "MainCamera";
            // Middle attacker spawn, eyes up, facing north.
            go.transform.position = new Vector3(0f, DockyardLayout.EyeHeight,
                DockyardLayout.Point("AtkSpawnCenter").Z);
            go.transform.rotation = Quaternion.identity;
            Camera camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.backgroundColor = new Color(0.52f, 0.68f, 0.82f);
            camera.fieldOfView = 70f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 450f;
            go.AddComponent<AudioListener>();
            UniversalAdditionalCameraData data =
                camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = true;
            // No Volume in these scenes; the exe's bloom is the range's.
            data.renderPostProcessing = false;
            return camera;
        }

        private static void OverviewCamera()
        {
            GameObject go = new GameObject("Overview Camera (disabled)");
            Vector3 centre = BoundsCentre();
            go.transform.position = new Vector3(centre.x, 90f, centre.z);
            // Looking straight down, north up.
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Camera camera = go.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 52f; // footprint, walls and air
            camera.nearClipPlane = 1f;
            camera.farClipPlane = 160f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.13f, 0.15f, 0.18f);
            UniversalAdditionalCameraData data =
                camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = false;
            data.renderPostProcessing = false;
            camera.enabled = false;
        }

        private static Vector3 BoundsCentre()
        {
            return new Vector3(
                (DockyardLayout.BoundsX0 + DockyardLayout.BoundsX1) * 0.5f, 0f,
                (DockyardLayout.BoundsZ0 + DockyardLayout.BoundsZ1) * 0.5f);
        }

        // ---- generated assets -------------------------------------------------

        private static void PersistGenerated(MapInstance map)
        {
            Dictionary<Texture2D, Texture2D> textures =
                new Dictionary<Texture2D, Texture2D>();
            for (int i = 0; i < map.GeneratedTextures.Count; i++)
            {
                Texture2D generated = map.GeneratedTextures[i];
                string path = GeneratedRoot + "/" + Safe(generated.name) + ".asset";
                Texture2D asset = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (asset == null)
                {
                    AssetDatabase.CreateAsset(generated, path);
                    asset = generated;
                }
                else if (asset != generated)
                {
                    asset.Reinitialize(generated.width, generated.height,
                        generated.format, generated.mipmapCount > 1);
                    asset.SetPixels32(generated.GetPixels32());
                    // Per-axis wrap: wall textures repeat along the run
                    // and clamp over the height, and wrapMode alone
                    // would flatten that on the second setup.
                    asset.wrapModeU = generated.wrapModeU;
                    asset.wrapModeV = generated.wrapModeV;
                    asset.filterMode = generated.filterMode;
                    asset.anisoLevel = generated.anisoLevel;
                    asset.name = generated.name;
                    asset.Apply();
                    EditorUtility.SetDirty(asset);
                }
                textures[generated] = asset;
            }

            Dictionary<Material, Material> materials =
                new Dictionary<Material, Material>();
            for (int i = 0; i < map.GeneratedMaterials.Count; i++)
            {
                Material generated = map.GeneratedMaterials[i];
                // Point at the persisted texture before any copy, so an
                // asset never references a runtime stripe texture.
                if (generated.HasProperty("_BaseMap"))
                {
                    Texture2D used = generated.GetTexture("_BaseMap") as Texture2D;
                    Texture2D persisted;
                    if (used != null && textures.TryGetValue(used, out persisted))
                        generated.SetTexture("_BaseMap", persisted);
                }
                string path = GeneratedRoot + "/" + Safe(generated.name) + ".mat";
                Material asset = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (asset == null)
                {
                    AssetDatabase.CreateAsset(generated, path);
                    asset = generated;
                }
                else if (asset != generated)
                {
                    EditorUtility.CopySerialized(generated, asset);
                    asset.name = generated.name;
                    EditorUtility.SetDirty(asset);
                }
                materials[generated] = asset;
            }

            Dictionary<Mesh, Mesh> meshes = new Dictionary<Mesh, Mesh>();
            for (int i = 0; i < map.GeneratedMeshes.Count; i++)
            {
                Mesh generated = map.GeneratedMeshes[i];
                string path = GeneratedRoot + "/" + Safe(generated.name) + ".asset";
                Mesh asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (asset == null)
                {
                    AssetDatabase.CreateAsset(generated, path);
                    asset = generated;
                }
                else if (asset != generated)
                {
                    asset.Clear();
                    // Index format first, then every channel the
                    // generated mesh carries: the old update path copied
                    // four arrays, so a 32-bit merged art mesh or any
                    // vertex colour would survive the first setup and
                    // vanish on the second.
                    asset.indexFormat = generated.indexFormat;
                    asset.vertices = generated.vertices;
                    asset.uv = generated.uv;
                    asset.normals = generated.normals;
                    if (generated.colors.Length == generated.vertices.Length)
                        asset.colors = generated.colors;
                    asset.triangles = generated.triangles;
                    asset.name = generated.name;
                    asset.RecalculateBounds();
                    EditorUtility.SetDirty(asset);
                }
                meshes[generated] = asset;
            }

            Renderer[] renderers =
                map.Root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] shared = renderers[i].sharedMaterials;
                bool changed = false;
                for (int j = 0; j < shared.Length; j++)
                {
                    Material persisted;
                    if (shared[j] != null &&
                        materials.TryGetValue(shared[j], out persisted) &&
                        persisted != shared[j])
                    {
                        shared[j] = persisted;
                        changed = true;
                    }
                }
                if (changed)
                    renderers[i].sharedMaterials = shared;
            }
            MeshFilter[] filters =
                map.Root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                Mesh persisted;
                if (filters[i].sharedMesh != null &&
                    meshes.TryGetValue(filters[i].sharedMesh, out persisted))
                    filters[i].sharedMesh = persisted;
            }
            MeshCollider[] colliders =
                map.Root.GetComponentsInChildren<MeshCollider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Mesh persisted;
                if (colliders[i].sharedMesh != null &&
                    meshes.TryGetValue(colliders[i].sharedMesh, out persisted))
                    colliders[i].sharedMesh = persisted;
            }

            // The runtime duplicates the second scene built, now that
            // nothing points at them.
            foreach (KeyValuePair<Material, Material> pair in materials)
                if (pair.Key != pair.Value)
                    UnityEngine.Object.DestroyImmediate(pair.Key);
            foreach (KeyValuePair<Mesh, Mesh> pair in meshes)
                if (pair.Key != pair.Value)
                    UnityEngine.Object.DestroyImmediate(pair.Key);
            foreach (KeyValuePair<Texture2D, Texture2D> pair in textures)
                if (pair.Key != pair.Value)
                    UnityEngine.Object.DestroyImmediate(pair.Key);
            AssetDatabase.SaveAssets();
        }

        private static string Safe(string name)
        {
            // Debug material names carry a colour's ToString, commas,
            // spaces and all; an asset path gets letters, digits, _ and -.
            char[] chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '_' &&
                    chars[i] != '-')
                    chars[i] = '_';
            return new string(chars);
        }

        // ---- minimap ------------------------------------------------------------

        private static void RenderMinimap(MapInstance map)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException(
                    "[Dockyard] No graphics device (-nographics?): the " +
                    "minimap is a real top-down render and setup must " +
                    "run without -nographics, as every capture here does.");
            bool fogWasOn = RenderSettings.fog;
            bool roofsWereOn = map.RoofsRoot.gameObject.activeSelf;
            bool overheadWasOn = map.ArtOverheadRoot != null &&
                map.ArtOverheadRoot.gameObject.activeSelf;
            bool debugWasOn = map.DebugMarkersVisible;
            GameObject cameraGo = new GameObject("Minimap Camera (never saved)");
            GameObject labels = null;
            RenderTexture target = new RenderTexture(MinimapWidth,
                MinimapHeight, 24, RenderTextureFormat.ARGB32)
                { antiAliasing = 4 };
            try
            {
                RenderSettings.fog = false;
                map.SetRoofsVisible(false);
                // Cranes, stacks and sea would cover routes from
                // directly above; low art (floors, paint, covers)
                // stays, and the bounds do not move.
                if (map.ArtOverheadRoot != null)
                    map.ArtOverheadRoot.gameObject.SetActive(false);
                map.SetDebugMarkersVisible(false);
                Vector3 centre = BoundsCentre();
                cameraGo.transform.position =
                    new Vector3(centre.x, 80f, centre.z);
                cameraGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                Camera camera = cameraGo.AddComponent<Camera>();
                camera.orthographic = true;
                // Exactly MapBounds: half the 97 m depth, and the
                // texture's aspect makes the width the 57 m.
                camera.orthographicSize =
                    (DockyardLayout.BoundsZ1 - DockyardLayout.BoundsZ0) * 0.5f;
                camera.aspect = (float)MinimapWidth / MinimapHeight;
                camera.nearClipPlane = 1f;
                camera.farClipPlane = 140f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.13f, 0.15f, 0.18f);
                camera.cullingMask = ~(1 << GameLayers.Viewmodel);
                camera.targetTexture = target;
                camera.enabled = false;
                UniversalAdditionalCameraData data =
                    camera.GetUniversalAdditionalCameraData();
                data.renderType = CameraRenderType.Base;
                data.renderShadows = false;
                data.renderPostProcessing = false;
                data.antialiasing = AntialiasingMode.None;

                camera.Render(); // discarded warm-up, as the captures do
                WritePng(camera, target, MinimapBasePath);
                labels = BuildLabels(map);
                WritePng(camera, target, MinimapPath);
            }
            finally
            {
                if (labels != null)
                    UnityEngine.Object.DestroyImmediate(labels);
                UnityEngine.Object.DestroyImmediate(cameraGo);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                map.SetRoofsVisible(roofsWereOn);
                if (map.ArtOverheadRoot != null)
                    map.ArtOverheadRoot.gameObject.SetActive(overheadWasOn);
                map.SetDebugMarkersVisible(debugWasOn);
                RenderSettings.fog = fogWasOn;
            }
            ImportMinimap(MinimapBasePath);
            ImportMinimap(MinimapPath);
        }

        private static void WritePng(Camera camera, RenderTexture target,
            string assetPath)
        {
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D image = new Texture2D(MinimapWidth, MinimapHeight,
                TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, MinimapWidth, MinimapHeight),
                0, 0);
            image.Apply();
            RenderTexture.active = previous;
            // A blank or near-blank frame is a failed render, not a
            // minimap: the footprint covers a good third of the image.
            Color32[] pixels = image.GetPixels32();
            Color32 first = pixels[0];
            int different = 0;
            for (int i = 0; i < pixels.Length; i += 37)
                if (Math.Abs(pixels[i].r - first.r) > 12 ||
                    Math.Abs(pixels[i].g - first.g) > 12 ||
                    Math.Abs(pixels[i].b - first.b) > 12)
                    different++;
            if (different < pixels.Length / 37 / 20)
            {
                UnityEngine.Object.DestroyImmediate(image);
                throw new InvalidOperationException(
                    "[Dockyard] Minimap render came back near-blank for " +
                    assetPath + " (" + different + " differing samples). " +
                    "Check the graphics device and the top-down camera; " +
                    "nothing was written.");
            }
            File.WriteAllBytes(assetPath, image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
        }

        private static void ImportMinimap(string assetPath)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer =
                AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                throw new InvalidOperationException(
                    "[Dockyard] Minimap did not import as a texture: " +
                    assetPath);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
        }

        /// <summary>Flat callout labels above the walls, from the
        /// CalloutZone data itself. English, stated: the built-in font
        /// has no CJK glyphs and a source-only project bundles no font;
        /// the Chinese names stay data for the glue.</summary>
        private static GameObject BuildLabels(MapInstance map)
        {
            GameObject root = new GameObject("Minimap Labels (never saved)");
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            Material backing = new Material(shader);
            if (backing.HasProperty("_BaseColor"))
                backing.SetColor("_BaseColor", new Color(0.05f, 0.07f, 0.09f));
            backing.color = new Color(0.05f, 0.07f, 0.09f);
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            for (int i = 0; i < map.Callouts.Count; i++)
            {
                CalloutZone callout = map.Callouts[i];
                Vector3 at = map.ToWorld(callout.LocalAnchor);
                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Label Backing " + callout.Region;
                quad.transform.SetParent(root.transform, false);
                quad.transform.position = new Vector3(at.x, 6.4f, at.z);
                quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                quad.transform.localScale = new Vector3(
                    1.2f + callout.DisplayName.Length * 0.78f, 1.9f, 1f);
                UnityEngine.Object.DestroyImmediate(quad.GetComponent<Collider>());
                quad.GetComponent<Renderer>().sharedMaterial = backing;

                GameObject go = new GameObject("Label " + callout.Region);
                go.transform.SetParent(root.transform, false);
                go.transform.position = new Vector3(at.x, 6.6f, at.z);
                // Flat, readable from above, north up.
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                TextMesh mesh = go.AddComponent<TextMesh>();
                if (font != null)
                {
                    mesh.font = font;
                    go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                }
                mesh.text = callout.DisplayName;
                mesh.fontSize = 128;
                mesh.fontStyle = FontStyle.Bold;
                mesh.color = Color.white;
                mesh.anchor = TextAnchor.MiddleCenter;
                mesh.alignment = TextAlignment.Center;
                mesh.characterSize = 1.5f * 10f / 128f;
            }
            return root;
        }

        // ---- helpers --------------------------------------------------------------

        private static void EnsureFolders()
        {
            string[] folders =
            {
                Stage4Build.Root + "/Scenes", Stage4Build.Root + "/Config",
                Stage4Build.Root + "/Maps", GeneratedRoot,
                Stage4Build.Root + "/Resources",
                Stage4Build.Root + "/Resources/Dockyard"
            };
            foreach (string folder in folders)
            {
                if (AssetDatabase.IsValidFolder(folder))
                    continue;
                int slash = folder.LastIndexOf('/');
                AssetDatabase.CreateFolder(folder.Substring(0, slash),
                    folder.Substring(slash + 1));
            }
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }
    }
}
