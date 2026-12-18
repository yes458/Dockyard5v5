using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The pure half of bot movement on the shared motor (2026-12-16):
    /// steering arithmetic against the motor's own tables, the
    /// waypoint planner naming points and nothing else, a peek that
    /// cannot arrive, and the combat gates the agent fills from its
    /// motor (airborne, ladder fire block). Geometry, NavMesh and
    /// fifty bots are the PlayMode test's.
    /// </summary>
    public sealed class BotMovementTests
    {
        private static MovementConfig Movement()
        {
            return BotSimulation.DefaultMovement();
        }

        [Test]
        public void Steering_StoppingDistanceIsTheMotorsOwnTables()
        {
            MovementConfig movement = Movement();
            // Release-and-walk from r = 1, band integrals by hand:
            // (.39..) (1-.61^2)/12 + (.61^2-.25^2)/16 + .25^2/8.4
            // = 0.07909 ratio-seconds, x 5.4 = 0.427 m.
            Assert.AreEqual(0.427f, BotSteering.StoppingDistance(1f,
                DecelerationMode.ReleaseWalk, 5.4f, movement), 0.002f);
            float counter = BotSteering.StoppingDistance(1f,
                DecelerationMode.CounterStrafe, 5.4f, movement);
            Assert.Less(counter, 0.427f, "a counter-strafe stops shorter");
            // The inverse really inverts, all the way down.
            float[] metres = { 0.02f, 0.1f, 0.25f, 0.427f };
            for (int i = 0; i < metres.Length; i++)
            {
                float speed = BotSteering.SpeedForStoppingDistance(
                    metres[i], 5.4f, movement);
                Assert.AreEqual(metres[i], BotSteering.StoppingDistance(
                    speed / 5.4f, DecelerationMode.ReleaseWalk, 5.4f,
                    movement), 0.004f, metres[i] + " m");
            }
            // Far away the wish is whole; close in it is the braking
            // fraction; inside the radius, arrived and no keys.
            bool arrived;
            Vector3 far = BotSteering.WishFor(Vector3.zero,
                new Vector3(10f, 0f, 0f), 0f, true, 5.4f, 5.4f, movement,
                out arrived);
            Assert.IsFalse(arrived);
            Assert.AreEqual(1f, far.magnitude, 0.001f);
            Vector3 near = BotSteering.WishFor(Vector3.zero,
                new Vector3(0.15f, 0f, 0f), 0f, true, 5.4f, 5.4f, movement,
                out arrived);
            Assert.Less(near.magnitude, 0.8f, "braking, not charging");
            BotSteering.WishFor(Vector3.zero, new Vector3(0.02f, 0f, 0f),
                0f, true, 5.4f, 5.4f, movement, out arrived);
            Assert.IsTrue(arrived);
            // A counter-strafe is reverse input; a release is nothing;
            // and the counter lets go before it accelerates backwards.
            Assert.AreEqual(-1f, BotSteering.StopWish(
                new Vector3(5.4f, 0f, 0f), true).x, 0.001f);
            Assert.AreEqual(Vector3.zero, BotSteering.StopWish(
                new Vector3(5.4f, 0f, 0f), false));
            Assert.AreEqual(Vector3.zero, BotSteering.StopWish(
                new Vector3(0.2f, 0f, 0f), true));
        }

        [Test]
        public void WaypointPlanner_NamesPoints_RunsThroughNodes()
        {
            Vector3[] nodes =
            {
                new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 6f),
                new Vector3(8f, 0f, 6f), new Vector3(8f, 0f, 0f)
            };
            int[][] edges =
            {
                new[] { 1 }, new[] { 0, 2 }, new[] { 1, 3 }, new[] { 2 }
            };
            BotPathPlanner planner = new BotPathPlanner();
            BotConfig config = ScriptableObject.CreateInstance<BotConfig>();
            try
            {
                planner.Configure(config, Movement(),
                    new WaypointGraph(nodes, edges), false);
                Assert.AreEqual(BotPlanKind.Waypoint, planner.Kind);
                Vector3 steering;
                bool finalLeg;
                Assert.IsTrue(planner.TrySteering(nodes[0], nodes[3],
                    BotLogic.TickSeconds, out steering, out finalLeg));
                Assert.AreEqual(nodes[1], steering,
                    "around, not through the middle");
                Assert.IsFalse(finalLeg, "nodes are run through");
                Assert.IsTrue(planner.TrySteering(nodes[1], nodes[3],
                    BotLogic.TickSeconds, out steering, out finalLeg));
                Assert.AreEqual(nodes[2], steering);
                Assert.IsTrue(planner.TrySteering(nodes[2], nodes[3],
                    BotLogic.TickSeconds, out steering, out finalLeg));
                Assert.AreEqual(nodes[3], steering);
                Assert.IsTrue(finalLeg, "the plant belongs at the goal");
                Assert.AreEqual(1, planner.Queries,
                    "one search for one goal, not one a tick");
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void PeekCycle_BlockedLegTimesOut_NeverPushesForever()
        {
            PeekCycle cycle = new PeekCycle();
            cycle.Reset(new PeekTuning(), 42);
            bool held = false;
            bool hiddenAgain = false;
            // The motor never moves: cover, an actor, a bad mark.
            for (int tick = 0; tick < 128 * 12; tick++)
            {
                cycle.Tick(BotLogic.TickSeconds, 0f, 0f);
                held |= cycle.Phase == PeekPhase.Holding;
                hiddenAgain |= held && cycle.Phase == PeekPhase.Hidden;
            }
            Assert.IsTrue(held, "the leg gave up into the hold");
            Assert.IsTrue(hiddenAgain, "and the cycle kept cycling");
            Assert.Greater(cycle.Tries, 1);
        }

        [Test]
        public void Combat_AirborneErrorAndLadderFireBlock()
        {
            BotConfig config = AssetDatabase.LoadAssetAtPath<BotConfig>(
                "Assets/_Project/Config/BotConfig.asset");
            WeaponData vandal = DamageSystemTests.Load("Vandal");
            Assert.AreEqual(20f, config.HearingRangeMetres, 0.001f);

            BotSkill skill = BotSkill.From(null);
            skill.CounterStrafeProbability = 0f;
            BotCombatState combat = new BotCombatState();
            combat.Reset(config, skill, vandal, 20261215, 0, 0f, 0f, false);
            combat.MovementTuning = Movement();
            int airborneShots = 0;
            float airborneError = 0f;
            for (int tick = 0; tick < 512; tick++)
            {
                BotShot shot;
                if (combat.Tick(Input(true, false), BotLogic.TickSeconds,
                        out shot))
                    airborneShots++;
                airborneError = combat.MovementError;
            }
            Assert.AreEqual(vandal.AirborneSpread, airborneError, 0.001f,
                "the flat airborne error, however slow the feet");
            Assert.Greater(airborneShots, 0, "the air is inaccurate, not locked");

            BotCombatState ladder = new BotCombatState();
            ladder.Reset(config, skill, vandal, 20261215, 0, 0f, 0f, false);
            ladder.MovementTuning = Movement();
            int ladderShots = 0;
            for (int tick = 0; tick < 512; tick++)
            {
                BotShot shot;
                if (ladder.Tick(Input(false, true), BotLogic.TickSeconds,
                        out shot))
                    ladderShots++;
            }
            Assert.AreEqual(0, ladderShots, "hands on the rungs");
        }

        private static BotCombatInput Input(bool airborne, bool fireBlocked)
        {
            return new BotCombatInput
            {
                Eye = new Vector3(0f, 1.62f, 0f),
                TargetRoot = new Vector3(0f, 0f, 12f),
                Visible = true,
                TargetAlive = true,
                WeaponsFree = true,
                OwnSpeed = 0f,
                OwnAirborne = airborne,
                FireBlocked = fireBlocked
            };
        }

        [Test]
        public void BotInput_PressesLatchOnce_LikeThePlayers()
        {
            BotMovementInput input = new BotMovementInput();
            input.Set(new MovementInputSnapshot
            {
                WishDirection = Vector3.right, Walk = true
            });
            input.PressJump();
            Assert.IsTrue(input.Sample().JumpPressed);
            MovementInputSnapshot second = input.Sample();
            Assert.IsFalse(second.JumpPressed, "one press, one tick");
            Assert.IsTrue(second.Walk, "held state stays held");
        }
    }
}
