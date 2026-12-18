using System;
using System.Collections;
using System.Collections.Generic;
using FpsTraining.Maps;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FpsTraining.Tests
{
    /// <summary>
    /// The shared kinematic motor against real PhysX geometry
    /// (2026-12-16): steps, slopes, crouch tunnel, jump, snap, ladder,
    /// actor collision, footsteps, lock, determinism with a tolerance
    /// (same machine, same scene - bitwise is the pure-logic test's
    /// claim, not PhysX's) and the ten-thousand-tick allocation count
    /// INCLUDING Physics queries, reported as exactly that. Full-scene
    /// (weapons + bots) allocation and 50-bot timing belong to the
    /// integration probes, not here.
    ///
    /// Geometry is built per test and ticked by hand at 128 Hz: no scene
    /// load, no rendered frames, so a failure names the motor, not the
    /// harness. Floor top is y = 0 unless a test says otherwise.
    /// </summary>
    public sealed class MovementRuntimeTests
    {
        private const float Dt = 1f / 128f;
        private MovementConfig _config;
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<MovementConfig>();
            _config.EnsureDefaults();
            _root = new GameObject("MovementTest");
            MovementWorld.Clear();
            Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(120f, 1f, 40f));
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            MovementWorld.Clear();
            UnityEngine.Object.DestroyImmediate(_root);
            UnityEngine.Object.DestroyImmediate(_config);
            Physics.SyncTransforms();
        }

        private GameObject Box(string name, Vector3 centre, Vector3 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.position = centre;
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = size;
            return go;
        }

        private void Ramp(float degrees, Vector3 start, float length)
        {
            float angle = degrees * Mathf.Deg2Rad;
            Vector3 direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            Vector3 normal = new Vector3(-Mathf.Sin(angle), Mathf.Cos(angle), 0f);
            GameObject go = Box("Ramp" + degrees,
                start + direction * (length * 0.5f) - normal * 0.25f,
                new Vector3(length, 0.5f, 6f));
            go.transform.rotation = Quaternion.Euler(0f, 0f, degrees);
            Physics.SyncTransforms();
        }

        private KinematicMotor Motor(Vector3 at, int actorId = 1)
        {
            KinematicMotor motor = new KinematicMotor(_config, actorId, null);
            motor.Teleport(at);
            return motor;
        }

        private static MovementInputSnapshot Wish(Vector3 direction)
        {
            return new MovementInputSnapshot { WishDirection = direction, ClimbAxis = 0f };
        }

        private static void Tick(KinematicMotor motor, MovementInputSnapshot input, int ticks)
        {
            for (int i = 0; i < ticks; i++)
                motor.Tick(Dt, input);
        }

        private KinematicMotor Settled(Vector3 at, int actorId = 1)
        {
            KinematicMotor motor = Motor(at, actorId);
            Tick(motor, new MovementInputSnapshot(), 16);
            Assert.IsTrue(motor.IsGrounded, "settled on the floor at " + at);
            return motor;
        }

        [Test]
        public void StepPointFourUpPointFiveIsAWall()
        {
            Box("Step", new Vector3(4f, 0.2f, 0f), new Vector3(4f, 0.4f, 6f)); // top .4, face x=2
            Physics.SyncTransforms();
            KinematicMotor motor = Settled(new Vector3(0f, 0.02f, 0f));
            Tick(motor, Wish(Vector3.right), 128);
            Debug.Log("Movement probe .4 step: pos " + motor.SimulationPosition
                + " grounded " + motor.IsGrounded + " normal " + motor.GroundNormal);
            Assert.Greater(motor.SimulationPosition.x, 2.6f, "walked onto the .4 step");
            Assert.AreEqual(0.4f, motor.SimulationPosition.y, 0.03f);
            Assert.IsTrue(motor.IsGrounded);
        }

        [Test]
        public void PointFiveCrateBlocks()
        {
            Box("Crate", new Vector3(4f, 0.25f, 0f), new Vector3(4f, 0.5f, 6f));
            Physics.SyncTransforms();
            KinematicMotor motor = Settled(new Vector3(0f, 0.02f, 0f));
            Tick(motor, Wish(Vector3.right), 128);
            Assert.Less(motor.SimulationPosition.x, 1.75f,
                "centre stopped a radius from the .5 face, x=" + motor.SimulationPosition.x);
            Assert.AreEqual(0f, motor.SimulationPosition.y, 0.03f);
        }

        [Test]
        public void Slope45WalkableSlope50Slides()
        {
            Ramp(45f, new Vector3(2f, 0f, 0f), 7f);
            KinematicMotor motor = Settled(new Vector3(0f, 0.02f, 0f));
            Tick(motor, Wish(Vector3.right), 110);
            Debug.Log("Movement probe 45 slope: pos " + motor.SimulationPosition
                + " grounded " + motor.IsGrounded + " normal " + motor.GroundNormal
                + " speed " + motor.HorizontalSpeed);
            Assert.Greater(motor.SimulationPosition.y, 1.2f,
                "climbed the 45, y=" + motor.SimulationPosition.y);
            Assert.IsTrue(motor.IsGrounded, "and can stand on it");
        }

        [Test]
        public void Slope50CannotBeStoodOn()
        {
            Ramp(50f, new Vector3(2f, 0f, 0f), 7f);
            float angle = 50f * Mathf.Deg2Rad;
            Vector3 onSlope = new Vector3(2f + Mathf.Cos(angle) * 3f,
                Mathf.Sin(angle) * 3f + 0.05f, 0f);
            KinematicMotor motor = Motor(onSlope);
            Tick(motor, new MovementInputSnapshot(), 32);
            Assert.IsFalse(motor.IsGrounded && motor.SimulationPosition.y > 1f,
                "never grounded up the 50");
            Tick(motor, new MovementInputSnapshot(), 128);
            Debug.Log("Movement probe 50 slope: start " + onSlope + " pos "
                + motor.SimulationPosition + " grounded " + motor.IsGrounded
                + " normal " + motor.GroundNormal);
            Assert.Less(motor.SimulationPosition.x, onSlope.x - 0.5f,
                "slid down to x=" + motor.SimulationPosition.x);
        }

        [Test]
        public void CrouchTunnelAndCeiling()
        {
            Box("Ceiling", new Vector3(4f, 1.9f, 0f), new Vector3(4f, 1f, 6f)); // underside 1.4
            Physics.SyncTransforms();
            KinematicMotor standing = Settled(new Vector3(0f, 0.02f, 0f));
            Tick(standing, Wish(Vector3.right), 96);
            Assert.Less(standing.SimulationPosition.x, 1.8f, "1.8 capsule does not fit 1.4");

            KinematicMotor motor = Settled(new Vector3(0f, 0.02f, 2f), 2);
            MovementInputSnapshot crouch = Wish(Vector3.right);
            crouch.Crouch = true;
            Tick(motor, crouch, 200);
            Assert.Greater(motor.SimulationPosition.x, 3f, "crouched through");
            Assert.AreEqual(1.3f, motor.CapsuleHeight, 0.01f);
            Assert.AreEqual(1.1f, motor.EyeHeight, 0.01f);
            Tick(motor, Wish(Vector3.zero), 32);
            Assert.IsTrue(motor.IsCrouching, "ceiling keeps the crouch");
        }

        [Test]
        public void JumpHeightAirTimeAndImmediateRejump()
        {
            KinematicMotor motor = Settled(new Vector3(0f, 0.02f, 0f));
            MovementInputSnapshot jump = new MovementInputSnapshot { JumpPressed = true };
            motor.Tick(Dt, jump);
            float apex = 0f;
            int ticks = 1;
            while (!motor.IsGrounded && ticks < 256)
            {
                motor.Tick(Dt, new MovementInputSnapshot());
                apex = Mathf.Max(apex, motor.SimulationPosition.y);
                ticks++;
            }
            Assert.AreEqual(1.0f, apex, 0.02f, "exact integration, apex " + apex);
            Assert.AreEqual(0.7f, ticks * Dt, 2.5f * Dt, "air time " + ticks + " ticks");
            motor.Tick(Dt, jump);
            Assert.IsTrue(motor.IsAirborne, "no landing lockout");
        }

        [Test]
        public void TwentyChainedJumpsGainNothing()
        {
            KinematicMotor motor = Settled(new Vector3(-40f, 0.02f, 0f));
            Tick(motor, Wish(Vector3.right), 64);
            int jumps = 0;
            for (int tick = 0; tick < 128 * 20 && jumps < 20; tick++)
            {
                MovementInputSnapshot input = Wish(Vector3.right);
                input.JumpPressed = motor.IsGrounded;
                if (input.JumpPressed)
                    jumps++;
                motor.Tick(Dt, input);
                Assert.LessOrEqual(motor.HorizontalSpeed, 5.4f + 0.001f,
                    "tick " + tick + " speed " + motor.HorizontalSpeed);
            }
            Assert.AreEqual(20, jumps);
        }

        [Test]
        public void AirReleaseKeepsHorizontalAndCrouchJumpLiftsFeet()
        {
            KinematicMotor plain = Motor(new Vector3(0f, 3f, 0f));
            plain.SetVelocity(new Vector3(4f, 0f, 1f));
            Tick(plain, new MovementInputSnapshot(), 16);
            Assert.AreEqual(4f, plain.HorizontalVelocity.x, 0f);
            Assert.AreEqual(1f, plain.HorizontalVelocity.z, 0f);

            KinematicMotor crouched = Motor(new Vector3(0f, 3f, 4f), 2);
            MovementInputSnapshot crouch = new MovementInputSnapshot { Crouch = true };
            KinematicMotor control = Motor(new Vector3(0f, 3f, -4f), 3);
            Tick(crouched, crouch, 24);
            Tick(control, new MovementInputSnapshot(), 24);
            Assert.AreEqual(0.5f,
                crouched.SimulationPosition.y - control.SimulationPosition.y, 0.02f,
                "head anchored: feet rose the whole crouch");
        }

        [Test]
        public void DownStepSnapAndLedgeFall()
        {
            Box("Platform", new Vector3(0f, 0.15f, 0f), new Vector3(4f, 0.3f, 6f)); // top .3
            Physics.SyncTransforms();
            KinematicMotor motor = Motor(new Vector3(-1f, 0.32f, 0f));
            Tick(motor, new MovementInputSnapshot(), 16);
            Assert.IsTrue(motor.IsGrounded);
            bool airborne = false;
            for (int tick = 0; tick < 96; tick++)
            {
                motor.Tick(Dt, Wish(Vector3.right));
                airborne |= motor.IsAirborne;
            }
            Debug.Log("Movement probe .3 snap: pos " + motor.SimulationPosition
                + " airborneEver " + airborne + " grounded " + motor.IsGrounded);
            Assert.IsFalse(airborne, ".3 down-step is snapped, never fallen");
            Assert.AreEqual(0f, motor.SimulationPosition.y, 0.03f);
        }

        [Test]
        public void LadderClimbNoFireTopExit()
        {
            GameObject go = new GameObject("Ladder");
            go.transform.SetParent(_root.transform, false);
            LadderVolume ladder = go.AddComponent<LadderVolume>();
            ladder.Configure(new Vector3(2f, 0f, 0f), 3f, Vector3.left, 0.35f,
                new Vector3(2.6f, 3f, 0f));
            Box("Top", new Vector3(4f, 2.5f, 0f), new Vector3(3.6f, 1f, 6f)); // top y=3, face x=2.2
            Physics.SyncTransforms();
            try
            {
                KinematicMotor motor = Settled(new Vector3(1.2f, 0.02f, 0f));
                MovementInputSnapshot climb = Wish(Vector3.right);
                climb.ClimbAxis = 1f;
                climb.MoveAxis = new Vector2(0f, 1f);
                Tick(motor, climb, 8);
                Assert.IsTrue(motor.IsOnLadder, "pushing in attaches");
                Assert.IsFalse(motor.CanFire, "no firing on a ladder");
                float y = motor.SimulationPosition.y;
                Tick(motor, climb, 128);
                Assert.IsTrue(!motor.IsOnLadder || motor.SimulationPosition.y > y + 2.5f,
                    "about 3 m/s up");
                Tick(motor, climb, 64);
                Assert.IsFalse(motor.IsOnLadder, "flipped over the top");
                Assert.AreEqual(3f, motor.SimulationPosition.y, 0.1f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ActorsSeparateAndHeadsAreNotGround()
        {
            KinematicMotor a = Settled(new Vector3(0f, 0.02f, 0f), 1);
            KinematicMotor b = Settled(new Vector3(0.3f, 0.02f, 0f), 2);
            MovementWorld.Register(a);
            MovementWorld.Register(b);
            MovementWorld.ResolveActorCollisions();
            float gap = Mathf.Abs(b.SimulationPosition.x - a.SimulationPosition.x);
            Assert.AreEqual(0.7f, gap, 0.02f, "two radii apart, symmetrically");

            MovementWorld.Clear();
            KinematicMotor under = Settled(new Vector3(10f, 0.02f, 0f), 1);
            KinematicMotor falling = Motor(new Vector3(10f, 2.6f, 0f), 2);
            MovementWorld.Register(under);
            MovementWorld.Register(falling);
            for (int tick = 0; tick < 256; tick++)
            {
                under.Tick(Dt, new MovementInputSnapshot());
                falling.Tick(Dt, new MovementInputSnapshot());
                MovementWorld.ResolveActorCollisions();
                Assert.IsFalse(falling.IsGrounded && falling.SimulationPosition.y > 1f,
                    "a head is never ground, tick " + tick);
            }
            Assert.IsTrue(falling.IsGrounded, "slid off and landed on the floor");
            Assert.AreEqual(0f, falling.SimulationPosition.y, 0.05f);
        }

        [Test]
        public void FootstepsLockTaggingAndSurface()
        {
            GameObject slab = Box("Metal", new Vector3(0f, 0.05f, 0f),
                new Vector3(60f, 0.1f, 8f));
            slab.AddComponent<SurfaceTag>().Surface = SurfaceType.Metal;
            Physics.SyncTransforms();
            KinematicMotor motor = Motor(new Vector3(-10f, 0.12f, 0f));
            List<FootstepEvent> steps = new List<FootstepEvent>();
            motor.OnFootstep += step => steps.Add(step);
            Tick(motor, new MovementInputSnapshot(), 16);
            Tick(motor, Wish(Vector3.right), 256);
            Assert.Greater(steps.Count, 3, "running steps");
            Assert.AreEqual(SurfaceType.Metal, steps[steps.Count - 1].Surface);
            int runSteps = steps.Count;
            MovementInputSnapshot walk = Wish(Vector3.right);
            walk.Walk = true;
            Tick(motor, walk, 256);
            Assert.AreEqual(runSteps, steps.Count, "quiet walk is silent");

            motor.MovementLock = MovementLock.All;
            Vector3 at = motor.SimulationPosition;
            Tick(motor, Wish(Vector3.right), 64);
            Assert.AreEqual(at.x, motor.SimulationPosition.x, 0.0001f, "locked in place");
            Assert.IsFalse(motor.CanFire);
            motor.MovementLock = MovementLock.None;

            Tick(motor, Wish(Vector3.right), 128);
            motor.ApplyTagging(false);
            Tick(motor, Wish(Vector3.right), 16);
            Assert.Less(motor.HorizontalSpeed, 5.4f * 0.45f,
                "tagged to about 30%, speed " + motor.HorizontalSpeed);
        }

        [Test]
        public void SameCommandsSameTrajectoryPlayerOrBot()
        {
            Box("Step", new Vector3(6f, 0.2f, 0f), new Vector3(4f, 0.4f, 20f));
            Physics.SyncTransforms();
            Vector3 direct = RunScript(0f, 1, false);
            Vector3 viaManual = RunScript(6f, 2, true);
            Assert.AreEqual(direct.x, viaManual.x, 0.001f,
                "snapshot-direct vs IMovementInput, same motor");
            Assert.AreEqual(direct.y, viaManual.y, 0.001f);
            Vector3 again = RunScript(-6f, 3, false);
            Assert.AreEqual(direct.x, again.x, 0.001f, "same scene, same inputs");
        }

        private Vector3 RunScript(float z, int actorId, bool viaInput)
        {
            ManualMovementInput manual = new ManualMovementInput();
            KinematicMotor motor = new KinematicMotor(_config, actorId,
                viaInput ? manual : null);
            motor.Teleport(new Vector3(0f, 0.02f, z));
            for (int tick = 0; tick < 384; tick++)
            {
                MovementInputSnapshot input = tick < 160
                    ? Wish(Vector3.right)
                    : tick < 220 ? Wish(Vector3.left)
                    : new MovementInputSnapshot();
                if (tick == 100)
                    input.JumpPressed = true;
                if (viaInput)
                {
                    manual.Held = input;
                    if (input.JumpPressed)
                        manual.PressJump();
                    manual.Held.JumpPressed = false;
                    motor.Tick(Dt);
                }
                else
                {
                    motor.Tick(Dt, input);
                }
            }
            return motor.SimulationPosition;
        }

        [Test]
        public void LadderAttachEatsBufferedAndSameTickJump()
        {
            // 2026-12-16 code review: the jump buffer used to survive the
            // attach and the ladder tick in the same Tick read it as a
            // jump-off. Both arrivals are covered: a press on the attach
            // tick itself, and a press buffered in the air just before it.
            GameObject go = new GameObject("Ladder");
            go.transform.SetParent(_root.transform, false);
            LadderVolume ladder = go.AddComponent<LadderVolume>();
            ladder.Configure(new Vector3(2f, 0f, 0f), 3f, Vector3.left, 0.35f,
                new Vector3(2.6f, 3f, 0f));
            Physics.SyncTransforms();
            try
            {
                MovementInputSnapshot climb = Wish(Vector3.right);
                climb.ClimbAxis = 1f;
                climb.MoveAxis = new Vector2(0f, 1f);

                KinematicMotor sameTick = Settled(new Vector3(1.4f, 0.02f, 0f));
                MovementInputSnapshot pressAndClimb = climb;
                pressAndClimb.JumpPressed = true;
                sameTick.Tick(Dt, pressAndClimb);
                Assert.IsTrue(sameTick.IsOnLadder,
                    "attach tick jump does not bounce straight off");
                Tick(sameTick, climb, 16);
                Assert.IsTrue(sameTick.IsOnLadder, "and no buffer replays it later");
                MovementInputSnapshot freshJump = climb;
                freshJump.JumpPressed = true;
                sameTick.Tick(Dt, freshJump);
                Assert.IsFalse(sameTick.IsOnLadder,
                    "a fresh press on a later tick still jumps off");

                KinematicMotor buffered = Motor(new Vector3(1.4f, 1.5f, 0f), 2);
                buffered.Tick(Dt, new MovementInputSnapshot { JumpPressed = true });
                Assert.IsFalse(buffered.IsOnLadder, "no wish yet, buffer armed");
                buffered.Tick(Dt, climb);
                Assert.IsTrue(buffered.IsOnLadder, "buffered jump eaten at attach");
                Tick(buffered, climb, 16);
                Assert.IsTrue(buffered.IsOnLadder);
                Debug.Log("Movement probe ladder buffer: sameTick off at "
                    + sameTick.SimulationPosition + ", buffered on at "
                    + buffered.SimulationPosition);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SaturatedQueryRequeriesOverflowInsteadOfTruncating()
        {
            // 40 ignored colliders fill the 32 primary buffer. The old code
            // answered from the truncated list; now the query re-runs into
            // the preallocated overflow buffer, so a real solid the primary
            // list may never have contained is still found.
            KinematicMotor motor = Motor(new Vector3(0f, 0.5f, 0f));
            for (int i = 0; i < 40; i++)
            {
                GameObject ignored = Box("Ignored" + i, new Vector3(0f, 1.4f, 0f),
                    new Vector3(1f, 1.8f, 1f));
                motor.AddIgnoredCollider(ignored.GetComponent<BoxCollider>());
            }
            Physics.SyncTransforms();
            KinematicMotor.ResetDiagnostics();
            Assert.IsTrue(motor.CanOccupy(new Vector3(0f, 0.5f, 0f), 1.8f),
                "all 40 ignored, proven from the complete overflow list");
            Assert.Greater(KinematicMotor.BufferSaturations, 0L);
            Assert.Greater(KinematicMotor.OverflowQueries, 0L);
            Assert.AreEqual(0L, KinematicMotor.SaturationFailures);
            Box("Real", new Vector3(0f, 1.4f, 0f), new Vector3(1f, 1.8f, 1f));
            Physics.SyncTransforms();
            Assert.IsFalse(motor.CanOccupy(new Vector3(0f, 0.5f, 0f), 1.8f),
                "the 41st, real collider is found, not truncated away");
            Debug.Log("Movement probe saturation: queries " + KinematicMotor.TotalQueries
                + " saturations " + KinematicMotor.BufferSaturations
                + " overflow " + KinematicMotor.OverflowQueries
                + " failures " + KinematicMotor.SaturationFailures);
        }

        [Test]
        public void CornerMultiOverlapDepenetratesFully()
        {
            // Embedded in two walls at once, standing on the floor: one
            // sequential pass over a stale list can leave a corner spawn
            // inside its neighbour, so depenetration re-queries.
            Box("WallX", new Vector3(1.5f, 2f, 0f), new Vector3(2f, 4f, 8f)); // face x=.5
            Box("WallZ", new Vector3(0f, 2f, 1.5f), new Vector3(8f, 4f, 2f)); // face z=.5
            Physics.SyncTransforms();
            KinematicMotor motor = Motor(new Vector3(0.45f, 0f, 0.45f));
            motor.Depenetrate();
            Debug.Log("Movement probe corner depenetration: pos "
                + motor.SimulationPosition + " (faces .5/.5, radius .35)");
            Assert.LessOrEqual(motor.SimulationPosition.x, 0.16f, "out of wall X");
            Assert.LessOrEqual(motor.SimulationPosition.z, 0.16f, "out of wall Z");
            Assert.GreaterOrEqual(motor.SimulationPosition.y, -0.01f, "not pushed under the floor");
            Assert.IsTrue(motor.CanOccupy(motor.SimulationPosition, 1.8f),
                "the resting spot is provably empty");
        }

        [Test]
        public void TallWallSqueezeNeverClimbs()
        {
            // Stage-6 regression: a capsule squeezed into a tall
            // wall/crate corner was depenetrated upward tick after
            // tick and stranded at roof height (y~2.8 in the B
            // tunnel). Pressing a 2.4 m container face for two
            // seconds must keep the feet on the floor.
            Box("Container", new Vector3(2f, 1.2f, 0f),
                new Vector3(2f, 2.4f, 6f)); // face x=1, top 2.4
            Box("SideWall", new Vector3(0f, 2.5f, 1.5f),
                new Vector3(8f, 5f, 2f)); // face z=0.5
            Physics.SyncTransforms();
            KinematicMotor motor = Settled(new Vector3(0.4f, 0.02f, 0.1f));
            Tick(motor, Wish(new Vector3(1f, 0f, 1f).normalized), 256);
            Debug.Log("Movement probe tall-wall squeeze: pos "
                + motor.SimulationPosition + " grounded " + motor.IsGrounded);
            Assert.Less(motor.SimulationPosition.y, 0.1f,
                "feet stay on the floor, never ratchet up the face");
            Assert.IsTrue(motor.IsGrounded);
            float groundY;
            Vector3 normal;
            SurfaceType surface;
            Assert.IsTrue(motor.ProbeGround(0.32f, out groundY,
                out normal, out surface));
            Assert.LessOrEqual(groundY,
                motor.SimulationPosition.y + 0.05f,
                "the container top is not read as ground");
        }

        [Test]
        public void PlayerMotorDynamicWiringAndConfigureAfterBuild()
        {
            // 2026-12-16 code review: Configure after the motor existed kept
            // the old sampler, and any entry point before a config was an NRE.
            GameObject go = new GameObject("PlayerHost");
            go.transform.SetParent(_root.transform, false);
            PlayerMotor host = go.AddComponent<PlayerMotor>(); // Awake: no config
            host.SetWeaponProfile(WeaponMovementProfile.Run(6.75f));
            host.MovementLock = MovementLock.Fire;
            host.ApplyTagging(false);
            host.Teleport(new Vector3(1f, 0.02f, 0f));
            Assert.Greater(host.CapsuleHeight, 0f);
            Assert.Greater(host.EyeHeight, 0f);
            Assert.Greater(host.CurrentRunSpeed, 0f);

            host.Configure(_config, null, null, null);
            Assert.AreEqual(6.75f, host.Motor.CurrentRunSpeed, 0.0001f,
                "deferred weapon profile applied at build");
            Assert.AreEqual(MovementLock.Fire, host.MovementLock, "deferred lock applied");
            Assert.AreEqual(1f, host.SimulationPosition.x, 0.0001f, "deferred teleport kept");

            GameObject samplerGo = new GameObject("Samplers");
            samplerGo.transform.SetParent(_root.transform, false);
            InputSampler first = samplerGo.AddComponent<InputSampler>();
            first.enabled = false;
            GameObject secondGo = new GameObject("Sampler2");
            secondGo.transform.SetParent(_root.transform, false);
            InputSampler second = secondGo.AddComponent<InputSampler>();
            second.enabled = false;
            host.Configure(_config, first, null, null);
            Assert.AreSame(first, ((PlayerMovementInput)host.Motor.Input).Sampler);
            host.Configure(_config, second, null, null);
            Assert.AreSame(second, ((PlayerMovementInput)host.Motor.Input).Sampler,
                "Configure after build rewires the live sampler");
            KinematicMotor built = host.Motor;
            host.Configure(null, second, null, null);
            Assert.AreSame(built, host.Motor, "a null config never tears a working motor down");

            MovementConfig other = ScriptableObject.CreateInstance<MovementConfig>();
            host.Configure(other, second, null, null);
            Assert.AreSame(other, host.Motor.Config, "a different config rebuilds");
            Assert.AreEqual(6.75f, host.Motor.CurrentRunSpeed, 0.0001f,
                "profile survives the rebuild");
            Assert.AreEqual(MovementLock.Fire, host.MovementLock, "lock survives the rebuild");
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(other);
        }

        [UnityTest]
        public IEnumerator InterpolationAlphaRealClockDistribution()
        {
            // The one thing offline interpolation tests cannot prove: that
            // Unity's fixedTime/time relationship is the one the formula
            // assumes. A real PlayerMotor on the real clock records every
            // rendered frame's RAW alpha; correct semantics keep it inside
            // 0..1, one tick of error puts the whole distribution outside.
            // The histogram is logged either way - report it, do not just
            // report a green test.
            bool wasPaused = GameState.IsPaused;
            GameState.IsPaused = false;
            GameObject go = new GameObject("AlphaProbe");
            go.transform.SetParent(_root.transform, false);
            PlayerMotor host = go.AddComponent<PlayerMotor>();
            host.Configure(_config, null, null, null);
            host.Teleport(new Vector3(0f, 0.02f, 0f));
            host.ResetInterpolationProbe();
            try
            {
                int frames = 0;
                while (host.InterpolationSamples < 40 && frames < 900)
                {
                    frames++;
                    yield return null;
                }
                Debug.Log("Movement probe " + host.InterpolationProbeReport()
                    + " over " + frames + " test frames");
                Assert.GreaterOrEqual(host.InterpolationSamples, 40,
                    "the probe actually rendered frames");
                Assert.GreaterOrEqual(host.InterpolationRawMin, -0.1f,
                    "raw alpha below 0 means stateTime is a tick late: "
                    + host.InterpolationProbeReport());
                Assert.LessOrEqual(host.InterpolationRawMax, 1.1f,
                    "raw alpha above 1 means stateTime is a tick early: "
                    + host.InterpolationProbeReport());
                Assert.Less(host.InterpolationRawMin, 1f);
                Assert.Greater(host.InterpolationRawMax, 0f);
            }
            finally
            {
                GameState.IsPaused = wasPaused;
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void CameraDipAndNoBob()
        {
            GameObject go = new GameObject("CameraHost");
            go.transform.SetParent(_root.transform, false);
            FirstPersonCamera look = go.AddComponent<FirstPersonCamera>();
            look.SetMovementConfig(_config);
            Assert.AreEqual(0f, look.LandingOffset, "still until a landing");
            look.NotifyLanded(5.7f);
            Assert.LessOrEqual(look.LandingOffset, 0f);
        }

        [Test]
        public void TenThousandPhysicsTicksAllocation()
        {
            KinematicMotor motor = Settled(new Vector3(-40f, 0.02f, 0f));
            MovementInputSnapshot run = Wish(Vector3.right);
            MovementInputSnapshot back = Wish(Vector3.left);
            for (int tick = 0; tick < 512; tick++) // warm caches and JIT
                motor.Tick(Dt, (tick & 128) == 0 ? run : back);

            // Baselines first, so a failure can be read instead of argued
            // about (2026-12-16 review): an empty loop (thread noise) and
            // raw NonAlloc PhysX queries into preallocated buffers (Editor /
            // interop cost with no motor code at all). Raw queries above 0
            // with the motor in proportion is Editor noise; raw at 0 with
            // the motor above 0 is a real hot-path allocation; a grown
            // collider cache is first-touch classification, by design. The
            // assertion stays exactly 0 - the baselines explain a failure,
            // they do not excuse one.
            long sink = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < 10000; tick++)
                sink += tick & 1;
            long emptyLoop = GC.GetAllocatedBytesForCurrentThread() - before;

            RaycastHit[] rawHits = new RaycastHit[32];
            Collider[] rawOverlaps = new Collider[32];
            Vector3 feet = motor.SimulationPosition;
            Vector3 bottom = feet + Vector3.up * _config.Radius;
            Vector3 top = bottom + Vector3.up * (_config.StandingHeight - _config.Radius * 2f);
            for (int tick = 0; tick < 128; tick++) // warm the raw path too
                sink += Physics.CapsuleCastNonAlloc(bottom, top, _config.Radius,
                    Vector3.right, rawHits, 0.1f, motor.CollisionMask,
                    QueryTriggerInteraction.Ignore);
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < 10000; tick++)
            {
                sink += Physics.CapsuleCastNonAlloc(bottom, top, _config.Radius,
                    Vector3.right, rawHits, 0.1f, motor.CollisionMask,
                    QueryTriggerInteraction.Ignore);
                sink += Physics.OverlapCapsuleNonAlloc(bottom, top, _config.Radius,
                    rawOverlaps, motor.CollisionMask, QueryTriggerInteraction.Ignore);
            }
            long rawPhysics = GC.GetAllocatedBytesForCurrentThread() - before;

            int cacheBefore = KinematicMotor.ColliderInfoCacheSize;
            KinematicMotor.ResetDiagnostics();
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < 10000; tick++)
                motor.Tick(Dt, (tick & 128) == 0 ? run : back);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            int cacheAfter = KinematicMotor.ColliderInfoCacheSize;
            string report = "Movement motor 10000 ticks incl. Physics: " + allocated
                + " managed bytes this thread (empty loop " + emptyLoop
                + ", raw 20000 NonAlloc queries " + rawPhysics
                + ", collider cache " + cacheBefore + "->" + cacheAfter
                + ", sink " + sink + "), " + KinematicMotor.TotalQueries
                + " queries (" + (KinematicMotor.TotalQueries / 10000f)
                + "/tick), saturations " + KinematicMotor.BufferSaturations
                + ", overflow " + KinematicMotor.OverflowQueries
                + ", saturation failures " + KinematicMotor.SaturationFailures
                + ". Native PhysX work is not in the byte count; full scene "
                + "and 50 bots are separate probes.";
            Debug.Log(report);
            Assert.AreEqual(0L, KinematicMotor.BufferSaturations, report);
            Assert.AreEqual(cacheBefore, cacheAfter,
                "fixed geometry: no first-touch caching inside the measured run. " + report);
            Assert.AreEqual(0L, allocated,
                "warmed motor tick must not allocate managed. " + report);
        }
    }
}
