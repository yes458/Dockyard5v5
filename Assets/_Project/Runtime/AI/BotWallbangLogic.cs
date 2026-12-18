using System;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Where a bot's wallbang evidence legally came from. The list is
    /// closed on purpose: visual memory, hearing (with error),
    /// team-mate callout (comm delay already paid), public spike
    /// events, and a team-mate's death. There is no "the enemy is
    /// there" source, and WallbangEvidence has no field a true enemy
    /// position, transform, health or facing could be passed through
    /// - the BeliefMap fairness red line, restated for shooting
    /// through walls. A silent, stationary player behind a wall
    /// produces no evidence, so no decision can aim at them; the
    /// fairness tests pin that.
    /// </summary>
    public enum WallbangEvidenceSource
    {
        None = 0,
        /// <summary>Own eyes saw them duck behind this cover moments
        /// ago. Tightest error, shortest life.</summary>
        VisualMemory = 1,
        /// <summary>Footsteps/gunshot/reload heard through the wall.
        /// The caller adds the hearing error before this struct
        /// exists; PositionErrorMetres states how big it was.</summary>
        Audio = 2,
        /// <summary>Delivered blackboard contact / player callout.</summary>
        Callout = 3,
        /// <summary>Public spike event: plant or defuse sound at a
        /// known device. The device position is public once planted;
        /// who is on it and their exact posture is not.</summary>
        SpikeEvent = 4,
        /// <summary>A team-mate died to someone at that angle
        /// (kill feed + own-team death position, both legal).</summary>
        TeammateDeath = 5
    }

    /// <summary>One piece of legal evidence, already degraded the way
    /// a human's would be: EstimatedPosition carries the caller's
    /// error, AgeSeconds is how stale it is, BeliefProbability is
    /// the belief-map mass at the target node (expected enemies,
    /// 0..~1), PositionErrorMetres is the error radius the caller
    /// applied. Nothing here is ground truth.</summary>
    public struct WallbangEvidence
    {
        public WallbangEvidenceSource Source;
        public Vector3 EstimatedPosition;
        public float PositionErrorMetres;
        public float AgeSeconds;
        public float BeliefProbability;
        /// <summary>Belief-map node the evidence points at, -1 when
        /// it is a free position (device, last-seen point).</summary>
        public int TargetNodeIndex;
        /// <summary>Heard defuse on the device: tap the defuse spot
        /// at crouch height, 1-3 rounds, instead of a spray.</summary>
        public bool HeardDefuse;
        /// <summary>Heard plant: tap the plant spot the same way.</summary>
        public bool HeardPlant;
    }

    /// <summary>Everything else the gate needs, all own-team or
    /// public: the bot's weapon tier and ammo, the measured
    /// retention of the line it would shoot (analyzer matrix or a
    /// solver trace from its own position - map knowledge, not enemy
    /// knowledge), whether it can simply see the target (then this
    /// is not a wallbang at all), and the cooldown clock.</summary>
    public struct WallbangContext
    {
        public PenetrationTier WeaponTier;
        public int MagazineRounds;
        public int MagazineSize;
        public int ReserveRounds;
        /// <summary>Retention of the shot line to the estimated
        /// position, 0 blocked. From WallbangLines/analyzer.</summary>
        public float LineRetention;
        public int LineLayers;
        public bool HasLineOfSight;
        public float SecondsSinceLastWallbang;
        /// <summary>Seeded roll in [0,1) for the skill gate, and a
        /// second for burst size / aim offset. Caller-seeded so
        /// batch runs reproduce.</summary>
        public float SkillRoll;
        public float BurstRoll;
    }

    public enum WallbangRejectReason
    {
        None = 0,
        NoEvidence,
        VisibleTarget,
        SkillGate,
        BeliefTooLow,
        EvidenceTooStale,
        ErrorTooLarge,
        WeaponTierTooLow,
        RetentionTooLow,
        AmmoReserve,
        Cooldown
    }

    public struct WallbangDecision
    {
        public bool Fire;
        public WallbangRejectReason RejectReason;
        /// <summary>Rounds in the burst when Fire: defuse/plant taps
        /// 1-3, visual-memory 2-4, audio/callout 2-5 by tier.</summary>
        public int BurstRounds;
        /// <summary>Where to aim: the estimated position plus a
        /// source-floored error offset, at chest height (crouch
        /// height for a defuse tap). Never the estimate exactly,
        /// never a true position - the offset floor is the fairness
        /// guarantee a probe can measure.</summary>
        public Vector3 AimPoint;
        public float AimErrorMetres;
        public float AimHeightMetres;
        /// <summary>Seconds before the next wallbang decision may
        /// fire, by difficulty. The caller stamps its clock.</summary>
        public float CooldownSeconds;
    }

    /// <summary>One audited decision, fired or not: source, belief,
    /// age, error, retention, tier, skill roll and aim error. A
    /// fairness probe reads the ring and proves every shot through
    /// a wall had a legal source and a floored aim error.</summary>
    public struct WallbangAuditEntry
    {
        public long Tick;
        public int BotSlot;
        public WallbangEvidenceSource Source;
        public float BeliefProbability;
        public float AgeSeconds;
        public float PositionErrorMetres;
        public float LineRetention;
        public PenetrationTier WeaponTier;
        public float SkillRoll;
        public float SkillProbability;
        public bool Fired;
        public WallbangRejectReason RejectReason;
        public int BurstRounds;
        public float AimErrorMetres;
    }

    /// <summary>Fixed ring of wallbang decisions, allocation-free
    /// after construction, the BeliefMap audit shape.</summary>
    public sealed class WallbangAudit
    {
        public const int Capacity = 256;
        private readonly WallbangAuditEntry[] _ring =
            new WallbangAuditEntry[Capacity];
        private int _head;
        private int _count;

        public int Count { get { return _count; } }
        public int FiredCount { get; private set; }

        public void Clear()
        {
            _head = 0;
            _count = 0;
            FiredCount = 0;
        }

        public void Record(WallbangAuditEntry entry)
        {
            _ring[_head] = entry;
            _head = (_head + 1) % Capacity;
            if (_count < Capacity)
                _count++;
            if (entry.Fired)
                FiredCount++;
        }

        public WallbangAuditEntry At(int indexFromOldest)
        {
            int start = _count < Capacity ? 0 : _head;
            return _ring[(start + indexFromOldest) % Capacity];
        }

        public int SourceCount(WallbangEvidenceSource source)
        {
            int count = 0;
            for (int i = 0; i < _count; i++)
                if (At(i).Source == source)
                    count++;
            return count;
        }
    }

    /// <summary>
    /// The wallbang gate, pure logic. A bot shoots through a wall
    /// only when ALL of these hold, in this order:
    ///   legal evidence, not already visible, skill roll under the
    ///   difficulty's wallbangSkill, belief at/above the source
    ///   threshold, evidence young enough, error small enough,
    ///   weapon tier able to pass (retention measured, not assumed),
    ///   retention at/above the usable floor, ammo kept in reserve,
    ///   cooldown elapsed.
    /// Difficulty changes probabilities, thresholds and error floors
    /// - never the information. Easy never wallbangs (skill 0).
    ///
    /// wallbangSkill ladder (specification): Easy 0, Medium 10,
    /// Hard 30, Expert 55, Master 70, Apex 85 percent. It lives on
    /// AIDifficultyPreset.WallbangSkillProbability, seeded from this
    /// table by TacticalDefaultContent; SkillForTier restates it for
    /// callers without a preset and tests pin the two together.
    /// </summary>
    public static class BotWallbangLogic
    {
        public static float SkillForTier(TacticalDifficultyTier tier)
        {
            switch (tier)
            {
                case TacticalDifficultyTier.Easy: return 0f;
                case TacticalDifficultyTier.Medium: return 0.10f;
                case TacticalDifficultyTier.Hard: return 0.30f;
                case TacticalDifficultyTier.Expert: return 0.55f;
                case TacticalDifficultyTier.Master: return 0.70f;
                case TacticalDifficultyTier.Apex: return 0.85f;
                default: return 0f;
            }
        }

        /// <summary>Belief mass needed per source (estimates): eyes
        /// and the device are strong evidence, ears and callouts
        /// must be corroborated by the belief map.</summary>
        public static float BeliefThreshold(
            WallbangEvidenceSource source)
        {
            switch (source)
            {
                case WallbangEvidenceSource.VisualMemory: return 0.35f;
                case WallbangEvidenceSource.SpikeEvent: return 0.30f;
                case WallbangEvidenceSource.TeammateDeath: return 0.45f;
                case WallbangEvidenceSource.Callout: return 0.55f;
                case WallbangEvidenceSource.Audio: return 0.60f;
                default: return float.MaxValue;
            }
        }

        /// <summary>Evidence lifetime per source, seconds: a duck
        /// behind cover is gone in two, a defuse tap window is the
        /// defuse itself, a callout ages like the contact it was.</summary>
        public static float MaxAgeSeconds(
            WallbangEvidenceSource source)
        {
            switch (source)
            {
                case WallbangEvidenceSource.VisualMemory: return 2.0f;
                case WallbangEvidenceSource.SpikeEvent: return 3.0f;
                case WallbangEvidenceSource.Audio: return 2.5f;
                case WallbangEvidenceSource.TeammateDeath: return 4.0f;
                case WallbangEvidenceSource.Callout: return 5.0f;
                default: return 0f;
            }
        }

        /// <summary>Largest position error worth shooting at, metres.
        /// Past this the bot is spraying a rumour.</summary>
        public static float MaxErrorMetres(
            WallbangEvidenceSource source)
        {
            switch (source)
            {
                case WallbangEvidenceSource.VisualMemory: return 1.2f;
                case WallbangEvidenceSource.SpikeEvent: return 1.5f;
                case WallbangEvidenceSource.TeammateDeath: return 2.0f;
                case WallbangEvidenceSource.Callout: return 2.5f;
                case WallbangEvidenceSource.Audio: return 3.0f;
                default: return 0f;
            }
        }

        /// <summary>Aim error floor per source, metres: even an Apex
        /// bot aiming at a heard defuse is this far off the estimate,
        /// because the estimate itself is not the enemy. Better
        /// brains shrink toward the floor, never through it.</summary>
        public static float AimErrorFloor(
            WallbangEvidenceSource source,
            TacticalDifficultyTier tier)
        {
            float baseFloor;
            switch (source)
            {
                case WallbangEvidenceSource.VisualMemory:
                    baseFloor = 0.18f; break;
                case WallbangEvidenceSource.SpikeEvent:
                    baseFloor = 0.30f; break;
                case WallbangEvidenceSource.TeammateDeath:
                    baseFloor = 0.40f; break;
                case WallbangEvidenceSource.Callout:
                    baseFloor = 0.50f; break;
                case WallbangEvidenceSource.Audio:
                    baseFloor = 0.60f; break;
                default:
                    baseFloor = 1f; break;
            }
            float skill = SkillForTier(tier);
            return baseFloor * (1f - 0.45f * skill);
        }

        /// <summary>Cooldown between wallbang bursts, seconds by
        /// tier: better brains re-tap sooner, nobody sprays a wall
        /// continuously.</summary>
        public static float CooldownForTier(
            TacticalDifficultyTier tier)
        {
            switch (tier)
            {
                case TacticalDifficultyTier.Medium: return 6f;
                case TacticalDifficultyTier.Hard: return 5f;
                case TacticalDifficultyTier.Expert: return 4f;
                case TacticalDifficultyTier.Master: return 3.5f;
                case TacticalDifficultyTier.Apex: return 3f;
                default: return 8f;
            }
        }

        /// <summary>Rounds the bot keeps back: it will not wallbang
        /// itself dry. At least a quarter magazine or 5 rounds,
        /// whichever is larger, unless the reserve can refill it.</summary>
        public static int AmmoReserveFloor(int magazineSize,
            int reserveRounds)
        {
            if (reserveRounds > 0)
                return 3;
            return Mathf.Max(5, magazineSize / 4);
        }

        public static WallbangDecision Decide(
            AIDifficultyPreset preset, WallbangEvidence evidence,
            WallbangContext context)
        {
            TacticalDifficultyTier tier = preset != null
                ? preset.Tier : TacticalDifficultyTier.Medium;
            float skill = preset != null
                ? Mathf.Clamp01(preset.WallbangSkillProbability)
                : SkillForTier(tier);
            WallbangDecision decision = new WallbangDecision
            {
                Fire = false,
                RejectReason = WallbangRejectReason.None,
                BurstRounds = 0,
                AimPoint = evidence.EstimatedPosition,
                AimErrorMetres = 0f,
                AimHeightMetres = WallbangLines.ChestHeight,
                CooldownSeconds = CooldownForTier(tier)
            };

            if (evidence.Source == WallbangEvidenceSource.None)
                return Reject(decision,
                    WallbangRejectReason.NoEvidence);
            if (context.HasLineOfSight)
                return Reject(decision,
                    WallbangRejectReason.VisibleTarget);
            if (skill <= 0f || context.SkillRoll >= skill)
                return Reject(decision,
                    WallbangRejectReason.SkillGate);
            if (evidence.BeliefProbability <
                    BeliefThreshold(evidence.Source))
                return Reject(decision,
                    WallbangRejectReason.BeliefTooLow);
            if (evidence.AgeSeconds >
                    MaxAgeSeconds(evidence.Source))
                return Reject(decision,
                    WallbangRejectReason.EvidenceTooStale);
            if (evidence.PositionErrorMetres >
                    MaxErrorMetres(evidence.Source))
                return Reject(decision,
                    WallbangRejectReason.ErrorTooLarge);
            if (context.WeaponTier == PenetrationTier.None ||
                context.LineLayers <= 0)
                return Reject(decision,
                    WallbangRejectReason.WeaponTierTooLow);
            if (context.LineRetention < WallbangLines.UsableRetention)
                return Reject(decision,
                    WallbangRejectReason.RetentionTooLow);
            int floor = AmmoReserveFloor(context.MagazineSize,
                context.ReserveRounds);
            if (context.MagazineRounds <= floor)
                return Reject(decision,
                    WallbangRejectReason.AmmoReserve);
            if (context.SecondsSinceLastWallbang <
                    decision.CooldownSeconds)
                return Reject(decision,
                    WallbangRejectReason.Cooldown);

            // Burst shape by behaviour. Heard defuse/plant is a tap
            // at the device spot, 1-3 rounds, crouch height for the
            // defuse; visual memory is a short burst at the cover
            // edge; audio/callout is a longer, less certain spray
            // that better brains keep shorter.
            // Clamp below 1: Floor(1*3)+1 would burst 4 on a
            // 1-3 tap (EditMode caught it, b22).
            float roll = Mathf.Min(0.999f,
                Mathf.Clamp01(context.BurstRoll));
            int burst;
            if (evidence.HeardDefuse || evidence.HeardPlant)
            {
                burst = 1 + Mathf.FloorToInt(roll * 3f); // 1..3
                decision.AimHeightMetres = evidence.HeardDefuse
                    ? WallbangLines.CrouchHeight
                    : WallbangLines.ChestHeight;
            }
            else if (evidence.Source ==
                     WallbangEvidenceSource.VisualMemory)
            {
                burst = 2 + Mathf.FloorToInt(roll * 3f); // 2..4
            }
            else
            {
                burst = 2 + Mathf.FloorToInt(roll * 4f); // 2..5
            }
            burst = Mathf.Min(burst,
                context.MagazineRounds - floor);
            if (burst <= 0)
                return Reject(decision,
                    WallbangRejectReason.AmmoReserve);
            decision.BurstRounds = burst;

            // Aim: estimate plus a floored error offset in a seeded
            // direction. The offset magnitude is the floor plus a
            // share of the evidence error, so worse evidence aims
            // worse and no tier aims at the estimate exactly.
            float floorError = AimErrorFloor(evidence.Source, tier);
            float magnitude = floorError +
                0.35f * Mathf.Max(0f, evidence.PositionErrorMetres) *
                (0.5f + 0.5f * roll);
            float yaw = roll * 360f * Mathf.Deg2Rad;
            Vector3 offset = new Vector3(Mathf.Sin(yaw) * magnitude,
                0f, Mathf.Cos(yaw) * magnitude);
            decision.AimErrorMetres = magnitude;
            decision.AimPoint = new Vector3(
                evidence.EstimatedPosition.x + offset.x,
                evidence.EstimatedPosition.y +
                    decision.AimHeightMetres,
                evidence.EstimatedPosition.z + offset.z);
            decision.Fire = true;
            return decision;
        }

        private static WallbangDecision Reject(
            WallbangDecision decision, WallbangRejectReason reason)
        {
            decision.Fire = false;
            decision.BurstRounds = 0;
            decision.RejectReason = reason;
            return decision;
        }

        /// <summary>Decide and audit in one call, so a caller cannot
        /// fire without leaving the fairness record.</summary>
        public static WallbangDecision DecideAudited(
            AIDifficultyPreset preset, WallbangEvidence evidence,
            WallbangContext context, WallbangAudit audit, long tick,
            int botSlot)
        {
            WallbangDecision decision = Decide(preset, evidence,
                context);
            if (audit != null)
            {
                audit.Record(new WallbangAuditEntry
                {
                    Tick = tick,
                    BotSlot = botSlot,
                    Source = evidence.Source,
                    BeliefProbability = evidence.BeliefProbability,
                    AgeSeconds = evidence.AgeSeconds,
                    PositionErrorMetres =
                        evidence.PositionErrorMetres,
                    LineRetention = context.LineRetention,
                    WeaponTier = context.WeaponTier,
                    SkillRoll = context.SkillRoll,
                    SkillProbability = preset != null
                        ? preset.WallbangSkillProbability
                        : SkillForTier(
                            TacticalDifficultyTier.Medium),
                    Fired = decision.Fire,
                    RejectReason = decision.RejectReason,
                    BurstRounds = decision.BurstRounds,
                    AimErrorMetres = decision.AimErrorMetres
                });
            }
            return decision;
        }
    }
}
