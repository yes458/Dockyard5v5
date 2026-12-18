using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Real Unity screenshots for the bot round: the bot arena with
    /// the all-behaviours field the runtime BotSystem lays out, the
    /// four peek styles stepped out of their pooled cover, a fifty-bot
    /// grid, and the settings panel. Editor only, PNGs outside
    /// Assets, nothing saved.
    ///
    /// Staged and stated: no tick runs and no shot is fired - peek
    /// bots are placed at their tuning's exposed offset by hand, so
    /// the pictures judge layout, cover and panel, never behaviour or
    /// feel. The canvas moves to ScreenSpaceCamera only so a
    /// RenderTexture can see it, same terms as the other captures.
    ///
    ///   Unity -batchmode -quit -projectPath . -executeMethod
    ///     FpsTraining.EditorTools.BotCapture.CaptureBots
    ///     [-captureOutput &lt;dir&gt;]
    /// </summary>
    public static class BotCapture
    {
        private const int Width = 1920;
        private const int Height = 1080;

        [MenuItem("FpsTraining/Capture Bots")]
        public static void CaptureBots()
        {
            Stage4Build.SetupProject();
            string output = ViewmodelCapture.GetCommandLineValue("-captureOutput");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(Directory.GetCurrentDirectory(),
                    "PreviewChecksUnity", "bots");
            Directory.CreateDirectory(output);

            GameObject systems = GameObject.Find("Systems");
            ModeManager sceneModes =
                systems != null ? systems.GetComponent<ModeManager>() : null;
            GameObject mainGo = GameObject.Find("Main Camera");
            Camera main = mainGo != null ? mainGo.GetComponent<Camera>() : null;
            GameObject player = GameObject.Find("Player");
            WeaponController sceneWeapons =
                player != null ? player.GetComponent<WeaponController>() : null;
            if (sceneModes == null || main == null || sceneWeapons == null)
                throw new InvalidOperationException("Generated scene is incomplete.");

            SerializedProperty weaponsProperty =
                new SerializedObject(sceneWeapons).FindProperty("_weapons");
            WeaponData[] weapons = new WeaponData[weaponsProperty.arraySize];
            for (int i = 0; i < weapons.Length; i++)
                weapons[i] = weaponsProperty.GetArrayElementAtIndex(i)
                    .objectReferenceValue as WeaponData;

            StringBuilder report = new StringBuilder();
            report.AppendLine("Bot range - real Unity capture");
            report.AppendLine("Staged: no tick, no shots; peek bots placed " +
                "at their exposed offsets by hand.");
            GameObject host = new GameObject("Bot Capture (never saved)");
            GameObject cameraGo = null;
            RenderTexture target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGB32);
            target.antiAliasing = 4;
            int shots = 0;
            try
            {
                ArenaMaterials materials =
                    ViewmodelCapture.ReadArenaMaterials(sceneModes);
                ArenaFactory.BuildArenas(host.transform, materials);
                BotConfig config = BotCatalog.Config(Stage4Build.Root);
                BotSystem bots = new BotSystem(config,
                    BotCatalog.Presets(Stage4Build.Root), weapons, materials,
                    null, null, null, null, host.transform);
                Camera camera = BuildCamera(main, target, out cameraGo);
                camera.Render(); // discarded warm-up, as the others do

                BotRunSettings run = new BotRunSettings
                {
                    behavior = BotRunSettings.BehaviorTestAll,
                    distanceMetres = 20f,
                    outline = true
                };
                bots.BeginSession(run);
                int placed = bots.SpawnRun(run);
                report.AppendLine("test-all bots: " + placed);
                StepPeeksOut(host.transform, config);
                Vector3 eye = new Vector3(ArenaLayout.BotSpawn.x, 1.62f,
                    ArenaLayout.BotSpawn.z);
                Place(camera, eye, eye + Vector3.forward * 20f);
                Save(camera, target, Path.Combine(output, "bot-testall.png"));
                shots++;
                Place(camera, new Vector3(ArenaLayout.BotCentre.x, 14f,
                        ArenaLayout.BotSpawn.z - 6f),
                    new Vector3(ArenaLayout.BotCentre.x, 0f,
                        ArenaLayout.BotSpawn.z + 24f));
                Save(camera, target, Path.Combine(output, "bot-arena.png"));
                shots++;

                BotBehaviorKind[] peeks =
                {
                    BotBehaviorKind.PeekWide, BotBehaviorKind.PeekShoulder,
                    BotBehaviorKind.PeekJiggle, BotBehaviorKind.HoldAngle
                };
                string[] names = { "wide", "shoulder", "jiggle", "hold" };
                BotAgent[] agents = host.GetComponentsInChildren<BotAgent>();
                for (int i = 0; i < peeks.Length; i++)
                {
                    for (int a = 0; a < agents.Length; a++)
                    {
                        if (agents[a].Behavior != peeks[i] || !agents[a].InUse)
                            continue;
                        Vector3 at = agents[a].transform.position;
                        Place(camera, new Vector3(at.x, 1.62f, at.z - 9f),
                            new Vector3(at.x, 1.3f, at.z));
                        Save(camera, target, Path.Combine(output,
                            "bot-peek-" + names[i] + ".png"));
                        shots++;
                    }
                }

                bots.Clear();
                BotRunSettings fifty = new BotRunSettings
                {
                    count = config.PoolCapacity,
                    distanceMetres = 20f,
                    behavior = (int)BotBehaviorKind.Strafe,
                    difficulty = (int)BotDifficultyChoice.Hard
                };
                bots.BeginSession(fifty);
                report.AppendLine("grid bots: " + bots.SpawnRun(fifty));
                Place(camera, eye, eye + Vector3.forward * 20f);
                Save(camera, target, Path.Combine(output, "bot-fifty.png"));
                shots++;

                BotSettingsUi ui = host.AddComponent<BotSettingsUi>();
                InvokePrivate(ui, "Awake");
                ui.Open();
                // By name: the host also carries the arenas, whose
                // ground-text canvas is the first in children - the
                // first capture dutifully photographed that instead.
                Transform canvasGo = host.transform.Find("Bot Settings Canvas");
                Canvas canvas = canvasGo != null
                    ? canvasGo.GetComponent<Canvas>() : null;
                if (canvas == null)
                    throw new InvalidOperationException(
                        "BotSettingsUi built no Bot Settings Canvas.");
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 0.29f;
                Canvas.ForceUpdateCanvases();
                camera.Render(); // scaler settles on the render texture
                Canvas.ForceUpdateCanvases();
                Save(camera, target, Path.Combine(output, "bot-settings.png"));
                shots++;
            }
            finally
            {
                if (cameraGo != null)
                    UnityEngine.Object.DestroyImmediate(cameraGo);
                UnityEngine.Object.DestroyImmediate(host);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                File.WriteAllText(Path.Combine(output, "bot-capture.txt"),
                    report.ToString());
            }
            Debug.Log("[Stage4] Bot capture: " + shots + " PNGs in " + output + ".");
        }

        /// <summary>Peek bots to their tuning's exposed offset, on the
        /// side the test field gave them, so the pictures show how
        /// much of each style the player gets.</summary>
        private static void StepPeeksOut(Transform host, BotConfig config)
        {
            BotAgent[] agents = host.GetComponentsInChildren<BotAgent>();
            for (int i = 0; i < agents.Length; i++)
            {
                BotBehaviorKind behavior = agents[i].Behavior;
                if (behavior != BotBehaviorKind.PeekWide &&
                    behavior != BotBehaviorKind.PeekShoulder &&
                    behavior != BotBehaviorKind.PeekJiggle &&
                    behavior != BotBehaviorKind.HoldAngle)
                    continue;
                // The test field alternates sides by lane; the hide
                // point sits behind the edge it will clear.
                float side = behavior == BotBehaviorKind.PeekShoulder ||
                    behavior == BotBehaviorKind.HoldAngle ? 1f : -1f;
                agents[i].Teleport(agents[i].SimulationPosition + new Vector3(
                    side * config.PeekFor(behavior).ExposeMetres, 0f, 0f));
            }
        }

        private static Camera BuildCamera(Camera main, RenderTexture target,
            out GameObject go)
        {
            go = new GameObject("Bot Capture Camera");
            Camera camera = go.AddComponent<Camera>();
            camera.clearFlags = main.clearFlags;
            camera.backgroundColor = main.backgroundColor;
            camera.cullingMask = main.cullingMask;
            camera.nearClipPlane = main.nearClipPlane;
            camera.farClipPlane = main.farClipPlane;
            camera.allowHDR = main.allowHDR;
            camera.targetTexture = target;
            camera.aspect = (float)Width / Height;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = true;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            return camera;
        }

        private static void Place(Camera camera, Vector3 at, Vector3 look)
        {
            camera.transform.position = at;
            camera.transform.LookAt(look, Vector3.up);
            camera.fieldOfView = 2f * Mathf.Atan(
                Mathf.Tan(ViewmodelCapture.DefaultHorizontalFov * 0.5f *
                    Mathf.Deg2Rad) * Height / Width) * Mathf.Rad2Deg;
            camera.aspect = (float)Width / Height;
        }

        private static void Save(Camera camera, RenderTexture target, string path)
        {
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D image = new Texture2D(Width, Height, TextureFormat.RGBA32,
                false);
            image.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            Debug.Log("[Stage4] Captured " + path);
        }

        private static void InvokePrivate(object owner, string method)
        {
            MethodInfo found = owner.GetType().GetMethod(method,
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (found == null)
                throw new InvalidOperationException(owner.GetType().Name +
                    " has no private " + method + "().");
            found.Invoke(owner, null);
        }
    }
}
