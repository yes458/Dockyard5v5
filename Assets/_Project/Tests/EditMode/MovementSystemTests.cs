using System;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The pure half of the shared movement motor (2026-12-16): banded
    /// deceleration against the specified table, r and the error
    /// coefficient, acceleration, air control, tagging, jump derivation,
    /// interpolation sampling at 144 / 240 Hz, determinism and the
    /// ten-thousand-tick allocation count for LOGIC ONLY. Physics
    /// (casts, steps, slopes, ladders, actors) is PlayMode's
    /// MovementRuntimeTests; nothing here claims a PhysX result.
    /// </summary>
    public sealed class MovementSystemTests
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

        // Ticks until the speed ratio first reaches a threshold, driving
        // the real GroundVelocity. Counter-strafe holds the opposite
        // direction; the stop is the tick the original component is gone.
        private int TicksToRatio(DecelerationMode mode, float threshold)
        {
            float run = 5.4f;
            Vector3 velocity = new Vector3(run, 0f, 0f);
            for (int tick = 1; tick <= 128; tick++)
            {
                DecelerationTier tier;
                DecelerationMode used;
                if (mode == DecelerationMode.CounterStrafe)
                {
                    velocity = MovementLogic.GroundVelocity(velocity, Vector3.left,
                        run, run, false, Dt, _config, out tier, out used);
                    if (threshold <= 0f ? velocity.x <= 0f : velocity.x / run <= threshold)
                        return tick;
                }
                else
                {
                    velocity = MovementLogic.GroundVelocity(velocity, Vector3.zero,
                        0f, run, mode == DecelerationMode.ReleaseWalk, Dt, _config,
                        out tier, out used);
                    if (velocity.magnitude / run <= threshold)
                        return tick;
                }
            }
            return -1;
        }

        private static void WithinTwoTicks(int ticks, float tableSeconds, string what)
        {
            Assert.Greater(ticks, 0, what + " never arrived");
            Assert.LessOrEqual(Mathf.Abs(ticks * Dt - tableSeconds), 2f * Dt + 0.0001f,
                what + ": " + ticks + " ticks = " + (ticks * Dt) + " s, table " + tableSeconds);
        }

        [Test]
        public void CounterStrafeTableWithinTwoTicks()
        {
            WithinTwoTicks(TicksToRatio(DecelerationMode.CounterStrafe, 0.61f), 0.055f, "counter .61");
            WithinTwoTicks(TicksToRatio(DecelerationMode.CounterStrafe, 0.25f), 0.104f, "counter .25");
            WithinTwoTicks(TicksToRatio(DecelerationMode.CounterStrafe, 0f), 0.160f, "counter 0");
        }

        [Test]
        public void ReleaseWalkTableWithinTwoTicks()
        {
            WithinTwoTicks(TicksToRatio(DecelerationMode.ReleaseWalk, 0.61f), 0.065f, "release+walk .61");
            WithinTwoTicks(TicksToRatio(DecelerationMode.ReleaseWalk, 0.25f), 0.110f, "release+walk .25");
            WithinTwoTicks(TicksToRatio(DecelerationMode.ReleaseWalk, 0f), 0.170f, "release+walk 0");
        }

        [Test]
        public void ReleaseOnlyDefaultsToReleaseWalkAndCounterStopsFirst()
        {
            Assert.AreEqual(TicksToRatio(DecelerationMode.ReleaseWalk, 0f),
                TicksToRatio(DecelerationMode.Release, 0f));
            Assert.LessOrEqual(TicksToRatio(DecelerationMode.CounterStrafe, 0f),
                TicksToRatio(DecelerationMode.ReleaseWalk, 0f),
                "counter-strafe must stop no later than release+walk");
        }

        [Test]
        public void OneLongTickCrossesBothBandsAnalytically()
        {
            float remaining;
            float ratio = MovementLogic.DecelerateRatio(1f, 0f,
                DecelerationMode.CounterStrafe, 0.104f, _config, out remaining);
            Assert.AreEqual(0.25f, ratio, 0.01f, "0.104 s in one step lands on .25");
            ratio = MovementLogic.DecelerateRatio(1f, 0f,
                DecelerationMode.CounterStrafe, 1f, _config, out remaining);
            Assert.AreEqual(0f, ratio);
            Assert.AreEqual(1f - MovementLogic.StoppingTime(1f,
                DecelerationMode.CounterStrafe, _config), remaining, 0.0005f,
                "leftover time is exact, so a counter-strafe re-accelerates in-tick");
        }

        [Test]
        public void ErrorCoefficientAnchors()
        {
            Assert.AreEqual(0f, MovementLogic.ErrorCoefficient(0.25f, _config), 0.0001f);
            Assert.AreEqual(0f, MovementLogic.ErrorCoefficient(0.1f, _config), 0.0001f);
            Assert.AreEqual(0.48f, MovementLogic.ErrorCoefficient(0.61f, _config), 0.001f);
            Assert.AreEqual(1f, MovementLogic.ErrorCoefficient(1f, _config), 0.0001f);
            // Stance caps are not accurate speeds, by spec: walk r=.6, crouch r=.5.
            Assert.AreEqual(0.4667f, MovementLogic.ErrorCoefficient(0.6f, _config), 0.001f);
            Assert.AreEqual(0.3333f, MovementLogic.ErrorCoefficient(0.5f, _config), 0.001f);
            Assert.AreEqual(0.6533f, MovementLogic.ErrorCoefficient(0.74f, _config), 0.001f,
                "rifle ADS full speed");
        }

        [Test]
        public void RatioDenominatorIsAlwaysBaseRunSpeed()
        {
            // 3.24 m/s is rifle walk cap, but r is .6, never 1.
            Assert.AreEqual(0.6f, MovementLogic.SpeedRatio(3.24f, 5.4f), 0.0001f);
            WeaponMovementProfile rifle = WeaponMovementProfile.Run(5.4f);
            Assert.AreEqual(3.24f, MovementLogic.StanceSpeed(rifle, _config, false, true), 0.0001f);
            Assert.AreEqual(2.70f, MovementLogic.StanceSpeed(rifle, _config, true, false), 0.0001f);
            Assert.AreEqual(4.05f, MovementLogic.StanceSpeed(
                WeaponMovementProfile.Run(6.75f), _config, false, true), 0.0001f, "knife walk");
            Assert.AreEqual(3.438f, MovementLogic.StanceSpeed(
                WeaponMovementProfile.Run(5.73f), _config, false, true), 0.0001f, "pistol walk");
            Assert.AreEqual(2.565f, MovementLogic.StanceSpeed(
                WeaponMovementProfile.Run(5.13f), _config, true, false), 0.0001f, "Operator crouch");
        }

        [Test]
        public void WeaponOverridesAndAdsArePerWeapon()
        {
            WeaponMovementProfile profile = new WeaponMovementProfile
            {
                RunSpeed = 5.13f,
                WalkSpeedOverride = 2.9f,
                AdsSpeedMultiplier = 0.76f,
                AdsSlowEnabled = true,
                AimAmount = 1f
            };
            Assert.AreEqual(2.9f, MovementLogic.StanceSpeed(profile, _config, false, true),
                0.0001f, "explicit override wins");
            Assert.AreEqual(0.76f, profile.EffectiveAdsMultiplier, 0.0001f,
                "Operator keeps .76, never the rifle .74");
            profile.AdsSlowEnabled = false;
            Assert.AreEqual(1f, profile.EffectiveAdsMultiplier, "ADS slow switched off");
            profile.AdsSlowEnabled = true;
            profile.AimAmount = 0f;
            Assert.AreEqual(1f, profile.EffectiveAdsMultiplier, "not aiming (sidearms live here)");
        }

        [Test]
        public void AccelerationReachesFullInAboutPoint15()
        {
            Vector3 velocity = Vector3.zero;
            for (int tick = 1; tick <= 15; tick++)
            {
                DecelerationTier tier; DecelerationMode mode;
                velocity = MovementLogic.GroundVelocity(velocity, Vector3.forward,
                    5.4f, 5.4f, false, Dt, _config, out tier, out mode);
            }
            Assert.Less(velocity.magnitude, 5.4f, "not full at 15 ticks");
            for (int tick = 16; tick <= 20; tick++)
            {
                DecelerationTier tier; DecelerationMode mode;
                velocity = MovementLogic.GroundVelocity(velocity, Vector3.forward,
                    5.4f, 5.4f, false, Dt, _config, out tier, out mode);
            }
            Assert.AreEqual(5.4f, velocity.magnitude, 0.0001f,
                "full by 20 ticks (.156 s; .15 s is 19.2 ticks)");
        }

        [Test]
        public void DiagonalAndRightAngleTurnsNeverGainSpeed()
        {
            Vector3[] wishes =
            {
                new Vector3(0f, 0f, 1f),                       // 90 degrees
                new Vector3(-0.7071f, 0f, 0.7071f),            // 135 degrees
                new Vector3(-0.7071f, 0f, -0.7071f)            // diagonal counter
            };
            for (int w = 0; w < wishes.Length; w++)
            {
                Vector3 velocity = new Vector3(5.4f, 0f, 0f);
                for (int tick = 0; tick < 256; tick++)
                {
                    DecelerationTier tier; DecelerationMode mode;
                    velocity = MovementLogic.GroundVelocity(velocity, wishes[w].normalized,
                        5.4f, 5.4f, false, Dt, _config, out tier, out mode);
                    Assert.LessOrEqual(velocity.magnitude, 5.4f + 0.0001f,
                        "turn " + w + " tick " + tick);
                }
                Assert.AreEqual(5.4f, velocity.magnitude, 0.001f, "settles at full, turn " + w);
                Assert.Greater(Vector3.Dot(velocity.normalized, wishes[w].normalized), 0.999f);
            }
        }

        [Test]
        public void AirControlCannotBrakeAndReleaseChangesNothing()
        {
            Vector3 velocity = new Vector3(5.4f, 0f, 0f);
            for (int tick = 0; tick < 90; tick++) // about one jump
                velocity = MovementLogic.AirVelocity(velocity, Vector3.zero, 5.4f, Dt, _config);
            Assert.AreEqual(5.4f, velocity.x, 0f, "no input: bit-for-bit unchanged");

            velocity = new Vector3(5.4f, 0f, 0f);
            for (int tick = 0; tick < 90; tick++)
                velocity = MovementLogic.AirVelocity(velocity, Vector3.left, 5.4f, Dt, _config);
            Assert.Greater(velocity.x, 0.5f, "a whole jump of opposite input cannot stop");

            // Source model (spec F): perpendicular wish gains a little
            // (dot capped at AirWishSpeedCap), never past the hard cap.
            velocity = new Vector3(5.4f, 0f, 0f);
            for (int tick = 0; tick < 90; tick++)
            {
                velocity = MovementLogic.AirVelocity(velocity, Vector3.forward, 5.4f, Dt, _config);
                Assert.LessOrEqual(velocity.magnitude, 5.4f * 1.2f + 0.0001f,
                    "hard cap run*1.2");
            }
            Assert.Less(velocity.magnitude - 5.4f, 0.1f,
                "fixed perpendicular wish: small gain only");
            // Straight wish at run speed gains exactly nothing.
            velocity = new Vector3(5.4f, 0f, 0f);
            for (int tick = 0; tick < 90; tick++)
                velocity = MovementLogic.AirVelocity(velocity, Vector3.right, 5.4f, Dt, _config);
            Assert.AreEqual(5.4f, velocity.magnitude, 0.0001f, "straight: no gain");
        }

        [Test]
        public void JumpGravityIsDerived()
        {
            Assert.AreEqual(16.3265f, MovementLogic.Gravity(_config), 0.001f, "8h/t^2");
            Assert.AreEqual(5.7143f, MovementLogic.JumpSpeed(_config), 0.001f, "4h/t");
        }

        [Test]
        public void TaggingOnsetHeaviestRefreshAndExpiry()
        {
            TaggingState tagging = new TaggingState();
            tagging.Clear();
            Vector3 velocity = new Vector3(5.4f, 0f, 0f);
            tagging.Apply(_config, true);   // through wall: 75% remains
            tagging.Apply(_config, false);  // standard is heavier: 30%
            for (int tick = 0; tick < 6; tick++)
                tagging.Tick(Dt, _config, ref velocity);
            Assert.AreEqual(5.4f, velocity.x, 0.0001f, "not yet: .05 s onset");
            tagging.Tick(Dt, _config, ref velocity);
            Assert.AreEqual(0.30f, tagging.Multiplier, 0.0001f, "heaviest, never multiplied");
            Assert.AreEqual(5.4f * 0.30f, velocity.x, 0.001f, "velocity scaled once");
            for (int tick = 0; tick < 60; tick++)
                tagging.Tick(Dt, _config, ref velocity);
            Assert.AreEqual(1f, tagging.Multiplier, 0.0001f, ".4 s and the cap lifts");

            _config.TaggingEnabled = false;
            tagging.Apply(_config, false);
            for (int tick = 0; tick < 20; tick++)
                tagging.Tick(Dt, _config, ref velocity);
            Assert.AreEqual(1f, tagging.Multiplier, "master switch");
        }

        private void TickTagging(ref TaggingState tagging, ref Vector3 velocity, int ticks)
        {
            for (int tick = 0; tick < ticks; tick++)
                tagging.Tick(Dt, _config, ref velocity);
        }

        [Test]
        public void TaggingChannelsDoNotDelayRenewOrHastenEachOther()
        {
            // 2026-12-16 code review, tick counts pinned by the cloud
            // mirror (Tools/movement_code_review_fixes_check.py): onset
            // .05 s is tick 7, onset+duration .45 s ends after tick 57.
            // A second hit inside the onset window must not postpone the
            // first (the single pending slot reset the delay: onset tick 10).
            TaggingState tagging = new TaggingState();
            tagging.Clear();
            Vector3 velocity = new Vector3(5.4f, 0f, 0f);
            tagging.Apply(_config, false);
            TickTagging(ref tagging, ref velocity, 3);
            tagging.Apply(_config, false);
            TickTagging(ref tagging, ref velocity, 3);
            Assert.AreEqual(1f, tagging.Multiplier, 0.0001f, "tick 6: onset not yet");
            TickTagging(ref tagging, ref velocity, 1);
            Assert.AreEqual(0.30f, tagging.Multiplier, 0.0001f,
                "tick 7: earliest onset stands");
            Assert.AreEqual(5.4f * 0.30f, velocity.x, 0.001f, "scaled once");

            // A weak through-wall hit must not renew the strong slow.
            tagging.Clear();
            velocity = new Vector3(5.4f, 0f, 0f);
            tagging.Apply(_config, false);
            TickTagging(ref tagging, ref velocity, 47);
            tagging.Apply(_config, true);
            TickTagging(ref tagging, ref velocity, 10);
            Assert.AreEqual(0.30f, tagging.Multiplier, 0.0001f, "tick 57: still strong");
            TickTagging(ref tagging, ref velocity, 3);
            Assert.AreEqual(0.75f, tagging.Multiplier, 0.0001f,
                "tick 60: strong expired on time, only the weak channel remains");
            TickTagging(ref tagging, ref velocity, 60);
            Assert.AreEqual(1f, tagging.Multiplier, 0.0001f, "tick 120: all expired");

            // A same-channel re-hit genuinely refreshes that channel.
            tagging.Clear();
            tagging.Apply(_config, false);
            TickTagging(ref tagging, ref velocity, 47);
            tagging.Apply(_config, false);
            TickTagging(ref tagging, ref velocity, 13);
            Assert.AreEqual(0.30f, tagging.Multiplier, 0.0001f,
                "tick 60: standard re-hit refreshed the standard channel");
            TickTagging(ref tagging, ref velocity, 60);
            Assert.AreEqual(1f, tagging.Multiplier, 0.0001f);

            // A strong hit after a weak one keeps its own onset instead of
            // riding the weak one's clock.
            tagging.Clear();
            velocity = new Vector3(5.4f, 0f, 0f);
            tagging.Apply(_config, true);
            TickTagging(ref tagging, ref velocity, 6);
            tagging.Apply(_config, false);
            TickTagging(ref tagging, ref velocity, 1);
            Assert.AreEqual(0.75f, tagging.Multiplier, 0.0001f, "tick 7: weak only");
            Assert.AreEqual(5.4f * 0.75f, velocity.x, 0.001f);
            TickTagging(ref tagging, ref velocity, 5);
            Assert.AreEqual(0.75f, tagging.Multiplier, 0.0001f, "tick 12: still weak");
            TickTagging(ref tagging, ref velocity, 1);
            Assert.AreEqual(0.30f, tagging.Multiplier, 0.0001f,
                "tick 13: strong on its own clock");
            Assert.AreEqual(5.4f * 0.30f, velocity.x, 0.001f,
                "scaled by the effective step, never multiplied");
        }

        [Test]
        public void TaggedAirCapCannotBeStrafedOff()
        {
            // The motor passes run * tagging as the air cap. Onset already
            // scaled the velocity; a whole jump of forward or strafe input
            // must not add it back.
            float cap = 5.4f * 0.30f;
            Vector3 velocity = new Vector3(cap, 0f, 0f);
            for (int tick = 0; tick < 90; tick++)
            {
                velocity = MovementLogic.AirVelocity(velocity, Vector3.right,
                    5.4f, cap, Dt, _config);
                Assert.LessOrEqual(velocity.magnitude, cap + 0.0001f, "tick " + tick);
            }
            velocity = new Vector3(cap, 0f, 0f);
            for (int tick = 0; tick < 90; tick++)
            {
                velocity = MovementLogic.AirVelocity(velocity, Vector3.forward,
                    5.4f, cap, Dt, _config);
                Assert.LessOrEqual(velocity.magnitude, cap + 0.0001f, "strafe tick " + tick);
            }
            // No input is still bit-for-bit, even above the cap: tagging
            // scales once on onset, the air never brakes a released stick.
            Vector3 released = MovementLogic.AirVelocity(new Vector3(5.4f, 0f, 0f),
                Vector3.zero, 5.4f, cap, Dt, _config);
            Assert.AreEqual(5.4f, released.x, 0f);
        }

        [Test]
        public void InterpolationStepsEvenlyAt144And240()
        {
            // Offline sampling of the real interpolation function against a
            // constant-velocity tick stream - the honest scope: no 240 Hz
            // display is claimed, the frame positions are.
            float[] rates = { 144f, 240f };
            for (int r = 0; r < rates.Length; r++)
            {
                float speed = 5.4f;
                float previousX = -1f;
                for (int frame = 10; frame < 200; frame++)
                {
                    float time = frame / rates[r];
                    int tick = Mathf.FloorToInt(time / Dt);
                    float stateTime = tick * Dt;
                    float alpha = MovementLogic.InterpolationAlpha(time, stateTime, Dt);
                    float x = MovementLogic.Interpolate(
                        new Vector3(speed * (stateTime - Dt), 0f, 0f),
                        new Vector3(speed * stateTime, 0f, 0f), alpha).x;
                    if (previousX >= 0f)
                    {
                        float step = x - previousX;
                        Assert.AreEqual(speed / rates[r], step, speed / rates[r] * 0.02f + 0.0005f,
                            rates[r] + " Hz frame " + frame + " step");
                    }
                    previousX = x;
                }
            }
        }

        [Test]
        public void SameLogicInputsAreBitIdentical()
        {
            Vector3 first = RunLogicScript();
            Vector3 second = RunLogicScript();
            Assert.AreEqual(first.x, second.x, 0f);
            Assert.AreEqual(first.z, second.z, 0f);
        }

        private Vector3 RunLogicScript()
        {
            Vector3 position = Vector3.zero;
            Vector3 velocity = Vector3.zero;
            for (int tick = 0; tick < 512; tick++)
            {
                Vector3 wish = tick < 128 ? Vector3.forward
                    : tick < 200 ? Vector3.back
                    : tick < 320 ? Vector3.zero
                    : new Vector3(0.6f, 0f, 0.8f);
                DecelerationTier tier; DecelerationMode mode;
                velocity = MovementLogic.GroundVelocity(velocity,
                    wish.sqrMagnitude > 0f ? wish.normalized : wish,
                    5.4f, 5.4f, tick >= 320, Dt, _config, out tier, out mode);
                position += velocity * Dt;
            }
            return position;
        }

        [Test]
        public void TenThousandLogicTicksAllocateNothing()
        {
            Vector3 velocity = Vector3.zero;
            TaggingState tagging = new TaggingState();
            tagging.Clear();
            float sink = 0f;
            // Warm-up: JIT and any first-touch costs are not the tick's.
            for (int tick = 0; tick < 512; tick++)
                sink += LogicTick(ref velocity, ref tagging, tick);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < 10000; tick++)
                sink += LogicTick(ref velocity, ref tagging, tick);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Debug.Log("Movement logic 10000 ticks: " + allocated +
                " managed bytes on this thread (logic only, no Physics; sink " + sink + ")");
            Assert.AreEqual(0L, allocated, "pure movement logic must not allocate");
        }

        private float LogicTick(ref Vector3 velocity, ref TaggingState tagging, int tick)
        {
            Vector3 wish = (tick & 64) == 0 ? Vector3.forward : Vector3.left;
            DecelerationTier tier; DecelerationMode mode;
            velocity = MovementLogic.GroundVelocity(velocity, wish, 5.4f, 5.4f,
                false, Dt, _config, out tier, out mode);
            velocity = MovementLogic.AirVelocity(velocity, wish, 5.4f, Dt, _config);
            tagging.Tick(Dt, _config, ref velocity);
            return MovementLogic.ErrorCoefficient(
                MovementLogic.SpeedRatio(velocity.magnitude, 5.4f), _config) + (int)tier;
        }

        [Test]
        public void OldAssetFieldsMigrateFromZero()
        {
            MovementConfig old = ScriptableObject.CreateInstance<MovementConfig>();
            try
            {
                old.MovementTuningVersion = 0;
                old.WalkSpeedMultiplier = 0f;
                old.CounterStrafeRateHigh = 0f;
                old.TaggingEnabled = false;
                old.CrouchingHeight = 1.25f;
                old.LandingJumpLockout = 0.12f;
                old.SkinWidth = 0f;
                old.EnsureDefaults();
                Assert.AreEqual(0.6f, old.WalkSpeedMultiplier);
                Assert.AreEqual(7.1f, old.CounterStrafeRateHigh);
                Assert.IsTrue(old.TaggingEnabled);
                Assert.AreEqual(1.3f, old.CrouchingHeight);
                Assert.AreEqual(0f, old.LandingJumpLockout);
                Assert.Greater(old.SkinWidth, 0f);
                old.WalkSpeedMultiplier = 0.55f;
                old.EnsureDefaults();
                Assert.AreEqual(0.55f, old.WalkSpeedMultiplier,
                    "later tuning is never overwritten");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(old);
            }
        }

        [Test]
        public void ManualInputEdgesFireExactlyOnce()
        {
            ManualMovementInput input = new ManualMovementInput();
            input.PressJump();
            Assert.IsTrue(input.Sample().JumpPressed);
            Assert.IsFalse(input.Sample().JumpPressed, "one press, one tick");
            Assert.AreEqual(1.7f, _config.FootstepStrideMetres, 0.0001f);
            float accumulated = 0f;
            Assert.IsFalse(FootstepLogic.Advance(ref accumulated, 0.8f, true, 1.7f));
            Assert.IsTrue(FootstepLogic.Advance(ref accumulated, 0.95f, true, 1.7f),
                "a step every 1.7 m of ground covered");
        }
    }
}
