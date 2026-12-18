using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using FpsTraining.Maps;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>One measured stop: tick-sampled times to the two band
    /// edges and to zero, the analytic table beside them, and how far
    /// the capsule travelled while stopping.</summary>
    public struct MovementStopResult
    {
        public DecelerationMode Mode;
        public float RunSpeed;
        public float StartRatio;
        public int AccelerationTicks;
        public int HighTicks;
        public int LowTicks;
        public int StopTicks;
        public float ExpectedHighSeconds;
        public float ExpectedLowSeconds;
        public float ExpectedStopSeconds;
        public float DistanceMetres;
        public bool Completed;

        public float HighSeconds { get { return HighTicks * MovementStopProbe.Dt; } }
        public float LowSeconds { get { return LowTicks * MovementStopProbe.Dt; } }
        public float StopSeconds { get { return StopTicks * MovementStopProbe.Dt; } }
    }

    /// <summary>
    /// The one-click stop test, and the same code the PlayMode tests
    /// assert on. Not a table printout: a fresh, unregistered
    /// KinematicMotor settles on the real lane, accelerates north under
    /// a real wish until it is at the weapon's full run, and is then
    /// ticked at 128 Hz through PhysX with counter-strafe, release, or
    /// release-plus-walk input. Times are the first tick whose signed
    /// speed ratio is at or under 0.61 / 0.25 / 0 - signed, because a
    /// counter-strafe crosses zero inside a tick and spends the rest
    /// of it accelerating back, so an unsigned speed never samples
    /// zero at all. Tick-sampled is stated plainly: the analytic
    /// MovementLogic.StoppingTime rides beside every number, and the
    /// pass bar is the spec's two ticks.
    ///
    /// The profile is the current weapon's run speed with no ADS and
    /// no tagging, so the ratio table is what is measured, not the
    /// stance the player happened to press F8 in. The probe motor is
    /// never registered with MovementWorld and the player is on Ignore
    /// Raycast, so running it cannot shove anybody.
    /// </summary>
    public static class MovementStopProbe
    {
        public const float Dt = 1f / 128f;

        public static MovementStopResult[] RunAll(MovementConfig config,
            Vector3 laneStartWorld, float runSpeed)
        {
            return new[]
            {
                Run(config, laneStartWorld, runSpeed, DecelerationMode.CounterStrafe),
                Run(config, laneStartWorld, runSpeed, DecelerationMode.Release),
                Run(config, laneStartWorld, runSpeed, DecelerationMode.ReleaseWalk)
            };
        }

        public static MovementStopResult Run(MovementConfig config,
            Vector3 laneStartWorld, float runSpeed, DecelerationMode mode)
        {
            MovementStopResult result = new MovementStopResult
            {
                Mode = mode,
                RunSpeed = runSpeed,
                HighTicks = -1,
                LowTicks = -1,
                StopTicks = -1
            };
            if (config == null || runSpeed <= 0f)
                return result;

            KinematicMotor motor = new KinematicMotor(config,
                9000 + (int)mode, null);
            motor.SetWeaponProfile(WeaponMovementProfile.Run(runSpeed));
            motor.Teleport(laneStartWorld);
            for (int i = 0; i < 16; i++)
                motor.Tick(Dt, new MovementInputSnapshot());
            if (!motor.IsGrounded)
                return result;

            MovementInputSnapshot north = new MovementInputSnapshot
            {
                WishDirection = Vector3.forward,
                FacingYawDegrees = 0f
            };
            int acceleration = 0;
            while (motor.SpeedRatio < 0.9999f && acceleration < 256)
            {
                motor.Tick(Dt, north);
                acceleration++;
            }
            result.AccelerationTicks = acceleration;
            result.StartRatio = motor.SpeedRatio;
            if (result.StartRatio < 0.9999f || !motor.IsGrounded)
                return result;

            float stop = MovementLogic.StoppingTime(result.StartRatio, mode, config);
            result.ExpectedStopSeconds = stop;
            result.ExpectedHighSeconds = stop - MovementLogic.StoppingTime(
                config.DecelerationBandHighRatio, mode, config);
            result.ExpectedLowSeconds = stop - MovementLogic.StoppingTime(
                config.DecelerationBandLowRatio, mode, config);

            MovementInputSnapshot input = new MovementInputSnapshot();
            if (mode == DecelerationMode.CounterStrafe)
                input.WishDirection = Vector3.back;
            else if (mode == DecelerationMode.ReleaseWalk)
                input.Walk = true;

            Vector3 start = motor.SimulationPosition;
            for (int tick = 1; tick <= 256; tick++)
            {
                motor.Tick(Dt, input);
                float signed = Vector3.Dot(motor.HorizontalVelocity,
                    Vector3.forward) / runSpeed;
                if (result.HighTicks < 0
                        && signed <= config.DecelerationBandHighRatio)
                    result.HighTicks = tick;
                if (result.LowTicks < 0
                        && signed <= config.DecelerationBandLowRatio)
                    result.LowTicks = tick;
                if (signed <= 0f)
                {
                    result.StopTicks = tick;
                    break;
                }
            }
            result.DistanceMetres = motor.SimulationPosition.z - start.z;
            result.Completed = result.HighTicks > 0 && result.LowTicks > 0
                && result.StopTicks > 0;
            return result;
        }

        public static string ModeName(DecelerationMode mode)
        {
            switch (mode)
            {
                case DecelerationMode.CounterStrafe: return "急停";
                case DecelerationMode.ReleaseWalk: return "松键+静步";
                default: return "松键";
            }
        }

        public static string Line(MovementStopResult result, MovementConfig config)
        {
            if (!result.Completed)
                return ModeName(result.Mode) + "：未完成（起点 r="
                    + result.StartRatio.ToString("0.000", CultureInfo.InvariantCulture)
                    + "，看日志）";
            return string.Format(CultureInfo.InvariantCulture,
                "{0}  r{1:0.00} {2:0.000}s({3}t) · r{4:0.00} {5:0.000}s({6}t) · " +
                "停 {7:0.000}s({8}t) · {9:0.00} m\n" +
                "      表 {10:0.000} / {11:0.000} / {12:0.000}s",
                ModeName(result.Mode),
                config.DecelerationBandHighRatio, result.HighSeconds,
                result.HighTicks,
                config.DecelerationBandLowRatio, result.LowSeconds,
                result.LowTicks,
                result.StopSeconds, result.StopTicks, result.DistanceMetres,
                result.ExpectedHighSeconds, result.ExpectedLowSeconds,
                result.ExpectedStopSeconds);
        }
    }


    /// <summary>
    /// The real-screen capture, on DockyardProbes' terms:
    ///
    ///   FpsTrainingStage4.exe -movementCapture
    ///     [-movementCaptureOutput &lt;dir&gt;]
    ///
    /// The menu first (the button is evidence, not last round's
    /// picture), then the spawn with the debug panel and a real F8 stop
    /// test on it, then every station with the panel off. A player
    /// build only: ScreenCapture and WaitForEndOfFrame are real places
    /// here and never in batchmode, which is what the PlayMode
    /// RenderTexture capture is for. The player's resolution and window
    /// mode are untouched.
    /// </summary>
    public sealed class MovementRangeProbes : MonoBehaviour
    {
        private MovementRange _range;
        private string _sandbox;

        public static bool CaptureRequested { get { return HasFlag("-movementCapture"); } }

        private static bool HasFlag(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (args[i] == flag)
                    return true;
            return false;
        }

        public void Begin(MovementRange range)
        {
            if (!Stage5.ProbeArgs5.TryGate("MovementProbe", out _sandbox))
            { Application.Quit(Stage5.ProbeArgs5.ExitRefused); return; }
            _range = range;
            StartCoroutine(Capture());
        }

        private IEnumerator Capture()
        {
            string output = DockyardProbes.CommandLineValue(
                "-movementCaptureOutput");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(_sandbox,
                    "MovementCapture");
            Directory.CreateDirectory(output);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot(Path.Combine(output, "movement-main-menu.png"));

            _range.Enter();
            // Past the countdown, settled at the spawn, then the real
            // one-click test so the panel picture carries numbers.
            yield return new WaitForSecondsRealtime(1.4f);
            MovementStopResult[] results = _range.RunStopTest();
            StringBuilder report = new StringBuilder();
            report.AppendLine("Movement_Range exe capture. Offset "
                + MovementRange.RangeOffset + ", lazy build "
                + _range.BuildMilliseconds + " ms.");
            PlayerMotor motor = FindObjectOfType<PlayerMotor>();
            for (int i = 0; i < results.Length; i++)
                report.AppendLine(MovementStopProbe.Line(results[i],
                    motor.Config));
            File.WriteAllText(Path.Combine(output, "movement-stop-test.txt"),
                report.ToString());
            yield return new WaitForSecondsRealtime(0.25f);
            yield return Shot(Path.Combine(output, "movement-spawn-panel.png"));

            _range.SetPanelVisible(false);
            yield return Station(output, "movement-platforms.png",
                new Vector3(-16f, 0.05f, -22.5f), 0f, 2f);
            yield return Station(output, "movement-ramps.png",
                new Vector3(-15f, 0.05f, -11.5f), 0f, 2f);
            yield return Station(output, "movement-gaps.png",
                new Vector3(15.5f, 0.05f, -27.5f), 8f, 3f);
            yield return Station(output, "movement-stairs-ladder.png",
                new Vector3(-14f, 0.05f, 2f), 0f, 2f);
            yield return Station(output, "movement-tunnel.png",
                new Vector3(18f, 0.05f, 0.5f), 0f, 3f);
            yield return Station(output, "movement-door.png",
                new Vector3(18f, 0.05f, 15f), 0f, 2f);
            yield return Station(output, "movement-lane.png",
                MovementRangeLayout.Spawn, 0f, 4f);

            Debug.Log("[MovementCapture] Shots and stop test in " + output);
            Application.Quit();
        }

        private IEnumerator Station(string output, string file, Vector3 local,
            float yaw, float pitch)
        {
            _range.TeleportLocal(local, yaw, pitch);
            // Gravity and the capsule get their say before the picture.
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot(Path.Combine(output, file));
        }

        private static IEnumerator Shot(string path)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            yield return null;
            yield return null;
            Debug.Log("[MovementCapture] " + path + " exists=" + File.Exists(path));
        }
    }
}
