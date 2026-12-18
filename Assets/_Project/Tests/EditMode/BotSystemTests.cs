using System;
using System.Diagnostics;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The bot specification's seven validations, against the real
    /// Config assets and the pure state the live bots run, plus the
    /// edges around them. Numbers are printed as well as asserted, so
    /// a test run is a report. The seventh validation here is logic
    /// only, labelled as such: rendered fifty-bot frame times come
    /// from the -botPerf probe in a real build, never from batchmode.
    /// </summary>
    public sealed class BotSystemTests
    {
        private const int Seed = 20261215;

        private static BotConfig Config()
        {
            BotConfig config = AssetDatabase.LoadAssetAtPath<BotConfig>(
                "Assets/_Project/Config/BotConfig.asset");
            Assert.IsNotNull(config, "BotConfig asset must exist");
            return config;
        }

        private static BotDifficultyPreset Preset(string name)
        {
            BotDifficultyPreset preset =
                AssetDatabase.LoadAssetAtPath<BotDifficultyPreset>(
                    "Assets/_Project/Config/Bot" + name + ".asset");
            Assert.IsNotNull(preset, "Bot" + name + " asset must exist");
            return preset;
        }

        private static BotDifficultyPreset[] Ladder()
        {
            return new[]
            {
                Preset("Easy"), Preset("Medium"), Preset("Hard"),
                Preset("Expert"), Preset("Master"), Preset("Apex")
            };
        }

        private static WeaponData Weapon(string name)
        {
            return DamageSystemTests.Load(name);
        }

        // ---- 1. reaction ------------------------------------------------

        [Test]
        public void Case1_ReactionsInInterval_NeverUnderTheFloor()
        {
            BotDifficultyPreset[] presets = Ladder();
            float[,] expected =
            {
                { 0.60f, 0.90f }, { 0.35f, 0.50f },
                { 0.20f, 0.28f }, { 0.18f, 0.24f },
                { 0.175f, 0.225f }, { 0.16f, 0.20f }
            };
            for (int i = 0; i < presets.Length; i++)
            {
                Assert.AreEqual(expected[i, 0], presets[i].ReactionMinSeconds,
                    0.0001f, presets[i].DisplayName);
                Assert.AreEqual(expected[i, 1], presets[i].ReactionMaxSeconds,
                    0.0001f, presets[i].DisplayName);
                SeededRandom rng = new SeededRandom(
                    BotLogic.DeriveSeed(Seed, i, 1));
                int lo = int.MaxValue;
                int hi = 0;
                for (int sample = 0; sample < 4000; sample++)
                {
                    int ticks = BotLogic.ReactionTicks(
                        presets[i].ReactionMinSeconds,
                        presets[i].ReactionMaxSeconds, rng);
                    lo = Mathf.Min(lo, ticks);
                    hi = Mathf.Max(hi, ticks);
                    Assert.GreaterOrEqual(ticks * BotLogic.TickSeconds,
                        BotLogic.ReactionFloorSeconds - 0.0001f);
                    Assert.GreaterOrEqual(ticks * BotLogic.TickSeconds,
                        expected[i, 0] - 0.0001f, presets[i].DisplayName);
                    Assert.LessOrEqual(ticks * BotLogic.TickSeconds,
                        expected[i, 1] + 0.0001f, presets[i].DisplayName);
                }
                TestContext.Out.WriteLine("reaction {0}: {1:0.0000}-{2:0.0000} s",
                    presets[i].DisplayName, lo * BotLogic.TickSeconds,
                    hi * BotLogic.TickSeconds);
            }
            // A preset edited under the floor is floored, not obeyed.
            SeededRandom floor = new SeededRandom(1);
            for (int i = 0; i < 200; i++)
                Assert.GreaterOrEqual(
                    BotLogic.ReactionTicks(0.05f, 0.10f, floor) *
                        BotLogic.TickSeconds,
                    BotLogic.ReactionFloorSeconds - 0.0001f);
        }

        [Test]
        public void Case1_FirstShotNeverBeforeReaction_PreAimedOrNot()
        {
            BotConfig config = Config();
            WeaponData vandal = Weapon("Vandal");
            BotDifficultyPreset[] presets = Ladder();
            for (int i = 0; i < presets.Length; i++)
            {
                int worstSettle = 0;
                for (int bot = 0; bot < 200; bot++)
                {
                    int reaction;
                    int fired = BotSimulation.FirstShotTicks(config,
                        BotSkill.From(presets[i]), vandal, Seed, bot, 20f,
                        out reaction);
                    Assert.GreaterOrEqual(fired, reaction,
                        presets[i].DisplayName + " bot " + bot);
                    worstSettle = Mathf.Max(worstSettle, fired - reaction);
                }
                // Pre-aimed on the chest, the only delay past the
                // reaction is the aim settling inside the threshold
                // against its own noise: a tick or two, stated.
                TestContext.Out.WriteLine(
                    "first shot {0}: never before the reaction, worst " +
                    "settle {1} ticks", presets[i].DisplayName, worstSettle);
                // Patch v2 intent-part + Gaussian noise: worst
                // settle measured 8-14 ticks across the ladder
                // (aim moves from chest pre-aim to intent part
                // against its own noise). Bound 20 ticks = 156 ms
                // past reaction, still human, never before it.
                Assert.LessOrEqual(worstSettle, 20,
                    presets[i].DisplayName);
            }
        }

        // ---- 2. occlusion and hearing ------------------------------------

        [Test]
        public void Case2_WallBlocksEverything_AndQuietFeetMakeNoEvent()
        {
            BotConfig config = Config();
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject root = new GameObject("BotUnderTest");
            // A floor, since the shared motor: a bot with nothing
            // under it falls, exactly as the player would.
            GameObject floor = new GameObject("Floor");
            floor.transform.position = new Vector3(0f, -0.5f, 10f);
            floor.AddComponent<BoxCollider>().size =
                new Vector3(40f, 1f, 60f);
            try
            {
                wall.transform.position = new Vector3(0f, 2f, 10f);
                wall.transform.localScale = new Vector3(8f, 4f, 0.5f);
                GameObject body = new GameObject("Body");
                body.transform.SetParent(root.transform, false);
                TargetHealth health = body.AddComponent<TargetHealth>();
                BotAgent agent = root.AddComponent<BotAgent>();
                agent.Bind(null, 0, health, null, null, null);
                agent.Spawn(config, BotSkill.From(Preset("Expert")),
                    Weapon("Vandal"), Seed, new BotSpawn
                    {
                        Behavior = BotBehaviorKind.Standing,
                        Position = Vector3.zero,
                        Anchor = Vector3.zero,
                        Axis = Vector3.right,
                        Hide = Vector3.zero,
                        Goal = Vector3.zero,
                        FaceYaw = 0f,
                        WeaponsFree = true
                    }, 100f, 0, 1f, true, false);
                Physics.SyncTransforms();
                for (int tick = 1; tick <= 384; tick++)
                {
                    BotTickContext ctx = Context(new Vector3(0f, 0f, 20f),
                        tick, true);
                    agent.MoveTick(BotLogic.TickSeconds, ctx);
                    agent.CombatTick(BotLogic.TickSeconds, ctx);
                }
                Assert.IsFalse(agent.IsVisibleToBot, "seen through a wall");
                Assert.AreEqual(0, agent.Combat.ShotsFired, "fired at a wall");
                Assert.AreEqual(0f, agent.Combat.AimYaw, 0.001f,
                    "turned toward a player it cannot see");

                // Hearing off: a step changes nothing. Hearing on, a
                // running step turns the head roughly, never exactly.
                agent.OnFootstep(new Vector3(12f, 0f, 4f), false);
                for (int tick = 385; tick <= 512; tick++)
                    agent.CombatTick(BotLogic.TickSeconds,
                        Context(new Vector3(0f, 0f, 20f), tick, false));
                Assert.AreEqual(0f, agent.Combat.AimYaw, 0.001f,
                    "heard with hearing off");

                UnityEngine.Object.DestroyImmediate(wall);
                wall = null;
                Physics.SyncTransforms();
                for (int tick = 513; tick <= 1024; tick++)
                {
                    BotTickContext ctx = Context(new Vector3(0f, 0f, 20f),
                        tick, true);
                    agent.MoveTick(BotLogic.TickSeconds, ctx);
                    agent.CombatTick(BotLogic.TickSeconds, ctx);
                }
                Assert.IsTrue(agent.IsVisibleToBot, "wall gone, still blind");
                Assert.Greater(agent.Combat.ShotsFired, 0,
                    "wall gone, never fired");
            }
            finally
            {
                if (wall != null)
                    UnityEngine.Object.DestroyImmediate(wall);
                UnityEngine.Object.DestroyImmediate(floor);
                UnityEngine.Object.DestroyImmediate(root);
            }
            // The quiet stances generate no footstep event at all.
            Assert.IsFalse(FootstepLogic.PlayerAudible(true, false, true),
                "walking");
            Assert.IsFalse(FootstepLogic.PlayerAudible(true, true, false),
                "crouching");
            Assert.IsFalse(FootstepLogic.PlayerAudible(false, false, false),
                "airborne");
            Assert.IsTrue(FootstepLogic.PlayerAudible(true, false, false),
                "running");
            float accumulated = FootstepLogic.PlayerStrideMetres * 0.5f;
            for (int i = 0; i < 500; i++)
                Assert.IsFalse(FootstepLogic.Advance(ref accumulated, 0.02f,
                    false, FootstepLogic.PlayerStrideMetres),
                    "a quiet approach leaked a step");
        }

        private static BotTickContext Context(Vector3 player, long tick,
            bool hearing)
        {
            return new BotTickContext
            {
                PlayerRoot = player,
                PlayerYaw = 180f,
                PlayerAlive = true,
                Now = tick * BotLogic.TickSeconds,
                Tick = tick,
                HearingEnabled = hearing
            };
        }

        [Test]
        public void FieldOfView_IsThePlayers103Degrees()
        {
            BotConfig config = Config();
            Assert.AreEqual(103f, config.HorizontalFovDegrees, 0.001f);
            Vector3 eye = new Vector3(0f, 1.62f, 0f);
            Assert.IsTrue(BotLogic.InView(eye, 0f, 0f,
                new Vector3(0f, 1.62f, 20f), config), "dead ahead");
            Assert.IsFalse(BotLogic.InView(eye, 0f, 0f,
                new Vector3(0f, 1.62f, -20f), config), "behind");
            float edge = Mathf.Tan(51.5f * Mathf.Deg2Rad) * 20f;
            Assert.IsTrue(BotLogic.InView(eye, 0f, 0f,
                new Vector3(edge - 0.2f, 1.62f, 20f), config), "inside edge");
            Assert.IsFalse(BotLogic.InView(eye, 0f, 0f,
                new Vector3(edge + 0.5f, 1.62f, 20f), config), "outside edge");
            Assert.IsFalse(BotLogic.InView(eye, 0f, 0f,
                new Vector3(0f, 30f, 10f), config), "over the vertical limit");
            Assert.IsFalse(BotLogic.InView(eye, 0f, 0f,
                new Vector3(0f, 1.62f, config.SightRangeMetres + 5f), config),
                "past sight range");
        }

        // ---- 3. movement spread -------------------------------------------

        [Test]
        public void Case3_RunningSpreadDwarfsStanding_CounterStrafeRecovers()
        {
            WeaponData vandal = Weapon("Vandal");
            float running = SpreadModel.ComputeForSpeed(vandal,
                vandal.RunSpeed, true, false, 0, 0f).Total;
            float standing = SpreadModel.ComputeForSpeed(vandal, 0f, true,
                false, 0, 0f).Total;
            MovementErrorState error = new MovementErrorState();
            error.Tick(vandal, vandal.RunSpeed, true, false,
                BotLogic.TickSeconds);
            int ticks = 0;
            while (error.Current > 0.001f && ticks < 128)
            {
                error.Tick(vandal, 0f, true, false, BotLogic.TickSeconds);
                ticks++;
            }
            TestContext.Out.WriteLine(
                "Vandal running {0:0.000} deg, standing {1:0.000} deg, " +
                "movement error gone {2} ticks ({3:0.000} s) after the stop",
                running, standing, ticks, ticks * BotLogic.TickSeconds);
            Assert.AreEqual(6.25f, running, 0.01f);
            Assert.AreEqual(0.25f, standing, 0.01f);
            // No hidden recovery timer since 2026-12-16: the error is
            // the measured speed's, so the tick the feet stop is the
            // tick it is gone, and r = 0.25 is already accurate.
            Assert.AreEqual(1, ticks, "a recovery delay crept back in");
            error.Tick(vandal, vandal.RunSpeed * 0.25f, true, false,
                BotLogic.TickSeconds);
            Assert.AreEqual(0f, error.Current, 0.0001f, "r .25 is accurate");
            // And the gate is the measured speed: a counter-strafing
            // bot still moving does not fire, however long it looks.
            BotSkill skill = BotSkill.From(Preset("Expert"));
            skill.CounterStrafeProbability = 1f;
            BotCombatState combat = new BotCombatState();
            combat.Reset(Config(), skill, vandal, Seed, 0, 0f, 0f, false);
            int shots = Drive(combat, 20f, vandal.RunSpeed, 384);
            Assert.AreEqual(0, shots, "fired at a run it meant to stop from");
            Assert.Greater(Drive(combat, 20f, 0f, 384), 0,
                "stopped and still silent");
        }

        private static int Drive(BotCombatState combat, float distance,
            float speed, int ticks)
        {
            int shots = 0;
            for (int i = 0; i < ticks; i++)
            {
                BotCombatInput input = new BotCombatInput
                {
                    Eye = new Vector3(0f, 1.62f, 0f),
                    TargetRoot = new Vector3(0f, 0f, distance),
                    Visible = true,
                    TargetAlive = true,
                    WeaponsFree = true,
                    OwnSpeed = speed
                };
                BotShot shot;
                if (combat.Tick(input, BotLogic.TickSeconds, out shot))
                    shots++;
            }
            return shots;
        }

        // ---- 4. peek styles -------------------------------------------------

        private struct PeekShape
        {
            public float Max;
            public int Tries;
            public float HoldSeconds;
            public float OutSeconds;
        }

        /// <summary>The cycle fed a measured offset, as the agent
        /// feeds it: MovementLogic's own ground velocity and
        /// BotSteering's own wish, one dimension, no geometry. The
        /// collision half is the PlayMode test's; this proves the
        /// four styles are still four shapes on the new tables.</summary>
        private static PeekShape RunPeek(PeekTuning tuning, int seed)
        {
            MovementConfig movement = BotSimulation.DefaultMovement();
            PeekCycle cycle = new PeekCycle();
            cycle.Reset(tuning, seed);
            PeekShape shape = new PeekShape();
            Vector3 position = Vector3.zero;
            Vector3 velocity = Vector3.zero;
            for (int i = 0; i < 128 * 30; i++)
            {
                cycle.Tick(BotLogic.TickSeconds, position.x, velocity.x);
                bool arrived;
                Vector3 wish = BotSteering.WishFor(position,
                    new Vector3(cycle.TargetOffset, 0f, 0f), 0f, true,
                    5.4f, 5.4f, movement, out arrived);
                float magnitude;
                Vector3 direction = MovementLogic.ResolveWish(
                    new MovementInputSnapshot { WishDirection = wish },
                    out magnitude);
                DecelerationTier tier;
                DecelerationMode mode;
                velocity = MovementLogic.GroundVelocity(velocity, direction,
                    5.4f * magnitude, 5.4f, false, BotLogic.TickSeconds,
                    movement, out tier, out mode);
                position += velocity * BotLogic.TickSeconds;
                shape.Max = Mathf.Max(shape.Max, position.x);
                if (cycle.Phase == PeekPhase.Holding)
                    shape.HoldSeconds += BotLogic.TickSeconds;
                if (position.x > 0.3f)
                    shape.OutSeconds += BotLogic.TickSeconds;
            }
            shape.Tries = cycle.Tries;
            return shape;
        }

        [Test]
        public void Case4_FourPeeksAreFourShapes_AndTuningBites()
        {
            BotConfig config = Config();
            PeekShape wide = RunPeek(config.Wide, 123);
            PeekShape shoulder = RunPeek(config.Shoulder, 123);
            PeekShape jiggle = RunPeek(config.Jiggle, 123);
            PeekShape hold = RunPeek(config.HoldAngle, 123);
            TestContext.Out.WriteLine(
                "wide max {0:0.00} m tries {1} hold {2:0.0} s; shoulder " +
                "{3:0.00} m {4} {5:0.0} s; jiggle {6:0.00} m {7} {8:0.0} s; " +
                "hold {9:0.00} m {10} {11:0.0} s (30 s each)",
                wide.Max, wide.Tries, wide.HoldSeconds,
                shoulder.Max, shoulder.Tries, shoulder.HoldSeconds,
                jiggle.Max, jiggle.Tries, jiggle.HoldSeconds,
                hold.Max, hold.Tries, hold.HoldSeconds);
            Assert.Greater(wide.Max, jiggle.Max + 0.7f, "wide is widest");
            Assert.Greater(jiggle.Max, shoulder.Max, "jiggle past shoulder");
            Assert.Less(shoulder.Max, 0.85f, "a shoulder, not a body");
            Assert.Greater(jiggle.Tries, wide.Tries * 2, "jiggle is busy");
            Assert.Greater(hold.HoldSeconds, wide.HoldSeconds * 1.6f,
                "hold angle holds");
            Assert.Less(hold.Tries, jiggle.Tries / 3, "hold rarely cycles");
            // Parameters really drive it.
            PeekTuning doubled = new PeekTuning
            {
                ExposeMetres = config.Wide.ExposeMetres * 2f,
                HoldMinSeconds = config.Wide.HoldMinSeconds,
                HoldMaxSeconds = config.Wide.HoldMaxSeconds,
                HideMinSeconds = config.Wide.HideMinSeconds,
                HideMaxSeconds = config.Wide.HideMaxSeconds,
                PositionJitterMetres = 0f
            };
            Assert.Greater(RunPeek(doubled, 123).Max, wide.Max + 1.5f,
                "expose metres ignored");
        }

        // ---- 5 and 6. ladder and determinism --------------------------------

        [Test]
        public void Case5_LadderIsMonotone_FixedSeedsLargeSample()
        {
            BotConfig config = Config();
            WeaponData vandal = Weapon("Vandal");
            BotDifficultyPreset[] presets = Ladder();
            BotSimResult[] results = new BotSimResult[presets.Length];
            for (int i = 0; i < presets.Length; i++)
            {
                results[i] = BotSimulation.Run(config,
                    BotSkill.From(presets[i]), vandal, Seed, 300, 20f, 6f);
                TestContext.Out.WriteLine(
                    "ladder {0}: hit {1:0.000} ({2}/{3}), head {4}, kills " +
                    "{5}/300, mean kill {6:0.000} s (6 s cap), hash {7:x8}",
                    presets[i].DisplayName, results[i].HitProbability,
                    results[i].Hits, results[i].Shots, results[i].HeadHits,
                    results[i].Kills, results[i].MeanKillSeconds,
                    results[i].Hash);
            }
            for (int i = 0; i < presets.Length - 1; i++)
            {
                Assert.Less(results[i].HitProbability,
                    results[i + 1].HitProbability,
                    presets[i].DisplayName + " hit probability");
                Assert.Greater(results[i].MeanKillSeconds,
                    results[i + 1].MeanKillSeconds,
                    presets[i].DisplayName + " kill speed");
            }
        }

        [Test]
        public void Case6_SameSeedSameHash_DifferentSeedDifferent()
        {
            BotConfig config = Config();
            BotSkill hard = BotSkill.From(Preset("Hard"));
            WeaponData vandal = Weapon("Vandal");
            BotSimResult a = BotSimulation.Run(config, hard, vandal, Seed,
                60, 20f, 6f);
            BotSimResult b = BotSimulation.Run(config, hard, vandal, Seed,
                60, 20f, 6f);
            BotSimResult c = BotSimulation.Run(config, hard, vandal, 777,
                60, 20f, 6f);
            TestContext.Out.WriteLine(
                "hash {0:x8} == {1:x8}, other seed {2:x8}, rng draws {3}",
                a.Hash, b.Hash, c.Hash, a.RngDraws);
            Assert.AreEqual(a.Hash, b.Hash);
            Assert.AreEqual(a.Shots, b.Shots);
            Assert.AreEqual(a.RngDraws, b.RngDraws);
            Assert.AreNotEqual(a.Hash, c.Hash);
        }

        // ---- 7. logic performance ---------------------------------------------

        [Test]
        public void Case7_FiftyBotsLogicTimingAndAllocation()
        {
            BotConfig config = Config();
            WeaponData vandal = Weapon("Vandal");
            BotCombatState[] bots = new BotCombatState[50];
            for (int i = 0; i < bots.Length; i++)
            {
                bots[i] = new BotCombatState();
                bots[i].Reset(config, BotSkill.From(Preset("Hard")), vandal,
                    Seed, i, 10f, 0f, false);
            }
            // Warm the JIT and every lazy path before measuring.
            LogicTicks(bots, 256);
            long heapBefore = GC.GetTotalMemory(true);
            Stopwatch watch = Stopwatch.StartNew();
            int shots = LogicTicks(bots, 1280); // ten seconds of fight
            watch.Stop();
            long allocated = GC.GetTotalMemory(false) - heapBefore;
            double perTickMs = watch.Elapsed.TotalMilliseconds / 1280.0;
            TestContext.Out.WriteLine(
                "50 bots logic only (not rendering): {0:0.0} ms for 1280 " +
                "ticks, {1:0.000} ms a tick, {2} shots, heap delta {3} bytes",
                watch.Elapsed.TotalMilliseconds, perTickMs, shots, allocated);
            Assert.Greater(shots, 0, "fifty bots and no fight");
            // A 128 Hz tick has 7.8 ms; the combat logic for the whole
            // pool must be a small fraction of it even in the editor.
            Assert.Less(perTickMs, 2.0, "logic tick too slow");
            Assert.Less(allocated, 256 * 1024,
                "the hot path allocated: " + allocated + " bytes");
        }

        private static int LogicTicks(BotCombatState[] bots, int ticks)
        {
            int shots = 0;
            for (int tick = 0; tick < ticks; tick++)
            {
                for (int i = 0; i < bots.Length; i++)
                {
                    BotCombatInput input = new BotCombatInput
                    {
                        Eye = new Vector3(i * 0.7f - 17f, 1.62f, 0f),
                        TargetRoot = new Vector3(
                            Mathf.Sin(tick * 0.01f) * 4f, 0f, 20f),
                        Visible = true,
                        TargetAlive = true,
                        WeaponsFree = true,
                        OwnSpeed = (i % 3) * 1.5f
                    };
                    BotShot shot;
                    if (bots[i].Tick(input, BotLogic.TickSeconds, out shot))
                        shots++;
                }
            }
            return shots;
        }

        // ---- the rules around them ---------------------------------------------

        [Test]
        public void PlayerBody_HasTheBotsOwnZones()
        {
            BotConfig config = Config();
            Vector3 root = new Vector3(0f, 0f, 20f);
            HitZone zone;
            float distance;
            Assert.IsTrue(PlayerBody.TryRaycast(new Vector3(0f, 1.638f, 0f),
                Vector3.forward, root, 180f, false, config, out zone,
                out distance));
            Assert.AreEqual(HitZone.Head, zone);
            Assert.IsTrue(PlayerBody.TryRaycast(new Vector3(0f, 1.134f, 0f),
                Vector3.forward, root, 180f, false, config, out zone,
                out distance));
            Assert.AreEqual(HitZone.Body, zone);
            Assert.IsTrue(PlayerBody.TryRaycast(new Vector3(0.13f, 0.405f, 0f),
                Vector3.forward, root, 180f, false, config, out zone,
                out distance));
            Assert.AreEqual(HitZone.Legs, zone);
            Assert.IsFalse(PlayerBody.TryRaycast(new Vector3(2f, 1.134f, 0f),
                Vector3.forward, root, 180f, false, config, out zone,
                out distance), "a metre wide is a miss");
            // The old 2.00 m head line is over the 1.8 m capsule now.
            Assert.IsFalse(PlayerBody.TryRaycast(new Vector3(0f, 1.82f, 0f),
                Vector3.forward, root, 180f, false, config, out zone,
                out distance), "head top is not the capsule");
            Assert.AreEqual(0.90f, HumanoidHitboxes.ActorScale(1.8f), 0.0001f);
            Assert.AreEqual(0.65f, HumanoidHitboxes.ActorScale(1.3f), 0.0001f);
            // Crouched, the standing head line passes over.
            Assert.IsFalse(PlayerBody.TryRaycast(new Vector3(0f, 1.638f, 0f),
                Vector3.forward, root, 180f, true, config, out zone,
                out distance), "crouch did not lower the head");
            // Operator numbers through the shared calculator.
            WeaponData op = Weapon("Operator");
            Assert.AreEqual(255, DamageCalculator.GetDamage(op, HitZone.Head, 20f));
            Assert.AreEqual(150, DamageCalculator.GetDamage(op, HitZone.Body, 20f));
            Assert.AreEqual(120, DamageCalculator.GetDamage(op, HitZone.Legs, 20f));
        }

        [Test]
        public void BurstBands_OperatorScope_KnifeRange_Reload()
        {
            BotConfig config = Config();
            WeaponData vandal = Weapon("Vandal");
            SeededRandom rng = new SeededRandom(9);
            Assert.AreEqual(vandal.MagazineSize,
                BurstPlanner.PlanShots(config, vandal, 6f, rng), "close spray");
            for (int i = 0; i < 100; i++)
            {
                int mid = BurstPlanner.PlanShots(config, vandal, 18f, rng);
                Assert.GreaterOrEqual(mid, 3);
                Assert.LessOrEqual(mid, 5);
            }
            Assert.AreEqual(1, BurstPlanner.PlanShots(config, vandal, 40f, rng),
                "far taps");

            BotSkill expert = BotSkill.From(Preset("Expert"));
            BotCombatState op = new BotCombatState();
            op.Reset(config, expert, Weapon("Operator"), Seed, 0, 0f, 0f, false);
            int reaction = 0;
            int fired = -1;
            for (int tick = 0; tick < 512 && fired < 0; tick++)
            {
                if (Drive(op, 30f, 0f, 1) > 0)
                    fired = tick;
                reaction = op.LastReactionTicks;
            }
            Assert.Greater(fired, reaction + 40,
                "the Operator fired without scoping and settling");

            BotCombatState knife = new BotCombatState();
            knife.Reset(config, expert, Weapon("Knife"), Seed, 0, 0f, 0f, false);
            Assert.AreEqual(0, Drive(knife, 10f, 0f, 256), "knife at 10 m");
            Assert.Greater(Drive(knife, 1.2f, 0f, 256), 0, "knife in reach");

            BotCombatState sheriff = new BotCombatState();
            sheriff.Reset(config, expert, Weapon("Sheriff"), Seed, 0, 0f, 0f,
                false);
            bool sawReload = false;
            for (int tick = 0; tick < 128 * 12; tick++)
            {
                Drive(sheriff, 6f, 0f, 1);
                sawReload |= sheriff.Reloading;
            }
            Assert.IsTrue(sawReload, "an empty magazine never reloaded");
        }

        [Test]
        public void Waypoints_SettingsAndOldHistory()
        {
            Vector3[] nodes =
            {
                new Vector3(0f, 0f, 0f), new Vector3(5f, 0f, 0f),
                new Vector3(5f, 0f, 5f), new Vector3(0f, 0f, 5f)
            };
            int[][] edges =
            {
                new[] { 1 }, new[] { 0, 2 }, new[] { 1, 3 }, new[] { 2 }
            };
            WaypointGraph graph = new WaypointGraph(nodes, edges);
            int[] path = new int[WaypointGraph.MaxNodes];
            Assert.AreEqual(4, graph.FindPath(0, 3, path));
            Assert.AreEqual(0, path[0]);
            Assert.AreEqual(3, path[3]);

            BotRunSettings junk = new BotRunSettings
            {
                count = 9999, distanceMetres = -4f, difficulty = 99,
                weapon = -2, behavior = 99, reactionOverride = 0.01f
            };
            junk.Normalize(50);
            Assert.AreEqual(50, junk.count);
            Assert.AreEqual(20f, junk.distanceMetres, 0.001f);
            Assert.AreEqual(0.16f, junk.reactionOverride, 0.0001f,
                "an override under the floor");

            HistoryFile old;
            Assert.IsTrue(HistoryStore.TryParse(
                "{\"version\":1,\"sessions\":[{\"mode\":\"Range\"," +
                "\"modeId\":0,\"score\":500,\"kills\":5}]}", out old));
            Assert.AreEqual(0, old.sessions[0].botDetailVersion);
            Assert.AreEqual(-1f, old.sessions[0].meanTtkSeconds, 0.0001f);
            Assert.AreEqual(500, old.sessions[0].score);
        }

        [Test]
        public void Assets_SayWhatTheDefaultsSay()
        {
            BotDifficultyPreset[] presets =
            {
                Preset("Easy"), Preset("Medium"), Preset("Hard"),
                Preset("Expert"), Preset("Master"), Preset("Apex"), Preset("Custom")
            };
            float[] noise = { 1.6f, 1.1f, 0.75f, 0.5f, 0.35f, 0.22f, 1.1f };
            float[] head = { 0.04f, 0.14f, 0.25f, 0.30f, 0.33f, 0.36f, 0.14f };
            BotDifficultyChoice[] choices =
            {
                BotDifficultyChoice.Easy, BotDifficultyChoice.Medium,
                BotDifficultyChoice.Hard, BotDifficultyChoice.Expert,
                BotDifficultyChoice.Master, BotDifficultyChoice.Apex,
                BotDifficultyChoice.Custom
            };
            for (int i = 0; i < presets.Length; i++)
            {
                BotDifficultyPreset expected = BotDefaults.Fill(
                    ScriptableObject.CreateInstance<BotDifficultyPreset>(),
                    choices[i]);
                Assert.AreEqual(expected.TurnSpeedDegrees,
                    presets[i].TurnSpeedDegrees, 0.001f, presets[i].DisplayName);
                Assert.AreEqual(noise[i], presets[i].AimNoiseDegrees, 0.001f);
                Assert.AreEqual(head[i], presets[i].HeadTendency, 0.001f);
                Assert.Less(presets[i].RecoilControlFactor, 1f,
                    "perfect recoil control is not a difficulty");
                UnityEngine.Object.DestroyImmediate(expected);
            }
            BotConfig config = Config();
            Assert.AreEqual(50, config.PoolCapacity);
            Assert.AreEqual(1f, config.DefaultRespawnSeconds, 0.001f);
            Assert.LessOrEqual(config.PerceptionIntervalTicks, 2);
            Assert.AreEqual(20f, config.HearingRangeMetres, 0.001f,
                "the asset, not only the code default, hears 20 m");
        }
    }
}
