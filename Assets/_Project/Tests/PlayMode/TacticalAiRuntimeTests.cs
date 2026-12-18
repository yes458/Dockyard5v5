using System.Collections.Generic;
using System.IO;
using FpsTraining.Loadout;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>Stage-4 runtime fairness: the sensor is the only enemy
    /// reader, occlusion loses the target, snapshots do not follow a
    /// teleported body, sounds are gated and biased, and a static audit
    /// keeps enemy-state symbols out of the decision files. Full-map
    /// behaviour is the -tacticalBatch/-tacticalFair probes on the real
    /// machine; these are the parts a small scene can judge exactly.</summary>
    public sealed class TacticalAiRuntimeTests
    {
        private readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _made.Count; i++)
                if (_made[i] != null) Object.DestroyImmediate(_made[i]);
            _made.Clear();
        }

        private MatchActorRuntime Actor(int id, MatchTeam team, Vector3 at)
        {
            GameObject root = new GameObject("actor" + id);
            _made.Add(root);
            root.transform.position = at;
            return new MatchActorRuntime
            {
                Root = root,
                State = new PlayerState(id, "p" + id, team,
                    team == MatchTeam.Alpha ? MatchSide.Attack : MatchSide.Defense,
                    false, 0)
            };
        }

        private GameObject Wall(Vector3 at, Vector3 size)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _made.Add(wall);
            wall.transform.position = at;
            wall.transform.localScale = size;
            Physics.SyncTransforms();
            return wall;
        }

        private static Vector3 Pos(MatchActorRuntime a)
        {
            return a.Root.transform.position;
        }

        [Test]
        public void ConeAndOcclusionGateVisionAndSnapshotDoesNotTrack()
        {
            BotConfig config = ScriptableObject.CreateInstance<BotConfig>();
            _made.Add(config);
            MatchActorRuntime bot = Actor(1, MatchTeam.Alpha, Vector3.zero);
            MatchActorRuntime enemy = Actor(100, MatchTeam.Bravo,
                new Vector3(0f, 0f, 12f));
            bot.Combat.SetAim(0f, 0f);
            List<MatchActorRuntime> actors =
                new List<MatchActorRuntime> { bot, enemy };
            TacticalSensor sensor = new TacticalSensor();
            Vector3 eye = Vector3.up * 1.62f;
            sensor.Sense(bot, actors, Pos, eye, config, 128, 128, 0, 1f);
            Assert.IsTrue(sensor.Current.Visible, "open line in cone");
            Assert.AreEqual(12f, sensor.Current.Position.z, 0.01f);
            Assert.AreEqual(1, sensor.FreshCount);

            // Behavioural poison: move the body and change its state
            // between perception ticks; the snapshot must not follow.
            enemy.Root.transform.position = new Vector3(30f, 0f, -20f);
            enemy.State.Health = 7;
            Assert.AreEqual(12f, sensor.Current.At(132, 128).z, 0.3f,
                "snapshot extrapolates itself, never the live body");

            // Behind the bot: outside the 103 degree cone.
            enemy.Root.transform.position = new Vector3(0f, 0f, -12f);
            sensor.Sense(bot, actors, Pos, eye, config, 256, 128, 0, 1f);
            Assert.IsFalse(sensor.Current.Visible, "behind the cone");

            // In front but walled off: occluded, target lost.
            enemy.Root.transform.position = new Vector3(0f, 0f, 12f);
            Wall(new Vector3(0f, 2f, 6f), new Vector3(8f, 5f, 0.5f));
            sensor.Sense(bot, actors, Pos, eye, config, 384, 128, 0, 1f);
            Assert.IsFalse(sensor.Current.Visible, "wall blocks all samples");
            Assert.AreEqual(0, sensor.FreshCount,
                "a silent still enemy behind a wall makes no contact");
        }

        [Test]
        public void VelocityComesFromConsecutiveSnapshotsOnly()
        {
            BotConfig config = ScriptableObject.CreateInstance<BotConfig>();
            _made.Add(config);
            MatchActorRuntime bot = Actor(1, MatchTeam.Alpha, Vector3.zero);
            MatchActorRuntime enemy = Actor(100, MatchTeam.Bravo,
                new Vector3(0f, 0f, 15f));
            bot.Combat.SetAim(0f, 0f);
            List<MatchActorRuntime> actors =
                new List<MatchActorRuntime> { bot, enemy };
            TacticalSensor sensor = new TacticalSensor();
            Vector3 eye = Vector3.up * 1.62f;
            sensor.Sense(bot, actors, Pos, eye, config, 128, 128, 0, 1f);
            enemy.Root.transform.position = new Vector3(0.125f, 0f, 15f);
            sensor.Sense(bot, actors, Pos, eye, config, 132, 128, 0, 1f);
            Assert.IsTrue(sensor.Current.Visible);
            Assert.AreEqual(4f, sensor.Current.EstimatedVelocity.x, 0.2f,
                "0.125 m in 4 ticks is 4 m/s, from snapshots alone");
        }

        [Test]
        public void HearingIsGatedBiasedAndCannotBeAveragedAway()
        {
            TacticalSensor sensor = new TacticalSensor();
            TacticalRandom rng = new TacticalRandom(20261216).Fork(5);
            TacticalSound far = new TacticalSound
            {
                Position = new Vector3(0f, 0f, 40f), RadiusMetres = 20f,
                Source = ContactSource.AudioFootstep, OriginTeam = 1,
                EnemyContact = true
            };
            EnemyContact contact;
            Assert.IsFalse(sensor.TryHear(Vector3.zero, far, 128, 128,
                0.15f, 0.5f, 0, rng, out contact), "out of earshot");
            TacticalSound near = far;
            near.Position = new Vector3(0f, 0f, 12f);
            Vector3 sum = Vector3.zero; int n = 0;
            for (int i = 0; i < 8; i++)
            {
                if (sensor.TryHear(Vector3.zero, near, 128 + i * 100, 128,
                        0.15f, 0.5f, 0, rng, out contact))
                {
                    sum += contact.Position; n++;
                    Assert.Greater(Vector3.Distance(contact.Position,
                        near.Position), 0.3f, "never the exact position");
                }
            }
            Assert.Greater(n, 3);
            Assert.Greater(Vector3.Distance(sum / n, near.Position), 0.4f,
                "correlated bias: repeats do not average to truth");
        }

        [Test]
        public void DecisionFilesCarryNoEnemyStateSymbols()
        {
            string root = Path.Combine(Application.dataPath,
                "_Project/Runtime/AI");
            string[] files = { "TacticalAiRuntime.cs", "TacticalOrders.cs" };
            string[] banned =
            {
                ".Health", ".ArmorValue", "TargetId", "forceFight",
                "LastKnownPosition", "Time.time", "Physics.Raycast", "~0,"
            };
            for (int i = 0; i < files.Length; i++)
            {
                string text = File.ReadAllText(Path.Combine(root, files[i]));
                // A bot's OWN health (low-health fallback) is legal
                // self-knowledge; enemy health is what is banned.
                text = text.Replace("bot.Actor.State.Health", "OWN_HP");
                for (int j = 0; j < banned.Length; j++)
                    Assert.IsFalse(text.Contains(banned[j]),
                        files[i] + " contains " + banned[j]);
            }
            string mode = File.ReadAllText(Path.Combine(Application.dataPath,
                "_Project/Runtime/Modes/MatchMode.cs"));
            Assert.IsTrue(mode.Contains("unreachable in batch"),
                "force-fight hard gate present");
        }

        [Test]
        public void BotOnlyRosterHasNoHumanAndTacticalSettingsClamp()
        {
            FpsTraining.Match.MatchSettings s =
                new FpsTraining.Match.MatchSettings
                {
                    BotOnlyMatch = true, AllyTacticalIndex = 9,
                    EnemyTacticalIndex = -2
                }.Normalize();
            Assert.AreEqual(5, s.AllyTacticalIndex); // +Master/Apex patch v2
            Assert.AreEqual(0, s.EnemyTacticalIndex);
            List<PlayerState> roster =
                FpsTraining.Match.MatchRoster.Create(s, null);
            Assert.AreEqual(10, roster.Count);
            for (int i = 0; i < roster.Count; i++)
                Assert.IsFalse(roster[i].IsHuman);
        }
        [Test]
        public void EscapeCastIgnoresUnperceivedBodies()
        {
            // Real physics fixture for the review fairness hole: an
            // enemy hitbox 1 m ahead must not change the world-geometry
            // clearance the escape cast reads, and an actor-tagged
            // collider is not world either. Full-map behaviour still
            // needs the real-machine batch; this judges the filter.
            GameObject wall = Wall(new Vector3(0f, 1f, 3f),
                new Vector3(4f, 3f, 0.4f));
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            _made.Add(body);
            body.transform.position = new Vector3(0f, 1f, 1.2f);
            body.AddComponent<Hitbox>();
            GameObject actor = new GameObject("tagged");
            _made.Add(actor);
            actor.AddComponent<MatchActorTag>();
            GameObject limb = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _made.Add(limb);
            limb.transform.SetParent(actor.transform, false);
            Physics.SyncTransforms();

            Assert.IsTrue(TacticalAiRuntime.EscapeWorldCollider(
                wall.GetComponent<Collider>()));
            Assert.IsFalse(TacticalAiRuntime.EscapeWorldCollider(
                body.GetComponent<Collider>()), "hitbox is not world");
            Assert.IsFalse(TacticalAiRuntime.EscapeWorldCollider(
                limb.GetComponent<Collider>()), "actor tag is not world");

            RaycastHit[] hits = new RaycastHit[16];
            int count = Physics.CapsuleCastNonAlloc(
                new Vector3(0f, 0.4f, 0f), new Vector3(0f, 1.5f, 0f), 0.32f,
                Vector3.forward, hits, 5f, GameLayers.WorldMask,
                QueryTriggerInteraction.Ignore);
            float clear = 5f; int world = 0;
            for (int i = 0; i < count; i++)
            {
                if (!TacticalAiRuntime.EscapeWorldCollider(hits[i].collider))
                    continue;
                world++;
                clear = Mathf.Min(clear, hits[i].distance);
            }
            Assert.Greater(world, 0, "the wall is still seen as geometry");
            Assert.Greater(clear, 1.8f,
                "clearance is to the wall, never to the body at 1.2 m");
        }

    }
}
