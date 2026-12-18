using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Verification 12 (bot wallbang fairness): the skill ladder,
    /// every gate, the typical behaviours, and the audit. The core
    /// fairness claims are structural and pinned here: evidence has
    /// no field for a true enemy position, a silent stationary
    /// player produces no evidence and therefore no shot, aim error
    /// is floored per source at every tier, and every fired decision
    /// leaves an audit entry naming its legal source.
    /// </summary>
    public sealed class WallbangBotTests
    {
        private readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void Cleanup()
        {
            for (int i = 0; i < _made.Count; i++)
                if (_made[i] != null)
                    Object.DestroyImmediate(_made[i]);
            _made.Clear();
        }

        private AIDifficultyPreset Preset(TacticalDifficultyTier tier)
        {
            AIDifficultyPreset preset =
                ScriptableObject.CreateInstance<AIDifficultyPreset>();
            preset.Tier = tier;
            preset.WallbangSkillProbability =
                BotWallbangLogic.SkillForTier(tier);
            _made.Add(preset);
            return preset;
        }

        private static WallbangEvidence Evidence(
            WallbangEvidenceSource source)
        {
            return new WallbangEvidence
            {
                Source = source,
                EstimatedPosition = new Vector3(10f, 0f, 20f),
                PositionErrorMetres = 0.5f,
                AgeSeconds = 0.5f,
                BeliefProbability = 0.9f,
                TargetNodeIndex = 3
            };
        }

        private static WallbangContext Context()
        {
            return new WallbangContext
            {
                WeaponTier = PenetrationTier.Medium,
                MagazineRounds = 25,
                MagazineSize = 25,
                ReserveRounds = 75,
                LineRetention = 0.7f,
                LineLayers = 1,
                HasLineOfSight = false,
                SecondsSinceLastWallbang = 99f,
                SkillRoll = 0f,
                BurstRoll = 0.5f
            };
        }

        [Test]
        public void SkillLadderMatchesTheSpecification()
        {
            Assert.AreEqual(0f, BotWallbangLogic.SkillForTier(
                TacticalDifficultyTier.Easy), 0.0001f);
            Assert.AreEqual(0.10f, BotWallbangLogic.SkillForTier(
                TacticalDifficultyTier.Medium), 0.0001f);
            Assert.AreEqual(0.30f, BotWallbangLogic.SkillForTier(
                TacticalDifficultyTier.Hard), 0.0001f);
            Assert.AreEqual(0.55f, BotWallbangLogic.SkillForTier(
                TacticalDifficultyTier.Expert), 0.0001f);
            Assert.AreEqual(0.70f, BotWallbangLogic.SkillForTier(
                TacticalDifficultyTier.Master), 0.0001f);
            Assert.AreEqual(0.85f, BotWallbangLogic.SkillForTier(
                TacticalDifficultyTier.Apex), 0.0001f);

            List<AIDifficultyPreset> difficulties =
                TacticalDefaultContent.CreateDifficulties();
            _made.AddRange(difficulties.ToArray());
            Assert.AreEqual(6, difficulties.Count);
            for (int i = 0; i < difficulties.Count; i++)
                Assert.AreEqual(
                    BotWallbangLogic.SkillForTier(
                        difficulties[i].Tier),
                    difficulties[i].WallbangSkillProbability,
                    0.0001f, difficulties[i].Id);
        }

        [Test]
        public void EasyNeverWallbangs()
        {
            WallbangDecision decision = BotWallbangLogic.Decide(
                Preset(TacticalDifficultyTier.Easy),
                Evidence(WallbangEvidenceSource.VisualMemory),
                Context());
            Assert.IsFalse(decision.Fire);
            Assert.AreEqual(WallbangRejectReason.SkillGate,
                decision.RejectReason);
        }

        [Test]
        public void SilentStationaryPlayerProducesNoShot()
        {
            // No evidence is the only representation of "silent and
            // still behind a wall": even Apex, perfect line, full
            // magazine, the gate answers NoEvidence and the aim
            // point is never computed from a true position.
            WallbangEvidence none = new WallbangEvidence
            {
                Source = WallbangEvidenceSource.None,
                EstimatedPosition = Vector3.zero,
                BeliefProbability = 0f
            };
            WallbangDecision decision = BotWallbangLogic.Decide(
                Preset(TacticalDifficultyTier.Apex), none, Context());
            Assert.IsFalse(decision.Fire);
            Assert.AreEqual(WallbangRejectReason.NoEvidence,
                decision.RejectReason);
        }

        [Test]
        public void EvidenceStructCannotCarryGroundTruth()
        {
            FieldInfo[] fields = typeof(WallbangEvidence)
                .GetFields(BindingFlags.Public |
                           BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                Assert.IsFalse(
                    typeof(Transform).IsAssignableFrom(
                        fields[i].FieldType),
                    fields[i].Name + " could carry a true transform");
                Assert.IsFalse(
                    typeof(Component).IsAssignableFrom(
                        fields[i].FieldType),
                    fields[i].Name + " could carry an actor");
                string name = fields[i].Name.ToLowerInvariant();
                Assert.IsFalse(name.Contains("true") ||
                               name.Contains("actual") ||
                               name.Contains("health") ||
                               name.Contains("facing"),
                    fields[i].Name + " sounds like ground truth");
            }
        }

        [Test]
        public void HeardDefuseTapsTheDefuseSpotOneToThreeRounds()
        {
            for (int rollStep = 0; rollStep <= 10; rollStep++)
            {
                WallbangEvidence evidence =
                    Evidence(WallbangEvidenceSource.SpikeEvent);
                evidence.HeardDefuse = true;
                WallbangContext context = Context();
                context.BurstRoll = rollStep / 10f;
                WallbangDecision decision = BotWallbangLogic.Decide(
                    Preset(TacticalDifficultyTier.Hard), evidence,
                    context);
                Assert.IsTrue(decision.Fire, "roll " + rollStep);
                Assert.GreaterOrEqual(decision.BurstRounds, 1);
                Assert.LessOrEqual(decision.BurstRounds, 3);
                Assert.AreEqual(WallbangLines.CrouchHeight,
                    decision.AimHeightMetres, 0.001f,
                    "defuse tap aims at crouch height");
            }
        }

        [Test]
        public void EveryGateRejectsOnItsOwn()
        {
            AIDifficultyPreset apex =
                Preset(TacticalDifficultyTier.Apex);
            WallbangEvidence evidence =
                Evidence(WallbangEvidenceSource.Audio);
            WallbangContext context = Context();

            Assert.IsTrue(BotWallbangLogic.Decide(apex, evidence,
                context).Fire, "baseline must fire");

            WallbangContext c = context;
            c.HasLineOfSight = true;
            Assert.AreEqual(WallbangRejectReason.VisibleTarget,
                BotWallbangLogic.Decide(apex, evidence, c)
                    .RejectReason);

            c = context; c.SkillRoll = 0.99f;
            Assert.AreEqual(WallbangRejectReason.SkillGate,
                BotWallbangLogic.Decide(apex, evidence, c)
                    .RejectReason);

            WallbangEvidence e = evidence;
            e.BeliefProbability = 0.1f;
            Assert.AreEqual(WallbangRejectReason.BeliefTooLow,
                BotWallbangLogic.Decide(apex, e, context)
                    .RejectReason);

            e = evidence; e.AgeSeconds = 99f;
            Assert.AreEqual(WallbangRejectReason.EvidenceTooStale,
                BotWallbangLogic.Decide(apex, e, context)
                    .RejectReason);

            e = evidence; e.PositionErrorMetres = 99f;
            Assert.AreEqual(WallbangRejectReason.ErrorTooLarge,
                BotWallbangLogic.Decide(apex, e, context)
                    .RejectReason);

            c = context; c.WeaponTier = PenetrationTier.None;
            Assert.AreEqual(WallbangRejectReason.WeaponTierTooLow,
                BotWallbangLogic.Decide(apex, evidence, c)
                    .RejectReason);

            c = context; c.LineRetention = 0.05f;
            Assert.AreEqual(WallbangRejectReason.RetentionTooLow,
                BotWallbangLogic.Decide(apex, evidence, c)
                    .RejectReason);

            c = context; c.MagazineRounds = 3; c.ReserveRounds = 0;
            Assert.AreEqual(WallbangRejectReason.AmmoReserve,
                BotWallbangLogic.Decide(apex, evidence, c)
                    .RejectReason);

            c = context; c.SecondsSinceLastWallbang = 0.5f;
            Assert.AreEqual(WallbangRejectReason.Cooldown,
                BotWallbangLogic.Decide(apex, evidence, c)
                    .RejectReason);
        }

        [Test]
        public void AimErrorIsFlooredPerSourceAtEveryTier()
        {
            WallbangEvidenceSource[] sources =
            {
                WallbangEvidenceSource.VisualMemory,
                WallbangEvidenceSource.Audio,
                WallbangEvidenceSource.Callout,
                WallbangEvidenceSource.SpikeEvent,
                WallbangEvidenceSource.TeammateDeath
            };
            for (int s = 0; s < sources.Length; s++)
                for (int t = 1; t <= 5; t++)
                {
                    TacticalDifficultyTier tier =
                        (TacticalDifficultyTier)t;
                    WallbangDecision decision =
                        BotWallbangLogic.Decide(Preset(tier),
                            Evidence(sources[s]), Context());
                    Assert.IsTrue(decision.Fire,
                        sources[s] + " " + tier);
                    Assert.GreaterOrEqual(decision.AimErrorMetres,
                        BotWallbangLogic.AimErrorFloor(sources[s],
                            tier) - 0.0001f,
                        sources[s] + " " + tier +
                        " aims inside its error floor");
                    float planar = Vector2.Distance(
                        new Vector2(decision.AimPoint.x,
                            decision.AimPoint.z),
                        new Vector2(10f, 20f));
                    Assert.AreEqual(decision.AimErrorMetres, planar,
                        0.001f, "aim point must sit at the stated " +
                                 "error from the estimate");
                }
        }

        [Test]
        public void AuditRecordsTheLegalSourceOfEveryShot()
        {
            WallbangAudit audit = new WallbangAudit();
            AIDifficultyPreset expert =
                Preset(TacticalDifficultyTier.Expert);
            WallbangEvidence defuse =
                Evidence(WallbangEvidenceSource.SpikeEvent);
            defuse.HeardDefuse = true;
            WallbangDecision fired = BotWallbangLogic.DecideAudited(
                expert, defuse, Context(), audit, 100, 2);
            Assert.IsTrue(fired.Fire);
            WallbangContext blocked = Context();
            blocked.LineRetention = 0f;
            BotWallbangLogic.DecideAudited(expert,
                Evidence(WallbangEvidenceSource.Audio), blocked,
                audit, 101, 2);
            Assert.AreEqual(2, audit.Count);
            Assert.AreEqual(1, audit.FiredCount);
            Assert.AreEqual(1, audit.SourceCount(
                WallbangEvidenceSource.SpikeEvent));
            WallbangAuditEntry entry = audit.At(0);
            Assert.AreEqual(WallbangEvidenceSource.SpikeEvent,
                entry.Source);
            Assert.IsTrue(entry.Fired);
            Assert.Greater(entry.AimErrorMetres, 0f);
            Assert.AreEqual(2, entry.BotSlot);
        }

        [Test]
        public void TypicalBehavioursHaveTheirBurstShapes()
        {
            AIDifficultyPreset master =
                Preset(TacticalDifficultyTier.Master);
            WallbangDecision visual = BotWallbangLogic.Decide(master,
                Evidence(WallbangEvidenceSource.VisualMemory),
                Context());
            Assert.IsTrue(visual.Fire);
            Assert.GreaterOrEqual(visual.BurstRounds, 2);
            Assert.LessOrEqual(visual.BurstRounds, 4);

            WallbangEvidence plant =
                Evidence(WallbangEvidenceSource.SpikeEvent);
            plant.HeardPlant = true;
            WallbangDecision plantTap = BotWallbangLogic.Decide(
                master, plant, Context());
            Assert.IsTrue(plantTap.Fire);
            Assert.LessOrEqual(plantTap.BurstRounds, 3);
            Assert.AreEqual(WallbangLines.ChestHeight,
                plantTap.AimHeightMetres, 0.001f);
        }
    }
}
