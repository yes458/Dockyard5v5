using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Bots on the shared kinematic motor against real geometry
    /// (2026-12-16): the same commands through the player's input
    /// shape and a bot's, quiet walk / crouch / hitbox scale, cover
    /// that blocks, tagging through TargetHealth's bullet source,
    /// 20 m hearing, a ladder climbed and not fired from, waypoint
    /// and NavMesh planning feeding the one controller, actors that
    /// cannot pass through each other, and fifty bots' query count.
    /// Hand-ticked at 128 Hz like MovementRuntimeTests; the NavMesh
    /// test yields frames because path answers are asynchronous.
    /// Frame times are the -botPerf probe's, never this file's.
    /// </summary>
    public sealed class BotMovementRuntimeTests
    {
        private const float Dt = 1f / 128f;
        private MovementConfig _movement;
        private BotConfig _config;
        private WeaponData _weapon;
        private GameObject _root;
        private int _nextIndex;

        [SetUp]
        public void SetUp()
        {
            _movement = ScriptableObject.CreateInstance<MovementConfig>();
            _movement.EnsureDefaults();
            _config = ScriptableObject.CreateInstance<BotConfig>();
            _weapon = ScriptableObject.CreateInstance<WeaponData>();
            _weapon.Category = WeaponCategory.Primary;
            _weapon.FireMode = WeaponFireMode.Automatic;
            _weapon.AimMode = WeaponAimMode.Ads;
            _weapon.Range = 80f;
            _weapon.FireRate = 10f;
            _weapon.MagazineSize = 25;
            _weapon.ReloadTime = 2f;
            _weapon.RunSpeed = 5.4f;
            _weapon.WalkSpeed = 3.24f;
            _weapon.CrouchSpeed = 2.7f;
            _weapon.RunMovementSpread = 6f;
            _weapon.AirborneSpread = 7f;
            _weapon.StandingSpreadMultiplier = 1f;
            _weapon.CrouchSpreadMultiplier = 0.85f;
            _weapon.AdsTime = 0.25f;
            _weapon.AdsSpreadMultiplier = 0.65f;
            _weapon.AdsMoveSpeedMultiplier = 0.74f;
            _weapon.AdsMoveSlowEnabled = true;
            _weapon.DamageRanges = new[] { new DamageRange(999f, 160, 40, 34) };
            _root = new GameObject("BotMovementTest");
            _nextIndex = 0;
            MovementWorld.Clear();
            Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(160f, 1f, 80f));
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            MovementWorld.Clear();
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_weapon);
            Object.DestroyImmediate(_config);
            Object.DestroyImmediate(_movement);
            Physics.SyncTransforms();
        }

        private GameObject Box(string name, Vector3 centre, Vector3 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.position = centre;
            go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        private BotAgent Bot(Vector3 at, BotBehaviorKind behavior,
            WaypointGraph graph = null, bool useNavMesh = false)
        {
            GameObject go = new GameObject("Bot" + _nextIndex);
            go.transform.SetParent(_root.transform, false);
            GameObject body = new GameObject("Body");
            body.transform.SetParent(go.transform, false);
            TargetHealth health = body.AddComponent<TargetHealth>();
            BotAgent agent = go.AddComponent<BotAgent>();
            agent.Bind(null, _nextIndex++, health, null, null, null);
            agent.SetMovementConfig(_movement);
            agent.Spawn(_config, BotSkill.From(null), _weapon, 20261216,
                new BotSpawn
                {
                    Behavior = behavior,
                    Position = at,
                    Anchor = at,
                    Axis = Vector3.right,
                    Hide = at,
                    Goal = at,
                    FaceYaw = 90f,
                    Graph = graph,
                    UseNavMesh = useNavMesh,
                    WeaponsFree = true
                }, 100f, 0, 1f, true, false);
            return agent;
        }

        private static BotTickContext Context(long tick, Vector3 player)
        {
            return new BotTickContext
            {
                PlayerRoot = player,
                PlayerYaw = 180f,
                PlayerAlive = true,
                Now = tick * Dt,
                Tick = tick,
                HearingEnabled = true
            };
        }

        private static void Tick(BotAgent bot, int ticks, long from = 1)
        {
            for (int i = 0; i < ticks; i++)
                bot.MoveTick(Dt, Context(from + i, new Vector3(0f, 0f, -60f)));
        }

        [Test]
        public void SameCommands_PlayerInputAndBotInput_OneTrajectory()
        {
            Box("Step", new Vector3(6f, 0.2f, 0f), new Vector3(4f, 0.4f, 30f));
            Physics.SyncTransforms();
            Vector3 player = RunScript(new ManualMovementInput(), 0, -6f);
            Vector3 bot = RunScript(null, 1000, 6f);
            Debug.Log("same commands: player " + player + ", bot " + bot);
            Assert.AreEqual(player.x, bot.x, 0.001f,
                "one motor, one trajectory, whoever holds the keys");
            Assert.AreEqual(player.y, bot.y, 0.001f);
        }

        /// <summary>A script with a run, a step, a jump, a counter-
        /// strafe, a quiet walk, a crouch and a tag in it. A null
        /// manual input means the bot's own BotMovementInput.</summary>
        private Vector3 RunScript(ManualMovementInput manual, int actorId,
            float z)
        {
            BotMovementInput botInput = new BotMovementInput();
            KinematicMotor motor = new KinematicMotor(_movement, actorId,
                manual != null ? (IMovementInput)manual : botInput);
            motor.SetWeaponProfile(_weapon.MovementProfile(0f));
            motor.Teleport(new Vector3(0f, 0.02f, z));
            for (int tick = 0; tick < 640; tick++)
            {
                MovementInputSnapshot snapshot = new MovementInputSnapshot();
                if (tick >= 16 && tick < 220)
                    snapshot.WishDirection = Vector3.right;
                else if (tick < 300)
                    snapshot.WishDirection = Vector3.left;
                else if (tick < 430)
                {
                    snapshot.WishDirection = Vector3.right;
                    snapshot.Walk = true;
                }
                else if (tick < 560)
                {
                    snapshot.WishDirection = Vector3.right;
                    snapshot.Crouch = true;
                }
                if (tick == 470)
                    motor.ApplyTagging(false);
                if (manual != null)
                {
                    manual.Held = snapshot;
                    if (tick == 150)
                        manual.PressJump();
                }
                else
                {
                    botInput.Set(snapshot);
                    if (tick == 150)
                        botInput.PressJump();
                }
                motor.Tick(Dt);
            }
            return motor.SimulationPosition;
        }

        [Test]
        public void Bot_QuietWalkCrouchAndHitboxScale_AreTheMotors()
        {
            BotAgent bot = Bot(new Vector3(-20f, 0.02f, 0f),
                BotBehaviorKind.External);
            int steps = 0;
            bot.Motor.OnFootstep += step => steps++;
            bot.DirectTo(new Vector3(20f, 0f, 0f), 0f, true, true);
            Tick(bot, 256);
            Assert.AreEqual(3.24f, bot.Speed, 0.05f, "quiet walk is .6 of run");
            Assert.AreEqual(0, steps, "and silent");
            Assert.AreEqual(0.467f, bot.Motor.MovementErrorCoefficient, 0.01f,
                "quiet is not accurate, for a bot either");

            bot.DirectTo(new Vector3(20f, 0f, 0f), 0f, true, false, true);
            Tick(bot, 256, 300);
            Assert.IsTrue(bot.Motor.IsCrouching);
            Assert.AreEqual(1.3f, bot.Motor.CapsuleHeight, 0.01f);
            Assert.AreEqual(2.7f, bot.Speed, 0.05f, "crouch is .5 of run");
            Assert.AreEqual(1.3f / 2.0f, bot.Health.transform.localScale.y,
                0.005f, "authored 2.0 m body on the 1.3 m capsule");
            Assert.AreEqual(1.1f, bot.Motor.EyeHeight, 0.01f);
        }

        [Test]
        public void Bot_CoverBlocks_BlockedJumpsOnce_NeverThrough()
        {
            Box("Wall", new Vector3(4f, 1.5f, 0f), new Vector3(0.5f, 3f, 10f));
            Physics.SyncTransforms();
            BotAgent bot = Bot(new Vector3(0f, 0.02f, 0f),
                BotBehaviorKind.External);
            bot.DirectTo(new Vector3(10f, 0f, 0f));
            float highest = 0f;
            for (int tick = 1; tick <= 128 * 4; tick++)
            {
                bot.MoveTick(Dt, Context(tick, new Vector3(0f, 0f, -60f)));
                highest = Mathf.Max(highest, bot.SimulationPosition.y);
                Assert.Less(bot.SimulationPosition.x, 3.75f,
                    "through the wall at tick " + tick);
            }
            Assert.Greater(highest, 0.4f,
                "blocked, so it jumped - the player's jump, not a climb");
        }

        [Test]
        public void Bot_TaggingThroughTargetHealth_StandardAndThroughWall()
        {
            BotAgent direct = Bot(new Vector3(-20f, 0.02f, -4f),
                BotBehaviorKind.External);
            BotAgent wall = Bot(new Vector3(-20f, 0.02f, 4f),
                BotBehaviorKind.External);
            direct.DirectTo(new Vector3(30f, 0f, -4f));
            wall.DirectTo(new Vector3(30f, 0f, 4f));
            Tick(direct, 192);
            Tick(wall, 192);
            Assert.Greater(direct.Speed, 5f, "at a run before the hit");
            TargetDamageResult result;
            direct.Health.ApplyDamage(20, HitZone.Body, BulletSource.Direct,
                out result);
            wall.Health.ApplyDamage(20, HitZone.Body,
                BulletSource.Penetrating, out result);
            Tick(direct, 16, 300);
            Tick(wall, 16, 300);
            Debug.Log("tagged speeds: direct " + direct.Speed +
                ", through-wall interface " + wall.Speed);
            Assert.Less(direct.Speed, 5.4f * 0.45f, "about 30% remains");
            Assert.Greater(wall.Speed, 5.4f * 0.6f,
                "the through-wall seam keeps about 75% (no wall bullet " +
                "exists yet; this is the interface, stated)");
            Assert.Less(wall.Speed, 5.4f * 0.9f);
        }

        [Test]
        public void Bot_HearingIsTwentyMetres()
        {
            BotAgent bot = Bot(Vector3.zero + Vector3.up * 0.02f,
                BotBehaviorKind.Standing);
            Tick(bot, 16);
            float yaw = bot.Combat.AimYaw;
            bot.OnFootstep(new Vector3(18f, 0f, 18f), true); // 25.5 m
            for (int tick = 20; tick < 148; tick++)
                bot.CombatTick(Dt, Context(tick, new Vector3(0f, 0f, -60f)));
            Assert.AreEqual(yaw, bot.Combat.AimYaw, 0.5f,
                "a step past 20 m turns nothing");
            bot.OnFootstep(new Vector3(10f, 0f, 10f), true); // 14.1 m
            for (int tick = 200; tick < 456; tick++)
                bot.CombatTick(Dt, Context(tick, new Vector3(0f, 0f, -60f)));
            Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(yaw, bot.Combat.AimYaw)),
                5f, "inside 20 m the head turns, roughly");
        }

        [Test]
        public void Bot_LadderClimbedNotFiredFrom()
        {
            GameObject go = new GameObject("Ladder");
            go.transform.SetParent(_root.transform, false);
            go.AddComponent<LadderVolume>().Configure(new Vector3(2f, 0f, 0f),
                3f, Vector3.left, 0.35f, new Vector3(2.6f, 3f, 0f));
            Box("Top", new Vector3(4f, 2.5f, 0f), new Vector3(3.6f, 1f, 6f));
            Physics.SyncTransforms();
            try
            {
                BotAgent bot = Bot(new Vector3(0.5f, 0.02f, 0f),
                    BotBehaviorKind.External);
                bot.DirectTo(new Vector3(2.6f, 3f, 0f));
                bool wasOnLadder = false;
                bool couldFireOnLadder = false;
                for (int tick = 1; tick <= 128 * 5; tick++)
                {
                    bot.MoveTick(Dt, Context(tick, new Vector3(0f, 0f, -60f)));
                    wasOnLadder |= bot.Motor.IsOnLadder;
                    couldFireOnLadder |= bot.Motor.IsOnLadder && bot.Motor.CanFire;
                }
                Assert.IsTrue(wasOnLadder, "the directed goal climbed it");
                Assert.IsFalse(couldFireOnLadder, "hands on the rungs");
                Assert.AreEqual(3f, bot.SimulationPosition.y, 0.15f,
                    "and flipped over the top, y=" + bot.SimulationPosition.y);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Bot_WaypointsAroundCover_SameController()
        {
            Box("Wall", new Vector3(4f, 1.5f, 0f), new Vector3(0.5f, 3f, 8f));
            Physics.SyncTransforms();
            Vector3[] nodes =
            {
                new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 7f),
                new Vector3(8f, 0f, 7f), new Vector3(8f, 0f, 0f)
            };
            int[][] edges =
            {
                new[] { 1 }, new[] { 0, 2 }, new[] { 1, 3 }, new[] { 2 }
            };
            BotAgent bot = Bot(new Vector3(0f, 0.02f, 0f),
                BotBehaviorKind.External, new WaypointGraph(nodes, edges));
            bot.DirectTo(nodes[3]);
            Tick(bot, 128 * 8);
            Assert.AreEqual(BotPlanKind.Waypoint, bot.Planner.Kind);
            Assert.Less(Vector3.Distance(
                    new Vector3(bot.SimulationPosition.x, 0f,
                        bot.SimulationPosition.z), nodes[3]), 0.3f,
                "around the wall and planted, at " + bot.SimulationPosition);
        }

        [UnityTest]
        public IEnumerator Bot_NavMeshPlansOnly_MotorWalksAround()
        {
            if (NavMesh.GetSettingsCount() == 0)
                Assert.Ignore("no NavMesh agent type in this project");
            GameObject wall = Box("NavWall", new Vector3(0f, 1.5f, 0f),
                new Vector3(0.5f, 3f, 8f));
            Mesh floorMesh = Resources.GetBuiltinResource<Mesh>("Plane.fbx");
            Mesh cubeMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Mesh,
                    sourceObject = floorMesh,
                    transform = Matrix4x4.TRS(Vector3.zero, Quaternion.identity,
                        new Vector3(40f, 1f, 40f)), // Plane.fbx is 1x1 m, measured
                    area = 0
                },
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Mesh,
                    sourceObject = cubeMesh,
                    transform = Matrix4x4.TRS(new Vector3(0f, 1.5f, 0f),
                        Quaternion.identity, new Vector3(0.5f, 3f, 8f)),
                    area = 0
                }
            };
            NavMeshBuildSettings settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = 0.35f;
            settings.agentHeight = 1.8f;
            settings.agentClimb = 0.35f;
            settings.agentSlope = 45f;
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(settings,
                sources, new Bounds(Vector3.zero, new Vector3(40f, 8f, 40f)),
                Vector3.zero, Quaternion.identity);
            Assert.IsNotNull(data, "the test mesh baked");
            NavMeshDataInstance instance = NavMesh.AddNavMeshData(data);
            Physics.SyncTransforms();
            try
            {
                BotAgent bot = Bot(new Vector3(-7f, 0.02f, 0f),
                    BotBehaviorKind.External, null, true);
                bot.DirectTo(new Vector3(7f, 0f, 0f));
                Assert.IsNotNull(bot.Planner.Agent);
                Assert.IsFalse(bot.Planner.Agent.updatePosition,
                    "the agent must not drive the transform");
                Assert.IsFalse(bot.Planner.Agent.updateRotation);
                Assert.AreEqual(ObstacleAvoidanceType.NoObstacleAvoidance,
                    bot.Planner.Agent.obstacleAvoidanceType,
                    "actor capsules are the one avoidance");
                // A barrier switch is waited out before any query.
                bot.NotifyNavMeshChanged();
                Assert.AreEqual(BotPlanStatus.Settling, bot.Planner.Status);
                yield return null;
                yield return null;
                yield return null;
                NavMeshPath probePath = new NavMeshPath();
                bool probeOk = NavMesh.CalculatePath(new Vector3(-7f, 0.06f, 0f),
                    new Vector3(7f, 0.06f, 0f), NavMesh.AllAreas, probePath);
                string probeText = "NavMesh probe calc=" + probeOk + " status=" +
                    probePath.status + " corners=" + probePath.corners.Length;
                foreach (Vector3 c in probePath.corners) probeText += " " + c;
                NavMeshHit sample;
                probeText += " sampleZ5=" + NavMesh.SamplePosition(
                    new Vector3(0f, 0f, 5f), out sample, 1f, NavMesh.AllAreas) +
                    " " + sample.position;
                probeText += " sampleGoal=" + NavMesh.SamplePosition(
                    new Vector3(7f, 0f, 0f), out sample, 2f, NavMesh.AllAreas) +
                    " " + sample.position;
                probeText += " floorBounds=" + floorMesh.bounds.size + " type=" + settings.agentTypeID + " voxel=" + settings.voxelSize + " tile=" + settings.tileSize + " minRegion=" + settings.minRegionArea + " agentOn=" + bot.Planner.Agent.isOnNavMesh + " agentType=" + bot.Planner.Agent.agentTypeID + " sample0=" + NavMesh.SamplePosition(new Vector3(-1f,0f,0f), out sample, 2f, NavMesh.AllAreas) + " " + sample.position;
                Debug.Log(probeText);

                for (int tick = 1; tick <= 128 * 10; tick++)
                {
                    bot.MoveTick(Dt, Context(tick, new Vector3(0f, 0f, -60f)));
                    Assert.IsTrue(
                        Mathf.Abs(bot.SimulationPosition.x) > 0.55f ||
                        Mathf.Abs(bot.SimulationPosition.z) > 4f ||
                        bot.SimulationPosition.x < 0f,
                        "never inside the wall, tick " + tick + " at " +
                        bot.SimulationPosition);
                    if (tick % 16 == 0)
                        yield return null; // path answers are asynchronous
                }
                Debug.Log("NavMesh bot ended at " + bot.SimulationPosition +
                    ", status " + bot.Planner.Status + ", queries " +
                    bot.Planner.Queries + ", " + bot.Planner.CornerReport());
                Assert.Greater(bot.SimulationPosition.x, 6f,
                    "planned around the wall and walked it on the motor");
                Assert.Less(bot.Planner.Queries, 60,
                    "planning at the replan rate, not a query a tick");
            }
            finally
            {
                instance.Remove();
                Object.DestroyImmediate(data);
                Object.DestroyImmediate(wall);
            }
        }

        [Test]
        public void Bots_CannotPassThroughEachOther()
        {
            BotAgent a = Bot(new Vector3(-4f, 0.02f, 0f),
                BotBehaviorKind.External);
            BotAgent b = Bot(new Vector3(4f, 0.02f, 0f),
                BotBehaviorKind.External);
            a.DirectTo(new Vector3(8f, 0f, 0f));
            b.DirectTo(new Vector3(-8f, 0f, 0f));
            for (int tick = 1; tick <= 128 * 3; tick++)
            {
                a.MoveTick(Dt, Context(tick, new Vector3(0f, 0f, -60f)));
                b.MoveTick(Dt, Context(tick, new Vector3(0f, 0f, -60f)));
                MovementWorld.ResolveActorCollisions();
                Vector3 gap = b.SimulationPosition - a.SimulationPosition;
                gap.y = 0f;
                Assert.Greater(gap.magnitude, 0.6f,
                    "capsules overlapped at tick " + tick);
            }
        }

        [Test]
        public void FiftyBots_QueryCountAndNoSaturation()
        {
            List<BotAgent> bots = new List<BotAgent>();
            for (int i = 0; i < 50; i++)
                bots.Add(Bot(new Vector3(-30f + (i % 10) * 6f, 0.02f,
                        -15f + (i / 10) * 7f), BotBehaviorKind.Strafe));
            for (int tick = 1; tick <= 64; tick++) // warm the caches
                for (int i = 0; i < bots.Count; i++)
                    bots[i].MoveTick(Dt, Context(tick, new Vector3(0f, 0f, -60f)));
            KinematicMotor.ResetDiagnostics();
            const int ticks = 256;
            for (int tick = 1; tick <= ticks; tick++)
            {
                for (int i = 0; i < bots.Count; i++)
                    bots[i].MoveTick(Dt, Context(tick, new Vector3(0f, 0f, -60f)));
                MovementWorld.ResolveActorCollisions();
            }
            double perBotTick = KinematicMotor.TotalQueries /
                (double)(ticks * bots.Count);
            Debug.Log("50 bots, " + ticks + " ticks: " +
                KinematicMotor.TotalQueries + " motor queries (" +
                perBotTick.ToString("0.00") + " a bot a tick, " +
                (KinematicMotor.TotalQueries / (double)ticks).ToString("0") +
                " a tick), saturations " + KinematicMotor.BufferSaturations +
                ", overflow " + KinematicMotor.OverflowQueries +
                ", failures " + KinematicMotor.SaturationFailures +
                ". Queries, not frame time: that is the -botPerf probe " +
                "in a rendered build, and the old 50-bot P99 does not " +
                "carry over to motors that collide.");
            Assert.AreEqual(0L, KinematicMotor.SaturationFailures);
            Assert.Less(perBotTick, 12.0, "query count ran away");
            Assert.Greater(perBotTick, 1.0, "the motors really queried");
        }
    }
}
