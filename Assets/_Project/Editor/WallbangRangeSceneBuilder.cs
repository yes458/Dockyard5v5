using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Creates Assets/_Project/Scenes/Wallbang_Range.unity: a
    /// directional light, a camera on the 10 m lane looking at the
    /// Soft row, and a WallbangRange root that builds the material x
    /// thickness matrix, targets, distance/angle lanes and panel at
    /// runtime. The scene file stays tiny on purpose - the range
    /// content is code (Runtime/Modes/WallbangRange.cs), so a config
    /// or matrix change never needs a scene rebuild.
    ///
    ///   Unity -batchmode -quit -projectPath . -executeMethod
    ///     FpsTraining.EditorTools.WallbangRangeSceneBuilder.RunBatch
    ///
    /// Play the scene and shoot the panels with any weapon rig wired
    /// into the scene, or feed RecordShot from a probe; F6 exports
    /// the analytic scan CSV either way.
    /// </summary>
    public static class WallbangRangeSceneBuilder
    {
        public const string ScenePath =
            "Assets/_Project/Scenes/Wallbang_Range.unity";

        [MenuItem("FpsTraining/Penetration/Build Wallbang_Range Scene")]
        public static void BuildFromMenu()
        {
            Build();
        }

        public static void RunBatch()
        {
            Build();
        }

        public static void Build()
        {
            if (!Application.isBatchMode &&
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException(
                    "[WallbangRange] build cancelled at the save " +
                    "prompt.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                NewSceneMode.Single);

            GameObject lightGo = new GameObject("Directional Light");
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            lightGo.transform.rotation =
                Quaternion.Euler(50f, -30f, 0f);

            GameObject cameraGo = new GameObject("Main Camera");
            cameraGo.tag = "MainCamera";
            Camera camera = cameraGo.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 200f;
            cameraGo.AddComponent<AudioListener>();
            // 10 m lane, eye height, facing the Soft row (+Z).
            cameraGo.transform.position = new Vector3(0f, 1.62f, -10f);
            cameraGo.transform.rotation = Quaternion.identity;

            GameObject rangeGo = new GameObject("Wallbang_Range");
            rangeGo.AddComponent<WallbangRange>();
            // Deliberately not built in the editor: the range
            // materials are runtime-created and would not survive a
            // scene save, and WallbangRange.Awake builds the whole
            // matrix on Play. The saved scene is light + camera +
            // this root, nothing else to go stale.

            Directory.CreateDirectory(
                Path.GetDirectoryName(ScenePath));
            if (!EditorSceneManager.SaveScene(
                    UnityEngine.SceneManagement.SceneManager
                        .GetActiveScene(), ScenePath))
                throw new InvalidOperationException(
                    "[WallbangRange] failed to save " + ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[WallbangRange] scene written: " + ScenePath +
                      " (matrix " + WallbangRange.Materials.Length +
                      " materials x " +
                      WallbangRange.Thicknesses.Length +
                      " thicknesses, lanes " +
                      string.Join("/", Array.ConvertAll(
                          WallbangRange.Distances,
                          d => d.ToString("0"))) + " m, angles " +
                      string.Join("/", Array.ConvertAll(
                          WallbangRange.Angles,
                          a => a.ToString("0"))) + " deg)");
        }
    }
}
