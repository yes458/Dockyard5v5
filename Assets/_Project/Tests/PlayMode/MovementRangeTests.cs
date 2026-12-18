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
    /// The movement range against its own signs (2026-12-16): the real
    /// builder at the origin, collider bounds for every signed number,
    /// and unregistered KinematicMotors ticked by hand at 128 Hz into
    /// the actual stations - the 0.3 m platform walked onto, the 0.5 a
    /// wall, 45 degrees climbed and 50 refused, stairs, the ladder to
    /// its roof, the 1.4 m tunnel crouched and not standing, the 1.0 m
    /// door threaded and the wall beside it not. The one-click stop
    /// test is asserted through the same MovementStopProbe F8 runs.
    /// Gap jumps are geometry here, not a timed jump: the edges are
    /// exact, and whether a hand makes the 4 m is a player's question.
    /// </summary>
    public sealed class MovementRangeTests
    {
        private const float Dt = MovementStopProbe.Dt;
        private MovementConfig _config;
        private MovementRangeInstance _range;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<MovementConfig>();
            _config.EnsureDefaults();
            MovementWorld.Clear();
            _range = MovementRangeBuilder.Build(null, Vector3.zero);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            MovementWorld.Clear();
            if (_range != null && _range.Root != null)
                UnityEngine.Object.DestroyImmediate(_range.Root.gameObject);
            UnityEngine.Object.DestroyImmediate(_config);
            Physics.SyncTransforms();
        }

        private Transform Find(string name)
        {
            Transform[] all = _range.Root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i].name == name)
                    return all[i];
            Assert.Fail("no " + name + " in the movement range");
            return null;
        }

        private Bounds SolidBounds(string name)
        {
            Collider collider = Find(name).GetComponent<Collider>();
            Assert.IsNotNull(collider, name + " has a collider");
            return collider.bounds;
        }

        private KinematicMotor Settled(Vector3 at, int actorId = 1)
        {
            KinematicMotor motor = new KinematicMotor(_config, actorId, null);
            motor.Teleport(at);
            for (int i = 0; i < 16; i++)
                motor.Tick(Dt, new MovementInputSnapshot());
            Assert.IsTrue(motor.IsGrounded, "settled at " + at);
            return motor;
        }

        private static MovementInputSnapshot North()
        {
            return new MovementInputSnapshot
            {
                WishDirection = Vector3.forward,
                ClimbAxis = 1f
            };
        }

        private static void Tick(KinematicMotor motor,
            MovementInputSnapshot input, int ticks)
        {
            for (int i = 0; i < ticks; i++)
                motor.Tick(Dt, input);
        }

        [Test]
        public void SignedGeometryIsExact()
        {
            for (int i = 0; i < MovementRangeLayout.PlatformHeights.Length; i++)
            {
                float height = MovementRangeLayout.PlatformHeights[i];
                Bounds bounds = SolidBounds(
                    "Platform " + height.ToString("0.##") + " m");
                Assert.AreEqual(height, bounds.max.y, 0.001f, "platform top");
                Assert.AreEqual(MovementRangeLayout.PlatformX[i], bounds.center.x,
                    0.001f);
            }
            for (int i = 0; i < MovementRangeLayout.RampDegrees.Length; i++)
            {
                float degrees = MovementRangeLayout.RampDegrees[i];
                Transform ramp = Find("Ramp " + degrees.ToString("0"));
                Vector3 up = ramp.TransformDirection(Vector3.forward);
                Assert.AreEqual(degrees,
                    Mathf.Asin(Mathf.Clamp(up.y, -1f, 1f)) * Mathf.Rad2Deg,
                    0.05f, "ramp angle the capsule meets");
                Assert.AreEqual(MovementRangeLayout.RampTopHeight,
                    SolidBounds("RampPlatform " + degrees.ToString("0")).max.y,
                    0.001f);
            }
            for (int i = 0; i < MovementRangeLayout.GapWidths.Length; i++)
            {
                float gap = MovementRangeLayout.GapWidths[i];
                string label = gap.ToString("0") + " m";
                Assert.AreEqual(MovementRangeLayout.GapTakeoffZ,
                    SolidBounds("GapRunUp " + label).max.z, 0.001f, "takeoff");
                Assert.AreEqual(MovementRangeLayout.GapTakeoffZ + gap,
                    SolidBounds("GapLanding " + label).min.z, 0.001f,
                    "landing one signed gap north");
                Assert.AreEqual(MovementRangeLayout.GapTopHeight,
                    SolidBounds("GapLanding " + label).max.y, 0.001f);
            }
            Assert.AreEqual(MovementRangeLayout.TunnelClearHeight,
                SolidBounds("TunnelCeiling").min.y, 0.001f, "1.4 underside");
            Assert.AreEqual(MovementRangeLayout.DoorWidth,
                SolidBounds("DoorWallEast").min.x
                    - SolidBounds("DoorWallWest").max.x,
                0.001f, "1.0 clear door");
            Assert.AreEqual(MovementRangeLayout.StairsTopHeight,
                SolidBounds("StairsPlatform").max.y, 0.001f);
            Assert.AreEqual(MovementRangeLayout.StairRise,
                SolidBounds("Stair 1").max.y, 0.001f);

            int lines = 0;
            Transform[] all = _range.Root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i].name.StartsWith("LaneLine "))
                    continue;
                lines++;
                Assert.IsNull(all[i].GetComponent<Collider>(),
                    "paint never stops a capsule");
                float local = all[i].position.z - MovementRangeLayout.LaneStartZ;
                Assert.AreEqual(0f, local % MovementRangeLayout.MarkSpacing,
                    0.001f, "a line every 5 m");
            }
            Assert.AreEqual(11, lines, "0 to 50 m");
        }

        [Test]
        public void LadderVisualsCarryNoColliderAndVolumeMatchesContract()
        {
            Transform visuals = Find("LadderVisuals");
            Assert.AreEqual(0,
                visuals.GetComponentsInChildren<Collider>(true).Length,
                "rails and rungs must not block the motor's own climb");
            Transform[] pieces = visuals.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < pieces.Length; i++)
                if (pieces[i] != visuals)
                    Assert.AreEqual(GameLayers.IgnoreRaycast, pieces[i].gameObject.layer);
            Assert.IsNotNull(_range.Ladder);
            Assert.AreEqual(new Vector3(MovementRangeLayout.LadderX, 0f,
                MovementRangeLayout.LadderFaceZ), _range.Ladder.Bottom);
            Assert.AreEqual(MovementRangeLayout.LadderTopHeight,
                _range.Ladder.TopY, 0.001f);
            Assert.AreEqual(new Vector3(0f, 0f, -1f), _range.Ladder.Outward);
            Assert.AreEqual(MovementRangeLayout.LadderTopExit,
                _range.Ladder.TopExit);
        }

        [Test]
        public void OneClickStopTestMatchesTheTableWithinTwoTicks()
        {
            MovementStopResult[] results = MovementStopProbe.RunAll(_config,
                new Vector3(0f, 0.02f, -14f), 5.4f);
            Assert.AreEqual(3, results.Length);
            for (int i = 0; i < results.Length; i++)
            {
                MovementStopResult r = results[i];
                Debug.Log("[MovementRangeTest] " + MovementStopProbe.Line(r, _config));
                Assert.IsTrue(r.Completed, r.Mode + " completed");
                Assert.AreEqual(1f, r.StartRatio, 0.001f, "from full run");
                Assert.LessOrEqual(Mathf.Abs(r.HighSeconds - r.ExpectedHighSeconds),
                    2f * Dt + 0.0001f, r.Mode + " to 0.61");
                Assert.LessOrEqual(Mathf.Abs(r.LowSeconds - r.ExpectedLowSeconds),
                    2f * Dt + 0.0001f, r.Mode + " to 0.25");
                Assert.LessOrEqual(Mathf.Abs(r.StopSeconds - r.ExpectedStopSeconds),
                    2f * Dt + 0.0001f, r.Mode + " to zero");
                Assert.Greater(r.DistanceMetres, 0f);
            }
            Assert.LessOrEqual(results[0].StopTicks, results[2].StopTicks,
                "counter-strafe stops no later than release plus walk");
        }

        [Test]
        public void PointThreeWalkedOntoPointFiveIsAWall()
        {
            KinematicMotor low = Settled(new Vector3(
                MovementRangeLayout.PlatformX[0], 0.02f, -19.5f));
            Tick(low, North(), 80);
            Assert.AreEqual(0.3f, low.SimulationPosition.y, 0.03f,
                "stepped onto the 0.3, at " + low.SimulationPosition);
            Assert.IsTrue(low.IsGrounded);

            KinematicMotor high = Settled(new Vector3(
                MovementRangeLayout.PlatformX[1], 0.02f, -19.5f), 2);
            Tick(high, North(), 128);
            Assert.AreEqual(0f, high.SimulationPosition.y, 0.03f,
                "the 0.5 is a wall, at " + high.SimulationPosition);
            Assert.Less(high.SimulationPosition.z,
                MovementRangeLayout.PlatformZ
                    - MovementRangeLayout.PlatformDepth * 0.5f - 0.25f);
        }

        [Test]
        public void Ramp45ClimbedRamp50Refused()
        {
            KinematicMotor walkable = Settled(new Vector3(
                MovementRangeLayout.RampX[2], 0.02f, -8.5f));
            Tick(walkable, North(), 120);
            Assert.Greater(walkable.SimulationPosition.y, 1.8f,
                "up the 45, at " + walkable.SimulationPosition);
            Assert.IsTrue(walkable.IsGrounded, "and standing there");

            KinematicMotor steep = Settled(new Vector3(
                MovementRangeLayout.RampX[3], 0.02f, -8.5f), 2);
            Tick(steep, North(), 128);
            Assert.Less(steep.SimulationPosition.y, 0.4f,
                "never climbed the 50, at " + steep.SimulationPosition);
        }

        [Test]
        public void StairsAndLadderReachTheirTops()
        {
            KinematicMotor stairs = Settled(new Vector3(
                MovementRangeLayout.StairsX, 0.02f, 5.5f));
            Tick(stairs, North(), 192);
            Assert.AreEqual(MovementRangeLayout.StairsTopHeight,
                stairs.SimulationPosition.y, 0.05f,
                "twelve 0.2 steps, at " + stairs.SimulationPosition);
            Assert.IsTrue(stairs.IsGrounded);

            KinematicMotor climber = Settled(new Vector3(
                MovementRangeLayout.LadderX, 0.02f, 9.8f), 2);
            bool wasOnLadder = false;
            bool fireBlocked = false;
            float highest = 0f;
            for (int i = 0; i < 220; i++)
            {
                climber.Tick(Dt, North());
                if (climber.IsOnLadder)
                {
                    wasOnLadder = true;
                    fireBlocked = fireBlocked || !climber.CanFire;
                }
                highest = Mathf.Max(highest, climber.SimulationPosition.y);
            }
            Assert.IsTrue(wasOnLadder, "pushing in attaches");
            Assert.IsTrue(fireBlocked, "no firing on the ladder");
            Assert.GreaterOrEqual(highest,
                MovementRangeLayout.LadderTopHeight - 0.05f,
                "flipped over the top, highest " + highest);
        }

        [Test]
        public void TunnelNeedsTheCrouchAndDoorThreads()
        {
            KinematicMotor standing = Settled(new Vector3(
                MovementRangeLayout.TunnelX, 0.02f, 3.5f));
            Tick(standing, North(), 128);
            Assert.Less(standing.SimulationPosition.z,
                MovementRangeLayout.TunnelStartZ - 0.2f,
                "1.8 does not fit 1.4, at " + standing.SimulationPosition);

            KinematicMotor crouched = Settled(new Vector3(
                MovementRangeLayout.TunnelX, 0.02f, 3.5f), 2);
            MovementInputSnapshot crouch = North();
            crouch.Crouch = true;
            Tick(crouched, crouch, 320);
            Assert.Greater(crouched.SimulationPosition.z,
                MovementRangeLayout.TunnelStartZ + 2f,
                "crouched in, at " + crouched.SimulationPosition);
            Assert.IsTrue(crouched.IsCrouching);

            KinematicMotor door = Settled(new Vector3(
                MovementRangeLayout.DoorX, 0.02f, 16.5f), 3);
            Tick(door, North(), 128);
            Assert.Greater(door.SimulationPosition.z,
                MovementRangeLayout.DoorWallZ + 1f,
                "through the 1.0 door, at " + door.SimulationPosition);

            KinematicMotor wall = Settled(new Vector3(15f, 0.02f, 16.5f), 4);
            Tick(wall, North(), 128);
            Assert.Less(wall.SimulationPosition.z,
                MovementRangeLayout.DoorWallZ - 0.4f,
                "the wall beside it holds, at " + wall.SimulationPosition);
        }
    }

    /// <summary>
    /// Real runtime movement-range evidence, DockyardRuntimeCapture's
    /// route: the Range scene actually plays, the menu entry builds the
    /// offset range over a plain range session, the F8 stop test runs,
    /// and a RenderTexture camera photographs from the player's eyes.
    /// Two plain frames before every shot, never WaitForEndOfFrame in
    /// batchmode. The capture camera excludes the viewmodel layer and
    /// post, and a screen-space panel cannot be in a RenderTexture at
    /// all - the panel and menu pictures are the exe's
    /// -movementCapture, not faked here. Screenshots are written
    /// before the asserts, so a red number still leaves pictures.
    ///
    /// Run: Unity -batchmode -runTests -testPlatform PlayMode
    ///   -testFilter MovementRangeRuntimeCapture
    ///   -movementCaptureOutput &lt;folder&gt;
    /// Without the flag the test ignores itself.
    /// </summary>
    public sealed class MovementRangeRuntimeCapture
    {
        private const int Width = 1920;
        private const int Height = 1080;
        private const int OverviewWidth = 1240;
        private const int OverviewHeight = 1320;

        private string _output;
        private MovementRange _range;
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
        public IEnumerator CaptureAndValidateMovementRange()
        {
            _output = Arg("-movementCaptureOutput");
            if (string.IsNullOrEmpty(_output))
                Assert.Ignore("No -movementCaptureOutput; movement " +
                    "runtime capture skipped.");
            Directory.CreateDirectory(_output);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 240;
            SceneManager.LoadScene("Range");
            yield return null;
            yield return new WaitForSecondsRealtime(1f);

            _range = UnityEngine.Object.FindObjectOfType<MovementRange>();
            ModeManager modes = UnityEngine.Object.FindObjectOfType<ModeManager>();
            _motor = UnityEngine.Object.FindObjectOfType<PlayerMotor>();
            _look = UnityEngine.Object.FindObjectOfType<FirstPersonCamera>();
            Assert.IsNotNull(_range, "MovementRange in Range");
            Assert.IsNotNull(modes, "ModeManager");
            Assert.IsNotNull(_motor, "PlayerMotor");
            Assert.IsNotNull(_look, "FirstPersonCamera");
            _main = _look.Camera;
            _camera = BuildCamera();
            _target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            _overview = new RenderTexture(OverviewWidth, OverviewHeight, 24,
                RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            _report.AppendLine("Movement_Range runtime PlayMode capture. Unity "
                + Application.unityVersion + ", offset "
                + MovementRange.RangeOffset
                + ". RenderTexture camera at the player's eyes, viewmodel "
                + "layer and post excluded; the menu and debug panel are "
                + "the exe -movementCapture.");

            // Three doors in and out, one cached range, fog restored.
            for (int i = 0; i < 3; i++)
            {
                _range.Enter();
                yield return Frames(3);
                Assert.IsTrue(_range.IsActive, "active on entry " + i);
                if (i < 2)
                {
                    modes.BackToMenu();
                    yield return Frames(3);
                    Assert.IsFalse(_range.IsActive, "menu leaves, round " + i);
                    Assert.IsTrue(RenderSettings.fog,
                        "range fog restored, round " + i);
                }
            }
            int roots = 0;
            GameObject[] all = UnityEngine.Object.FindObjectsOfType<GameObject>();
            for (int i = 0; i < all.Length; i++)
                if (all[i].name == "Movement_Range"
                        && all[i].transform.parent == null)
                    roots++;
            _report.AppendLine("entries 3, Movement_Range roots " + roots
                + ", lazy build " + _range.BuildMilliseconds + " ms, mode "
                + modes.Mode + ", bot session " + modes.IsBotSession
                + ", armed allowance " + modes.Definition.ArmedBots
                + ", active bots " + modes.Bots.ActiveCount
                + ", dummy pool " + ModeManager.DummyPoolSize);

            yield return new WaitForSecondsRealtime(1.2f);
            MovementStopResult[] results = _range.RunStopTest();
            for (int i = 0; i < results.Length; i++)
                _report.AppendLine(MovementStopProbe.Line(results[i],
                    _motor.Config));

            yield return Overview("movement-overview.png");
            yield return Player("movement-spawn.png",
                MovementRangeLayout.Spawn, 0f, 4f);
            yield return Player("movement-platforms.png",
                new Vector3(-16f, 0.05f, -22.5f), 0f, 2f);
            yield return Player("movement-ramps.png",
                new Vector3(-15f, 0.05f, -11.5f), 0f, 2f);
            yield return Player("movement-gaps.png",
                new Vector3(15.5f, 0.05f, -27.5f), 8f, 3f);
            yield return Player("movement-stairs-ladder.png",
                new Vector3(-14f, 0.05f, 2f), 0f, 2f);
            yield return Player("movement-ladder-roof.png",
                new Vector3(MovementRangeLayout.LadderX,
                    MovementRangeLayout.LadderTopHeight + 0.05f, 13.5f),
                180f, 8f);
            yield return Player("movement-tunnel.png",
                new Vector3(18f, 0.05f, 0.5f), 0f, 3f);
            yield return Player("movement-door.png",
                new Vector3(18f, 0.05f, 15f), 0f, 2f);

            _report.AppendLine("shots: " + _shots);
            File.WriteAllText(Path.Combine(_output,
                "movement-runtime-capture.txt"), _report.ToString());
            Debug.Log("[MovementRange] Runtime capture: " + _shots
                + " shots in " + _output + "\n" + _report);

            Assert.AreEqual(1, roots, "one cached movement range");
            Assert.IsFalse(RenderSettings.fog, "fog off inside the range");
            Assert.AreEqual(TrainingModeId.Range, modes.Mode,
                "a plain range session underneath");
            Assert.IsFalse(modes.IsBotSession);
            Assert.AreEqual(0, modes.Definition.ArmedBots);
            Assert.AreEqual(0, modes.Bots.ActiveCount, "no armed bot fielded");
            Assert.AreEqual(18, ModeManager.DummyPoolSize);
            for (int i = 0; i < results.Length; i++)
            {
                Assert.IsTrue(results[i].Completed, results[i].Mode + " stop");
                Assert.LessOrEqual(Mathf.Abs(results[i].StopSeconds
                        - results[i].ExpectedStopSeconds),
                    2f * MovementStopProbe.Dt + 0.0001f,
                    results[i].Mode + " within two ticks of the table");
            }
        }

        private IEnumerator Overview(string file)
        {
            Vector3 centre = _range.Instance.ToWorld(Vector3.zero);
            _camera.orthographic = true;
            _camera.orthographicSize = MovementRangeLayout.BoundsZ + 3f;
            _camera.targetTexture = _overview;
            _camera.transform.position = new Vector3(centre.x, 80f, centre.z);
            _camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _camera.aspect = (float)OverviewWidth / OverviewHeight;
            _camera.nearClipPlane = 1f;
            _camera.farClipPlane = 140f;
            yield return Shot(file, _overview, OverviewWidth, OverviewHeight);
        }

        private IEnumerator Player(string file, Vector3 local, float yaw,
            float pitch)
        {
            _range.TeleportLocal(local, yaw, pitch);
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
            _report.AppendLine(file + ": player local "
                + _range.Instance.ToLocal(_motor.SimulationPosition)
                + " grounded " + _motor.IsGrounded);
            yield return Shot(file, _target, Width, Height);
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
            GameObject go = new GameObject("Movement Capture Camera");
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
