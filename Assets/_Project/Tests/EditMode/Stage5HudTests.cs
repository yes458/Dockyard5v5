using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Match;
using FpsTraining.Stage5;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// 5A, the part EditMode can honestly judge: kill-feed queue and
    /// fade, alive blocks, the scoreboard fairness cut in the DATA,
    /// objective prompts following whatever binding labels they are
    /// handed, and the sight-cone maths the scene raycast supply
    /// pre-screens with. Nothing here proves a panel renders, a ray
    /// hits a wall or a layout fits 21:9; those are real-window items.
    /// </summary>
    public sealed class Stage5HudTests
    {
        private static PlayerState Player(int id, MatchTeam team,
            MatchSide side, bool human)
        {
            PlayerState p = new PlayerState(id, "P" + id, team, side,
                human, id % 5);
            p.Health = 73;
            p.Credits = 2400;
            p.RoundStartCredits = 800;
            p.Armor = ArmorKind.Heavy;
            p.ArmorValue = 41;
            p.HasDevice = true;
            p.Primary = new WeaponInstance(1, ItemIds.Vandal, 25, 50);
            p.Kills = 4; p.Deaths = 2; p.Assists = 1;
            return p;
        }

        private static KillFeed5Entry Entry(int killer, float at)
        {
            return new KillFeed5Entry
            {
                KillerId = killer, VictimId = killer + 10,
                KillerName = "K" + killer, VictimName = "V",
                WeaponId = ItemIds.Ghost, At = at
            };
        }

        // ---- kill feed ---------------------------------------------------

        [Test]
        public void KillFeedIsNewestFirstAndCapped()
        {
            KillFeed5 feed = new KillFeed5(6);
            for (int i = 0; i < 9; i++) feed.Add(Entry(i, i * 0.1f));
            Assert.AreEqual(6, feed.Count);
            Assert.AreEqual(8, feed[0].KillerId);
            Assert.AreEqual(3, feed[5].KillerId);
            feed.SetCapacity(2);
            Assert.AreEqual(2, feed.Count);
            Assert.AreEqual(8, feed[0].KillerId);
            feed.SetCapacity(0);
            feed.Add(Entry(1, 1f));
            Assert.AreEqual(0, feed.Count);
        }

        [Test]
        public void KillFeedFadesAtTheEndAndPrunesAtFiveSeconds()
        {
            KillFeed5 feed = new KillFeed5(6);
            feed.Add(Entry(1, 10f));
            Assert.AreEqual(1f, KillFeed5.AlphaAt(feed[0], 10f), 0.001f);
            Assert.AreEqual(1f, KillFeed5.AlphaAt(feed[0], 14.4f), 0.001f);
            float mid = KillFeed5.AlphaAt(feed[0], 14.7f);
            Assert.Greater(mid, 0f);
            Assert.Less(mid, 1f);
            Assert.IsFalse(feed.Prune(14.9f));
            Assert.IsTrue(feed.Prune(15f));
            Assert.AreEqual(0, feed.Count);
        }

        // ---- alive blocks --------------------------------------------------

        [Test]
        public void AliveBlocksKeepDeadSlotsInRosterOrder()
        {
            List<PlayerState> players = new List<PlayerState>();
            for (int i = 0; i < 5; i++)
                players.Add(Player(i, MatchTeam.Alpha, MatchSide.Attack, i == 0));
            for (int i = 5; i < 10; i++)
                players.Add(Player(i, MatchTeam.Bravo, MatchSide.Defense, false));
            players[2].Alive = false;
            players[7].Alive = false;
            List<AliveBlock5> blocks = new List<AliveBlock5>();
            AliveBlocks5.Fill(players, MatchTeam.Alpha, blocks);
            Assert.AreEqual(5, blocks.Count);
            Assert.IsTrue(blocks[0].IsHuman);
            Assert.IsFalse(blocks[2].Alive);
            Assert.AreEqual(2, blocks[2].PlayerId);
            AliveBlocks5.Fill(players, MatchTeam.Bravo, blocks);
            Assert.AreEqual(5, blocks.Count);
            Assert.IsFalse(blocks[2].Alive);
            Assert.AreEqual(7, blocks[2].PlayerId);
        }

        // ---- scoreboard fairness cut ---------------------------------------

        [Test]
        public void EnemyRowCarriesNoHealthCreditsOrEquipment()
        {
            List<PlayerState> players = new List<PlayerState>
            {
                Player(0, MatchTeam.Alpha, MatchSide.Attack, true),
                Player(5, MatchTeam.Bravo, MatchSide.Defense, false)
            };
            List<ScoreRow5> rows = new List<ScoreRow5>();
            ScoreRows5.Fill(players, MatchTeam.Alpha,
                delegate(PlayerState p) { return 123.4f; },
                false, true, false, rows);
            ScoreRow5 ally = rows[0], enemy = rows[1];
            Assert.AreEqual(73, ally.Health);
            Assert.AreEqual(2400, ally.Credits);
            Assert.AreEqual(ItemIds.Vandal, ally.WeaponId);
            // The cut is in the data, not the painting.
            Assert.AreEqual(-1, enemy.Health);
            Assert.AreEqual(-1, enemy.Credits);
            Assert.AreEqual("", enemy.WeaponId);
            Assert.AreEqual(-1, enemy.ArmorKindValue);
            Assert.AreEqual(-1, enemy.ArmorValue);
            Assert.IsFalse(enemy.HasDevice);
            // Public facts stay: the feed already told everyone.
            Assert.AreEqual(4, enemy.Kills);
            Assert.AreEqual(123.4f, enemy.Adr, 0.01f);
            Assert.AreEqual(800, enemy.RoundStartCredits);
        }

        [Test]
        public void EnemyEquipmentAndDebugFullAreExplicitOptIns()
        {
            List<PlayerState> players = new List<PlayerState>
            {
                Player(5, MatchTeam.Bravo, MatchSide.Defense, false)
            };
            List<ScoreRow5> rows = new List<ScoreRow5>();
            ScoreRows5.Fill(players, MatchTeam.Alpha, null, true, false,
                false, rows);
            Assert.AreEqual(ItemIds.Vandal, rows[0].WeaponId);
            Assert.AreEqual(-1, rows[0].Health,
                "equipment opt-in must not leak health");
            Assert.AreEqual(-1, rows[0].RoundStartCredits);
            ScoreRows5.Fill(players, MatchTeam.Alpha, null, false, false,
                true, rows);
            Assert.AreEqual(73, rows[0].Health);
            Assert.AreEqual(2400, rows[0].Credits);
        }

        // ---- objective prompts follow bindings ------------------------------

        private static ObjectiveFacts5 Live(MatchSide side)
        {
            return new ObjectiveFacts5
            {
                Phase = MatchPhase.RoundLive, Side = side, Alive = true,
                PlantedSite = -1, PlantTimeEnough = true
            };
        }

        [Test]
        public void PlantAndDefusePromptsUseTheLabelsTheyAreHanded()
        {
            ObjectiveFacts5 facts = Live(MatchSide.Attack);
            facts.Carrying = true;
            facts.InPlantZone = true;
            ObjectivePrompt5 prompt = ObjectivePrompts5.Resolve(facts,
                "4", "F", "B", "A", "B-site");
            Assert.AreEqual(ObjectiveKind5.Plant, prompt.Kind);
            Assert.AreEqual("hud.plant_hint", prompt.LocalizationKey);
            Assert.AreEqual("4", prompt.Argument);
            // Rebind the device slot: the prompt follows, no hard cap.
            prompt = ObjectivePrompts5.Resolve(facts, "T", "F", "B",
                "A", "B-site");
            Assert.AreEqual("T", prompt.Argument);

            facts = Live(MatchSide.Defense);
            facts.Planted = true;
            facts.PlantedSite = 1;
            facts.NearPlantedDevice = true;
            prompt = ObjectivePrompts5.Resolve(facts, "4", "F", "B",
                "A", "B-site");
            Assert.AreEqual(ObjectiveKind5.Defuse, prompt.Kind);
            Assert.AreEqual("F", prompt.Argument,
                "defuse is interact, never the specification's 4");
            facts.NearPlantedDevice = false;
            prompt = ObjectivePrompts5.Resolve(facts, "4", "F", "B",
                "A", "B-site");
            Assert.AreEqual(ObjectiveKind5.PlantedDefend, prompt.Kind);
            Assert.AreEqual("B-site", prompt.Argument);
        }

        [Test]
        public void PromptsCoverBuyCarryDroppedAndStayQuietWhenDead()
        {
            ObjectiveFacts5 facts = Live(MatchSide.Attack);
            facts.Phase = MatchPhase.BuyPhase;
            Assert.AreEqual("B", ObjectivePrompts5.Resolve(facts, "4",
                "F", "B", "A", "B-site").Argument);
            facts = Live(MatchSide.Attack);
            facts.Carrying = true;
            Assert.AreEqual(ObjectiveKind5.Carry,
                ObjectivePrompts5.Resolve(facts, "4", "F", "B", "A",
                    "B-site").Kind);
            facts.Carrying = false;
            facts.DeviceDropped = true;
            facts.NearDroppedDevice = true;
            ObjectivePrompt5 prompt = ObjectivePrompts5.Resolve(facts,
                "4", "F", "B", "A", "B-site");
            Assert.AreEqual(ObjectiveKind5.PickupDevice, prompt.Kind);
            Assert.AreEqual("F", prompt.Argument);
            facts.Alive = false;
            Assert.AreEqual(ObjectiveKind5.None,
                ObjectivePrompts5.Resolve(facts, "4", "F", "B", "A",
                    "B-site").Kind);
            // A defender is never handed dropped facts by the HUD, and
            // even the generic line says nothing about the device spot.
            facts = Live(MatchSide.Defense);
            Assert.AreEqual(ObjectiveKind5.Defend,
                ObjectivePrompts5.Resolve(facts, "4", "F", "B", "A",
                    "B-site").Kind);
        }

        // ---- sight cone (the pure half of the supply) ------------------------

        [Test]
        public void ConeRejectsBehindOutsideVerticalAndTooFar()
        {
            Vector3 eye = new Vector3(0f, 1.62f, 0f);
            // Facing north (+Z), bot cone 103 x 71, 80 m.
            Assert.IsTrue(SightCone5.InCone(eye, 0f, 0f,
                new Vector3(0f, 1.4f, 20f), 51.5f, 35.5f, 80f));
            Assert.IsFalse(SightCone5.InCone(eye, 0f, 0f,
                new Vector3(0f, 1.4f, -20f), 51.5f, 35.5f, 80f),
                "unoccluded but behind must never show");
            Assert.IsFalse(SightCone5.InCone(eye, 0f, 0f,
                new Vector3(30f, 1.4f, 5f), 51.5f, 35.5f, 80f));
            Assert.IsFalse(SightCone5.InCone(eye, 0f, 0f,
                new Vector3(0f, 30f, 10f), 51.5f, 35.5f, 80f),
                "above the vertical cone");
            Assert.IsFalse(SightCone5.InCone(eye, 0f, 0f,
                new Vector3(0f, 1.4f, 90f), 51.5f, 35.5f, 80f));
            Assert.IsTrue(SightCone5.InCone(eye, 0f, 0f,
                new Vector3(0f, 1.4f, 90f), 51.5f, 35.5f, 0f),
                "0 = no artificial cap, the human's case");
            // Yaw 90 faces east.
            Assert.IsTrue(SightCone5.InCone(eye, 90f, 0f,
                new Vector3(20f, 1.4f, 0f), 51.5f, 35.5f, 80f));
            // Pitch positive-up.
            Assert.IsTrue(SightCone5.InCone(eye, 0f, 40f,
                new Vector3(0f, 18f, 20f), 51.5f, 35.5f, 80f));
        }

        [Test]
        public void CameraHalfHorizontalMatchesTheLockedFovMaths()
        {
            // 16:9, vertical 70.53 -> horizontal 103 (audit 5.4).
            Assert.AreEqual(51.5f, SightCone5.HalfHorizontalFromCamera(
                70.53f, 16f / 9f), 0.15f);
            // 21:9 keeps the same horizontal by design.
            Assert.AreEqual(51.5f, SightCone5.HalfHorizontalFromCamera(
                56.63f, 21f / 9f), 0.15f);
            // Scoped in, the cone really is narrower.
            Assert.Less(SightCone5.HalfHorizontalFromCamera(20f, 16f / 9f),
                20f);
        }

        [Test]
        public void GateRechecksTheConeTheSupplyClaimed()
        {
            // Even if a sight line were wrongly supplied for an enemy
            // behind the observer, MapVisibility refuses it.
            MapVisibility gate = new MapVisibility();
            List<MapActor> actors = new List<MapActor>
            {
                new MapActor { PlayerId = 0, Side = MatchSide.Attack,
                    Alive = true, X = 0f, Z = 0f, YawDegrees = 0f,
                    ViewHalfAngleDegrees = 51.5f },
                new MapActor { PlayerId = 5, Side = MatchSide.Defense,
                    Alive = true, X = 0f, Z = -10f, YawDegrees = 0f }
            };
            List<MapMarker> output = new List<MapMarker>();
            gate.Update(0f, 0, MatchSide.Attack, actors,
                new List<MapSightLine> { new MapSightLine(0, 5) },
                new MapDevice(), output);
            for (int i = 0; i < output.Count; i++)
                Assert.AreNotEqual(MapMarkerKind.Enemy, output[i].Kind);
            actors[1] = new MapActor { PlayerId = 5,
                Side = MatchSide.Defense, Alive = true, X = 0f, Z = 10f };
            gate.Update(0.1f, 0, MatchSide.Attack, actors,
                new List<MapSightLine> { new MapSightLine(0, 5) },
                new MapDevice(), output);
            bool seen = false;
            for (int i = 0; i < output.Count; i++)
                seen |= output[i].Kind == MapMarkerKind.Enemy &&
                        output[i].InSightNow;
            Assert.IsTrue(seen);
        }

        // ---- frame stats / history ------------------------------------------

        [Test]
        public void FrameStatsReportWorstPercentAndLatencyEstimate()
        {
            HudFrameStats5 stats = new HudFrameStats5();
            for (int i = 0; i < 99; i++) stats.Add(0.01f);
            stats.Add(0.1f);
            Assert.Greater(stats.AverageFps, 80f);
            Assert.AreEqual(10f, stats.OnePercentLowFps, 0.5f);
            Assert.AreEqual(10f + 500f / 128f,
                HudFrameStats5.EstimatedLatencyMs(10f, 128), 0.001f);
        }

        [Test]
        public void HistoryIconsCoverEveryEnding()
        {
            Assert.AreEqual(0, RoundReason5.IconFamily(
                MatchRoundEndReason.DefendersEliminated));
            Assert.AreEqual(0, RoundReason5.IconFamily(
                MatchRoundEndReason.AttackersEliminated));
            Assert.AreEqual(1, RoundReason5.IconFamily(
                MatchRoundEndReason.Detonation));
            Assert.AreEqual(2, RoundReason5.IconFamily(
                MatchRoundEndReason.Defused));
            Assert.AreEqual(3, RoundReason5.IconFamily(
                MatchRoundEndReason.TimeExpired));
            Assert.AreEqual("reason.time_expired",
                RoundReason5.Key(MatchRoundEndReason.TimeExpired));
        }
        [Test]
        public void VisualAudioCueIsCoarseAndRadiusGated()
        {
            // Ahead / right / behind at yaw 0; own feet and out of
            // hearing radius never mark.
            Assert.AreEqual(0, VisualAudioCues5.SectorFor(
                Vector3.zero, 0f, new Vector3(0f, 0f, 10f), 20f));
            Assert.AreEqual(2, VisualAudioCues5.SectorFor(
                Vector3.zero, 0f, new Vector3(10f, 0f, 0f), 20f));
            Assert.AreEqual(4, VisualAudioCues5.SectorFor(
                Vector3.zero, 0f, new Vector3(0f, 0f, -10f), 20f));
            Assert.AreEqual(-1, VisualAudioCues5.SectorFor(
                Vector3.zero, 0f, new Vector3(0f, 0f, 1f), 20f));
            Assert.AreEqual(-1, VisualAudioCues5.SectorFor(
                Vector3.zero, 0f, new Vector3(0f, 0f, 30f), 20f));
        }
    }
}
