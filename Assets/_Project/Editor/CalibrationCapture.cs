using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Real Unity screenshots for the 2026-12-15 spread/recoil round:
    /// the calibration wall at its three firing points (the runtime
    /// CalibrationWall geometry and panel, plus the runtime HUD's spread
    /// panel and pull-down assist), the mode menu with its calibration
    /// button, and the damage-test settings page with the new spread
    /// rows. Editor only, PNGs outside Assets, nothing saved.
    ///
    /// Staged and stated: no shots are fired (the panel reads zero
    /// recorded, the spread panel the standing first-shot breakdown of
    /// the serialised first weapon), readouts that need a running
    /// simulation stay as a first frame leaves them, and the canvases
    /// move to ScreenSpaceCamera only so a RenderTexture can see them -
    /// same terms as DamageCapture. Reflection only starts components
    /// the editor will not start and hands them session state.
    /// </summary>
    public static class CalibrationCapture
    {
        private const int Width = 1920;
        private const int Height = 1080;

        public static void CaptureCalibration()
        {
            Stage4Build.SetupProject();
            string output = ViewmodelCapture.GetCommandLineValue("-captureOutput");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(Directory.GetCurrentDirectory(),
                    "PreviewChecksUnity", "calibration");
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
            TrainingConfig config =
                new SerializedObject(sceneModes).FindProperty("_config")
                    .objectReferenceValue as TrainingConfig;
            SerializedProperty weaponsProperty =
                new SerializedObject(sceneWeapons).FindProperty("_weapons");
            WeaponData[] weapons = new WeaponData[weaponsProperty.arraySize];
            for (int i = 0; i < weapons.Length; i++)
                weapons[i] = weaponsProperty.GetArrayElementAtIndex(i)
                    .objectReferenceValue as WeaponData;

            StringBuilder report = new StringBuilder();
            report.AppendLine("Calibration wall / menu / settings - real Unity capture");
            report.AppendLine("Staged: no shots fired, zero recorded, standing " +
                "first-shot spread; simulation readouts as a first frame leaves them.");
            GameObject host = new GameObject("Calibration Capture (never saved)");
            GameObject cameraGo = null;
            RenderTexture target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGB32);
            target.antiAliasing = 4;
            bool hadEventSystem = GameObject.Find("EventSystem") != null;
            int shots = 0;
            try
            {
                Camera camera = BuildCamera(main, target, out cameraGo);

                GameSettings settings = host.AddComponent<GameSettings>();
                SetProperty(settings, "Sensitivity", 0.35f);
                SetProperty(settings, "Dpi", 800);
                SetProperty(settings, "HorizontalFov", ViewmodelCapture.DefaultHorizontalFov);
                SetProperty(settings, "FpsCap", 0);
                SetProperty(settings, "VSync", false);
                SetProperty(settings, "ShowFrameTime", false);
                SetProperty(settings, "AdsSensitivityMultiplier", 1f);
                SetProperty(settings, "ScopeSensitivityMultiplier", 1f);
                SetProperty(settings, "Crosshair", CrosshairSettings.Defaults());
                SetProperty(settings, "MasterVolume", 1f);
                SetProperty(settings, "ResolutionWidth", Width);
                SetProperty(settings, "ResolutionHeight", Height);
                SetProperty(settings, "FullScreen", false);
                SetProperty(settings, "AimInputMode", AimInputMode.Click);
                SetProperty(settings, "GraphicsQuality", GraphicsTiers.Default);
                SetProperty(settings, "EnemyHighlight", false);
                SetProperty(settings, "KillEffectsEnabled", true);
                SetProperty(settings, "KillBadgeEnabled", true);
                SetProperty(settings, "KillSoundVolume", 1f);
                SetProperty(settings, "TestArmorTier", ArmorTier.None);
                SetProperty(settings, "TestHealth", GameSettings.DefaultTestHealth);
                SetProperty(settings, "DamageNumbersEnabled", true);
                SetProperty(settings, "DamageDebugPanelEnabled", true);
                SetProperty(settings, "SpreadDebugPanelEnabled", true);
                SetProperty(settings, "RecoilAssistEnabled", true);
                SetProperty(settings, "SpreadSeed", GameSettings.DefaultSpreadSeed);

                ModeManager modes = host.AddComponent<ModeManager>();
                SetField(modes, "_config", config);
                SetField(modes, "_profile", config.ProfileFor(modes.Difficulty));
                ModeSession session = (ModeSession)GetField(modes, "_session");

                FirstPersonCamera look = host.AddComponent<FirstPersonCamera>();
                PlayerMotor motor = host.AddComponent<PlayerMotor>();
                WeaponController controller = host.AddComponent<WeaponController>();
                SetField(controller, "_weapons", weapons);
                SetField(controller, "_look", look);
                SetField(controller, "_motor", motor);
                // Action state lives in WeaponActionStateMachine now; the
                // old _current/_ammo/_boltUntil fields are gone.
                controller.InitialiseActions(0);

                CalibrationWall wall = host.AddComponent<CalibrationWall>();
                wall.Configure(modes, motor, look, controller, settings);
                InvokePrivate(wall, "Awake");
                Canvas wallCanvas = host.GetComponentInChildren<Canvas>(true);
                wallCanvas.renderMode = RenderMode.ScreenSpaceCamera;
                wallCanvas.worldCamera = camera;
                wallCanvas.planeDistance = 0.29f;

                HudAndPause hud = host.AddComponent<HudAndPause>();
                hud.Configure(settings, host.AddComponent<InputSampler>(),
                    controller, modes, host.AddComponent<PlayerHealth>(), camera, wall);
                InvokePrivate(hud, "Awake");
                Transform hudCanvasGo = host.transform.Find("HUD Canvas");
                Canvas hudCanvas = hudCanvasGo.GetComponent<Canvas>();
                hudCanvas.renderMode = RenderMode.ScreenSpaceCamera;
                hudCanvas.worldCamera = camera;
                hudCanvas.planeDistance = 0.3f;

                // Menu first, while the session is still in it.
                Place(camera, new Vector3(CalibrationWall.WallCentre.x, 1.62f,
                        CalibrationWall.WallCentre.z - 10f),
                    CalibrationWall.WallCentre);
                Canvas.ForceUpdateCanvases();
                camera.Render(); // discarded warm-up, as the other tools
                Save(camera, target, Path.Combine(output, "menu.png")); shots++;
                report.AppendLine("menu.png - mode menu, calibration button row.");

                // Settings, damage-test page (new spread rows).
                InvokePrivate(hud, "OpenSettings");
                hud.GetType().GetMethod("ShowSettingsPage", Private)
                    .Invoke(hud, new object[] { 3 });
                Canvas.ForceUpdateCanvases();
                Save(camera, target, Path.Combine(output, "settings-damage-spread.png")); shots++;
                report.AppendLine("settings-damage-spread.png - damage page, spread rows.");

                // The wall, in a range session as the game enters it.
                if (!session.StartMode(TrainingModeId.Range))
                    throw new InvalidOperationException("ModeSession refused the range.");
                InvokePrivate(hud, "RefreshPhase");
                InvokePrivate(hud, "UpdateModeHud");
                InvokePrivate(hud, "UpdateSpreadPanels");
                GameObject panelRoot = (GameObject)GetField(wall, "_panelRoot");
                Text panelText = (Text)GetField(wall, "_panelText");
                panelRoot.SetActive(true);
                SetField(wall, "_active", true);
                SetField(wall, "_status", "已记录 0 发");
                float[] distances = { 5f, 10f, 20f };
                for (int i = 0; i < distances.Length; i++)
                {
                    SetField(wall, "_distance", distances[i]);
                    panelText.text = (string)wall.GetType()
                        .GetMethod("PanelLines", Private).Invoke(wall, null);
                    Place(camera, new Vector3(CalibrationWall.WallCentre.x, 1.62f,
                            CalibrationWall.WallCentre.z - distances[i]),
                        CalibrationWall.WallCentre);
                    Canvas.ForceUpdateCanvases();
                    string name = "wall-" + distances[i].ToString("0") + "m.png";
                    Save(camera, target, Path.Combine(output, name)); shots++;
                    report.AppendLine(name + " - panel: " +
                        panelText.text.Replace("\n", " | "));
                }
                Text spread = (Text)GetField(hud, "_spreadDebugText");
                report.AppendLine("spread panel: " + spread.text.Replace("\n", " | "));
                if (string.IsNullOrEmpty(spread.text))
                    throw new InvalidOperationException("Spread panel text is empty.");
            }
            finally
            {
                if (cameraGo != null)
                    UnityEngine.Object.DestroyImmediate(cameraGo);
                UnityEngine.Object.DestroyImmediate(host);
                if (!hadEventSystem)
                {
                    GameObject eventSystem = GameObject.Find("EventSystem");
                    if (eventSystem != null)
                        UnityEngine.Object.DestroyImmediate(eventSystem);
                }
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                File.WriteAllText(Path.Combine(output, "calibration-capture.txt"),
                    report.ToString());
            }
            Debug.Log("[Stage4] Calibration capture: " + shots + " PNGs in " + output + ".");
        }

        private static Camera BuildCamera(Camera main, RenderTexture target,
            out GameObject go)
        {
            go = new GameObject("Calibration Capture Camera");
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
                Mathf.Tan(ViewmodelCapture.DefaultHorizontalFov * 0.5f * Mathf.Deg2Rad) *
                Height / Width) * Mathf.Rad2Deg;
            camera.aspect = (float)Width / Height;
        }

        private static void Save(Camera camera, RenderTexture target, string path)
        {
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            Debug.Log("[Stage4] Captured " + path);
        }

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private static void InvokePrivate(object owner, string method)
        {
            MethodInfo found = owner.GetType().GetMethod(method, Private);
            if (found == null)
                throw new InvalidOperationException(owner.GetType().Name +
                                                    " has no private " + method + "().");
            found.Invoke(owner, null);
        }

        private static object GetField(object owner, string field)
        {
            FieldInfo found = owner.GetType().GetField(field, Private);
            if (found == null)
                throw new InvalidOperationException(owner.GetType().Name +
                                                    " has no field " + field + ".");
            return found.GetValue(owner);
        }

        private static void SetField(object owner, string field, object value)
        {
            FieldInfo found = owner.GetType().GetField(field, Private);
            if (found == null)
                throw new InvalidOperationException(owner.GetType().Name +
                                                    " has no field " + field + ".");
            found.SetValue(owner, value);
        }

        private static void SetProperty(object owner, string property, object value)
        {
            PropertyInfo found = owner.GetType().GetProperty(property);
            MethodInfo setter = found != null ? found.GetSetMethod(true) : null;
            if (setter == null)
                throw new InvalidOperationException(owner.GetType().Name +
                                                    " has no setter for " + property + ".");
            setter.Invoke(owner, new[] { value });
        }
    }
}
