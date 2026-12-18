using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Stage-4 4A: blackboard fairness/delay/decay, tactic anti-repeat
    /// and share, difficulty probabilities, deadlines, content and
    /// analysis structure.
    ///
    /// PRE-REGISTERED probability protocol (plan reviews 2026-12-16,
    /// fixed before any result was seen; do not retune seeds to pass):
    /// probability metrics n=20000 per preset, seeds derived from
    /// 20261216 by preset/metric index, tolerance 4 binomial standard
    /// errors + 0.002. Tactic share: denominator is consecutive picks
    /// for ONE side+phase, n=4000, economies cycled in a fixed pattern,
    /// results settled by a fixed pattern; no category may exceed 50 %
    /// and no category may repeat back to back. Match win rates are
    /// 4E's problem and must report denominators plus same-match round
    /// correlation - nothing here claims them.
    /// </summary>
    public sealed class TacticalAiTests
    {
        private const long SeedBase = 20261216L;
        private const int ProbabilitySamples = 20000;
        private const int ShareRounds = 4000;
        private readonly List<UnityEngine.Object> _made =
            new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _made.Count; i++)
                if (_made[i] != null) UnityEngine.Object.DestroyImmediate(_made[i]);
            _made.Clear();
        }

        private TacticalCatalog Catalog()
        {
            TacticalCatalog c = TacticalDefaultContent.CreateRuntimeCatalog();
            _made.Add(c);
            for (int i = 0; i < c.Plans.Count; i++) _made.Add(c.Plans[i]);
            for (int i = 0; i < c.Personalities.Count; i++) _made.Add(c.Personalities[i]);
            for (int i = 0; i < c.DifficultyPresets.Count; i++) _made.Add(c.DifficultyPresets[i]);
            return c;
        }

        private static EnemyContact Contact(float x, float z, long tick,
            float confidence = 1f, ContactSource source = ContactSource.Visual,
            int reporter = 0)
        {
            return new EnemyContact(new Vector3(x, 0f, z), Vector3.zero,
                tick, confidence, source, reporter);
        }

        // ---- fairness structure and blackboard --------------------------------

        [Test]
        public void EnemyContactCarriesOnlyTheSixWhitelistedFields()
        {
            FieldInfo[] fields = typeof(EnemyContact).GetFields(
                BindingFlags.Public | BindingFlags.Instance);
            Assert.AreEqual(6, fields.Length);
            List<string> names = new List<string>();
            for (int i = 0; i < fields.Length; i++) names.Add(fields[i].Name);
            CollectionAssert.AreEquivalent(new[]
            {
                "Position", "EstimatedVelocity", "Tick", "Confidence",
                "Source", "ReporterSlot"
            }, names);
        }

        [Test]
        public void BlackboardDelaysByTicksAndAuditsSources()
        {
            TeamBlackboard board = new TeamBlackboard(128, 8f, 0.08f);
            board.Report(Contact(0f, 0f, 0), 0.9f); // 115 ticks
            board.Report(Contact(20f, 0f, 0, 0.6f,
                ContactSource.AudioGunshot, 1), 128L);
            board.Tick(114);
            Assert.AreEqual(0, board.ContactCount, "nothing arrives early");
            board.Tick(115);
            Assert.AreEqual(1, board.ContactCount);
            board.Tick(128);
            Assert.AreEqual(2, board.ContactCount);
            Assert.AreEqual(2, board.ReportsReceived);
            Assert.AreEqual(2, board.ReportsDelivered);
            Assert.AreEqual(1, board.SourceCount(ContactSource.Visual));
            Assert.AreEqual(1, board.SourceCount(ContactSource.AudioGunshot));
            Assert.AreEqual(115L, board.EarliestDeliveryTick);
        }

        [Test]
        public void ConfidenceHalvesEveryEightSecondsAndExpires()
        {
            TeamBlackboard board = new TeamBlackboard(128, 8f, 0.08f);
            EnemyContact c = Contact(0f, 0f, 0);
            Assert.AreEqual(1f, board.ConfidenceAt(c, 0), 0.001f);
            Assert.AreEqual(0.5f, board.ConfidenceAt(c, 8 * 128), 0.001f);
            Assert.AreEqual(0.25f, board.ConfidenceAt(c, 16 * 128), 0.001f);
            board.Report(c, 0L);
            board.Tick(0);
            Assert.AreEqual(1, board.ContactCount);
            board.Tick(40 * 128); // 1 * 0.5^5 = 0.031 < 0.08 floor
            Assert.AreEqual(0, board.ContactCount);
            Assert.AreEqual(1, board.ContactsExpired);
        }

        [Test]
        public void IndependentContactsAreSpatialAndRefreshesMerge()
        {
            TeamBlackboard board = new TeamBlackboard(128, 8f, 0.08f);
            board.Report(Contact(0f, 0f, 0, 1f, ContactSource.Visual, 0), 0L);
            board.Report(Contact(2f, 0f, 0, 0.6f,
                ContactSource.AudioGunshot, 1), 0L);
            board.Report(Contact(30f, 0f, 0, 1f, ContactSource.Visual, 2), 0L);
            board.Tick(0);
            Assert.AreEqual(3, board.ContactCount);
            Assert.AreEqual(2, board.CountIndependent(0, 7f),
                "two callouts 2 m apart are one enemy until proven otherwise");
            // Same reporter/source/place within a second refreshes.
            board.Report(Contact(1f, 0f, 64, 1f, ContactSource.Visual, 0), 64L);
            board.Tick(64);
            Assert.AreEqual(3, board.ContactCount);
            Assert.AreEqual(1, board.ContactsMerged);
            Assert.AreEqual(2, board.CountNear(Vector3.zero, 7f, 64));
        }

        [Test]
        public void RepeatedSoundKeepsItsCorrelatedBias()
        {
            TacticalRandom random = new TacticalRandom(SeedBase);
            SoundErrorBias bias = SoundErrorBias.Create(random);
            Vector3 listener = Vector3.zero;
            Vector3 source = new Vector3(20f, 0f, 0f);
            Vector3 first = bias.Apply(listener, source, 0.15f, 0.8f);
            for (int i = 0; i < 50; i++)
                Assert.AreEqual(first, bias.Apply(listener, source, 0.15f, 0.8f),
                    "N beeps must not average the error away");
            float error = Vector3.Distance(first, source);
            Assert.GreaterOrEqual(error, 1.5f - 0.001f); // >= half of 3 m
            Assert.LessOrEqual(error, 3f + 0.001f);
            // Close sound: absolute floor, never near-exact.
            Vector3 close = bias.Apply(listener, new Vector3(1f, 0f, 0f),
                0.15f, 0.8f);
            Assert.GreaterOrEqual(
                Vector3.Distance(close, new Vector3(1f, 0f, 0f)), 0.4f - 0.001f);
            // Occlusion only ever makes it worse.
            Vector3 occluded = bias.Apply(listener, source, 0.15f, 0.8f, 1.6f);
            Assert.Greater(Vector3.Distance(occluded, source), error);
        }

        [Test]
        public void RandomStreamsAreIndependentAndSeeded()
        {
            TacticalRandomStreams a = new TacticalRandomStreams(SeedBase);
            TacticalRandomStreams b = new TacticalRandomStreams(SeedBase);
            for (int i = 0; i < 100; i++) a.Perception.NextFloat();
            for (int i = 0; i < 20; i++)
                Assert.AreEqual(b.Selection.NextFloat(), a.Selection.NextFloat(),
                    "perception draws must not shift tactic selection");
            Assert.AreNotEqual(
                a.StreamSeed(TacticalRandomStream.Selection),
                a.StreamSeed(TacticalRandomStream.Perception));
        }

        // ---- content -------------------------------------------------------------

        [Test]
        public void DefaultContentIsCompleteAndReferencesRealNodes()
        {
            TacticalCatalog catalog = Catalog();
            Assert.AreEqual(28, catalog.Plans.Count);
            Assert.GreaterOrEqual(catalog.Personalities.Count, 5);
            Assert.AreEqual(6, catalog.DifficultyPresets.Count); // +Master/Apex patch v2
            List<string> problems = catalog.Problems();
            Assert.IsEmpty(problems, string.Join("\n", problems.ToArray()));

            TacticCategory[] attack =
            {
                TacticCategory.Default, TacticCategory.Rush,
                TacticCategory.Split, TacticCategory.MidControl,
                TacticCategory.FakeHit, TacticCategory.SlowLurk
            };
            for (int i = 0; i < attack.Length; i++)
                for (int site = 0; site < 2; site++)
                    Assert.AreEqual(1, Count(catalog, MatchSide.Attack,
                        TacticPhase.Round, attack[i], (TacticalSite)site),
                        attack[i] + " " + (TacticalSite)site);
            string[] defence = { "def_212", "def_131", "def_stack_a",
                "def_stack_b", "def_aggressive", "def_conservative" };
            for (int i = 0; i < defence.Length; i++)
                Assert.IsNotNull(catalog.PlanById(defence[i]), defence[i]);
            for (int site = 0; site < 2; site++)
            {
                Assert.AreEqual(3, CountPhase(catalog, TacticPhase.PostPlant,
                    (TacticalSite)site));
                Assert.AreEqual(2, CountPhase(catalog, TacticPhase.Retake,
                    (TacticalSite)site));
            }
            // Every attack round plan plants; every seat has steps.
            for (int i = 0; i < catalog.Plans.Count; i++)
            {
                TacticPlan p = catalog.Plans[i];
                Assert.AreEqual(5, p.Roles.Count, p.Id);
                if (p.Side != MatchSide.Attack || p.Phase != TacticPhase.Round)
                    continue;
                bool plants = false;
                for (int r = 0; r < p.Roles.Count; r++)
                    for (int s = 0; s < p.Roles[r].Steps.Count; s++)
                        if (p.Roles[r].Steps[s].Type == TacticalStepType.Plant)
                            plants = true;
                Assert.IsTrue(plants, p.Id + " never plants");
            }
        }

        private static int Count(TacticalCatalog c, MatchSide side,
            TacticPhase phase, TacticCategory category, TacticalSite site)
        {
            int n = 0;
            for (int i = 0; i < c.Plans.Count; i++)
                if (c.Plans[i].Side == side && c.Plans[i].Phase == phase &&
                    c.Plans[i].Category == category && c.Plans[i].Site == site) n++;
            return n;
        }

        private static int CountPhase(TacticalCatalog c, TacticPhase phase,
            TacticalSite site)
        {
            int n = 0;
            for (int i = 0; i < c.Plans.Count; i++)
                if (c.Plans[i].Phase == phase && c.Plans[i].Site == site) n++;
            return n;
        }

        [Test]
        public void DifficultyTableMatchesTheSpec()
        {
            TacticalCatalog catalog = Catalog();
            float[] comm = { 1.2f, 0.9f, 0.6f, 0.4f };
            float[] sync = { 5f, 3f, 1.5f, 0.7f };
            float[] mistake = { 0.25f, 0.15f, 0.07f, 0.03f };
            float[] trade = { 0.40f, 0.60f, 0.80f, 0.92f };
            float[] quiet = { 0.20f, 0.45f, 0.70f, 0.90f };
            float[] retake = { 0.15f, 0.40f, 0.70f, 0.90f };
            float previousThreshold = 0f;
            for (int i = 0; i < 4; i++)
            {
                AIDifficultyPreset d = catalog.DifficultyPresets[i];
                Assert.AreEqual(comm[i], d.CommDelaySeconds, 0.001f, d.Id);
                Assert.AreEqual(sync[i], d.SyncErrorSeconds, 0.001f, d.Id);
                Assert.AreEqual(mistake[i], d.MistakeProbability, 0.001f, d.Id);
                Assert.AreEqual(trade[i], d.TradeProbability, 0.001f, d.Id);
                Assert.AreEqual(quiet[i], d.QuietMovementProbability, 0.001f, d.Id);
                Assert.AreEqual(retake[i], d.RetakeSyncProbability, 0.001f, d.Id);
                Assert.Greater(d.RotateConfirmationThreshold, previousThreshold,
                    "rotation threshold rises low/medium/higher/high");
                previousThreshold = d.RotateConfirmationThreshold;
            }
            Assert.AreEqual(0.15f, catalog.SoundPositionErrorFraction, 0.001f);
            Assert.AreEqual(8f, catalog.ContactHalfLifeSeconds, 0.001f);
            Assert.AreEqual(45f, catalog.CommitDeadlineSecondsRemaining, 0.001f);
            Assert.GreaterOrEqual(catalog.DecisionHz, 8f);
            Assert.LessOrEqual(catalog.DecisionHz, 10f);
        }

        // ---- selection --------------------------------------------------------------

        [Test]
        public void NoCategoryRepeatsOrDominatesOverFourThousandRounds()
        {
            TacticalCatalog catalog = Catalog();
            BuyStrategy[] economies =
            {
                BuyStrategy.FullBuy, BuyStrategy.FullBuy, BuyStrategy.HalfBuy,
                BuyStrategy.FullBuy, BuyStrategy.ForceBuy, BuyStrategy.Eco,
                BuyStrategy.FullBuy, BuyStrategy.Pistol
            };
            MatchSide[] sides = { MatchSide.Attack, MatchSide.Defense };
            for (int s = 0; s < sides.Length; s++)
            {
                TacticalSelector selector = new TacticalSelector();
                TacticHistory history = new TacticHistory();
                TacticalRandom random = new TacticalRandom(SeedBase + s * 7919L);
                Dictionary<TacticCategory, int> counts =
                    new Dictionary<TacticCategory, int>();
                TacticCategory previous = TacticCategory.Retake;
                bool first = true;
                for (int round = 0; round < ShareRounds; round++)
                {
                    TacticSelectionContext c = TacticSelectionContext.RoundStart(
                        sides[s], economies[round % economies.Length],
                        round % 24 + 1);
                    c.ScoreDifference = (round % 9) - 4;
                    c.IsPistolRound = c.Economy == BuyStrategy.Pistol;
                    TacticPlan plan = selector.Select(catalog.Plans, c,
                        history, random);
                    Assert.IsNotNull(plan);
                    Assert.AreEqual(sides[s], plan.Side);
                    Assert.IsTrue(TacticalEconomy.Allows(
                        plan.AllowedEconomies, c.Economy),
                        plan.Id + " picked on " + c.Economy);
                    if (!first)
                        Assert.AreNotEqual(previous, plan.Category,
                            sides[s] + " round " + round + " repeated " + plan.Category);
                    first = false;
                    previous = plan.Category;
                    counts[plan.Category] = counts.ContainsKey(plan.Category)
                        ? counts[plan.Category] + 1 : 1;
                    history.Record(plan);
                    history.MarkResult(sides[s], TacticPhase.Round, round % 3 != 0);
                }
                foreach (KeyValuePair<TacticCategory, int> pair in counts)
                    Assert.LessOrEqual(pair.Value / (float)ShareRounds, 0.50f,
                        sides[s] + " " + pair.Key + " share " +
                        pair.Value + "/" + ShareRounds);
                Assert.GreaterOrEqual(counts.Count, 5,
                    sides[s] + " must actually use its playbook");
            }
        }

        [Test]
        public void PostPlantNeverRepeatsTheExactPlanAndHonoursSite()
        {
            TacticalCatalog catalog = Catalog();
            TacticalSelector selector = new TacticalSelector();
            TacticHistory history = new TacticHistory();
            TacticalRandom random = new TacticalRandom(SeedBase + 13L);
            string previous = null;
            for (int i = 0; i < 500; i++)
            {
                TacticSelectionContext c = TacticSelectionContext.RoundStart(
                    MatchSide.Attack, BuyStrategy.FullBuy, 5);
                c.Phase = TacticPhase.PostPlant;
                c.RequiredSite = TacticalSite.B;
                c.AvailablePlayers = 2;
                TacticPlan plan = selector.Select(catalog.Plans, c, history, random);
                Assert.IsNotNull(plan);
                Assert.AreEqual(TacticalSite.B, plan.Site);
                Assert.AreNotEqual(previous, plan.Id);
                previous = plan.Id;
                history.Record(plan);
            }
        }

        // ---- probabilities (pre-registered, see class summary) ------------------------

        private static void AssertProbability(string name, float expected,
            int hits)
        {
            float observed = hits / (float)ProbabilitySamples;
            float tolerance = 4f * Mathf.Sqrt(
                expected * (1f - expected) / ProbabilitySamples) + 0.002f;
            Assert.AreEqual(expected, observed, tolerance,
                name + " n=" + ProbabilitySamples);
        }

        [Test]
        public void DifficultyProbabilitiesLandOnTheTable()
        {
            TacticalCatalog catalog = Catalog();
            for (int i = 0; i < 4; i++)
            {
                AIDifficultyPreset d = catalog.DifficultyPresets[i];
                int trade = 0, quiet = 0, sync = 0, mistake = 0, save = 0;
                TacticalRandom rTrade = new TacticalRandom(SeedBase + i * 1000L + 1);
                TacticalRandom rQuiet = new TacticalRandom(SeedBase + i * 1000L + 2);
                TacticalRandom rSync = new TacticalRandom(SeedBase + i * 1000L + 3);
                TacticalRandom rMistake = new TacticalRandom(SeedBase + i * 1000L + 4);
                TacticalRandom rSave = new TacticalRandom(SeedBase + i * 1000L + 5);
                for (int n = 0; n < ProbabilitySamples; n++)
                {
                    if (TacticalLogic.ShouldTrade(d, rTrade)) trade++;
                    if (TacticalLogic.ShouldMoveQuiet(d, rQuiet)) quiet++;
                    if (TacticalLogic.ShouldSyncRetake(d, rSync)) sync++;
                    if (TacticalLogic.RollMistake(d, rMistake)) mistake++;
                    if (TacticalLogic.DecideSave(d, rSave, true)) save++;
                }
                AssertProbability(d.Id + " trade", d.TradeProbability, trade);
                AssertProbability(d.Id + " quiet", d.QuietMovementProbability, quiet);
                AssertProbability(d.Id + " retake sync", d.RetakeSyncProbability, sync);
                AssertProbability(d.Id + " mistake", d.MistakeProbability, mistake);
                AssertProbability(d.Id + " save accuracy", d.SaveAccuracy, save);

                TacticalRandom rOffset = new TacticalRandom(SeedBase + i * 1000L + 6);
                for (int n = 0; n < 2000; n++)
                {
                    float offset = TacticalLogic.SyncOffsetSeconds(d, rOffset);
                    Assert.GreaterOrEqual(offset, -d.SyncErrorSeconds);
                    Assert.LessOrEqual(offset, d.SyncErrorSeconds);
                }
            }
        }

        // ---- rotation, deadlines, save --------------------------------------------------

        [Test]
        public void RotationNeedsMoreEvidenceAtHigherDifficulty()
        {
            TacticalCatalog catalog = Catalog();
            AIDifficultyPreset easy = catalog.DifficultyPresets[0];
            AIDifficultyPreset expert = catalog.DifficultyPresets[3];
            float gunshot = TacticalLogic.RotateEvidence(1, 0.6f, 0, false, false);
            float visual = TacticalLogic.RotateEvidence(1, 1f, 0, false, false);
            float confirmed = TacticalLogic.RotateEvidence(2, 1f, 0, false, false);
            Assert.AreEqual(RotateDecision.Rotate,
                TacticalLogic.DecideRotate(easy, gunshot, 8f, 30f),
                "easy rotates on one gunshot and can be faked out");
            Assert.AreEqual(RotateDecision.Hold,
                TacticalLogic.DecideRotate(expert, visual, 8f, 30f));
            Assert.AreEqual(RotateDecision.Rotate,
                TacticalLogic.DecideRotate(expert, confirmed, 8f, 30f));
            Assert.AreEqual(RotateDecision.TooLate,
                TacticalLogic.DecideRotate(expert, confirmed, 20f, 10f),
                "confirmed but travel says the site is already gone");
            Assert.AreEqual(2f, TacticalLogic.RotateEvidence(0, 0f, 0, false, true));
        }

        [Test]
        public void CommitDeadlineAndRetakeBoundaryAreExact()
        {
            // Attack commit: 45 s remaining, or earlier when travel says so.
            Assert.IsFalse(TacticalLogic.MustCommit(46f, 45f, 10f, 4f, 3f));
            Assert.IsTrue(TacticalLogic.MustCommit(45f, 45f, 10f, 4f, 3f));
            Assert.IsTrue(TacticalLogic.MustCommit(50f, 45f, 45f, 4f, 3f),
                "long travel commits earlier than the plain deadline");

            // Retake: travel 10 + fight 5 + defuse 7 = 22; checkpoint
            // reached leaves 3.5 of channel, so 18.5.
            Assert.AreEqual(22f, TacticalLogic.LatestRetakeStart(
                10f, 5f, 7f, 3.5f, false), 0.001f);
            Assert.AreEqual(18.5f, TacticalLogic.LatestRetakeStart(
                10f, 5f, 7f, 3.5f, true), 0.001f);

            long detonation = 100000L;
            long latest = TacticalLogic.LatestRetakeStartTick(detonation,
                10 * 128, 5 * 128, 7 * 128, 448, false);
            Assert.AreEqual(detonation - 22 * 128, latest);
            Assert.IsTrue(TacticalLogic.CanStartRetake(latest, detonation,
                10 * 128, 5 * 128, 7 * 128, 448, false), "on the tick: feasible");
            Assert.IsFalse(TacticalLogic.CanStartRetake(latest + 1, detonation,
                10 * 128, 5 * 128, 7 * 128, 448, false), "one tick late: not");
            Assert.AreEqual(latest + 448, TacticalLogic.LatestRetakeStartTick(
                detonation, 10 * 128, 5 * 128, 7 * 128, 448, true),
                "the 3.5 s checkpoint buys exactly its ticks");
        }

        [Test]
        public void SaveCallRulesAndFakeDefuseClock()
        {
            Assert.IsFalse(TacticalLogic.CorrectSaveCall(
                1, 5, 2900, true, false, 10f, true), "last round: never save");
            Assert.IsFalse(TacticalLogic.CorrectSaveCall(
                1, 5, 0, true, false, 10f, false), "worthless gun");
            Assert.IsTrue(TacticalLogic.CorrectSaveCall(
                2, 4, 2900, true, false, 10f, false), "cannot arrive");
            Assert.IsTrue(TacticalLogic.CorrectSaveCall(
                1, 4, 2900, false, true, 40f, false), "badly outnumbered");
            Assert.IsFalse(TacticalLogic.CorrectSaveCall(
                4, 4, 2900, true, true, 30f, false), "even retake goes");

            TacticalCatalog catalog = Catalog();
            TacticalRandom random = new TacticalRandom(SeedBase + 77L);
            for (int i = 0; i < 200; i++)
                Assert.IsFalse(TacticalLogic.ShouldFakeDefuse(
                    catalog.DifficultyPresets[3], random, 9f, 7f, 3),
                    "no fake when the clock only just fits the defuse");
        }

        [Test]
        public void StuckTrackerAndDecisionStagger()
        {
            StuckTracker stuck = new StuckTracker();
            Assert.IsFalse(stuck.Update(Vector3.zero, 0, true, 128, 3f, 0.35f));
            Assert.IsFalse(stuck.Update(Vector3.zero, 383, true, 128, 3f, 0.35f));
            Assert.IsTrue(stuck.Update(Vector3.zero, 384, true, 128, 3f, 0.35f));
            Assert.AreEqual(1, stuck.StuckEvents);
            // Active waiting is not stuck.
            Assert.IsFalse(stuck.Update(Vector3.zero, 400, false, 128, 3f, 0.35f));
            Assert.IsFalse(stuck.Update(Vector3.zero, 2000, false, 128, 3f, 0.35f));
            // Channel gap (shard0 2026-12-16: 51/51 net events were
            // the carrier at plant completion): wants-to-move, then
            // 4 s of channel fed as wantsMove=false, then wants to
            // move again from the same spot - the channel seconds
            // must not complete the 3 s window, but 3 real
            // wants-to-move seconds after it still count.
            StuckTracker channel = new StuckTracker();
            Assert.IsFalse(channel.Update(Vector3.zero, 0, true, 128, 3f, 0.35f));
            for (long tick = 1; tick <= 512; tick++)
                Assert.IsFalse(channel.Update(Vector3.zero, tick, false, 128, 3f, 0.35f));
            Assert.IsFalse(channel.Update(Vector3.zero, 513, true, 128, 3f, 0.35f),
                "first tick after a 4 s channel is not 3 s stuck");
            Assert.IsFalse(channel.Update(Vector3.zero, 513 + 383, true, 128, 3f, 0.35f));
            Assert.IsTrue(channel.Update(Vector3.zero, 513 + 384, true, 128, 3f, 0.35f),
                "3 real wants-to-move seconds still count");

            int decisions = 0;
            for (long tick = 0; tick < 1280; tick++)
                if (TacticalLogic.IsDecisionTick(tick, 3, 9f, 128)) decisions++;
            Assert.GreaterOrEqual(decisions / 10f, 8f);
            Assert.LessOrEqual(decisions / 10f, 10f);
            // Slots are staggered, not synchronised.
            int sameTick = 0;
            for (int slot = 0; slot < 10; slot++)
                if (TacticalLogic.IsDecisionTick(0, slot, 9f, 128)) sameTick++;
            Assert.Less(sameTick, 10);
        }

        [Test]
        public void BlackboardAndLogicHotPathsAllocateNothing()
        {
            TeamBlackboard board = new TeamBlackboard(128, 8f, 0.08f);
            TacticalRandom random = new TacticalRandom(SeedBase);
            StuckTracker stuck = new StuckTracker();
            for (int i = 0; i < 200; i++) // warm up
            {
                board.Report(Contact(i % 20, 0f, i, 1f,
                    ContactSource.Visual, i % 5), (long)i);
                board.Tick(i);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            int sink = 0;
            for (int i = 200; i < 5200; i++)
            {
                board.Report(Contact(i % 20, 0f, i, 1f,
                    ContactSource.Visual, i % 5), (long)i);
                board.Tick(i);
                sink += board.CountIndependent(i, 7f);
                if (random.Roll(0.5f)) sink++;
                if (stuck.Update(Vector3.zero, i, true, 128, 3f, 0.35f)) sink++;
                if (TacticalLogic.IsDecisionTick(i, 2, 9f, 128)) sink++;
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Greater(sink, 0);
            Assert.AreEqual(0L, allocated, "hot path allocated " + allocated + " B");
        }

        // ---- analysis structure and shipped assets ----------------------------------------

        [Test]
        public void AnalysisMatrixAccessorsHonourTheMinusOneConvention()
        {
            // Structure only - a two-node fixture, not measured map data.
            MapAnalysisData data = ScriptableObject.CreateInstance<MapAnalysisData>();
            _made.Add(data);
            data.NodeIds = new[] { "a", "b" };
            data.TravelSecondsMatrix = new[] { 0f, 2.5f, -1f, 0f };
            data.TravelMetresMatrix = new[] { 0f, 13.5f, -1f, 0f };
            data.VisibleMatrix = new[] { true, true, true, true };
            data.SightDistanceMatrix = new[] { 0f, 9f, 9f, 0f };
            Assert.IsTrue(data.HasMatrix);
            float seconds;
            Assert.IsTrue(data.TryTravelSeconds("a", "b", out seconds));
            Assert.AreEqual(2.5f, seconds);
            Assert.IsFalse(data.TryTravelSeconds("b", "a", out seconds),
                "partial/unreachable is -1, never an arrival");
            Assert.AreEqual(-1, data.IndexOf("missing"));
        }

        [Test]
        public void ShippedAssetsWhenPresentAreCompleteAndMeasured()
        {
            TacticalCatalog catalog = AssetDatabase.LoadAssetAtPath<TacticalCatalog>(
                "Assets/_Project/Resources/Tactical/TacticalCatalog.asset");
            if (catalog == null)
                Assert.Ignore("Tactical assets not generated yet; run " +
                    "Stage4Build.SetupProject (content itself is tested above).");
            Assert.AreEqual(28, catalog.Plans.Count);
            List<string> problems = catalog.Problems();
            Assert.IsEmpty(problems, string.Join("\n", problems.ToArray()));

            MapAnalysisData analysis = catalog.Analysis;
            if (analysis == null || !analysis.HasMatrix)
                Assert.Ignore("Catalog present but MapAnalyzer.RunBatch has " +
                    "not measured the map yet; no matrix is claimed.");
            Assert.AreEqual(DockyardLayout.Nodes.Length, analysis.NodeCount);
            Assert.AreEqual(46, analysis.NodeCount);
            for (int i = 0; i < analysis.NodeCount; i++)
            {
                Assert.AreEqual(DockyardLayout.Nodes[i].Id, analysis.NodeIds[i]);
                Assert.AreEqual(0f, analysis.TravelSeconds(i, i));
            }
            Assert.IsEmpty(analysis.ValidationErrors,
                string.Join("\n", analysis.ValidationErrors.ToArray()));
            Assert.AreEqual(12, analysis.Callouts.Count);
            Assert.Greater(analysis.HoldScores.Count, 0);
            Assert.AreEqual(DockyardLayout.Routes.Length,
                analysis.NamedRoutes.Count);
        }

        [Test]
        public void DelayedOrderAndSpecialistVocabulary()
        {
            BotOrder order = new BotOrder();
            order.Set(BotOrderKind.Rotate, 2, "Hold_ABack", Vector3.one,
                TacticalMovementMode.Run, 55, 1000, -1);
            Assert.AreEqual(1000L, order.StartTick, "undelayed starts now");
            order.StartTick = 1000 + 192; // 1.5 s at 128 Hz
            Assert.Greater(order.StartTick, order.IssuedTick);
            Assert.AreNotEqual(BotSpecialist.Operator, BotSpecialist.Aggressor);
            Assert.AreEqual(17, (int)BotOrderKind.ClutchIsolate);
        }
        // ---- 2026-12-16 review fixes ------------------------------------------

        [Test]
        public void SaveHardConstraintsNeverFlipAtAnyDifficulty()
        {
            TacticalCatalog catalog = Catalog();
            for (int i = 0; i < 4; i++)
            {
                AIDifficultyPreset d = catalog.DifficultyPresets[i];
                TacticalRandom rng = new TacticalRandom(SeedBase + 900L + i);
                for (int n = 0; n < 500; n++)
                {
                    // Pistol, last round, worthless gun, man beside the
                    // device: retake every time, Easy included (the old
                    // gate flipped 4v5/2-man cases at 1-accuracy).
                    Assert.AreEqual(SaveOutcome.Retake,
                        TacticalLogic.DecideSaveCall(d, rng, 4, 5, 2900,
                            true, 45f, false, true, 10f, 20f).Outcome,
                        d.Id + " pistol");
                    Assert.AreEqual(SaveOutcome.Retake,
                        TacticalLogic.DecideSaveCall(d, rng, 2, 5, 2900,
                            true, 45f, true, false, 10f, 20f).Outcome,
                        d.Id + " last round");
                    Assert.AreEqual(SaveOutcome.Retake,
                        TacticalLogic.DecideSaveCall(d, rng, 2, 5, 500,
                            true, 45f, false, false, 10f, 20f).Outcome,
                        d.Id + " worthless gun");
                    Assert.AreEqual(SaveOutcome.Retake,
                        TacticalLogic.DecideSaveCall(d, rng, 2, 5, 2900,
                            true, 45f, false, false, 1.5f, 30f).Outcome,
                        d.Id + " beside the device");
                    Assert.AreEqual(SaveOutcome.SaveTeam,
                        TacticalLogic.DecideSaveCall(d, rng, 4, 4, 2900,
                            false, 45f, false, false, 40f, -5f).Outcome,
                        d.Id + " unreachable");
                    Assert.AreEqual(SaveOutcome.SaveTeam,
                        TacticalLogic.DecideSaveCall(d, rng, 2, 5, 2900,
                            true, 45f, false, false, 10f, 20f).Outcome,
                        d.Id + " down three");
                    Assert.AreEqual(SaveOutcome.Retake,
                        TacticalLogic.DecideSaveCall(d, rng, 5, 5, 2900,
                            true, 45f, false, false, 10f, 20f).Outcome,
                        d.Id + " even numbers, full clock, no roll");
                }
            }
        }

        [Test]
        public void SaveGreyZoneMistakesAreADelayOrOneGun()
        {
            TacticalCatalog catalog = Catalog();
            AIDifficultyPreset easy = catalog.DifficultyPresets[0];
            TacticalRandom rng = new TacticalRandom(SeedBase + 901L);
            int delayed = 0, oneSaves = 0, teamSaves = 0;
            for (int n = 0; n < 2000; n++)
            {
                SaveCall tight = TacticalLogic.DecideSaveCall(easy, rng,
                    4, 5, 2900, true, 45f, false, false, 10f, 20f);
                Assert.AreNotEqual(SaveOutcome.SaveTeam, tight.Outcome,
                    "a down-1 must-retake is never given up whole");
                if (tight.Outcome == SaveOutcome.RetakeDelayed)
                {
                    delayed++;
                    Assert.Greater(tight.DelaySeconds, 0f);
                }
                SaveCall grey = TacticalLogic.DecideSaveCall(easy, rng,
                    3, 5, 2900, true, 45f, false, false, 10f, 20f);
                if (grey.Outcome == SaveOutcome.RetakeOneSaves) oneSaves++;
                if (grey.Outcome == SaveOutcome.SaveTeam) teamSaves++;
            }
            Assert.Greater(delayed, 0, "Easy hesitates sometimes");
            Assert.Greater(oneSaves, 0);
            Assert.Greater(teamSaves, 0);
            Assert.AreEqual(2000, oneSaves + teamSaves,
                "down two is save or one-gun-back, nothing else");
        }

        [Test]
        public void RotationLeavesAWatcherDeathsDecayAndRefusalsAreReal()
        {
            Assert.AreEqual(1, TacticalLogic.RotateMoverCount(0.90f, false, 4));
            Assert.AreEqual(1, TacticalLogic.RotateMoverCount(0.75f, false, 4),
                "Hard sends one too, not only Expert");
            Assert.AreEqual(1, TacticalLogic.RotateMoverCount(0.55f, false, 4),
                "one visual contact shades one Medium defender over; " +
                "the rest wait for confirmation (final3 tuning)");
            Assert.AreEqual(2, TacticalLogic.RotateMoverCount(0.35f, false, 4),
                "Easy still over-rotates, with two not three");
            Assert.AreEqual(2, TacticalLogic.RotateMoverCount(0.55f, false, 4,
                2, 3, 3), "counts really come from the catalog arguments");
            Assert.AreEqual(3, TacticalLogic.RotateMoverCount(0.55f, true, 5),
                "a confirmed hit still sends the full rotation");
            Assert.AreEqual(2, TacticalLogic.RotateMoverCount(0.55f, true, 3),
                "confirmed stage 2 still leaves the far watcher");
            Assert.AreEqual(1, TacticalLogic.RotateMoverCount(0.55f, true, 2));
            Assert.AreEqual(0, TacticalLogic.RotateMoverCount(0.55f, true, 0));

            Assert.IsTrue(TacticalLogic.IsRecentDeath(0, 12 * 128, 128));
            Assert.IsFalse(TacticalLogic.IsRecentDeath(0, 13 * 128, 128),
                "an old death cannot confirm a later contact");

            Assert.IsFalse(TacticalLogic.CanReplaceOrder(true, 60, false, 55),
                "live trade refuses a rotation");
            Assert.IsTrue(TacticalLogic.CanReplaceOrder(true, 60, true, 55));
            Assert.IsTrue(TacticalLogic.CanReplaceOrder(false, 0, false, 55));
            Assert.IsTrue(TacticalLogic.CanReplaceOrder(true, 40, false, 55));
        }

        [Test]
        public void ClutchObjectiveNeverDefaultsToAAndReadsTheClock()
        {
            Vector3 own = new Vector3(20f, 0f, 18f); // B site
            Vector3 cluster = new Vector3(24f, 0f, 12f);
            Assert.AreEqual(cluster, TacticalLogic.ClutchObjective(false,
                Vector3.zero, true, cluster, false, Vector3.zero, own));
            Assert.AreEqual(own, TacticalLogic.ClutchObjective(false,
                Vector3.zero, false, Vector3.zero, false, Vector3.zero, own),
                "Site=None with no contact holds its own ground");
            Assert.AreEqual(new Vector3(1f, 0f, 2f),
                TacticalLogic.ClutchObjective(true, new Vector3(1f, 0f, 2f),
                    true, cluster, true, Vector3.zero, own));

            Assert.AreEqual(9f,
                TacticalLogic.PlantedDefenderClutchSeconds(45f, 10f, 7f));
            Assert.AreEqual(5f,
                TacticalLogic.PlantedDefenderClutchSeconds(25f, 10f, 7f));
            Assert.AreEqual(0f,
                TacticalLogic.PlantedDefenderClutchSeconds(20f, 10f, 7f),
                "deadline near: defuse owns the bot");
            Assert.AreEqual(0f, TacticalLogic.UnplantedClutchSeconds(15f, 16f));
            Assert.AreEqual(9f, TacticalLogic.UnplantedClutchSeconds(60f, 0f));
        }

        [Test]
        public void ChannelDelaySlotOffsetsAndHeightArrival()
        {
            Assert.IsTrue(TacticalLogic.ChannelDelayBlocks(100, 0, 228, false),
                "covers-first hold is real at the device");
            Assert.IsFalse(TacticalLogic.ChannelDelayBlocks(228, 0, 228, false));
            Assert.IsFalse(TacticalLogic.ChannelDelayBlocks(100, 0, 228, true),
                "critical clock drops the hold");
            Assert.IsTrue(TacticalLogic.ChannelDelayBlocks(100, 200, 0, false),
                "StartTick delays the channel too");

            Assert.AreEqual(Vector3.zero, TacticalLogic.SlotOffset(0));
            for (int slot = 1; slot < 5; slot++)
                Assert.AreEqual(1.6f, TacticalLogic.SlotOffset(slot).magnitude,
                    0.001f);
            Assert.AreNotEqual(TacticalLogic.SlotOffset(1),
                TacticalLogic.SlotOffset(2));

            Vector3 platform = new Vector3(-24.5f, 3f, 20.5f);
            Assert.IsFalse(TacticalLogic.ArrivedAt(
                new Vector3(-24.5f, 0f, 20.5f), platform, 1.4f),
                "under the platform is not on it");
            Assert.IsTrue(TacticalLogic.ArrivedAt(
                new Vector3(-24.5f, 3f, 20.5f), platform, 1.4f));
        }

        [Test]
        public void ProgressAuditCountsLivelockAndSlowSlideOnly()
        {
            // Live-lock: body keeps moving 0.4 m, goal never gets
            // 0.5 m closer - invisible to the 3 s / 0.35 m net detector.
            ProgressAuditTracker wedged = new ProgressAuditTracker();
            int flags = 0;
            for (int second = 0; second <= 7; second++)
                flags |= wedged.Update(
                    new Vector3(second % 2 == 0 ? 0f : 0.4f, 0f, 0f),
                    new Vector3(20f, 0f, 0f), second * 128L, true, 128);
            Assert.AreNotEqual(0, flags & ProgressAuditTracker.LivelockFlag);

            ProgressAuditTracker sliding = new ProgressAuditTracker();
            flags = 0;
            for (int second = 0; second <= 3; second++)
                flags |= sliding.Update(new Vector3(second * 0.4f, 0f, 0f),
                    new Vector3(20f, 0f, 0f), second * 128L, true, 128);
            Assert.AreNotEqual(0, flags & ProgressAuditTracker.SlowSlideFlag);

            ProgressAuditTracker running = new ProgressAuditTracker();
            flags = 0;
            for (int second = 0; second <= 7; second++)
                flags |= running.Update(new Vector3(second * 5f, 0f, 0f),
                    new Vector3(100f, 0f, 0f), second * 128L, true, 128);
            Assert.AreEqual(0, flags, "real running is neither");
            Assert.AreEqual(0, running.Update(Vector3.zero,
                new Vector3(100f, 0f, 0f), 9999, false, 128),
                "not wanting to move is never charged");
        }

        [Test]
        public void NavMeshSamplingGatesKeepBotsOffCrateTops()
        {
            Vector3 anchor = new Vector3(10f, 0f, 10f);
            Assert.IsTrue(TacticalLogic.SameLevelSample(anchor,
                new Vector3(10.4f, 0.2f, 10f), 1.2f), "ramp seam is fine");
            Assert.IsFalse(TacticalLogic.SameLevelSample(anchor,
                new Vector3(10.4f, 1.25f, 10f), 1.2f),
                "a crate top is not the anchor's level");
            Assert.IsFalse(TacticalLogic.SameLevelSample(anchor,
                new Vector3(12f, 0f, 10f), 1.2f), "flat snap is bounded");

            Vector3 high = new Vector3(23.1f, 2.8f, 0.3f);
            Assert.IsTrue(TacticalLogic.IsDownwardRescue(high,
                new Vector3(22.4f, 0f, 0.3f)), "mesh below, near edge");
            Assert.IsFalse(TacticalLogic.IsDownwardRescue(high,
                new Vector3(20.5f, 0f, 0.3f)), "over 2 m flat is no rescue");
            Assert.IsFalse(TacticalLogic.IsDownwardRescue(high,
                new Vector3(22.4f, 2.4f, 0.3f)),
                "a container top is not downward");
            Assert.IsFalse(TacticalLogic.IsDownwardRescue(
                new Vector3(0f, 0f, 0f), new Vector3(0.5f, 3f, 0f)),
                "never rescue upward");

            Assert.AreEqual(1, TacticalLogic.RescueCornerStart(true, 5,
                high, new Vector3(22.4f, 0f, 0.3f)));
            Assert.AreEqual(0, TacticalLogic.RescueCornerStart(true, 1,
                high, new Vector3(22.4f, 0f, 0.3f)));
            Assert.AreEqual(0, TacticalLogic.RescueCornerStart(false, 5,
                high, new Vector3(22.4f, 0f, 0.3f)),
                "ordinary paths never skip a corner");
            Assert.AreEqual(0, TacticalLogic.RescueCornerStart(true, 5,
                high, new Vector3(22.4f, 2.4f, 0.3f)),
                "a same-level first corner is a real turn, kept");

            Assert.IsFalse(TacticalLogic.EscapeSampleAllowed(anchor,
                new Vector3(10.5f, 1.25f, 10f), false),
                "escape may not climb a crate");
            Assert.IsFalse(TacticalLogic.EscapeSampleAllowed(
                new Vector3(0f, 3f, 0f), new Vector3(0.5f, 0f, 0f), false),
                "normal escape may not drop off the platform");
            Assert.IsTrue(TacticalLogic.EscapeSampleAllowed(high,
                new Vector3(22.4f, 0f, 0.3f), true),
                "high escape lands on the lower mesh");
            Assert.IsFalse(TacticalLogic.EscapeSampleAllowed(high,
                new Vector3(22.4f, 2.4f, 0.3f), true));
        }

        [Test]
        public void EscapeCastIsWorldGeometryOnlyInTheSource()
        {
            string root = Path.Combine(Application.dataPath,
                "_Project/Runtime/AI");
            string orders = File.ReadAllText(
                Path.Combine(root, "TacticalOrders.cs"));
            string runtime = File.ReadAllText(
                Path.Combine(root, "TacticalAiRuntime.cs"));
            Assert.IsFalse(orders.Contains("Physics.Raycast"),
                "no decision raycast in TacticalOrders");
            Assert.IsFalse(orders.Contains("~0,"),
                "no all-layers mask in TacticalOrders");
            Assert.IsFalse(runtime.Contains("Physics."),
                "team brain casts nothing");
            Assert.IsTrue(orders.Contains("CapsuleCastNonAlloc"));
            Assert.IsTrue(orders.Contains("EscapeWorldCollider"));
            Assert.IsTrue(orders.Contains("GetComponent<Hitbox>()"));
            Assert.IsTrue(orders.Contains("MatchActorTag"));
            Assert.IsTrue(orders.Contains("GameLayers.WorldMask"));
        }


        [Test]
        public void PickupPlantSlackBoundaries()
        {
            // left - (bot->spike + spike->site + plant + buffer).
            Assert.AreEqual(0f, TacticalLogic.PickupPlantSlack(
                20f, 5f, 8f, 4f, 3f), 0.0001f,
                "slack 0 exactly fits");
            Assert.AreEqual(-0.5f, TacticalLogic.PickupPlantSlack(
                19.5f, 5f, 8f, 4f, 3f), 0.0001f,
                "negative slack cannot plant in time");
            Assert.AreEqual(8f, TacticalLogic.PickupPlantSlack(
                28f, 5f, 8f, 4f, 3f), 0.0001f);
            Assert.IsTrue(TacticalLogic.IsPickupPlantUrgent(8f, 8f),
                "urgent boundary inclusive");
            Assert.IsFalse(TacticalLogic.IsPickupPlantUrgent(8.01f, 8f));
            Assert.IsTrue(TacticalLogic.IsPickupPlantUrgent(-3f, 8f),
                "unreachable is urgent too (save gate decides)");
            Assert.AreEqual(20f, TacticalLogic.PickupPlantSlack(
                20f, -5f, -8f, -4f, -3f), 0.0001f,
                "negative legs clamp, never invent time");
            // The device-to-site leg matters: same bot distance,
            // farther site flips reachable to unreachable.
            Assert.Greater(TacticalLogic.PickupPlantSlack(
                15f, 4f, 3f, 4f, 3f), 0f);
            Assert.Less(TacticalLogic.PickupPlantSlack(
                15f, 4f, 6f, 4f, 3f), 0f);
        }

        [Test]
        public void BotCrouchAndJumpPeekGateBoundaries()
        {
            Assert.IsTrue(TacticalLogic.BotShouldCrouch(
                true, false, false, false, 5f, 0.6f),
                "crouch-move order");
            Assert.IsTrue(TacticalLogic.BotShouldCrouch(
                false, true, false, false, 5f, 0.6f),
                "arrived hold posture");
            Assert.IsTrue(TacticalLogic.BotShouldCrouch(
                false, false, true, true, 0.59f, 0.6f),
                "combat crouch under the cap");
            Assert.IsFalse(TacticalLogic.BotShouldCrouch(
                false, false, true, true, 0.6f, 0.6f),
                "speed boundary is strict");
            Assert.IsFalse(TacticalLogic.BotShouldCrouch(
                false, false, false, true, 0f, 0.6f),
                "not visible, no combat crouch");
            Assert.IsFalse(TacticalLogic.BotShouldCrouch(
                false, false, true, false, 0f, 0.6f),
                "combat did not ask");
            BotJumpPeekGate gate = new BotJumpPeekGate();
            Assert.IsFalse(gate.ShouldJumpPeek(0f, 0f),
                "zero probability never jump-peeks");
            Assert.IsTrue(gate.ShouldJumpPeek(0.05f, 0.049f));
            Assert.IsFalse(gate.ShouldJumpPeek(0.05f, 0.05f),
                "roll boundary is strict");
            // b21 ladder: Medium (default match tier) must not be 0 -
            // that was why default bots never jumped.
            TacticalCatalog catalog = Catalog();
            float[] expected = { 0.02f, 0.05f, 0.08f, 0.11f, 0.13f, 0.16f };
            Assert.AreEqual(expected.Length,
                catalog.DifficultyPresets.Count);
            for (int i = 0; i < expected.Length; i++)
                Assert.AreEqual(expected[i],
                    catalog.DifficultyPresets[i].JumpPeekProbability,
                    0.0001f, catalog.DifficultyPresets[i].Id);
            // Order crouch posture round-trips and clears.
            BotOrder order = new BotOrder();
            order.Set(BotOrderKind.Hold, 0, "Hold_X", Vector3.zero,
                TacticalMovementMode.RunThenQuiet, 68, 0, -1, true);
            Assert.IsTrue(order.CrouchPosture);
            order.Clear();
            Assert.IsFalse(order.CrouchPosture);
        }

        [Test]
        public void B21BotJumpScenariosExclusionsAndCooldown()
        {
            TacticalLogic.BotJumpInputs i =
                new TacticalLogic.BotJumpInputs
                {
                    Grounded = true, Holding = true,
                    VisibleDistance = -1f, AlertAgeSeconds = 99f
                };
            Assert.AreEqual(TacticalLogic.BotJumpKind.Peek,
                TacticalLogic.BotJumpScenario(i), "arrived holder peeks");
            // Hard exclusions suppress every discretionary kind.
            i.ChannelOwner = true;
            Assert.AreEqual(TacticalLogic.BotJumpKind.None,
                TacticalLogic.BotJumpScenario(i), "channel never jumps");
            i.ChannelOwner = false; i.Quiet = true;
            Assert.AreEqual(TacticalLogic.BotJumpKind.None,
                TacticalLogic.BotJumpScenario(i), "quiet never jumps");
            i.Quiet = false; i.CrouchPosture = true;
            Assert.AreEqual(TacticalLogic.BotJumpKind.None,
                TacticalLogic.BotJumpScenario(i),
                "crouch posture never jumps");
            i.CrouchPosture = false; i.Grounded = false;
            Assert.AreEqual(TacticalLogic.BotJumpKind.None,
                TacticalLogic.BotJumpScenario(i), "airborne no re-jump");
            i.Grounded = true;
            // Fresh gunshot alert while holding: alert hop outranks peek.
            i.AlertAgeSeconds = 0.5f; i.AlertIsThreat = true;
            Assert.AreEqual(TacticalLogic.BotJumpKind.AlertHop,
                TacticalLogic.BotJumpScenario(i));
            i.AlertAgeSeconds = 1.21f;
            Assert.AreEqual(TacticalLogic.BotJumpKind.Peek,
                TacticalLogic.BotJumpScenario(i), "stale alert falls back");
            // Travelling with fresh alert / dangerous pre-aim: moving peek.
            i.Holding = false; i.WantsMove = true;
            i.HorizontalSpeed = 4f; i.AlertAgeSeconds = 2f;
            i.AlertIsThreat = false;
            Assert.AreEqual(TacticalLogic.BotJumpKind.MovingPeek,
                TacticalLogic.BotJumpScenario(i));
            i.AlertAgeSeconds = 99f; i.PreAimDanger = 0.5f;
            Assert.AreEqual(TacticalLogic.BotJumpKind.MovingPeek,
                TacticalLogic.BotJumpScenario(i));
            i.PreAimDanger = 0.2f;
            Assert.AreEqual(TacticalLogic.BotJumpKind.None,
                TacticalLogic.BotJumpScenario(i),
                "calm travel does not hop");
            // Close visible fight while moving: dodge; far or still: none.
            i.Visible = true; i.VisibleDistance = 8f;
            Assert.AreEqual(TacticalLogic.BotJumpKind.CombatDodge,
                TacticalLogic.BotJumpScenario(i));
            i.VisibleDistance = 12.01f;
            Assert.AreEqual(TacticalLogic.BotJumpKind.None,
                TacticalLogic.BotJumpScenario(i), "far fight no dodge");
            i.VisibleDistance = 8f; i.WantsMove = false;
            i.HorizontalSpeed = 0.5f;
            Assert.AreEqual(TacticalLogic.BotJumpKind.None,
                TacticalLogic.BotJumpScenario(i),
                "standing in front of a gun does not hop");
            // Probabilities scale from the preset base, per window.
            Assert.AreEqual(0.125f, TacticalLogic.BotJumpProbability(
                TacticalLogic.BotJumpKind.Peek, 0.05f), 0.0001f,
                "peek boosted: holders rarely get a window (b21 batch)");
            Assert.AreEqual(0.04f, TacticalLogic.BotJumpProbability(
                TacticalLogic.BotJumpKind.MovingPeek, 0.05f), 0.0001f);
            Assert.AreEqual(0f, TacticalLogic.BotJumpProbability(
                TacticalLogic.BotJumpKind.None, 0.16f), 0.0001f);
            // Cooldown: Medium base x1.2, Apex shorter, Easy longer,
            // missing catalog value falls back instead of zero.
            Assert.AreEqual(6f,
                TacticalLogic.BotJumpCooldownSeconds(5f, 1), 0.0001f);
            Assert.Less(TacticalLogic.BotJumpCooldownSeconds(5f, 5),
                TacticalLogic.BotJumpCooldownSeconds(5f, 1));
            Assert.Greater(TacticalLogic.BotJumpCooldownSeconds(5f, 0),
                TacticalLogic.BotJumpCooldownSeconds(5f, 1));
            Assert.Greater(TacticalLogic.BotJumpCooldownSeconds(0f, 1),
                0f);
        }

        [Test]
        public void B20PlantPriorityBeatsUrgentPickupAndRotateIsMicroEligible()
        {
            TacticalCatalog catalog = Catalog();
            // b20 timeout root cause A: Plant priority must beat urgent
            // PickupSpike (90), otherwise a carrier who just picked up
            // the device gets plant-refused on the commit tick.
            Assert.Greater(catalog.PlantOrderPriority,
                catalog.PickupSpikeUrgentPriority,
                "PlantOrderPriority must beat PickupSpikeUrgentPriority");
            Assert.IsTrue(TacticalLogic.CanReplaceOrder(true,
                    catalog.PickupSpikeUrgentPriority, false,
                    catalog.PlantOrderPriority),
                "Plant order must replace an active urgent PickupSpike");
            Assert.Greater(catalog.PlantUrgentClockSeconds, 0f,
                "PlantUrgentClockSeconds must be positive");
            // b20 balance: confirmed rotation evidence threshold is
            // configurable and gently above the old hardcoded 1.15.
            Assert.GreaterOrEqual(catalog.RotateConfirmedEvidenceThreshold,
                1.15f);
            Assert.LessOrEqual(catalog.RotateConfirmedEvidenceThreshold,
                1.6f);
            // b20 long-hold root cause: Rotate (expire=-1) and Retreat
            // must be micro-eligible once arrived, while exact-position
            // channel/pickup orders stay non-micro.
            Assert.IsTrue(TacticalAiRuntime.MicroEligibleOrder(
                    BotOrderKind.Rotate),
                "Rotate must allow micro-repositioning after arrival");
            Assert.IsTrue(TacticalAiRuntime.MicroEligibleOrder(
                    BotOrderKind.Retreat),
                "Retreat must allow micro-repositioning after arrival");
            Assert.IsFalse(TacticalAiRuntime.MicroEligibleOrder(
                    BotOrderKind.Plant),
                "Plant keeps its exact position");
            Assert.IsFalse(TacticalAiRuntime.MicroEligibleOrder(
                    BotOrderKind.Defuse),
                "Defuse keeps its exact position");
            Assert.IsFalse(TacticalAiRuntime.MicroEligibleOrder(
                    BotOrderKind.PickupSpike),
                "PickupSpike keeps its exact position");
        }

        [Test]
        public void B20TimeoutAndLongHoldFixesPreserveFairnessInSource()
        {
            string root = Path.Combine(Application.dataPath,
                "_Project/Runtime/AI");
            string runtime = File.ReadAllText(
                Path.Combine(root, "TacticalAiRuntime.cs"));
            string orders = File.ReadAllText(
                Path.Combine(root, "TacticalOrders.cs"));
            Assert.IsTrue(runtime.Contains("ClearPickupSpikeOrders"),
                "TrackDeviceChange must clear stale PickupSpike orders");
            Assert.IsTrue(runtime.Contains("bool committed = CommitSite("),
                "CommitFired must only latch when CommitSite succeeds");
            Assert.IsTrue(runtime.Contains("RotateConfirmedEvidenceThreshold"),
                "TryRotateSite must read RotateConfirmedEvidenceThreshold");
            Assert.IsTrue(orders.Contains("urgentPlant"),
                "MoveBot must exempt urgent Plant from visible-stop freeze");
            Assert.IsTrue(orders.Contains("PlantUrgentClockSeconds"),
                "MoveBot and TryChannel must share PlantUrgentClockSeconds");
        }

    }
}