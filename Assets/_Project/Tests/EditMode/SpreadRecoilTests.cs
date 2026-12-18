using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The spread/recoil specification of 2026-12-15 as amended
    /// 2026-12-16 (one speed-ratio movement error with no recovery
    /// timer, area-uniform moving and centre-biased accurate draws, the
    /// rifles' 1.8 running vertical recoil, a seeded tail past the
    /// deterministic pattern opening), locked against the real Config
    /// assets and the pure models the game runs. The player's eight
    /// cases first, in their amended form, then the switches and edges
    /// around them. Distribution cases use one fixed seed and say so:
    /// they lock what that seeded sequence does against the
    /// distribution's own mean, not a claim about all seeds.
    /// Expected numbers are restated here on purpose, as in the damage
    /// tests: an asset retune has to change a test with it, deliberately.
    ///
    /// The 30 m head case is reported honestly: this trainer's head
    /// hitbox is a 0.34 x 0.36 m ellipsoid (wider than a real head, see
    /// HumanoidHitboxes), and a 0.25 degree cone at 30 m is a disc of
    /// radius tan(0.25) * 30 = 0.131 m. That disc lies entirely inside
    /// the ellipse (worst case (0.131/0.17)^2 = 0.59 of the boundary), so
    /// a centred standing first shot hits the head 1000 times in 1000 -
    /// not because the threshold was bent, but because the training head
    /// is large. Against a narrower head the same cone would not.
    /// </summary>
    public sealed class SpreadRecoilTests
    {
        private const float Dt = 1f / 128f;

        private static WeaponData Load(string name)
        {
            return DamageSystemTests.Load(name);
        }

        private static void Ticks(RecoilModel model, float seconds)
        {
            int count = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < count; i++)
                model.Tick(Dt);
        }

        private static WeaponData Synthetic(int magazine, RecoilStep[] steps)
        {
            WeaponData w = ScriptableObject.CreateInstance<WeaponData>();
            w.DisplayName = "Synthetic";
            w.FireMode = WeaponFireMode.Automatic;
            w.FireRate = 10f;
            w.MagazineSize = magazine;
            w.recoveryTime = 0.35f;
            w.RecoilSteps = steps;
            w.RecoilKickRate = 20f;
            w.recoilRecoverySpeed = 12f;
            w.recoverToOrigin = 1f;
            w.RunSpeed = 5.4f;
            w.WalkSpeed = 3.24f;
            w.CrouchSpeed = 2.7f;
            w.StandingSpreadMultiplier = 1f;
            w.CrouchSpreadMultiplier = 0.85f;
            w.AdsSpreadMultiplier = 1f;
            return w;
        }

        // ---- The player's eight ------------------------------------------

        [Test]
        public void Case1_Vandal30mFirstShot_InsideQuarterDegree_AndOnTheHead()
        {
            WeaponData vandal = Load("Vandal");
            float spread = SpreadModel.ComputeForSpeed(vandal, 0f, true, false, 0, 0f).Total;
            Assert.AreEqual(0.25f, spread, 0.0001f);
            SeededRandom random = new SeededRandom(12345);
            int headHits = 0;
            float halfX = HumanoidHitboxes.HeadSize.x * 0.5f;
            float halfY = HumanoidHitboxes.HeadSize.y * 0.5f;
            for (int i = 0; i < 1000; i++)
            {
                Vector2 offset = SpreadModel.SampleOffset(random, vandal, spread,
                    0f, true); // accurate: centre-biased, same cone
                Assert.LessOrEqual(offset.magnitude, 0.25f + 0.00001f, "shot " + i);
                Vector3 direction = SpreadModel.ApplyCone(Vector3.forward,
                    Vector3.right, Vector3.up, offset);
                Assert.LessOrEqual(Vector3.Angle(Vector3.forward, direction),
                    0.25f + 0.001f, "shot " + i);
                Vector3 point = direction / direction.z * 30f;
                float ellipse = (point.x / halfX) * (point.x / halfX) +
                    (point.y / halfY) * (point.y / halfY);
                if (ellipse <= 1f)
                    headHits++;
            }
            // The whole 0.131 m disc is inside the 0.34 x 0.36 m training
            // head, so the true rate is 100%, by geometry, not luck.
            Assert.AreEqual(1000, headHits);
            Assert.AreEqual(0.131f, Mathf.Tan(0.25f * Mathf.Deg2Rad) * 30f, 0.001f);
        }

        [Test]
        public void Case2_OneSpeedRatioLine_RunWalkCrouchAndTheMarks()
        {
            WeaponData vandal = Load("Vandal");
            float standing = SpreadModel.ComputeForSpeed(vandal, 0f, true, false, 0, 0f).Total;
            SpreadBreakdown walk = SpreadModel.ComputeForSpeed(vandal,
                vandal.WalkSpeed, true, false, 0, 0f);
            SpreadBreakdown run = SpreadModel.ComputeForSpeed(vandal,
                vandal.RunSpeed, true, false, 0, 0f);
            Assert.AreEqual(6f, run.Movement, 0.001f, "coefficient 1 at r 1");
            // Quiet-walk is r 0.60: coefficient 0.35/0.75 = 0.4667, and
            // 6 degrees of run error makes 2.8 - off the same line, no
            // walk anchor of its own.
            Assert.AreEqual(2.8f, walk.Movement, 0.001f);
            Assert.Greater(walk.Total, standing);
            Assert.Less(walk.Total, run.Total);
            // The specified marks, exact.
            Assert.AreEqual(0f, SpreadModel.MovementErrorCoefficient(0.25f), 0.0001f);
            Assert.AreEqual(0f, SpreadModel.MovementErrorCoefficient(0.1f), 0.0001f);
            Assert.AreEqual(0.48f, SpreadModel.MovementErrorCoefficient(0.61f), 0.0001f);
            Assert.AreEqual(1f, SpreadModel.MovementErrorCoefficient(1f), 0.0001f);
            Assert.AreEqual(1f, SpreadModel.MovementErrorCoefficient(1.2f), 0.0001f,
                "clamped past a full run");
            Assert.AreEqual(0f, SpreadModel.TargetMovementError(vandal,
                vandal.RunSpeed * 0.25f, true, false), 0.0001f, "accurate at r 0.25");
            Assert.AreEqual(2.88f, SpreadModel.TargetMovementError(vandal,
                vandal.RunSpeed * 0.61f, true, false), 0.001f, "0.48 of 6 at r 0.61");
            // Crouch is r 0.50, coefficient 1/3: 2 degrees before the
            // posture factor, from the line rather than an anchor.
            Assert.AreEqual(2f, SpreadModel.TargetMovementError(vandal,
                vandal.CrouchSpeed, true, true), 0.001f, "crouch-move component");
            // The air is independent of r, both ways.
            Assert.AreEqual(7f, SpreadModel.TargetMovementError(vandal, 0f, false, false),
                0.001f, "airborne, jumping in place included");
            Assert.AreEqual(7f, SpreadModel.TargetMovementError(vandal,
                vandal.RunSpeed, false, false), 0.001f, "airborne at full speed, same");
        }

        [Test]
        public void SpeedRatio_DenominatorIsTheFixedBaselineRunSpeed()
        {
            // Entering walk, crouch or ADS must not redefine the speed
            // the player is actually doing as a full run: r divides by
            // the asset's RunSpeed and nothing else.
            WeaponData vandal = Load("Vandal");
            Assert.AreEqual(0.6f, SpreadModel.SpeedRatio(vandal, vandal.WalkSpeed),
                0.0001f);
            Assert.AreEqual(0.5f, SpreadModel.SpeedRatio(vandal, vandal.CrouchSpeed),
                0.0001f);
            Assert.AreEqual(0.74f, SpreadModel.SpeedRatio(vandal,
                vandal.RunSpeed * vandal.AdsMoveSpeedMultiplier), 0.0001f,
                "a full ADS run is r 0.74, not r 1");
            // What those ratios are worth, stated so nobody mistakes a
            // quiet walk for accurate: only r 0.25 and under is.
            Assert.AreEqual(0.6533f, SpreadModel.MovementErrorCoefficient(0.74f),
                0.0001f, "full ADS run coefficient");
            Assert.AreEqual(0.4667f, SpreadModel.MovementErrorCoefficient(0.6f),
                0.0001f, "quiet-walk coefficient - not accurate");
            Assert.AreEqual(0.3333f, SpreadModel.MovementErrorCoefficient(0.5f),
                0.0001f, "crouch coefficient - not accurate either");
            Assert.AreEqual(0.68f, SpreadModel.MovementErrorCoefficient(0.76f),
                0.0001f, "a full scoped Operator run");
            Assert.AreEqual(1f, SpreadModel.SpeedRatio(vandal, vandal.RunSpeed),
                0.0001f);
            Assert.AreEqual(0f, SpreadModel.SpeedRatio(null, 5f));
            // The knife has a ratio (the debug panel wants one) and no error.
            WeaponData knife = Load("Knife");
            Assert.AreEqual(1f, SpreadModel.SpeedRatio(knife, knife.RunSpeed), 0.0001f);
            Assert.AreEqual(0f, SpreadModel.TargetMovementError(knife,
                knife.RunSpeed, true, false));
            Assert.AreEqual(0f, SpreadModel.TargetMovementError(knife, 0f, false, false));
        }

        [Test]
        public void Case3_NoHiddenRecovery_AccuracyFollowsTheSpeedItself()
        {
            WeaponData vandal = Load("Vandal");
            MovementErrorState state = new MovementErrorState();
            state.Tick(vandal, vandal.RunSpeed, true, false, Dt);
            Assert.AreEqual(6f, state.Current, 0.001f);
            Assert.AreEqual(1f, state.SpeedRatio, 0.0001f);
            Assert.AreEqual(1f, state.ErrorCoefficient, 0.0001f);
            // One tick later the motor is at r 0.25 and the error is
            // exactly zero on that same tick: the motor's deceleration
            // is the only stop, with no decay timer behind it. (The old
            // MovementRecoveryTime is still serialized on the asset and
            // nothing reads it.)
            state.Tick(vandal, vandal.RunSpeed * 0.25f, true, false, Dt);
            Assert.AreEqual(0f, state.Current, 0.0001f, "accurate the tick the speed is");
            Assert.AreEqual(0.25f, SpreadModel.Compute(vandal, state.Current,
                false, 0, 0f).Total, 0.0001f, "standing cone again");
            // And no lag the other way either, airborne included.
            state.Tick(vandal, vandal.RunSpeed * 0.61f, true, false, Dt);
            Assert.AreEqual(2.88f, state.Current, 0.001f);
            Assert.AreEqual(0.48f, state.ErrorCoefficient, 0.0001f);
            state.Tick(vandal, 0f, false, false, Dt);
            Assert.AreEqual(7f, state.Current, 0.001f, "the air, this tick");
            Assert.IsFalse(state.IsGrounded);
            state.Tick(vandal, 0f, true, false, Dt);
            Assert.AreEqual(0f, state.Current, 0.0001f, "landed still, accurate");
            state.Reset();
            Assert.AreEqual(0f, state.SpeedRatio);
            Assert.IsTrue(state.IsGrounded);
        }

        [Test]
        public void Case4_SprayMonotonicToCap_AndResetsPastRecoveryTime()
        {
            string[] names = { "Vandal", "Phantom", "Ghost", "Sheriff" };
            for (int n = 0; n < names.Length; n++)
            {
                WeaponData w = Load(names[n]);
                float previous = -1f;
                for (int i = 0; i < w.MagazineSize; i++)
                {
                    float spray = SpreadModel.SprayError(w, i);
                    Assert.GreaterOrEqual(spray, previous, names[n] + " shot " + i);
                    Assert.LessOrEqual(spray, w.maxSprayError + 0.0001f);
                    previous = spray;
                }
                Assert.AreEqual(w.maxSprayError,
                    SpreadModel.SprayError(w, w.MagazineSize - 1), 0.001f,
                    names[n] + " reaches its cap inside the magazine");
                Assert.AreEqual(0f, SpreadModel.SprayError(w, 0), 0.0001f);
            }
            WeaponData vandal = Load("Vandal");
            RecoilModel model = new RecoilModel();
            for (int i = 0; i < 10; i++)
                model.OnShot(vandal, 1f);
            Assert.AreEqual(10, model.ShotsInBurst);
            Ticks(model, vandal.recoveryTime + Dt);
            Assert.AreEqual(0, model.ShotsInBurst);
            Assert.AreEqual(0f, SpreadModel.SprayError(vandal, model.ShotsInBurst),
                0.0001f);
        }

        [Test]
        public void Case5_RefireBeforeRecoveryAccumulates_AfterResets()
        {
            WeaponData vandal = Load("Vandal");
            RecoilModel model = new RecoilModel();
            for (int i = 0; i < 3; i++)
                model.OnShot(vandal, 1f);
            Ticks(model, vandal.recoveryTime - 0.05f);
            model.OnShot(vandal, 1f);
            Assert.AreEqual(4, model.ShotsInBurst, "same burst, still climbing");
            Assert.Greater(SpreadModel.SprayError(vandal, model.ShotsInBurst),
                SpreadModel.SprayError(vandal, 3));

            RecoilModel waited = new RecoilModel();
            for (int i = 0; i < 3; i++)
                waited.OnShot(vandal, 1f);
            Ticks(waited, vandal.recoveryTime + 1f);
            Assert.AreEqual(0, waited.ShotsInBurst);
            Assert.AreEqual(Vector2.zero, waited.Offset, "fully recovered");
            waited.OnShot(vandal, 1f);
            Assert.AreEqual(1, waited.ShotsInBurst, "a fresh burst");
        }

        [Test]
        public void Case6_Phantom10m_LearnedPatternPullDownStaysConcentrated()
        {
            WeaponData phantom = Load("Phantom");
            RecoilModel model = new RecoilModel();
            SeededRandom random = new SeededRandom(12345);
            // The controller's own recoil stream for this seed, so the
            // seeded tail past shot 7 is in the spray being judged.
            SeededRandom recoilRandom = new SeededRandom(12345 ^ 0x51F15EED);
            float maxRadius = 0f;
            float sumRadius = 0f;
            float uncompensatedLastY = 0f;
            float next = 0f;
            int tick = 0;
            int fired = 0;
            while (fired < 15)
            {
                model.Tick(Dt);
                float time = tick * Dt;
                tick++;
                if (time + 0.000001f < next)
                    continue;
                // The learned pull: exactly against the deterministic
                // pattern point the previous shots earned. The chase lag
                // and the cone are all that is left - no mouse correction
                // in the model does any of this for the player.
                Vector2 learned = fired == 0 ? Vector2.zero
                    : phantom.CumulativeRecoilAfterShot(fired - 1);
                Vector2 residual = model.Offset - learned;
                float spread = SpreadModel.Compute(phantom, 0f, false, fired, 0f).Total;
                Vector2 degrees = residual + SpreadModel.SampleOffset(random,
                    phantom, spread, 0f, true); // standing: centre-biased
                Vector2 metres = new Vector2(
                    Mathf.Tan(degrees.x * Mathf.Deg2Rad) * 10f,
                    Mathf.Tan(degrees.y * Mathf.Deg2Rad) * 10f);
                maxRadius = Mathf.Max(maxRadius, metres.magnitude);
                sumRadius += metres.magnitude;
                uncompensatedLastY = Mathf.Tan(model.Offset.y * Mathf.Deg2Rad) * 10f;
                model.OnShot(phantom, 1f, 1f, recoilRandom);
                fired++;
                next += phantom.FireInterval;
            }
            // Uncompensated, shot 15 is the better part of a metre high;
            // pulled against the pattern, every hole is inside 30 cm of
            // the aim point and the mean hole inside 15 cm - the cone
            // (up to 1.10 degrees, 19 cm at 10 m) plus a tenth of a degree
            // of chase lag, and nothing else.
            Assert.Greater(uncompensatedLastY, 0.8f);
            Assert.Less(maxRadius, 0.30f, "worst compensated hole, metres");
            Assert.Less(sumRadius / 15f, 0.15f, "mean compensated hole, metres");
        }

        [Test]
        public void Case7_Operator_ScopedStationaryZero_MovingAndHipLarge()
        {
            WeaponData op = Load("Operator");
            Assert.AreEqual(0f, SpreadModel.ComputeForSpeed(op, 0f, true, false, 0, 1f).Total);
            Assert.AreEqual(0f, SpreadModel.ComputeForSpeed(op, 0f, true, true, 0, 1f).Total);
            Assert.AreEqual(5f, SpreadModel.ComputeForSpeed(op, 0f, true, false, 0, 0f).Total,
                0.001f, "hip");
            Assert.Greater(SpreadModel.ComputeForSpeed(op, op.RunSpeed, true, false, 0, 1f).Total,
                5f, "scoped and running");
            Assert.Greater(SpreadModel.ComputeForSpeed(op, op.RunSpeed, true, false, 0, 0f).Total,
                10f, "hip and running, larger still");
            Assert.Greater(SpreadModel.ComputeForSpeed(op, 0f, false, false, 0, 1f).Total,
                6f, "scoped and airborne");
            // One heavy kick, and the view is home before the bolt is.
            Assert.AreEqual(1, op.RecoilSteps.Length);
            Assert.AreEqual(2.6f, op.RecoilSteps[0].pitchKick, 0.001f);
            RecoilModel model = new RecoilModel();
            model.OnShot(op, 1f);
            Ticks(model, op.BoltTime);
            Assert.AreEqual(0, model.ShotsInBurst);
            Assert.Less(model.Offset.magnitude, 0.05f);
        }

        [Test]
        public void Case8_SameSeed_IdenticalSequence()
        {
            WeaponData vandal = Load("Vandal");
            Vector2[] first = new Vector2[200];
            Vector2[] second = new Vector2[200];
            for (int run = 0; run < 2; run++)
            {
                SeededRandom random = new SeededRandom(777);
                for (int i = 0; i < 200; i++)
                {
                    float spread = SpreadModel.Compute(vandal, 0f, false,
                        i % vandal.MagazineSize, 0f).Total;
                    (run == 0 ? first : second)[i] =
                        SpreadModel.SampleOffset(random, spread);
                }
            }
            for (int i = 0; i < 200; i++)
                Assert.AreEqual(first[i], second[i], "draw " + i);
            SeededRandom other = new SeededRandom(778);
            Assert.AreNotEqual(first[0],
                SpreadModel.SampleOffset(other, 0.25f), "another seed, another spray");
        }

        // ---- Switches and edges --------------------------------------------

        [Test]
        public void Ads_RifleBasesFireRateAndMoveSpeed_WithSwitches()
        {
            WeaponData vandal = Load("Vandal");
            WeaponData phantom = Load("Phantom");
            Assert.AreEqual(0.157f, SpreadModel.ComputeForSpeed(vandal, 0f, true, false, 0, 1f).Total,
                0.0001f);
            Assert.AreEqual(0.11f, SpreadModel.ComputeForSpeed(phantom, 0f, true, false, 0, 1f).Total,
                0.0001f);
            Assert.AreEqual(vandal.FireInterval / 0.9f,
                SpreadModel.FireInterval(vandal, true), 0.0001f, "about -10% fire rate");
            Assert.AreEqual(vandal.FireInterval, SpreadModel.FireInterval(vandal, false),
                0.0001f);
            Assert.AreEqual(0.74f, SpreadModel.MoveSpeedMultiplier(vandal, 1f), 0.0001f,
                "about -26% move speed");
            Assert.AreEqual(0.74f, SpreadModel.MoveSpeedMultiplier(phantom, 1f), 0.0001f);
            Assert.AreEqual(0.76f,
                SpreadModel.MoveSpeedMultiplier(Load("Operator"), 1f), 0.0001f,
                "the Operator keeps its own 0.76, never the rifles' 0.74");
            Assert.IsTrue(vandal.AdsMoveSlowEnabled && phantom.AdsMoveSlowEnabled &&
                Load("Operator").AdsMoveSlowEnabled, "the switch, shipped on");
            Assert.Less(SpreadModel.ComputeForSpeed(phantom, 0f, true, false, 10, 1f).Total,
                SpreadModel.ComputeForSpeed(phantom, 0f, true, false, 10, 0f).Total,
                "ADS spray tighter");

            WeaponData w = Synthetic(10, new[] { new RecoilStep(0.5f, 0f) });
            w.AdsFireRateMultiplier = 0.9f;
            w.AdsMoveSpeedMultiplier = 0.74f;
            w.AdsFireRateEnabled = false;
            w.AdsMoveSlowEnabled = false;
            Assert.AreEqual(w.FireInterval, SpreadModel.FireInterval(w, true), 0.0001f,
                "fire penalty switched off");
            Assert.AreEqual(1f, SpreadModel.MoveSpeedMultiplier(w, 1f), 0.0001f,
                "move penalty switched off");
            Object.DestroyImmediate(w);
        }

        [Test]
        public void Posture_StandingOne_CrouchPointEightFive()
        {
            WeaponData vandal = Load("Vandal");
            Assert.AreEqual(1f, vandal.StandingSpreadMultiplier, 0.0001f);
            Assert.AreEqual(0.85f, vandal.CrouchSpreadMultiplier, 0.0001f);
            Assert.AreEqual(0.25f * 0.85f,
                SpreadModel.ComputeForSpeed(vandal, 0f, true, true, 0, 0f).Total, 0.0001f);
            SpreadBreakdown b = SpreadModel.ComputeForSpeed(vandal, vandal.RunSpeed,
                true, false, 5, 0f);
            Assert.AreEqual((b.Base + b.Movement + b.Spray) * b.PostureMultiplier,
                b.Total, 0.0001f, "the panel's lines add up");
        }

        [Test]
        public void YawFlip_MirrorsTheWholePattern()
        {
            WeaponData w = Synthetic(10, new[]
            {
                new RecoilStep(0.7f, 0.2f), new RecoilStep(0.6f, -0.4f)
            });
            Assert.AreEqual(0.2f, w.GetRecoilStep(0).yawKick, 0.0001f);
            w.FlipRecoilYaw = true;
            Assert.AreEqual(-0.2f, w.GetRecoilStep(0).yawKick, 0.0001f);
            Assert.AreEqual(0.4f, w.GetRecoilStep(1).yawKick, 0.0001f);
            Assert.AreEqual(0.7f, w.GetRecoilStep(0).pitchKick, 0.0001f, "pitch untouched");
            Object.DestroyImmediate(w);
        }

        [Test]
        public void PatternJson_RoundTrip_AndRefusalsChangeNothing()
        {
            WeaponData vandal = Load("Vandal");
            WeaponData copy = Synthetic(vandal.MagazineSize, new RecoilStep[0]);
            copy.DisplayName = "Vandal";
            string json = RecoilPatternJson.Export(vandal);
            Assert.IsTrue(RecoilPatternJson.Import(copy, json));
            Assert.AreEqual(vandal.RecoilSteps.Length, copy.RecoilSteps.Length);
            for (int i = 0; i < vandal.RecoilSteps.Length; i++)
            {
                Assert.AreEqual(vandal.RecoilSteps[i].pitchKick,
                    copy.RecoilSteps[i].pitchKick, 0.0001f);
                Assert.AreEqual(vandal.RecoilSteps[i].yawKick,
                    copy.RecoilSteps[i].yawKick, 0.0001f);
            }
            RecoilStep[] kept = copy.RecoilSteps;
            Assert.IsFalse(RecoilPatternJson.Import(copy, "not json"));
            Assert.IsFalse(RecoilPatternJson.Import(copy,
                RecoilPatternJson.Export(Load("Phantom"))), "another weapon's file");
            Assert.IsFalse(RecoilPatternJson.Import(copy,
                "{\"weapon\":\"Vandal\",\"steps\":[]}"), "empty");
            Assert.AreSame(kept, copy.RecoilSteps, "refusals changed nothing");
            Object.DestroyImmediate(copy);
        }

        [Test]
        public void PatternTail_LastStepTrend_BoundedByTheMagazine()
        {
            WeaponData w = Synthetic(10, new[]
            {
                new RecoilStep(1f, 0f), new RecoilStep(0.2f, 0.1f)
            });
            Assert.AreEqual(0.2f, w.GetRecoilStep(9).pitchKick, 0.0001f,
                "past the array the last step holds");
            RecoilModel model = new RecoilModel();
            for (int i = 0; i < 30; i++)
                model.OnShot(w, 1f);
            Assert.AreEqual(10, model.ShotsInBurst, "a burst cannot outgrow the magazine");
            Assert.AreEqual(1f + 9f * 0.2f, model.BurstOffset.y, 0.001f,
                "finite tail, no unlimited climb");
            Object.DestroyImmediate(w);
        }

        [Test]
        public void PlayModeEdit_LandsOnTheNextShot()
        {
            WeaponData w = Synthetic(10, new[]
            {
                new RecoilStep(0.5f, 0f), new RecoilStep(0.5f, 0f)
            });
            RecoilModel model = new RecoilModel();
            model.OnShot(w, 1f);
            w.RecoilSteps[1] = new RecoilStep(2f, 0f); // the Inspector edit
            model.OnShot(w, 1f);
            Assert.AreEqual(2.5f, model.BurstOffset.y, 0.001f,
                "no cached copy of the array");
            Object.DestroyImmediate(w);
        }

        [Test]
        public void Recovery_LinearSpeedAndRecoverToOrigin()
        {
            WeaponData w = Synthetic(10, new[] { new RecoilStep(2.4f, 0f) });
            w.recoverToOrigin = 0.5f;
            RecoilModel model = new RecoilModel();
            model.OnShot(w, 1f);
            Ticks(model, w.recoveryTime); // chase lands, burst drops
            float atDrop = model.Offset.y;
            Assert.Greater(atDrop, 2.25f);
            Ticks(model, 0.05f);
            Assert.AreEqual(atDrop - w.recoilRecoverySpeed * 0.05f, model.Offset.y,
                0.05f, "degrees per second, linear (whole ticks)");
            Ticks(model, 2f);
            // The tick that dropped the burst also travelled one tick
            // of recovery, so atDrop is one tick below the offset the
            // half was taken of (real EditMode run, 2026-12-15).
            Assert.AreEqual((atDrop + w.recoilRecoverySpeed * Dt) * 0.5f,
                model.Offset.y, 0.01f, "half given back, half kept");
            model.DropBurst(true);
            Ticks(model, 2f);
            Assert.AreEqual(Vector2.zero, model.Offset, "a switch always comes home");
            Object.DestroyImmediate(w);
        }

        [Test]
        public void Patterns_StageThreeMagnitudeAndShape()
        {
            WeaponData vandal = Load("Vandal");
            WeaponData phantom = Load("Phantom");
            Assert.AreEqual(7.77f, vandal.CumulativeRecoilAfterShot(24).y, 0.001f);
            Assert.AreEqual(6.72f, phantom.CumulativeRecoilAfterShot(29).y, 0.001f);
            Assert.AreEqual(3.60f, Load("Ghost").CumulativeRecoilAfterShot(14).y, 0.001f);
            Assert.AreEqual(6.60f, Load("Sheriff").CumulativeRecoilAfterShot(5).y, 0.001f);
            // Early shots mostly vertical, the sway after; the Vandal
            // bigger both ways than the Phantom.
            for (int i = 0; i < 4; i++)
                Assert.Less(Mathf.Abs(vandal.RecoilSteps[i].yawKick),
                    vandal.RecoilSteps[i].pitchKick * 0.5f, "Vandal shot " + i);
            Assert.Greater(Mathf.Abs(vandal.CumulativeRecoilAfterShot(14).x),
                Mathf.Abs(phantom.CumulativeRecoilAfterShot(14).x));
            Assert.Greater(vandal.CumulativeRecoilAfterShot(14).y,
                phantom.CumulativeRecoilAfterShot(14).y);
            // Sheriff: a heavy lift every shot; Ghost: small standing cone.
            Assert.Greater(Load("Sheriff").RecoilSteps[0].pitchKick, 1.2f);
            Assert.Less(SpreadModel.ComputeForSpeed(Load("Ghost"), 0f, true, false, 0, 0f).Total,
                0.3f);
        }

        [Test]
        public void CarrySpeeds_AsSpecified()
        {
            Assert.AreEqual(5.4f, Load("Vandal").RunSpeed, 0.001f);
            Assert.AreEqual(5.4f, Load("Phantom").RunSpeed, 0.001f);
            Assert.AreEqual(5.73f, Load("Ghost").RunSpeed, 0.001f);
            Assert.AreEqual(5.73f, Load("Sheriff").RunSpeed, 0.001f);
            Assert.AreEqual(5.13f, Load("Operator").RunSpeed, 0.001f);
            Assert.AreEqual(6.75f, Load("Knife").RunSpeed, 0.001f);
            // The per-weapon overrides, exact: quiet-walk 0.60 x run and
            // crouch 0.50 x run on every asset, stated in metres a second
            // so nobody has to take the multipliers on trust. The old
            // 2.75 / 2.2 rifle speeds are gone, not relabelled.
            string[] names = { "Vandal", "Phantom", "Ghost", "Sheriff", "Operator", "Knife" };
            float[] walks = { 3.24f, 3.24f, 3.438f, 3.438f, 3.078f, 4.05f };
            float[] crouches = { 2.7f, 2.7f, 2.865f, 2.865f, 2.565f, 3.375f };
            for (int i = 0; i < names.Length; i++)
            {
                WeaponData w = Load(names[i]);
                Assert.AreEqual(walks[i], w.WalkSpeed, 0.0001f, names[i] + " walk");
                Assert.AreEqual(crouches[i], w.CrouchSpeed, 0.0001f, names[i] + " crouch");
                Assert.AreEqual(0.6f, w.WalkSpeed / w.RunSpeed, 0.0001f, names[i]);
                Assert.AreEqual(0.5f, w.CrouchSpeed / w.RunSpeed, 0.0001f, names[i]);
            }
        }

        [Test]
        public void MovementProfile_CarriesTheAssetOverridesAndAdsSwitch()
        {
            WeaponData vandal = Load("Vandal");
            WeaponMovementProfile profile = vandal.MovementProfile(1f);
            Assert.AreEqual(5.4f, profile.RunSpeed, 0.0001f);
            Assert.AreEqual(3.24f, profile.WalkSpeedOverride, 0.0001f);
            Assert.AreEqual(2.7f, profile.CrouchSpeedOverride, 0.0001f);
            Assert.AreEqual(0.74f, profile.EffectiveAdsMultiplier, 0.0001f);
            Assert.AreEqual(1f, vandal.MovementProfile(0f).EffectiveAdsMultiplier,
                0.0001f, "not aiming, no slow");
            Assert.AreEqual(0.76f, Load("Operator").MovementProfile(1f)
                .EffectiveAdsMultiplier, 0.0001f, "its own, never the rifles'");
            // The profile and the spread model agree on the eased slow.
            Assert.AreEqual(SpreadModel.MoveSpeedMultiplier(vandal, 0.5f),
                vandal.MovementProfile(0.5f).EffectiveAdsMultiplier, 0.0001f);
        }

        // ---- The 2026-12-16 distribution and recoil cases -----------------

        /// <summary>One fixed seed, 20000 draws: the mean radius and the
        /// share inside half the cone, against each distribution's own
        /// values. Area-uniform (radius R*sqrt(u)) means 2R/3 and a
        /// quarter; the shipped stationary exponent 1 (radius R*u) means
        /// R/2 and a half. The tolerances are wide next to what seed
        /// 12345 actually does (uniform 0.6665 / 0.2495, stationary
        /// 0.5000 / 0.4997, checked outside Unity against the same
        /// xorshift), and narrow enough that the two distributions can
        /// never pass as each other.</summary>
        [Test]
        public void ConeDraw_MovingAreaUniform_AccurateCentreBiased()
        {
            WeaponData vandal = Load("Vandal");
            Assert.AreEqual(1f, vandal.StationarySpreadRadialExponent, 0.0001f);
            const int draws = 20000;
            const float cone = 6f;
            for (int mode = 0; mode < 3; mode++)
            {
                // 0 moving, 1 airborne at any coefficient, 2 accurate.
                SeededRandom random = new SeededRandom(12345);
                float sum = 0f;
                int insideHalf = 0;
                for (int i = 0; i < draws; i++)
                {
                    Vector2 offset = mode == 0
                        ? SpreadModel.SampleOffset(random, vandal, cone, 1f, true)
                        : mode == 1
                            ? SpreadModel.SampleOffset(random, vandal, cone, 0f, false)
                            : SpreadModel.SampleOffset(random, vandal, cone, 0f, true);
                    Assert.LessOrEqual(offset.magnitude, cone + 0.00001f,
                        "mode " + mode + " draw " + i + " inside the cone");
                    sum += offset.magnitude / cone;
                    if (offset.magnitude <= cone * 0.5f)
                        insideHalf++;
                }
                float mean = sum / draws;
                float share = (float)insideHalf / draws;
                if (mode == 2)
                {
                    Assert.AreEqual(0.5f, mean, 0.01f, "stationary mean radius");
                    Assert.AreEqual(0.5f, share, 0.015f, "stationary inside R/2");
                }
                else
                {
                    Assert.AreEqual(2f / 3f, mean, 0.01f, "uniform mean, mode " + mode);
                    Assert.AreEqual(0.25f, share, 0.015f, "uniform inside R/2, mode " + mode);
                }
            }
            // The threshold is the error line itself.
            Assert.IsTrue(SpreadModel.IsAccurate(0f, true));
            Assert.IsFalse(SpreadModel.IsAccurate(0.001f, true));
            Assert.IsFalse(SpreadModel.IsAccurate(0f, false), "the air is never accurate");
            // Same seed, same shots, either distribution; a zero cone
            // spends nothing and stays exact (the scoped Operator).
            SeededRandom a = new SeededRandom(777);
            SeededRandom b = new SeededRandom(777);
            for (int i = 0; i < 200; i++)
                Assert.AreEqual(
                    SpreadModel.SampleOffset(a, vandal, 2f, i % 2, i % 3 != 0),
                    SpreadModel.SampleOffset(b, vandal, 2f, i % 2, i % 3 != 0),
                    "draw " + i);
            Assert.AreEqual(Vector2.zero,
                SpreadModel.SampleOffset(a, Load("Operator"), 0f, 0f, true));
        }

        [Test]
        public void RunningRecoil_RiflesOnePointEightVerticalOnly_EasedIn()
        {
            WeaponData vandal = Load("Vandal");
            WeaponData phantom = Load("Phantom");
            Assert.AreEqual(1.8f, vandal.RunningVerticalRecoilMultiplier, 0.0001f);
            Assert.AreEqual(1.8f, phantom.RunningVerticalRecoilMultiplier, 0.0001f);
            Assert.AreEqual(1f, RecoilModel.RunningVerticalRecoilScale(vandal, 0f, true),
                0.0001f, "standing");
            Assert.AreEqual(1f, RecoilModel.RunningVerticalRecoilScale(vandal, 0.5f, true),
                0.0001f, "crouching");
            Assert.AreEqual(1f, RecoilModel.RunningVerticalRecoilScale(vandal, 0.6f, true),
                0.0001f, "quiet-walking kicks as before");
            Assert.AreEqual(1.28f, RecoilModel.RunningVerticalRecoilScale(vandal, 0.74f, true),
                0.001f, "a full ADS run, part of the way");
            Assert.AreEqual(1.4f, RecoilModel.RunningVerticalRecoilScale(vandal, 0.8f, true),
                0.001f, "eased, no cliff");
            Assert.AreEqual(1.8f, RecoilModel.RunningVerticalRecoilScale(vandal, 1f, true),
                0.0001f, "a full run");
            Assert.AreEqual(1.8f, RecoilModel.RunningVerticalRecoilScale(phantom, 1f, true),
                0.0001f);
            Assert.AreEqual(1f, RecoilModel.RunningVerticalRecoilScale(vandal, 1f, false),
                0.0001f, "airborne is not running; the flat error is its price");
            string[] others = { "Operator", "Ghost", "Sheriff", "Knife" };
            for (int i = 0; i < others.Length; i++)
                Assert.AreEqual(1f, RecoilModel.RunningVerticalRecoilScale(
                    Load(others[i]), 1f, true), 0.0001f, others[i]);

            // Vertical only, in the model: two deterministic shots at a
            // full run climb 1.8x and drift exactly as standing, and the
            // spread radius never sees the 1.8 at all.
            RecoilModel standing = new RecoilModel();
            RecoilModel running = new RecoilModel();
            for (int i = 0; i < 2; i++)
            {
                standing.OnShot(vandal, 1f);
                running.OnShot(vandal, 1f, 1.8f, null);
            }
            Assert.AreEqual(standing.BurstOffset.y * 1.8f, running.BurstOffset.y,
                0.001f, "pitch scaled");
            Assert.AreEqual(standing.BurstOffset.x, running.BurstOffset.x, 0.0001f,
                "yaw untouched");
            Assert.AreEqual(6.25f, SpreadModel.ComputeForSpeed(vandal,
                vandal.RunSpeed, true, false, 0, 0f).Total, 0.001f,
                "the running cone is 0.25 + 6, not 1.8x anything");
            // ADS and running compose per step, neither snapping the other.
            RecoilModel adsRun = new RecoilModel();
            adsRun.OnShot(vandal, vandal.AdsRecoilMultiplier, 1.28f, null);
            Assert.AreEqual(0.75f * 1.28f * 0.85f, adsRun.BurstOffset.y, 0.001f);

            // Before Combine, never on the leftover: refire at a full run
            // while the view still carries more than one scaled step, and
            // the target is that leftover exactly - the 1.8 did not
            // amplify what was already there.
            RecoilModel refired = new RecoilModel();
            for (int i = 0; i < 10; i++)
                refired.OnShot(vandal, 1f);
            Ticks(refired, vandal.recoveryTime + 0.1f);
            Assert.AreEqual(0, refired.ShotsInBurst);
            float leftover = refired.Offset.y;
            Assert.Greater(leftover, 0.75f * 1.8f, "still carrying plenty");
            refired.OnShot(vandal, 1f, 1.8f, null);
            Assert.AreEqual(leftover, refired.Target.y, 0.0001f,
                "the floor, unscaled");
            Assert.AreEqual(0.75f * 1.8f, refired.BurstOffset.y, 0.001f,
                "only this shot's pitchKick was scaled");
        }

        [Test]
        public void RecoilTail_DeterministicOpening_SeededSmallOffsetsAfter()
        {
            WeaponData vandal = Load("Vandal");
            Assert.AreEqual(7, vandal.DeterministicRecoilShots);
            Assert.AreEqual(7, Load("Phantom").DeterministicRecoilShots);
            Assert.AreEqual(0.02f, vandal.RecoilRandomPitchDegrees, 0.0001f);
            Assert.AreEqual(0.06f, vandal.RecoilRandomYawDegrees, 0.0001f);
            Assert.IsFalse(RecoilModel.HasPatternOffset(vandal, 6));
            Assert.IsTrue(RecoilModel.HasPatternOffset(vandal, 7));
            Assert.IsFalse(RecoilModel.HasPatternOffset(Load("Operator"), 4),
                "no amplitude, no draws");
            Assert.IsFalse(RecoilModel.HasPatternOffset(Load("Knife"), 4));

            // Two seeds: the opening is the asset pattern under both, the
            // tail parts, and the same seed repeats the whole magazine.
            RecoilModel[] models = new RecoilModel[3];
            int[] seeds = { 4242, 4243, 4242 };
            Vector2[] openings = new Vector2[3];
            for (int m = 0; m < 3; m++)
            {
                models[m] = new RecoilModel();
                SeededRandom random = new SeededRandom(seeds[m]);
                for (int i = 0; i < vandal.MagazineSize; i++)
                {
                    models[m].OnShot(vandal, 1f, 1f, random);
                    if (i == vandal.DeterministicRecoilShots - 1)
                        openings[m] = models[m].BurstOffset;
                }
            }
            Vector2 exactOpening =
                vandal.CumulativeRecoilAfterShot(vandal.DeterministicRecoilShots - 1);
            for (int m = 0; m < 3; m++)
            {
                Assert.AreEqual(exactOpening.x, openings[m].x, 0.0001f, "opening x " + m);
                Assert.AreEqual(exactOpening.y, openings[m].y, 0.0001f, "opening y " + m);
            }
            Assert.AreEqual(models[0].BurstOffset, models[2].BurstOffset,
                "same seed, same magazine");
            Assert.AreNotEqual(models[0].BurstOffset, models[1].BurstOffset,
                "another seed, another tail");
            // Small, and bounded by construction: 18 offset steps of at
            // most 0.02 / 0.06 degrees can move the end of the magazine
            // no further than that from the stage-3 pattern, which is
            // itself unchanged (Patterns_StageThreeMagnitudeAndShape).
            Vector2 exact = vandal.CumulativeRecoilAfterShot(vandal.MagazineSize - 1);
            int offsetSteps = vandal.MagazineSize - vandal.DeterministicRecoilShots;
            for (int m = 0; m < 3; m++)
            {
                Assert.LessOrEqual(Mathf.Abs(models[m].BurstOffset.y - exact.y),
                    offsetSteps * vandal.RecoilRandomPitchDegrees + 0.0001f);
                Assert.LessOrEqual(Mathf.Abs(models[m].BurstOffset.x - exact.x),
                    offsetSteps * vandal.RecoilRandomYawDegrees + 0.0001f);
            }
            // The exact path still is: no source, no offset, any shot.
            RecoilModel plain = new RecoilModel();
            for (int i = 0; i < vandal.MagazineSize; i++)
                plain.OnShot(vandal, 1f);
            Assert.AreEqual(exact.x, plain.BurstOffset.x, 0.0001f);
            Assert.AreEqual(exact.y, plain.BurstOffset.y, 0.0001f);
        }

        [Test]
        public void OldHistory_WithoutShotDetail_StillReads()
        {
            HistoryFile data;
            Assert.IsTrue(HistoryStore.TryParse(
                "{\"version\":1,\"sessions\":[{\"modeId\":0,\"score\":500," +
                "\"shots\":40,\"hitDetailVersion\":1,\"hitDetails\":[]}]}",
                out data));
            Assert.AreEqual(1, data.sessions.Count);
            Assert.AreEqual(500, data.sessions[0].score);
            Assert.AreEqual(0, data.sessions[0].shotDetailVersion);
            Assert.AreEqual(0, data.sessions[0].shotDetails.Count);
        }
    }
}
