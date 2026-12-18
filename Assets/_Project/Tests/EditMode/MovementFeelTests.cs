using System;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Spec F validation list (2026-12-17), pure-logic half. Twelve
    /// groups: taps, ground stability, deceleration error, air model,
    /// chained jumps, buffer queue, SOCD, accumulator/interpolation,
    /// look history, wall/corner slide, determinism/replay, and the
    /// 10000-tick allocation count. PhysX, Input System callback timing
    /// and feel are NOT claimed here - they need the laptop (see
    /// Tools/movement-diagnosis-2026-12-17.md).
    /// </summary>
    public sealed class MovementFeelTests
    {
        private const float Dt = 1f / 128f;
        private MovementConfig _config;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<MovementConfig>();
            _config.EnsureDefaults();
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_config);
        }

        private static TimestampedInputEvent Ev(double t, MovementKey k, bool down)
        {
            return new TimestampedInputEvent { Time = t, Key = k, Down = down };
        }

        // 1. Taps of 10/20/50 ms always register at least one tick,
        //    at every press phase; a reverse tap triggers counter-strafe.
        [Test]
        public void TapsRegisterAtLeastOneTick()
        {
            foreach (double ms in new[] { 0.010, 0.020, 0.050 })
            {
                for (int phase = 0; phase < 32; phase++)
                {
                    AxisStateTracker tracker = new AxisStateTracker();
                    double down = phase * (Dt / 32.0);
                    tracker.Apply(Ev(down, MovementKey.Right, true));
                    tracker.Apply(Ev(down + ms, MovementKey.Right, false));
                    int seen = 0;
                    for (int tick = 0; tick < 16; tick++)
                        if (tracker.SampleAxes().x > 0f) seen++;
                    Assert.GreaterOrEqual(seen, 1,
                        ms * 1000 + "ms tap phase " + phase + " lost");
                }
            }
            // Reverse tap while running right: one tick of left input
            // must enter the counter-strafe table.
            AxisStateTracker reverse = new AxisStateTracker();
            reverse.Apply(Ev(0.0, MovementKey.Left, true));
            reverse.Apply(Ev(0.010, MovementKey.Left, false));
            Vector2 axes = reverse.SampleAxes();
            Assert.AreEqual(-1f, axes.x, "reverse tap seen");
            DecelerationTier tier; DecelerationMode mode;
            Vector3 v = MovementLogic.GroundVelocity(
                new Vector3(5.4f, 0f, 0f), new Vector3(axes.x, 0f, 0f),
                5.4f, 5.4f, false, Dt, _config, out tier, out mode);
            Assert.AreEqual(DecelerationMode.CounterStrafe, mode);
            Assert.Less(v.x, 5.4f);
        }

        // 2. Ground stability: alternating probe at a seam never
        //    flickers; a real ledge confirms in 2 ticks.
        [Test]
        public void GroundHysteresisNoFlicker()
        {
            GroundHysteresis h = new GroundHysteresis
            {
                LeaveConfirmTicks = _config.GroundLeaveConfirmTicks
            };
            for (int i = 0; i < 64; i++)
                Assert.IsTrue(h.Observe(i % 2 == 0), "seam tick " + i);
            Assert.IsTrue(h.Observe(true), "hit resets miss run");
            Assert.IsTrue(h.Observe(false), "first miss survives");
            Assert.IsFalse(h.Observe(false), "second miss confirms leave");
            h.Reset();
            Assert.IsTrue(h.Observe(true));
            Assert.AreEqual(0.3f, _config.GroundSnapDistance, 0.0001f,
                "snap stays 0.3 m");
        }

        // 3. Deceleration calibration unchanged, error <= 2 ticks.
        [Test]
        public void DecelerationCalibrationKept()
        {
            Assert.AreEqual(0.055f,
                MovementLogic.StoppingTime(1f, DecelerationMode.CounterStrafe, _config)
                - MovementLogic.StoppingTime(0.61f, DecelerationMode.CounterStrafe, _config),
                2f * Dt);
            float counter = MovementLogic.StoppingTime(
                1f, DecelerationMode.CounterStrafe, _config);
            float release = MovementLogic.StoppingTime(
                1f, DecelerationMode.ReleaseWalk, _config);
            Assert.AreEqual(0.160f, counter, 2f * Dt, "counter-strafe to 0");
            Assert.AreEqual(0.170f, release, 2f * Dt, "release+walk to 0");
            Assert.AreEqual(0.104f, counter
                - MovementLogic.StoppingTime(0.25f, DecelerationMode.CounterStrafe, _config),
                2f * Dt, "counter to .25");
            Assert.AreEqual(0.110f, release
                - MovementLogic.StoppingTime(0.25f, DecelerationMode.ReleaseWalk, _config),
                2f * Dt, "release+walk to .25");
        }

        // Greedy-optimal strafe: wish angle re-optimised each tick.
        // Theoretical ceiling, matching the diagnosis mirror.
        private float OptimalJumpGain(float run, int jumps)
        {
            Vector3 velocity = new Vector3(run, 0f, 0f);
            for (int jump = 0; jump < jumps; jump++)
            {
                for (int tick = 0; tick < 89; tick++) // ~0.7 s air time
                {
                    float baseAngle = Mathf.Atan2(velocity.z, velocity.x);
                    Vector3 best = velocity;
                    float bestSpeed = velocity.magnitude;
                    for (int i = 0; i < 72; i++)
                    {
                        float a = baseAngle + (i / 72f - 0.5f) * Mathf.PI;
                        Vector3 wish = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        Vector3 candidate = MovementLogic.AirVelocity(
                            velocity, wish, run, Dt, _config);
                        if (candidate.magnitude > bestSpeed)
                        {
                            bestSpeed = candidate.magnitude;
                            best = candidate;
                        }
                    }
                    velocity = best;
                }
            }
            return velocity.magnitude - run;
        }

        // 4. Air model calibration targets.
        [Test]
        public void AirGainCalibration()
        {
            float rifleSingle = OptimalJumpGain(5.4f, 1);
            Assert.GreaterOrEqual(rifleSingle, 0.08f, "rifle single " + rifleSingle);
            Assert.LessOrEqual(rifleSingle, 0.22f, "rifle single " + rifleSingle);
            float knifeEight = OptimalJumpGain(6.75f, 8);
            Assert.LessOrEqual(knifeEight, 1.0f, "knife 8 chained " + knifeEight);
            Assert.Greater(knifeEight, 0.3f, "chained jumps do gain some");
        }

        // 5. Hard cap and continuity: air never exceeds run*1.2,
        //    straight wish gains nothing, release changes nothing.
        [Test]
        public void AirHardCapAndContinuity()
        {
            Vector3 v = new Vector3(6.75f * 1.19f, 0f, 0f);
            for (int tick = 0; tick < 200; tick++)
            {
                v = MovementLogic.AirVelocity(v, Vector3.forward, 6.75f, Dt, _config);
                Assert.LessOrEqual(v.magnitude, 6.75f * 1.2f + 0.0001f);
            }
            Vector3 straight = MovementLogic.AirVelocity(
                new Vector3(5.4f, 0f, 0f), Vector3.right, 5.4f, Dt, _config);
            Assert.AreEqual(5.4f, straight.x, 0.0001f);
            Vector3 released = MovementLogic.AirVelocity(
                new Vector3(6.0f, 0f, 1.0f), Vector3.zero, 5.4f, Dt, _config);
            Assert.AreEqual(6.0f, released.x, 0f, "release bit-for-bit");
        }

        // 6. Jump buffer queue: presses never merge; 0.10 s window;
        //    wheel notches are separate presses.
        [Test]
        public void JumpBufferQueueNeverMerges()
        {
            Assert.AreEqual(0.10f, _config.JumpBufferSeconds, 0.0001f);
            JumpBufferQueue queue = new JumpBufferQueue(16);
            queue.Push(1.000, _config.JumpBufferSeconds);
            queue.Push(1.010, _config.JumpBufferSeconds);
            queue.Push(1.020, _config.JumpBufferSeconds); // 3 wheel notches
            Assert.AreEqual(3, queue.Count);
            Assert.IsTrue(queue.TryConsume(1.050));
            Assert.IsTrue(queue.TryConsume(1.060));
            Assert.IsTrue(queue.TryConsume(1.070));
            Assert.IsFalse(queue.TryConsume(1.080));
            queue.Push(2.000, _config.JumpBufferSeconds);
            Assert.IsFalse(queue.HasLive(2.101), "expired after 0.10 s");
            Assert.IsFalse(_config.HoldToAutoHop, "auto-hop default off");
            Assert.GreaterOrEqual(_config.BhopGraceTicks, 1);
            Assert.LessOrEqual(_config.BhopGraceTicks, 2);
        }

        // 7. SOCD: Neutral default, LastInputWins optional, release
        //    resumes the still-held key.
        [Test]
        public void SocdModes()
        {
            Assert.AreEqual(SocdMode.Neutral, _config.Socd);
            AxisStateTracker neutral = new AxisStateTracker();
            neutral.Apply(Ev(0.0, MovementKey.Left, true));
            neutral.Apply(Ev(0.1, MovementKey.Right, true));
            Assert.AreEqual(0f, neutral.SampleAxes().x, "neutral");
            neutral.Apply(Ev(0.2, MovementKey.Right, false));
            Assert.AreEqual(-1f, neutral.SampleAxes().x, "left resumes");

            AxisStateTracker last = new AxisStateTracker
            {
                Socd = SocdMode.LastInputWins
            };
            last.Apply(Ev(0.0, MovementKey.Left, true));
            last.Apply(Ev(0.1, MovementKey.Right, true));
            Assert.AreEqual(1f, last.SampleAxes().x, "last wins");
            last.Apply(Ev(0.2, MovementKey.Right, false));
            Assert.AreEqual(-1f, last.SampleAxes().x, "left resumes");
        }

        // 8. Accumulator: 128 Hz, max 4 ticks/frame, drops counted,
        //    alpha never extrapolates.
        [Test]
        public void AccumulatorMaxFourAndAlphaClamped()
        {
            TickAccumulator acc = TickAccumulator.At128Hz(4);
            Assert.AreEqual(2, acc.Advance(2.5 / 128.0));
            Assert.AreEqual(0.5f, acc.Alpha, 0.01f);
            Assert.AreEqual(4, acc.Advance(1.0), "hitch capped at 4");
            Assert.Greater(acc.DroppedTicks, 100);
            Assert.GreaterOrEqual(acc.Alpha, 0f);
            Assert.LessOrEqual(acc.Alpha, 1f);
            TickAccumulator steady = TickAccumulator.At128Hz(4);
            int total = 0;
            for (int frame = 0; frame < 240; frame++)
                total += steady.Advance(1.0 / 240.0);
            Assert.AreEqual(128, total, "240 fps for 1 s = 128 ticks");
        }

        // 9. Look history: tick-time yaw, short way across +-180.
        [Test]
        public void LookHistoryTickTimeYaw()
        {
            LookHistory history = new LookHistory(64);
            history.Push(0.00, 170f, 0f);
            history.Push(0.05, -170f, 10f);
            history.Push(0.10, -160f, 20f);
            float yaw, pitch;
            history.SampleAt(0.025, out yaw, out pitch);
            Assert.AreEqual(180f, Mathf.Abs(yaw), 1f, "crosses 180, not 0");
            Assert.AreEqual(5f, pitch, 0.1f);
            history.SampleAt(0.10, out yaw, out pitch);
            Assert.AreEqual(-160f, yaw, 0.1f);
            history.SampleAt(9.0, out yaw, out pitch);
            Assert.AreEqual(-160f, yaw, 0.1f, "past end clamps, no extrapolate");
        }

        // 10. Wall/corner slide: only normal component removed.
        [Test]
        public void WallAndCornerSlide()
        {
            Vector3 slid = MovementLogic.SlideVelocity(
                new Vector3(-3f, 0f, 4f), Vector3.right);
            Assert.AreEqual(0f, slid.x, 0.0001f, "into-wall removed");
            Assert.AreEqual(4f, slid.z, 0.0001f, "tangential kept exactly");
            Vector3 corner = MovementLogic.CornerSlideVelocity(
                new Vector3(-3f, 2f, -4f), Vector3.right, Vector3.forward);
            Assert.AreEqual(0f, corner.x, 0.0001f);
            Assert.AreEqual(0f, corner.z, 0.0001f);
            Assert.AreEqual(2f, corner.y, 0.0001f, "slides up the corner line");
            Assert.AreEqual(0.02f, _config.SkinWidth, 0.0001f);
            Assert.LessOrEqual(_config.PenetrationRecoveryIterations, 4);
            Assert.LessOrEqual(_config.MaxSlideIterations, 4);
        }

        // 11. Determinism + scripted replay + anomaly detector.
        [Test]
        public void ReplayDeterministicAndAnomaliesCounted()
        {
            MovementInputSnapshot[] script = new MovementInputSnapshot[512];
            for (int i = 0; i < script.Length; i++)
            {
                script[i] = new MovementInputSnapshot
                {
                    MoveAxis = new Vector2(i % 128 < 64 ? 1f : -1f, 1f),
                    JumpPressed = i % 90 == 0,
                    Walk = i % 256 < 32
                };
            }
            Vector3 endA, endB;
            int hashA = ScriptedReplay.RunHash(script, script.Length,
                Vector3.zero, 5.4f, _config, out endA);
            int hashB = ScriptedReplay.RunHash(script, script.Length,
                Vector3.zero, 5.4f, _config, out endB);
            Assert.AreEqual(hashA, hashB, "same script, same trajectory");
            Assert.AreEqual(endA, endB);

            InputRecorder recorder = new InputRecorder(256) { Enabled = true };
            for (int i = 0; i < 32; i++)
                recorder.Record(new MovementTickRecord
                {
                    Tick = i,
                    Grounded = i % 2 == 0, // flicker
                    HorizontalVelocity = new Vector3(5f, 0f, 0f),
                    Alpha = 0.5f
                });
            MovementAnomalies anomalies =
                MovementAnomalyDetector.Analyze(recorder, 5.4f * 1.2f);
            Assert.Greater(anomalies.GroundedFlicker, 0);
            Assert.AreEqual(0, anomalies.SpeedOverHardCap);
            Assert.AreEqual(0, anomalies.AlphaOutOfRange);
        }

        // 12. 10000 pure-logic ticks, zero managed allocation.
        [Test]
        public void TenThousandTicksZeroAllocation()
        {
            AxisStateTracker tracker = new AxisStateTracker();
            JumpBufferQueue queue = new JumpBufferQueue(16);
            TickAccumulator acc = TickAccumulator.At128Hz(4);
            LookHistory history = new LookHistory(64);
            GroundHysteresis hysteresis = new GroundHysteresis
            {
                LeaveConfirmTicks = 2
            };
            Vector3 velocity = new Vector3(5.4f, 0f, 0f);
            float sink = 0f;
            for (int tick = 0; tick < 1000; tick++) // warm up
                sink += FeelTick(ref tracker, ref queue, ref acc,
                    ref history, ref hysteresis, ref velocity, tick);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < 10000; tick++)
                sink += FeelTick(ref tracker, ref queue, ref acc,
                    ref history, ref hysteresis, ref velocity, tick);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Debug.Log("Feel logic 10000 ticks: " + allocated +
                " managed bytes (logic only, no Physics; sink " + sink + ")");
            Assert.AreEqual(0L, allocated);
        }

        private float FeelTick(ref AxisStateTracker tracker,
            ref JumpBufferQueue queue, ref TickAccumulator acc,
            ref LookHistory history, ref GroundHysteresis hysteresis,
            ref Vector3 velocity, int tick)
        {
            if (tick % 64 == 0)
            {
                tracker.Apply(Ev(tick * Dt, MovementKey.Right, true));
                queue.Push(tick * Dt, _config.JumpBufferSeconds);
            }
            if (tick % 64 == 32)
                tracker.Apply(Ev(tick * Dt, MovementKey.Right, false));
            Vector2 axes = tracker.SampleAxes();
            queue.TryConsume(tick * Dt);
            acc.Advance(Dt);
            history.Push(tick * Dt, tick % 360, 0f);
            float yaw, pitch;
            history.SampleAt(tick * Dt, out yaw, out pitch);
            hysteresis.Observe(tick % 3 != 0);
            Vector3 wish = new Vector3(axes.x, 0f, axes.y);
            DecelerationTier tier; DecelerationMode mode;
            velocity = MovementLogic.GroundVelocity(velocity, wish,
                5.4f, 5.4f, false, Dt, _config, out tier, out mode);
            velocity = MovementLogic.AirVelocity(velocity, wish,
                5.4f, Dt, _config);
            return velocity.x + yaw * 0.001f + acc.Alpha;
        }
    }
}
