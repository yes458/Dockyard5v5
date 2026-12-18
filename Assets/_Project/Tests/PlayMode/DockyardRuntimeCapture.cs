using System;
using System.Collections;
using System.IO;
using System.Text;
using FpsTraining.Maps;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Real runtime Dockyard evidence, on the route earlier rounds
    /// verified: the Range scene actually plays, the menu entry builds
    /// and bakes the offset map, the player is teleported and settles
    /// under gravity, and a RenderTexture camera photographs from the
    /// player's own eyes. Two plain frames before every shot, never
    /// WaitForEndOfFrame - that never resumes in batchmode (measured
    /// 2026-12-16). The capture camera excludes the viewmodel layer
    /// and post, so the pictures judge the map, and the report says so;
    /// the IMGUI big map and panel only exist on a real screen and are
    /// the exe's -dockyardCapture, not faked here.
    ///
    /// Also the runtime NavMesh probe both plan reviews asked for:
    /// enter and leave three times with one cached instance, a doorway
    /// path, barriers closed sealing the attacker spawn after the
    /// carving settle and open again, and the full MapValidatorCore
    /// report written beside the shots. Screenshots are written before
    /// the validation assert, so a red route still leaves pictures.
    ///
    /// Run: Unity -batchmode -runTests -testPlatform PlayMode
    ///   -testFilter DockyardRuntimeCapture
    ///   -dockyardCaptureOutput &lt;folder&gt;
    /// Without the flag the test ignores itself.
    /// </summary>
    public sealed class DockyardRuntimeCapture
    {
        private const int Width = 1920;
        private const int Height = 1080;
        private const int OverviewWidth = 912;
        private const int OverviewHeight = 1552;

        private string _output;
        private DockyardEntry _entry;
        private ModeManager _modes;
        private PlayerMotor _motor;
        private FirstPersonCamera _look;
        private Camera _main;
        private Camera _camera;
        private RenderTexture _target;
        private RenderTexture _overview;
        private readonly StringBuilder _report = new StringBuilder();
        private int _shots;

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator CaptureAndValidateDockyard()
        {
            _output = Arg("-dockyardCaptureOutput");
            if (string.IsNullOrEmpty(_output))
                Assert.Ignore("No -dockyardCaptureOutput; Dockyard " +
                    "runtime capture skipped.");
            Directory.CreateDirectory(_output);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 240;
            SceneManager.LoadScene("Range");
            yield return null;
            yield return new WaitForSecondsRealtime(1f);

            _entry = UnityEngine.Object.FindObjectOfType<DockyardEntry>();
            _modes = UnityEngine.Object.FindObjectOfType<ModeManager>();
            _motor = UnityEngine.Object.FindObjectOfType<PlayerMotor>();
            _look = UnityEngine.Object.FindObjectOfType<FirstPersonCamera>();
            Assert.IsNotNull(_entry, "DockyardEntry in Range");
            Assert.IsNotNull(_modes, "ModeManager");
            Assert.IsNotNull(_motor, "PlayerMotor");
            Assert.IsNotNull(_look, "FirstPersonCamera");
            _main = _look.Camera;
            _camera = BuildCamera();
            _target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            _overview = new RenderTexture(OverviewWidth, OverviewHeight,
                24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            _report.AppendLine("Dockyard runtime PlayMode capture. Unity " +
                Application.unityVersion + ", offset " +
                DockyardEntry.MapOffset +
                ". RenderTexture camera at the player's eyes, viewmodel " +
                "layer and post excluded; IMGUI big map/panel are the " +
                "exe -dockyardCapture.");

            // Three doors in and out, one cached map and bake.
            for (int i = 0; i < 3; i++)
            {
                _entry.Enter();
                yield return Frames(3);
                Assert.IsTrue(_entry.IsActive, "active on entry " + i);
                if (i < 2)
                {
                    _modes.BackToMenu();
                    yield return Frames(3);
                    Assert.IsFalse(_entry.IsActive,
                        "menu leaves the map, round " + i);
                    Assert.IsTrue(RenderSettings.fog,
                        "range fog restored, round " + i);
                }
            }
            int roots = 0;
            GameObject[] all = UnityEngine.Object.FindObjectsOfType<GameObject>();
            for (int i = 0; i < all.Length; i++)
                if (all[i].name == "Dockyard" && all[i].transform.parent == null)
                    roots++;
            _report.AppendLine("entries 3, Dockyard roots " + roots +
                ", NavMesh baked " + _entry.NavMesh.IsBaked + ", " +
                _entry.NavMesh.SourceCount + " sources, " +
                _entry.NavMesh.SettingsSummary);
            Assert.AreEqual(1, roots, "one cached Dockyard");
            Assert.IsTrue(_entry.NavMesh.IsBaked, "runtime NavMesh baked");
            Assert.IsFalse(RenderSettings.fog, "fog off inside the map");

            // Past the countdown, settled.
            yield return new WaitForSecondsRealtime(1.2f);
            MapInstance map = _entry.Map;

            yield return Overview("dockyard-overview-roofs-hidden.png",
                false, false);
            yield return Overview("dockyard-overview-roofs.png", true, false);
            yield return Player("dockyard-atk-spawn.png",
                new Vector3(0f, 0f, -43f), 0f, 0f);
            yield return Player("dockyard-def-spawn.png",
                new Vector3(0f, 0f, 46f), 180f, 0f);
            yield return Player("dockyard-a-long.png",
                new Vector3(-25.75f, 0f, -18f), 0f, 0f);
            yield return Player("dockyard-a-platform.png",
                new Vector3(-24.5f, DockyardLayout.PlatformHeight, 20.5f),
                135f, 10f);
            yield return Player("dockyard-site-a.png",
                new Vector3(-14f, 0f, 11f), 315f, 0f);
            yield return Player("dockyard-mid.png",
                new Vector3(-7f, 0f, -11f), 0f, 0f);
            yield return Player("dockyard-mid-link.png",
                new Vector3(0f, 0f, -2.25f), 90f, 0f);
            yield return Player("dockyard-b-warehouse.png",
                new Vector3(26f, 0f, 10f), 330f, 0f);
            yield return Player("dockyard-b-tunnel.png",
                new Vector3(22f, 0f, -4f), 0f, 0f);

            map.SetDebugMarkersVisible(true);
            yield return Overview("dockyard-markers-overview.png",
                false, true);
            yield return Player("dockyard-markers-site-a.png",
                new Vector3(-14f, 0f, 11f), 315f, 0f);
            map.SetDebugMarkersVisible(false);

            // Barrier carving, photographed and pathed: closed seals
            // the attacker spawn, open gives the route back. Carving is
            // asynchronous, so the settle frames are part of the test.
            Vector3 spawn = map.ToWorld(
                DockyardLayout.Point("AtkSpawnCenter").Local);
            Vector3 siteA = map.ToWorld(
                DockyardLayout.Point("SiteACenter").Local);
            float length;
            bool openBefore = _entry.NavMesh.TryPathLength(spawn, siteA,
                out length);
            _report.AppendLine("path ATK spawn to A, barriers open: " +
                openBefore + " " + length.ToString("0.0") + " m");
            bool barriersFound = map.BarriersEnabled;
            yield return MapNavMesh.SetBarriersAndSettle(map, true);
            yield return Frames(2);
            yield return Player("dockyard-barrier-closed.png",
                new Vector3(0f, 0f, -43f), 0f, 0f);
            bool closed = _entry.NavMesh.TryPathLength(spawn, siteA,
                out length);
            _report.AppendLine("path with barriers closed after settle: " +
                closed + " (sealed is the pass)");
            // The validator contract: the caller opens the barriers
            // and waits out the carving, Validate switches nothing.
            yield return MapNavMesh.SetBarriersAndSettle(map, false);
            yield return Frames(2);
            bool openAfter = _entry.NavMesh.TryPathLength(spawn, siteA,
                out length);
            _report.AppendLine("path reopened: " + openAfter + " " +
                length.ToString("0.0") + " m");

            MapValidationReport validation =
                MapValidatorCore.Validate(map, _entry.NavMesh);
            yield return MapNavMesh.SetBarriersAndSettle(map, barriersFound);
            File.WriteAllText(Path.Combine(_output,
                "dockyard-validation-playmode.txt"), validation.ToText());
            _report.AppendLine("shots: " + _shots);
            _report.AppendLine("validation: " + (validation.AllPassed
                ? "PASS" : validation.HasFailures ? "FAIL"
                    : "NOT FULLY VERIFIED") +
                " (dockyard-validation-playmode.txt)");
            File.WriteAllText(Path.Combine(_output,
                "dockyard-runtime-capture.txt"), _report.ToString());
            Debug.Log("[Dockyard] Runtime capture: " + _shots +
                " shots in " + _output + "\n" + validation.ToText());

            Assert.IsTrue(openBefore, "spawn to A with barriers open");
            Assert.IsFalse(closed, "closed barriers seal the spawn");
            Assert.IsTrue(openAfter, "reopened barriers give the path back");
            Assert.IsTrue(validation.AllPassed, validation.ToText());
        }

        private IEnumerator Player(string file, Vector3 local, float yaw,
            float pitch)
        {
            _entry.Teleport(_entry.Map.ToWorld(local + Vector3.up * 0.05f),
                yaw);
            _look.SetView(yaw, pitch);
            // Gravity and the capsule get their say before the picture.
            yield return new WaitForSecondsRealtime(0.2f);
            _look.SetView(yaw, pitch);
            _camera.orthographic = false;
            _camera.targetTexture = _target;
            _camera.transform.position = _main.transform.position;
            _camera.transform.rotation = _main.transform.rotation;
            _camera.fieldOfView = _main.fieldOfView;
            _camera.aspect = (float)Width / Height;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 450f;
            _report.AppendLine(file + ": player local " +
                _entry.Map.ToLocal(_motor.transform.position) +
                " grounded " + _motor.IsGrounded);
            yield return Shot(file, _target, Width, Height);
        }

        private IEnumerator Overview(string file, bool roofs, bool markers)
        {
            MapInstance map = _entry.Map;
            map.SetRoofsVisible(roofs);
            map.SetDebugMarkersVisible(markers);
            Vector3 centre = map.ToWorld(new Vector3(
                (DockyardLayout.BoundsX0 + DockyardLayout.BoundsX1) * 0.5f,
                0f,
                (DockyardLayout.BoundsZ0 + DockyardLayout.BoundsZ1) * 0.5f));
            _camera.orthographic = true;
            _camera.orthographicSize = 51f;
            _camera.targetTexture = _overview;
            _camera.transform.position =
                new Vector3(centre.x, 90f, centre.z);
            _camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _camera.aspect = (float)OverviewWidth / OverviewHeight;
            _camera.nearClipPlane = 1f;
            _camera.farClipPlane = 160f;
            yield return Shot(file, _overview, OverviewWidth, OverviewHeight);
            map.SetRoofsVisible(true);
            map.SetDebugMarkersVisible(markers);
        }

        private IEnumerator Shot(string file, RenderTexture target,
            int width, int height)
        {
            yield return null;
            yield return null;
            _camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D image = new Texture2D(width, height,
                TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            RenderTexture.active = previous;
            image.Apply();
            File.WriteAllBytes(Path.Combine(_output, file),
                image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            _shots++;
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
                yield return null;
        }

        private static Camera BuildCamera()
        {
            GameObject go = new GameObject("Dockyard Capture Camera");
            Camera camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.backgroundColor = new Color(0.36f, 0.42f, 0.47f);
            camera.cullingMask = ~(1 << GameLayers.Viewmodel);
            camera.allowHDR = true;
            camera.enabled = false;
            UniversalAdditionalCameraData data =
                camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = true;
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
