using System;
using System.Collections.Generic;
using FpsTraining.Maps;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Patch v2 item 5 (belief map + pre-aim + human-like + callouts)
    /// and item 3 tactical presets (Master/Apex). Pure logic only:
    /// no scene, no NavMesh, no enemy bodies - the fairness contract
    /// is that these APIs cannot even take one. Matrix tests use
    /// synthetic matrices; the null-matrix fallback is the cloud
    /// reality (no MapAnalysisData asset) and is tested as such.
    /// </summary>
    public sealed class PatchV2BeliefTests
    {
        private readonly List<UnityEngine.Object> _made =
            new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _made.Count; i++)
                if (_made[i] != null)
                    UnityEngine.Object.DestroyImmediate(_made[i]);
            _made.Clear();
        }

        private TacticalCatalog Catalog()
        {
            TacticalCatalog c =
                TacticalDefaultContent.CreateRuntimeCatalog();
            _made.Add(c);
            for (int i = 0; i < c.Plans.Count; i++) _made.Add(c.Plans[i]);
            for (int i = 0; i < c.Personalities.Count; i++)
                _made.Add(c.Personalities[i]);
            for (int i = 0; i < c.DifficultyPresets.Count; i++)
                _made.Add(c.DifficultyPresets[i]);
            return c;
        }

        private static BeliefMap DockyardBelief()
        {
            return BeliefMap.ForDockyard(Vector3.zero, null);
        }

        private static EnemyContact ContactAt(Vector3 at,
            ContactSource source, float confidence = 1f, long tick = 0)
        {
            return new EnemyContact(at, Vector3.zero, tick, confidence,
                source, 0);
        }

        private static int NodeIndex(string id)
        {
            for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
                if (DockyardLayout.Nodes[i].Id == id) return i;
            return -1;
        }

        // ---- belief map ------------------------------------------------

        [Test]
        public void BeliefHas46NodesAndNullMatrixFallback()
        {
            BeliefMap belief = DockyardBelief();
            Assert.AreEqual(46, belief.NodeCount);
            Assert.IsFalse(belief.UsingTravelMatrix,
                "cloud has no analysis asset: fallback must say so");
            Assert.IsFalse(belief.UsingVisibilityMatrix);
            Assert.AreEqual(5f, belief.TotalMass, 0.01f);
        }

        [Test]
        public void VisualInjectionConcentratesButStaysOneEnemy()
        {
            BeliefMap belief = DockyardBelief();
            int node = NodeIndex("Hold_ALongCrates");
            Vector3 at = belief.NodePosition(node);
            float before = belief.ProbabilityAt(node);
            belief.ObserveDelivered(
                ContactAt(at, ContactSource.Visual), 1f, 128);
            float after = belief.ProbabilityAt(node);
            Assert.Greater(after, before * 3f);
            Assert.Less(after, 1.6f,
                "one sighting is one enemy, not the whole team");
            float top;
            Assert.AreEqual(node, belief.TopNode(out top));
            Assert.AreEqual(5f, belief.TotalMass, 0.01f,
                "alive-count constraint holds after injection");
            Assert.AreEqual(1,
                belief.SourceCount(BeliefSource.BlackboardVisual));
        }

        [Test]
        public void FootstepRaisesLocalAndRegionMass()
        {
            BeliefMap belief = DockyardBelief();
            int node = NodeIndex("Hold_ALongCrates");
            float regionBefore = belief.RegionMass(MapRegion.ALong);
            float nodeBefore = belief.ProbabilityAt(node);
            belief.ObserveDelivered(ContactAt(belief.NodePosition(node),
                ContactSource.AudioFootstep, 0.5f), 0.5f, 128);
            Assert.Greater(belief.ProbabilityAt(node), nodeBefore);
            Assert.Greater(belief.RegionMass(MapRegion.ALong),
                regionBefore);
            Assert.AreEqual(1,
                belief.SourceCount(BeliefSource.BlackboardFootstep));
        }

        [Test]
        public void ClearedAreaIsNotHighProbability()
        {
            BeliefMap belief = DockyardBelief();
            int node = NodeIndex("Hold_ALongCrates");
            Vector3 at = belief.NodePosition(node);
            // Look north up A Long from south of the crates, see nobody.
            belief.ObserveNegative(at + new Vector3(0f, 0f, -8f), 0f,
                100f, 20f, 0.85f, 128, 0);
            Assert.Less(belief.ProbabilityAt(node), 5f / 46f,
                "cleared node must drop below uniform");
            Assert.AreEqual(5f, belief.TotalMass, 0.01f);
            Assert.AreEqual(1,
                belief.SourceCount(BeliefSource.NegativeVisual));
        }

        [Test]
        public void NegativeEvidenceLowersAVisualPeak()
        {
            BeliefMap belief = DockyardBelief();
            int node = NodeIndex("Hold_ALongCrates");
            Vector3 at = belief.NodePosition(node);
            belief.ObserveDelivered(
                ContactAt(at, ContactSource.Visual), 1f, 0);
            float peak = belief.ProbabilityAt(node);
            for (int i = 0; i < 6; i++)
                belief.ObserveNegative(at + new Vector3(0f, 0f, -8f),
                    0f, 100f, 20f, 0.5f, 128 + i, 0);
            Assert.Less(belief.ProbabilityAt(node), peak * 0.6f);
        }

        [Test]
        public void DiffusionSpreadsAndStaleCertaintyExpires()
        {
            BeliefMap belief = DockyardBelief();
            int node = NodeIndex("Hold_ALongCrates");
            belief.ObserveDelivered(ContactAt(belief.NodePosition(node),
                ContactSource.Visual), 1f, 0);
            float peak0 = belief.ProbabilityAt(node);
            float neighbour0 = belief.MassInRadius(
                belief.NodePosition(node), 12f);
            for (int i = 0; i < 9 * 5; i++) belief.Tick(1f / 9f, i);
            Assert.Less(belief.ProbabilityAt(node), peak0,
                "peak diffuses along travel time");
            Assert.AreEqual(5f, belief.TotalMass, 0.01f);
            for (int i = 0; i < 9 * 25; i++) belief.Tick(1f / 9f, i);
            float top;
            belief.TopNode(out top);
            Assert.Less(top, peak0 * 0.75f,
                "30 s without information: mostly prior again");
            Assert.Greater(neighbour0, 0f);
        }

        [Test]
        public void AliveCountConstraintRenormalisesOnDeath()
        {
            BeliefMap belief = DockyardBelief();
            belief.ObserveDelivered(ContactAt(
                belief.NodePosition(NodeIndex("Hold_ALongCrates")),
                ContactSource.Visual), 1f, 0);
            belief.SetAliveEnemies(3, 128);
            Assert.AreEqual(3f, belief.TotalMass, 0.01f);
            Assert.AreEqual(1,
                belief.SourceCount(BeliefSource.PublicEnemyDeath));
            belief.SetAliveEnemies(0, 256);
            Assert.AreEqual(0f, belief.TotalMass, 0.001f);
        }

        [Test]
        public void BeliefHotPathsDoNotAllocate()
        {
            BeliefMap belief = DockyardBelief();
            Vector3 at = belief.NodePosition(10);
            EnemyContact contact = ContactAt(at, ContactSource.Visual);
            // Warm up JIT/exp paths, then measure collections.
            for (int i = 0; i < 50; i++)
            {
                belief.ObserveDelivered(contact, 0.9f, i);
                belief.Tick(1f / 9f, i);
                belief.ObserveNegative(at, 0f, 100f, 20f, 0.2f, i, 0);
            }
            GC.Collect();
            int gen0 = GC.CollectionCount(0);
            long heap = GC.GetTotalMemory(false);
            for (int i = 0; i < 500; i++)
            {
                belief.ObserveDelivered(contact, 0.9f, i);
                belief.Tick(1f / 9f, i);
                belief.ObserveNegative(at, 0f, 100f, 20f, 0.2f, i, 0);
                float top;
                belief.TopNode(out top);
                belief.RegionMass(MapRegion.SiteA);
            }
            Assert.AreEqual(gen0, GC.CollectionCount(0),
                "no gen0 collections on the belief hot path");
            Assert.Less(GC.GetTotalMemory(false) - heap, 65536,
                "heap growth must stay negligible");
        }

        [Test]
        public void SyntheticMatrixIsUsedWhenProvided()
        {
            Vector3[] positions =
            {
                new Vector3(0f, 0f, 0f), new Vector3(10f, 0f, 0f),
                new Vector3(20f, 0f, 0f)
            };
            int[] regions = { 5, 5, 4 };
            float[] travel = { 0f, 2f, 4f, 2f, 0f, 2f, 4f, 2f, 0f };
            bool[] visible =
            {
                true, true, false, true, true, true, false, true, true
            };
            BeliefMap belief = new BeliefMap(positions, regions,
                travel, visible);
            Assert.IsTrue(belief.UsingTravelMatrix);
            Assert.IsTrue(belief.UsingVisibilityMatrix);
            Assert.AreEqual(4f, belief.TravelSeconds(0, 2), 0.001f);
            Assert.IsFalse(belief.NodesVisible(0, 2));
            Assert.IsTrue(belief.NodesVisible(0, 1));
        }

        [Test]
        public void HabitPriorIsCappedAndSwitchable()
        {
            PlayerHabitPrior habit = new PlayerHabitPrior(46);
            for (int i = 0; i < 40; i++) habit.ObserveSighting(3);
            float[] weights = new float[46];
            habit.WriteWeights(weights);
            Assert.LessOrEqual(weights[3], habit.MaxBoost);
            Assert.Greater(weights[3], 1f);
            habit.Enabled = false;
            habit.WriteWeights(weights);
            Assert.AreEqual(1f, weights[3], 0.001f,
                "disabled habit prior is neutral");
            habit.Enabled = true;
            habit.ObserveSighting(3);
            float before = habit.CountAt(3);
            habit.DecayRound();
            Assert.Less(habit.CountAt(3), before);
        }

        // ---- pre-aim -----------------------------------------------------

        [Test]
        public void PreAimPicksMostDangerousVisibleAngle()
        {
            // Three nodes east/west/north; belief peak west but the
            // visibility matrix says west is not visible from here.
            Vector3[] positions =
            {
                new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 15f),
                new Vector3(-15f, 0f, 0f), new Vector3(15f, 0f, 0f)
            };
            int[] regions = { 5, 5, 5, 5 };
            float[] travel = new float[16];
            bool[] visible = new bool[16];
            for (int i = 0; i < 16; i++) { travel[i] = 3f; visible[i] = true; }
            visible[0 * 4 + 2] = false; // west not visible from node 0
            BeliefMap belief = new BeliefMap(positions, regions,
                travel, visible);
            belief.ResetRound(5, null, 0);
            belief.ObserveDelivered(ContactAt(positions[2],
                ContactSource.Visual), 1f, 0);
            belief.ObserveDelivered(ContactAt(positions[1],
                ContactSource.AudioFootstep, 0.5f), 0.5f, 0);
            AIDifficultyPreset preset = Catalog()
                .PresetForTier(TacticalDifficultyTier.Apex);
            PreAimDecision decision = PreAimLogic.ChooseAngle(belief,
                positions[0], 0f, preset, 0f, 0.05f);
            Assert.IsTrue(decision.HasAngle);
            Assert.AreNotEqual(2, decision.NodeIndex,
                "invisible angle must not be pre-aimed");
            Assert.AreEqual(1, decision.NodeIndex);
            Assert.AreEqual(0f, decision.YawDegrees, 3f,
                "north node, near-zero placement error at Apex");
        }

        [Test]
        public void PreAimHeadHeightAndCrouchPitch()
        {
            Vector3 eye = new Vector3(0f, 1.62f, 0f);
            Vector3 flat = new Vector3(0f, 0f, 10f);
            Assert.AreEqual(0f, PreAimLogic.HeadPitchDegrees(
                eye, flat, false), 0.01f, "standing head = eye height");
            Assert.Less(PreAimLogic.HeadPitchDegrees(eye, flat, true),
                -2f, "crouched defuser head pitches down");
            Vector3 platform = new Vector3(0f, 3f, 10f);
            Assert.Greater(PreAimLogic.HeadPitchDegrees(
                eye, platform, false), 10f, "raised angle pitches up");
        }

        [Test]
        public void PrefireGateNeedsBeliefFreshContactAndAmmo()
        {
            AIDifficultyPreset apex = Catalog()
                .PresetForTier(TacticalDifficultyTier.Apex);
            int burst;
            Assert.IsTrue(PreAimLogic.PrefireGate(apex, 0.9f, 0.5f,
                25, 25, 0f, out burst));
            Assert.Greater(burst, 0);
            Assert.IsFalse(PreAimLogic.PrefireGate(apex, 0.3f, 0.5f,
                25, 25, 0f, out burst), "low belief: no prefire");
            Assert.IsFalse(PreAimLogic.PrefireGate(apex, 0.9f, 5f,
                25, 25, 0f, out burst), "stale contact: no prefire");
            Assert.IsFalse(PreAimLogic.PrefireGate(apex, 0.9f, 0.5f,
                8, 25, 0f, out burst), "magazine reserve kept");
            AIDifficultyPreset easy = Catalog()
                .PresetForTier(TacticalDifficultyTier.Easy);
            Assert.IsFalse(PreAimLogic.PrefireGate(easy, 0.9f, 0.5f,
                25, 25, 0.5f, out burst),
                "easy brain rarely prefires");
        }

        [Test]
        public void ReloadPunishClimbsTheLadder()
        {
            TacticalCatalog catalog = Catalog();
            float easy = PreAimLogic.ReloadPunishDelay(
                catalog.PresetForTier(TacticalDifficultyTier.Easy),
                10f, 0.5f);
            float apex = PreAimLogic.ReloadPunishDelay(
                catalog.PresetForTier(TacticalDifficultyTier.Apex),
                10f, 0.5f);
            Assert.AreEqual(-1f, easy, "easy holds on a reload sound");
            Assert.GreaterOrEqual(apex, 0f, "apex punishes it");
            Assert.AreEqual(-1f, PreAimLogic.ReloadPunishDelay(
                catalog.PresetForTier(TacticalDifficultyTier.Apex),
                40f, 0f), "too far to punish");
        }

        // ---- defuse contest ----------------------------------------------

        private static DefuseContestInput Contest(bool los, int near,
            float deviceLeft, float defuseLeft, bool beforeCheckpoint)
        {
            DefuseContestInput input = new DefuseContestInput();
            input.HeardDefuse = true;
            input.HasLineOfSight = los;
            input.SwingersNear = near;
            input.OwnAlive = 3;
            input.EnemyAliveBelieved = 2;
            input.DeviceSecondsLeft = deviceLeft;
            input.DefuseSecondsLeft = defuseLeft;
            input.BeforeCheckpoint = beforeCheckpoint;
            input.TravelSecondsToDevice = 1.5f;
            input.Roll = 0.1f;
            input.PeeksShown = 0;
            return input;
        }

        [Test]
        public void DefuseContestStylesFollowNumbersAndClock()
        {
            AIDifficultyPreset master = Catalog()
                .PresetForTier(TacticalDifficultyTier.Master);
            Assert.AreEqual(DefuseContestAction.HoldAndFire,
                DefuseContestLogic.Decide(master,
                    Contest(true, 1, 20f, 7f, true)).Action,
                "line of sight: shoot, do not swing");
            DefuseContestDecision wide = DefuseContestLogic.Decide(
                master, Contest(false, 2, 25f, 7f, true));
            Assert.AreEqual(DefuseContestAction.WideSwing, wide.Action);
            Assert.IsTrue(wide.Simultaneous,
                "master swings together");
            Assert.GreaterOrEqual(wide.SwingDelaySeconds, 0.2f);
            Assert.LessOrEqual(wide.SwingDelaySeconds, 2.8f);
            Assert.IsTrue(wide.AimAtCrouchHeadHeight);
            Assert.AreEqual(DefuseContestAction.ShoulderPeek,
                DefuseContestLogic.Decide(master,
                    Contest(false, 1, 25f, 7f, true)).Action,
                "lone bot shoulders first");
            DefuseContestInput jiggle = Contest(false, 1, 25f, 7f, true);
            jiggle.PeeksShown = 1;
            Assert.AreEqual(DefuseContestAction.JigglePeek,
                DefuseContestLogic.Decide(master, jiggle).Action);
            Assert.AreEqual(DefuseContestAction.FullCommit,
                DefuseContestLogic.Decide(master,
                    Contest(false, 1, 8.5f, 7f, false)).Action,
                "clock critical: commit now");
            Assert.AreEqual(DefuseContestAction.HoldCrossfire,
                DefuseContestLogic.Decide(master,
                    Contest(false, 2, 6f, 7f, false)).Action,
                "channel cannot finish in time: clock already won");
            DefuseContestDecision checkpoint =
                DefuseContestLogic.Decide(master,
                    Contest(false, 1, 11f, 7f, true));
            Assert.IsTrue(checkpoint.MustInterruptBeforeCheckpoint);
        }

        [Test]
        public void DefuseCoverageWarningsAreData()
        {
            BeliefMap belief = DockyardBelief();
            int[] defuse = { NodeIndex("Defuse_AWest") };
            int[] cover =
            {
                NodeIndex("Hold_ABack"), NodeIndex("Cover_SiteACenter")
            };
            DefuseCoverageWarning[] warnings =
                new DefuseCoverageWarning[4];
            int count = DefuseContestLogic.BuildCoverageWarnings(
                belief, defuse, 1, cover, 2, warnings);
            // No visibility matrix in the cloud: range fallback.
            DefuseCoverageWarning w = DefuseContestLogic.CheckCoverage(
                belief, defuse[0], cover, 2);
            Assert.AreEqual(2, w.CoverNodesChecked);
            Assert.GreaterOrEqual(count, 0);
            // Synthetic matrix: nobody sees the spot = hard warning.
            Vector3[] positions =
            {
                new Vector3(0f, 0f, 0f), new Vector3(10f, 0f, 0f)
            };
            float[] travel = { 0f, 2f, 2f, 0f };
            bool[] visible = { true, false, false, true };
            BeliefMap blind = new BeliefMap(positions,
                new[] { 4, 4 }, travel, visible);
            DefuseCoverageWarning hard =
                DefuseContestLogic.CheckCoverage(blind, 0,
                    new[] { 1 }, 1);
            Assert.AreEqual(2, hard.Severity);
            Assert.AreEqual(0f, hard.CoverageFraction, 0.001f);
        }

        // ---- human-like / diversity ---------------------------------------

        [Test]
        public void HumanlikeDecisions()
        {
            TacticalCatalog catalog = Catalog();
            AIDifficultyPreset apex =
                catalog.PresetForTier(TacticalDifficultyTier.Apex);
            AIDifficultyPreset easy =
                catalog.PresetForTier(TacticalDifficultyTier.Easy);
            Assert.Less(HumanlikeLogic.HesitationSeconds(apex, 0.5f),
                HumanlikeLogic.HesitationSeconds(easy, 0.5f));
            Assert.AreEqual(HumanlikeAction.FallBackSave,
                HumanlikeLogic.LowHealthDecision(apex, 15, 2, 4,
                    true, 0f));
            Assert.AreEqual(HumanlikeAction.Continue,
                HumanlikeLogic.LowHealthDecision(apex, 90, 5, 5,
                    false, 0f));
            Assert.IsTrue(HumanlikeLogic.ShouldRepositionAfterKill(
                apex, 0.1f));
            Assert.AreEqual(PeekStyleChoice.Shoulder,
                HumanlikeLogic.BaitPeek(apex, 0, 0f));
            Assert.AreEqual(PeekStyleChoice.Jiggle,
                HumanlikeLogic.BaitPeek(apex, 1, 0f));
            Assert.AreNotEqual(0f,
                HumanlikeLogic.CrossfireYawOffset(apex, 0f, 0.9f));
            Assert.IsTrue(HumanlikeLogic.ReadsFake(apex, 0.7f, 0f),
                "apex reads a one-visual fake");
            Assert.IsFalse(HumanlikeLogic.ReadsFake(easy, 0.7f, 0.5f));
            Assert.AreEqual(1f, HumanlikeLogic.DiversityWeight(0));
            Assert.Less(HumanlikeLogic.DiversityWeight(3), 0.2f);
        }

        [Test]
        public void TenRoundsStayDiverse()
        {
            // Pure-logic mirror of weighted tactic picking with the
            // diversity weight: 10 rounds, 6 openers, fixed seed.
            TacticalRandom rng = new TacticalRandom(12345);
            int[] counts = new int[6];
            int distinct = 0;
            for (int round = 0; round < 10; round++)
            {
                float total = 0f;
                for (int i = 0; i < 6; i++)
                    total += HumanlikeLogic.DiversityWeight(counts[i]);
                float roll = rng.NextFloat() * total;
                int pick = 5;
                float acc = 0f;
                for (int i = 0; i < 6; i++)
                {
                    acc += HumanlikeLogic.DiversityWeight(counts[i]);
                    if (roll < acc) { pick = i; break; }
                }
                if (counts[pick] == 0) distinct++;
                counts[pick]++;
            }
            Assert.GreaterOrEqual(distinct, 4,
                "10 rounds must not collapse onto one opener");
            for (int i = 0; i < 6; i++)
                Assert.LessOrEqual(counts[i], 4);
        }

        // ---- callouts -------------------------------------------------------

        [Test]
        public void CalloutsRespectDelayTeamCooldownAndOffSwitch()
        {
            CalloutQueue queue = new CalloutQueue();
            // Observed tick 0, comm delay 0.30 s at 128 Hz = 38 ticks.
            Assert.IsTrue(queue.Enqueue(0, MapRegion.ALong,
                CalloutKind.Footstep, 2, 0, 38, 1, 0.5f));
            CalloutEvent e;
            Assert.IsFalse(queue.Poll(37, 0, out e),
                "nothing before the comm delay");
            Assert.IsFalse(queue.Poll(38, 1, out e),
                "other team never receives it");
            Assert.IsTrue(queue.Poll(38, 0, out e));
            Assert.AreEqual(MapRegion.ALong, e.Region);
            Assert.AreEqual(2, e.CountEstimate);
            Assert.IsTrue(CalloutText.FormatChinese(e).Contains("A长道"));
            // Cooldown: same region+kind inside 3 s is dropped.
            Assert.IsFalse(queue.Enqueue(0, MapRegion.ALong,
                CalloutKind.Footstep, 1, 100, 138, 1, 0.5f));
            Assert.AreEqual(1, queue.DroppedCooldown);
            queue.Enabled = false;
            Assert.IsFalse(queue.Enqueue(0, MapRegion.SiteB,
                CalloutKind.Visual, 1, 1000, 1000, 0, 1f));
            Assert.IsFalse(queue.Poll(2000, 0, out e));
        }

        // ---- difficulty ladder / adaptive -----------------------------------

        [Test]
        public void MasterApexSpecValuesAndLadderMonotonic()
        {
            TacticalCatalog catalog = Catalog();
            Assert.AreEqual(6, catalog.DifficultyPresets.Count);
            AIDifficultyPreset master =
                catalog.PresetForTier(TacticalDifficultyTier.Master);
            AIDifficultyPreset apex =
                catalog.PresetForTier(TacticalDifficultyTier.Apex);
            Assert.AreEqual(0.30f, master.CommDelaySeconds, 0.001f);
            Assert.AreEqual(0.20f, apex.CommDelaySeconds, 0.001f);
            Assert.AreEqual(0.5f, master.SyncErrorSeconds, 0.001f);
            Assert.AreEqual(0.3f, apex.SyncErrorSeconds, 0.001f);
            Assert.AreEqual(0.015f, master.MistakeProbability, 0.0001f);
            Assert.AreEqual(0.005f, apex.MistakeProbability, 0.0001f);
            Assert.AreEqual(0.95f, master.TradeProbability, 0.001f);
            Assert.AreEqual(0.98f, apex.TradeProbability, 0.001f);
            Assert.AreEqual(0.95f, master.RetakeSyncProbability, 0.001f);
            Assert.AreEqual(0.98f, apex.RetakeSyncProbability, 0.001f);
            Assert.AreEqual(0.95f, master.QuietMovementProbability, 0.001f);
            Assert.AreEqual(0.98f, apex.QuietMovementProbability, 0.001f);
            Assert.Greater(master.RotateConfirmationThreshold, 0.70f,
                "master does not rotate on one visual");
            Assert.Greater(apex.RotateConfirmationThreshold,
                master.RotateConfirmationThreshold);
            // Whole ladder monotonic in the headline parameters.
            AIDifficultyPreset lower = null;
            for (int t = 0; t <= (int)TacticalDifficultyTier.Apex; t++)
            {
                AIDifficultyPreset d = catalog.PresetForTier(
                    (TacticalDifficultyTier)t);
                Assert.IsNotNull(d, "tier " + t);
                if (lower != null)
                {
                    Assert.LessOrEqual(d.CommDelaySeconds,
                        lower.CommDelaySeconds);
                    Assert.LessOrEqual(d.MistakeProbability,
                        lower.MistakeProbability);
                    Assert.LessOrEqual(d.SyncErrorSeconds,
                        lower.SyncErrorSeconds);
                    Assert.GreaterOrEqual(d.TradeProbability,
                        lower.TradeProbability);
                    Assert.GreaterOrEqual(d.QuietMovementProbability,
                        lower.QuietMovementProbability);
                    Assert.GreaterOrEqual(d.CrossfireProbability,
                        lower.CrossfireProbability);
                    Assert.GreaterOrEqual(
                        d.SimultaneousSwingProbability,
                        lower.SimultaneousSwingProbability);
                    Assert.GreaterOrEqual(d.ClutchIsolateProbability,
                        lower.ClutchIsolateProbability);
                    Assert.GreaterOrEqual(d.ReloadPunishProbability,
                        lower.ReloadPunishProbability);
                    Assert.GreaterOrEqual(
                        d.RepositionAfterKillProbability,
                        lower.RepositionAfterKillProbability);
                    Assert.GreaterOrEqual(d.FakeResistanceProbability,
                        lower.FakeResistanceProbability);
                    Assert.LessOrEqual(d.PreAimErrorDegrees,
                        lower.PreAimErrorDegrees);
                }
                lower = d;
            }
            Assert.IsEmpty(catalog.Problems(),
                string.Join("\n", catalog.Problems().ToArray()));
        }

        [Test]
        public void ExpertLookupNeverReturnsMasterOrApex()
        {
            TacticalCatalog catalog = Catalog();
            Assert.AreEqual(TacticalDifficultyTier.Expert,
                catalog.PresetFor(BotDifficultyChoice.Expert).Tier);
            Assert.AreEqual(TacticalDifficultyTier.Master,
                catalog.PresetForTacticalIndex(4).Tier);
            Assert.AreEqual(TacticalDifficultyTier.Apex,
                catalog.PresetForTacticalIndex(5).Tier);
            Assert.AreEqual(TacticalDifficultyTier.Apex,
                catalog.PresetForTacticalIndex(99).Tier,
                "index clamps to the ladder");
            Assert.AreEqual(TacticalDifficultyTier.Easy,
                catalog.PresetForTacticalIndex(-3).Tier);
        }

        [Test]
        public void AdaptiveDifficultyDefaultOffAndBounded()
        {
            TacticalCatalog catalog = Catalog();
            Assert.IsFalse(catalog.AdaptiveDifficultyEnabled,
                "adaptive difficulty is opt-in, default off");
            AIDifficultyPreset authored =
                catalog.PresetForTier(TacticalDifficultyTier.Medium);
            AIDifficultyPreset clone = authored.CloneRuntime();
            _made.Add(clone);
            AdaptiveDifficultyState adaptive =
                new AdaptiveDifficultyState();
            adaptive.Reset(false);
            adaptive.ObserveRound(false, 5);
            adaptive.ApplyTo(authored, clone);
            Assert.AreEqual(authored.CommDelaySeconds,
                clone.CommDelaySeconds, 0.001f,
                "disabled adaptive changes nothing");
            adaptive.Reset(true);
            for (int i = 0; i < 30; i++)
                adaptive.ObserveRound(false, 5);
            Assert.LessOrEqual(adaptive.Rating, 1f);
            adaptive.ApplyTo(authored, clone);
            Assert.Less(clone.CommDelaySeconds,
                authored.CommDelaySeconds);
            Assert.GreaterOrEqual(clone.CommDelaySeconds, 0.15f,
                "comm delay floor: never instant callouts");
            Assert.AreEqual(0.9f, authored.CommDelaySeconds, 0.001f,
                "authored asset untouched");
        }
    }
}
