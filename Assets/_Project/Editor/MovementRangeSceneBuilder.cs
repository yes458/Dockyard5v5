using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// The real Movement_Range scene, from the same
    /// MovementRangeBuilder the exe runs - one geometry source, two
    /// doors, no drift. The scene sits at the origin; only the exe's
    /// lazy copy is offset west of the arenas.
    ///
    /// Lighting is the range's sun, ambient and skybox from the one
    /// place that owns them, fog off (it was sized for arenas). A spawn
    /// camera with the fly rig and a disabled orthographic overview,
    /// Dockyard_Test's terms: no capsule, no weapons and no session,
    /// because the exe's menu button is where the range is judged on
    /// foot. The ladder volume, surface tags and signs are the real
    /// components either way; label fonts are re-applied on wake by
    /// MovementRangeLabels, since a dynamic OS font is not an asset.
    ///
    /// A scene file cannot hold a runtime material, so the builder's
    /// generated materials are persisted under Movement/Generated and
    /// every renderer remapped, updated in place so GUIDs survive a
    /// colour edit. Boxes keep Unity's built-in cube and need none of
    /// this; there are no generated meshes or textures here.
    /// </summary>
    internal static class MovementRangeSceneBuilder
    {
        internal const string ScenePath =
            Stage4Build.Root + "/Scenes/Movement_Range.unity";
        private const string GeneratedRoot =
            Stage4Build.Root + "/Movement/Generated";

        public static void BuildAll(Stage3Assets assets)
        {
            EnsureFolders();
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Scene switches unload unreferenced assets; the skybox is
            // the only Stage3Assets entry this scene needs (the same
            // measured trap the Dockyard scenes state).
            if (assets.Skybox == null)
                assets.Skybox = SceneTextures.Skybox();
            RangeSceneBuilder.BuildLighting(assets);
            RenderSettings.fog = false;

            MovementRangeInstance range =
                MovementRangeBuilder.Build(null, Vector3.zero);
            PersistMaterials(range);
            Camera camera = SpawnCamera();
            OverviewCamera();
            GameObject rig = new GameObject("Movement Range Rig");
            rig.AddComponent<MovementRangeSceneBootstrap>().Configure(camera);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save " + ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[MovementRange] Scene generated: " + ScenePath +
                " (origin, fly rig; on foot is the exe menu button).");
        }

        private static Camera SpawnCamera()
        {
            GameObject go = new GameObject("Spawn Camera");
            go.tag = "MainCamera";
            // The spawn, eyes up, facing the stations.
            go.transform.position = MovementRangeLayout.Spawn
                + Vector3.up * 1.57f;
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
            // No Volume in this scene; the exe's bloom is the range's.
            data.renderPostProcessing = false;
            return camera;
        }

        private static void OverviewCamera()
        {
            GameObject go = new GameObject("Overview Camera (disabled)");
            go.transform.position = new Vector3(0f, 80f, 0f);
            // Looking straight down, north up.
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Camera camera = go.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = MovementRangeLayout.BoundsZ + 3f;
            camera.nearClipPlane = 1f;
            camera.farClipPlane = 140f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.13f, 0.15f, 0.18f);
            UniversalAdditionalCameraData data =
                camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = false;
            data.renderPostProcessing = false;
            camera.enabled = false;
        }

        private static void PersistMaterials(MovementRangeInstance range)
        {
            Dictionary<Material, Material> materials =
                new Dictionary<Material, Material>();
            for (int i = 0; i < range.GeneratedMaterials.Count; i++)
            {
                Material generated = range.GeneratedMaterials[i];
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

            Renderer[] renderers =
                range.Root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] shared = renderers[i].sharedMaterials;
                bool changed = false;
                for (int j = 0; j < shared.Length; j++)
                {
                    Material persisted;
                    if (shared[j] != null
                            && materials.TryGetValue(shared[j], out persisted)
                            && persisted != shared[j])
                    {
                        shared[j] = persisted;
                        changed = true;
                    }
                }
                if (changed)
                    renderers[i].sharedMaterials = shared;
            }
            foreach (KeyValuePair<Material, Material> pair in materials)
                if (pair.Key != pair.Value)
                    UnityEngine.Object.DestroyImmediate(pair.Key);
            AssetDatabase.SaveAssets();
        }

        private static string Safe(string name)
        {
            char[] chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '_'
                        && chars[i] != '-')
                    chars[i] = '_';
            return new string(chars);
        }

        private static void EnsureFolders()
        {
            string[] folders =
            {
                Stage4Build.Root + "/Scenes",
                Stage4Build.Root + "/Movement", GeneratedRoot
            };
            for (int i = 0; i < folders.Length; i++)
            {
                if (AssetDatabase.IsValidFolder(folders[i]))
                    continue;
                int slash = folders[i].LastIndexOf('/');
                AssetDatabase.CreateFolder(folders[i].Substring(0, slash),
                    folders[i].Substring(slash + 1));
            }
        }
    }
}
