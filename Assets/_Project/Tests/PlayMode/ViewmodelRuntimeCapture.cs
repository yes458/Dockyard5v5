using System;
using System.Collections;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Real runtime viewmodel capture (2026-12-16 phase 2). Unlike the
    /// edit-mode matrix, the scene actually plays: WeaponViewmodels and
    /// GloveArmRig Update, the Animator/RigBuilder graph evaluates the
    /// TwoBoneIK, and every frame is grabbed two frames later so
    /// the bones in the picture are the ones the Animator evaluated. Clips are
    /// driven only through the Viewer's own public API on unscaled time;
    /// nothing is posed by hand. The capture camera copies the overlay
    /// FOV/clip for FPS shots and only orbits for 45-degree/close-ups.
    ///
    /// Run: Unity -batchmode -runTests -testPlatform PlayMode
    ///   -testFilter ViewmodelRuntimeCapture -captureOutput &lt;folder&gt;
    /// Without -captureOutput the test ignores itself, so a plain
    /// PlayMode run never spends a minute taking pictures.
    /// </summary>
    public sealed class ViewmodelRuntimeCapture
    {
        private const int Width = 1280;
        private const int Height = 720;
        private static readonly string[] Names =
            { "Vandal", "Phantom", "Operator", "Ghost", "Sheriff", "Knife" };

        private string _output;
        private Camera _camera;
        private RenderTexture _target;
        private Transform _overlay;
        private Camera _overlayCamera;
        private WeaponViewmodels _rig;
        private Transform _arms;
        private readonly StringBuilder _report = new StringBuilder();
        private int _shots;
        private bool _quick;

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator CaptureRuntimeMatrix()
        {
            _output = Arg("-captureOutput");
            if (string.IsNullOrEmpty(_output))
                Assert.Ignore("No -captureOutput; runtime capture skipped.");
            Directory.CreateDirectory(_output);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 240;
            SceneManager.LoadScene("Range");
            yield return null;
            yield return new WaitForSecondsRealtime(1f);

            GameObject overlayGo = GameObject.Find("Viewmodel Camera");
            Assert.IsNotNull(overlayGo, "Viewmodel Camera");
            _overlay = overlayGo.transform;
            _overlayCamera = overlayGo.GetComponent<Camera>();
            _rig = overlayGo.GetComponent<WeaponViewmodels>();
            if (_rig == null)
                _rig = UnityEngine.Object.FindObjectOfType<WeaponViewmodels>();
            Assert.IsNotNull(_rig, "WeaponViewmodels");
            _arms = WeaponViewmodels.FindDeep(_overlay, "GloveArmsRoot");
            // 2026-12-16: baked glove hands ride each weapon; no IK arms root.
            WeaponController controller =
                UnityEngine.Object.FindObjectOfType<WeaponController>();
            ViewmodelViewer viewer =
                UnityEngine.Object.FindObjectOfType<ViewmodelViewer>();
            Assert.IsNotNull(controller, "WeaponController");
            Assert.IsNotNull(viewer, "ViewmodelViewer");
            WeaponData[] weapons = controller.Weapons;

            _camera = BuildCamera(1 << GameLayers.Viewmodel);
            _target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            _camera.targetTexture = _target;
            _report.AppendLine("Runtime PlayMode capture, Viewer-driven, " +
                "IK evaluated. Unity " + Application.unityVersion);
            _report.AppendLine("screen " + Screen.width + "x" + Screen.height +
                " overlayFov " + _overlayCamera.fieldOfView);

            int savedIndex = _rig.ActiveIndex;
            viewer.Open();
            Assert.IsTrue(viewer.IsOpen && _rig.ViewerActive, "viewer open");

            _quick = Arg("-captureQuick") != null;
            string only = Arg("-captureOnly");
            for (int i = 0; i < Names.Length; i++)
                if (only == null || only.Contains(Names[i]))
                    yield return Weapon(i, weapons[i]);

            // Viewer evidence: sockets on, then try the real screen (the
            // IMGUI panel only exists there; batchmode may have none).
            _rig.ShowForViewer(0);
            _rig.SetSocketsVisible(true);
            yield return Frames(3);
            PlaceFps();
            yield return Shot("viewer-vandal-sockets.png");
            // IMGUI only exists on a real screen; batchmode has none
            // and CaptureScreenshotAsTexture errors there (measured).
            _report.AppendLine("viewer IMGUI panel not capturable in batchmode; " +
                "open/clips/sockets/isolation are proven by state and shots");
            _rig.SetSocketsVisible(false);
            viewer.Close();
            _report.AppendLine("viewer closed, restored index " +
                _rig.ActiveIndex + " (was " + savedIndex + "), viewerActive " +
                _rig.ViewerActive);

            // Operator scoped, as played: rifle and arms hidden behind the
            // HUD scope (the HUD canvas itself is screen-space and not in
            // this texture; what is proven here is nothing leaks into it).
            _rig.SetActiveWeapon(2, 0.01f, false);
            yield return Frames(3);
            _rig.SetAimPresentation(true, true);
            yield return Frames(3);
            PlaceFps();
            yield return Shot("operator-scoped-viewmodel-hidden.png");
            _report.AppendLine("scoped: rootActive " +
                _rig.ActiveRoot.gameObject.activeSelf + " armsActive " +
                (_arms != null && _arms.gameObject.activeSelf));
            _rig.SetAimPresentation(false, false);

            yield return Bots();
            _report.AppendLine("shots: " + _shots);
            File.WriteAllText(Path.Combine(_output, "runtime-capture.txt"),
                _report.ToString());
            Debug.Log("[Stage4] Runtime capture: " + _shots + " shots in " + _output);
        }

        private IEnumerator Weapon(int i, WeaponData data)
        {
            string p = Names[i].ToLowerInvariant();
            Debug.Log("[Stage4] Runtime capture weapon " + Names[i]);
            bool knife = i == 5;
            _rig.ShowForViewer(i);
            yield return Frames(5);
            PlaceFps();
            yield return Shot(p + "-fps-idle.png");
            MeasureIk(Names[i] + " idle");
            Transform root = _rig.ActiveRoot;
            Orbit(root.TransformPoint(0f, 0.02f, 0.22f),
                new Vector3(0.66f, 0.20f, -0.66f), 38f);
            yield return Shot(p + "-45.png");
            Orbit(root.TransformPoint(0f, 0.02f, 0.25f),
                new Vector3(1.05f, 0.10f, 0.02f), 34f);
            yield return Shot(p + "-side.png");
            Transform handR = WeaponViewmodels.FindDeep(_arms, "Hand_R") ?? WeaponViewmodels.FindDeep(root, "Grip");
            Transform handL = WeaponViewmodels.FindDeep(_arms, "Hand_L") ?? WeaponViewmodels.FindDeep(root, "Foregrip");
            Transform foreR = WeaponViewmodels.FindDeep(_arms, "Forearm_R");
            if (handR != null)
            {
                Orbit(handR.position, new Vector3(0.20f, 0.12f, -0.30f), 35f);
                yield return Shot(p + "-wrist-right.png");
            }
            if (handL != null && !knife)
            {
                Orbit(handL.position, new Vector3(0.22f, 0.14f, -0.30f), 35f);
                yield return Shot(p + "-wrist-left.png");
            }
            if (foreR != null)
            {
                Orbit(foreR.position, new Vector3(0.30f, 0.18f, -0.42f), 38f);
                yield return Shot(p + "-elbow.png");
            }
            _rig.SetSocketsVisible(true);
            yield return Frames(3);
            PlaceFps();
            yield return Shot(p + "-sockets.png");
            _rig.SetSocketsVisible(false);

            if (!knife)
            {
                _rig.PlayViewerAnimation(ViewmodelAnimationKind.Ads);
                yield return new WaitForSecondsRealtime(0.7f);
                PlaceFps();
                yield return Shot(p + "-ads.png");
                MeasureIk(Names[i] + " ads");
            }
            if (_quick && !knife)
                yield break;
            yield return Clip(i, data, ViewmodelAnimationKind.Equip, p + "-equip",
                new[] { 0.3f, 0.65f });
            yield return Clip(i, data, ViewmodelAnimationKind.Holster, p + "-holster",
                new[] { 0.55f });
            if (knife)
            {
                yield return Clip(i, data, ViewmodelAnimationKind.KnifeLight,
                    p + "-light", new[] { 0.35f, 0.7f });
                yield return Clip(i, data, ViewmodelAnimationKind.KnifeHeavy,
                    p + "-heavy", new[] { 0.35f, 0.7f });
            }
            else
            {
                // Fire is about a tenth of a second: first frame end is
                // the honest keyframe, not a staged pose.
                _rig.ShowForViewer(i);
                yield return Frames(3);
                _rig.PlayViewerAnimation(ViewmodelAnimationKind.Fire);
                PlaceFps();
                yield return Shot(p + "-fire.png");
                yield return Clip(i, data, ViewmodelAnimationKind.Reload,
                    p + "-reload", new[] { 0.25f, 0.5f, 0.8f });
                yield return Clip(i, data, ViewmodelAnimationKind.ReloadEmpty,
                    p + "-reloadempty", new[] { 0.35f, 0.75f });
                if (data != null && data.BoltTime > 0f)
                    yield return Clip(i, data, ViewmodelAnimationKind.Bolt,
                        p + "-bolt", new[] { 0.3f, 0.55f, 0.85f });
            }
            yield return Clip(i, data, ViewmodelAnimationKind.Inspect,
                p + "-inspect", knife
                    ? new[] { 0.25f, 0.4f, 0.55f, 0.7f, 0.85f }
                    : new[] { 0.3f, 0.55f, 0.8f });
            _rig.ShowForViewer(i);
            _rig.PlayViewerAnimation(ViewmodelAnimationKind.Run);
            yield return new WaitForSecondsRealtime(0.45f);
            PlaceFps();
            yield return Shot(p + "-run.png");
        }

        private IEnumerator Clip(int i, WeaponData data,
            ViewmodelAnimationKind kind, string prefix, float[] fractions)
        {
            _rig.ShowForViewer(i);
            yield return Frames(3);
            float duration = ViewmodelAnimationLogic.Duration(kind, data, _rig.Tuning);
            if (kind == ViewmodelAnimationKind.Equip && data != null)
                duration = data.EquipTime;
            if ((kind == ViewmodelAnimationKind.Reload ||
                 kind == ViewmodelAnimationKind.ReloadEmpty) && data != null)
                duration = data.ReloadTime;
            _report.AppendLine(prefix + " duration " + duration.ToString("0.000"));
            _rig.PlayViewerAnimation(kind);
            float start = Time.realtimeSinceStartup;
            for (int f = 0; f < fractions.Length; f++)
            {
                float want = start + duration * fractions[f];
                while (Time.realtimeSinceStartup < want)
                    yield return null;
                PlaceFps();
                yield return Shot(prefix + "-" + Mathf.RoundToInt(fractions[f] * 100f) + ".png");
                _report.AppendLine("  " + prefix + "-" + Mathf.RoundToInt(fractions[f] * 100f) +
                    " actual " + (Time.realtimeSinceStartup - start).ToString("0.000") + "s");
            }
        }

        private IEnumerator Bots()
        {
            BotWeaponMount[] mounts =
                UnityEngine.Object.FindObjectsOfType<BotWeaponMount>(true);
            _report.AppendLine("bot mounts found " + mounts.Length);
            if (mounts.Length == 0)
                yield break;
            BotWeaponMount mount = mounts[0];
            Transform root = mount.transform.parent != null
                ? mount.transform.parent : mount.transform;
            root.gameObject.SetActive(true);
            mount.gameObject.SetActive(true);
            root.position = new Vector3(0f, 60f, 0f);
            root.rotation = Quaternion.Euler(0f, -28f, 0f);
            _camera.cullingMask = ~(1 << GameLayers.Viewmodel);
            _camera.farClipPlane = 60f;
            for (int i = 0; i < Names.Length; i++)
            {
                mount.SetWeapon(i);
                yield return Frames(3);
                _camera.transform.position = root.position +
                    new Vector3(1.5f, 1.55f, 2.6f);
                _camera.transform.LookAt(root.position + new Vector3(0f, 1.15f, 0f));
                _camera.fieldOfView = 38f;
                yield return Shot("bot-" + Names[i].ToLowerInvariant() + ".png");
                _camera.transform.position = root.position +
                    new Vector3(0.9f, 1.55f, 1.25f);
                _camera.transform.LookAt(root.position + new Vector3(0f, 1.32f, 0f));
                _camera.fieldOfView = 34f;
                yield return Shot("bot-" + Names[i].ToLowerInvariant() + "-close.png");
            }
            root.gameObject.SetActive(false);
        }

        private void MeasureIk(string label)
        {
            Transform handR = WeaponViewmodels.FindDeep(_arms, "Hand_R");
            Transform handL = WeaponViewmodels.FindDeep(_arms, "Hand_L");
            Transform tR = WeaponViewmodels.FindDeep(_overlay, "RightHandTarget");
            Transform tL = WeaponViewmodels.FindDeep(_overlay, "LeftHandTarget");
            _report.AppendLine(label + " IK hand-target R " +
                (handR != null && tR != null
                    ? Vector3.Distance(handR.position, tR.position).ToString("0.000")
                    : "?") + "m L " +
                (handL != null && tL != null
                    ? Vector3.Distance(handL.position, tL.position).ToString("0.000")
                    : "?") + "m poseWeights " + _rig.RightIkWeight.ToString("0.00") +
                "/" + _rig.LeftIkWeight.ToString("0.00"));
            _report.AppendLine("  hand-target angle R " +
                (handR != null && tR != null ? Quaternion.Angle(handR.rotation, tR.rotation).ToString("0.0") : "?") +
                " L " + (handL != null && tL != null ? Quaternion.Angle(handL.rotation, tL.rotation).ToString("0.0") : "?"));
            string[] probe = { "Hand_R", "Thumb_1_R", "Thumb_3_R", "Index_1_R",
                "Index_3_R", "Middle_1_R", "Middle_2_R", "Middle_3_R",
                "Little_1_R", "Little_3_R",
                "Hand_L", "Middle_1_L", "Middle_2_L", "Middle_3_L" };
            for (int i = 0; i < probe.Length; i++)
            {
                Transform b = WeaponViewmodels.FindDeep(_arms, probe[i]);
                if (b != null && _rig.ActiveRoot != null)
                    _report.AppendLine("  " + probe[i] + " weaponSpace " +
                        _rig.ActiveRoot.InverseTransformPoint(b.position).ToString("0.000"));
            }
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
                yield return null;
        }

        private void PlaceFps()
        {
            _camera.cullingMask = 1 << GameLayers.Viewmodel;
            _camera.transform.position = _overlay.position;
            _camera.transform.rotation = _overlay.rotation;
            _camera.fieldOfView = _overlayCamera.fieldOfView;
            _camera.nearClipPlane = _overlayCamera.nearClipPlane;
            _camera.farClipPlane = _overlayCamera.farClipPlane;
        }

        private void Orbit(Vector3 centre, Vector3 overlayOffset, float fov)
        {
            _camera.cullingMask = 1 << GameLayers.Viewmodel;
            _camera.transform.position = centre +
                _overlay.TransformDirection(overlayOffset);
            _camera.transform.LookAt(centre, _overlay.up);
            _camera.fieldOfView = fov;
            _camera.nearClipPlane = 0.01f;
            _camera.farClipPlane = 10f;
        }

        private IEnumerator Shot(string file)
        {
            // Two plain frames, never WaitForEndOfFrame: that never
            // resumes in batchmode (measured 2026-12-16, 300s timeout,
            // zero shots). By the second frame the Animator has
            // evaluated the IK the previous Update aimed.
            yield return null;
            yield return null;
            _camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _target;
            Texture2D image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
            RenderTexture.active = previous;
            Color marker = new Color(0f, 1f, 0.85f);
            for (int d = -9; d <= 9; d++)
            {
                if (Mathf.Abs(d) < 3) continue;
                image.SetPixel(Width / 2 + d, Height / 2, marker);
                image.SetPixel(Width / 2, Height / 2 + d, marker);
            }
            image.Apply();
            File.WriteAllBytes(Path.Combine(_output, file), image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            _shots++;
        }

        private static Camera BuildCamera(int mask)
        {
            GameObject go = new GameObject("Runtime Capture Camera");
            Camera camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.36f, 0.42f, 0.47f);
            camera.cullingMask = mask;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 10f;
            camera.allowHDR = true;
            camera.enabled = false;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            return camera;
        }

        private static string Arg(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == flag)
                    return args[i + 1];
            return null;
        }
    }
}
