using System;
using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Stage-4 tactical vocabulary. Sides deliberately reuse
    /// <see cref="MatchSide"/> (Attack/Defense, the half a roster is
    /// playing) instead of inventing a third team enum next to
    /// MatchTeam/TeamId. Everything in this file is plain serialisable
    /// data or a reusable order object: no scene references, no enemy
    /// references, and node references are stable DockyardLayout ids so
    /// assets survive a map rebuild and can be validated in EditMode.
    ///
    /// Fairness contract for the whole AI module: plans, blackboards and
    /// orders may carry positions a team has legitimately observed or
    /// been ordered to, never an enemy id, transform, health, weapon or
    /// facing. The only place enemy bodies may be read is the runtime
    /// perception sensor, which must reduce them to an EnemyContact
    /// snapshot (TeamBlackboard.cs) before anything here sees them.
    /// </summary>
    public enum TacticalSite
    {
        /// <summary>Whole-map / either site (most defence setups).</summary>
        None = -1,
        /// <summary>Values match Maps.SiteId so a cast is exact.</summary>
        A = 0,
        B = 1
    }

    public static class TacticalSites
    {
        public static TacticalSite From(SiteId site)
        {
            return site == SiteId.A ? TacticalSite.A : TacticalSite.B;
        }

        public static bool TryToSiteId(TacticalSite site, out SiteId id)
        {
            id = SiteId.A;
            if (site == TacticalSite.None) return false;
            id = site == TacticalSite.A ? SiteId.A : SiteId.B;
            return true;
        }

        public static TacticalSite Other(TacticalSite site)
        {
            if (site == TacticalSite.A) return TacticalSite.B;
            if (site == TacticalSite.B) return TacticalSite.A;
            return TacticalSite.None;
        }
    }

    /// <summary>Which buy strategies a plan may be picked on. Flag
    /// values are this enum's own; use Allows(), never a cast from
    /// Economy.BuyStrategy (whose values are a plain 0..4 list).</summary>
    [Flags]
    public enum TacticalEconomyMask
    {
        None = 0,
        Pistol = 1,
        FullBuy = 2,
        HalfBuy = 4,
        ForceBuy = 8,
        Eco = 16,
        Any = Pistol | FullBuy | HalfBuy | ForceBuy | Eco
    }

    public static class TacticalEconomy
    {
        public static TacticalEconomyMask MaskFor(BuyStrategy strategy)
        {
            switch (strategy)
            {
                case BuyStrategy.Pistol: return TacticalEconomyMask.Pistol;
                case BuyStrategy.FullBuy: return TacticalEconomyMask.FullBuy;
                case BuyStrategy.HalfBuy: return TacticalEconomyMask.HalfBuy;
                case BuyStrategy.ForceBuy: return TacticalEconomyMask.ForceBuy;
                default: return TacticalEconomyMask.Eco;
            }
        }

        public static bool Allows(TacticalEconomyMask mask, BuyStrategy strategy)
        {
            // An empty mask in a hand-made asset means "not restricted",
            // not "never pickable": a silent dead plan is worse than a
            // permissive one, and the catalog validator flags it.
            return mask == TacticalEconomyMask.None ||
                   (mask & MaskFor(strategy)) != TacticalEconomyMask.None;
        }
    }

    /// <summary>When a plan is eligible. Round plans are picked at round
    /// start; PostPlant/Retake replace them the moment the device is
    /// planted (attackers / defenders respectively).</summary>
    public enum TacticPhase
    {
        Round = 0,
        PostPlant = 1,
        Retake = 2
    }

    /// <summary>The anti-repeat unit: the selector never runs the same
    /// category twice in a row for one side+phase while an alternative
    /// category exists. StackA and StackB share Stack on purpose;
    /// PostPlant/Retake plans share one category each, so there the
    /// selector falls back to not repeating the exact plan id.</summary>
    public enum TacticCategory
    {
        Default = 0,
        Rush = 1,
        Split = 2,
        MidControl = 3,
        FakeHit = 4,
        SlowLurk = 5,
        Standard212 = 6,
        MidHeavy131 = 7,
        Stack = 8,
        Aggressive = 9,
        Conservative = 10,
        PostPlant = 11,
        Retake = 12
    }

    public enum BotRole
    {
        Entry = 0,
        Trade = 1,
        Carrier = 2,
        Support = 3,
        Lurker = 4,
        Anchor = 5,
        Rotator = 6,
        Mid = 7,
        Flex = 8,
        Defuser = 9
    }

    public enum TacticalStepType
    {
        MoveTo = 0,
        Hold = 1,
        /// <summary>Enter checking the named node/angle before moving on.</summary>
        Clear = 2,
        /// <summary>Stay until the trigger fires or the timeout passes.</summary>
        WaitFor = 3,
        /// <summary>Synchronised site entry (sync error from difficulty).</summary>
        Execute = 4,
        Plant = 5,
        PostPlant = 6,
        Defuse = 7,
        Rotate = 8,
        Peek = 9,
        Lurk = 10,
        /// <summary>Make noise / show presence without committing.</summary>
        Fake = 11,
        Cover = 12,
        Regroup = 13,
        Retreat = 14,
        Trade = 15
    }

    public enum TacticalTrigger
    {
        None = 0,
        /// <summary>TriggerValue seconds after the round went live.</summary>
        TimeElapsed = 1,
        /// <summary>TriggerValue seconds of round time remaining.</summary>
        TimeRemaining = 2,
        EnemyContact = 3,
        TeammateDeath = 4,
        SpikePlanted = 5,
        SpikeDropped = 6,
        /// <summary>Every living squad mate reached their wait step.</summary>
        AllReady = 7,
        SiteClear = 8,
        NoiseHeard = 9,
        FirstKill = 10,
        ManAdvantage = 11,
        ManDisadvantage = 12
    }

    /// <summary>What a plan does when a contingency trigger fires. The
    /// runtime owns execution; this is only the authored intent.</summary>
    public enum TacticalContingency
    {
        None = 0,
        ContinuePlan = 1,
        ExecuteNow = 2,
        RotateOtherSite = 3,
        FallBack = 4,
        Regroup = 5,
        SaveWeapons = 6,
        RetakeNow = 7,
        HoldPositions = 8,
        AbortFake = 9
    }

    public enum TacticalMovementMode
    {
        Run = 0,
        /// <summary>Walk speed, no footstep audio events.</summary>
        WalkQuiet = 1,
        Crouch = 2,
        /// <summary>Run until near the node, quiet for the last stretch;
        /// whether a bot remembers is the difficulty quiet probability.</summary>
        RunThenQuiet = 3,
        Stationary = 4
    }

    public enum BotOrderKind
    {
        None = 0,
        FollowPlanStep = 1,
        MoveTo = 2,
        Hold = 3,
        Clear = 4,
        Execute = 5,
        Plant = 6,
        Defuse = 7,
        FakeDefuse = 8,
        Rotate = 9,
        Retake = 10,
        Investigate = 11,
        Trade = 12,
        PickupSpike = 13,
        Regroup = 14,
        Save = 15,
        Retreat = 16,
        ClutchIsolate = 17,
        /// <summary>Temporary overlay beside the human device carrier;
        /// never replaces the bot's plan seat or step.</summary>
        Escort = 18,
        /// <summary>Fetch an own-team dropped weapon the bot needs.</summary>
        PickupWeapon = 19
    }

    /// <summary>Observable specialist layer on top of the plan seat
    /// (2026-12-16 rework): Operator = actually holding the Operator,
    /// Aggressor = high-aggression entry/mid/flex temperament. Shown in
    /// F9 and logs; behaviour differs (line changes / early noisy
    /// execute), aim and health never do.</summary>
    public enum BotSpecialist { None = 0, Operator = 1, Aggressor = 2 }

    /// <summary>How a contact was legitimately obtained. There is no
    /// "known" or "debug" source: if it is not one of these, it does not
    /// belong on a blackboard. Planted-device position is public match
    /// state, not a contact, and is handled by the runtime directly.</summary>
    public enum ContactSource
    {
        Visual = 0,
        AudioGunshot = 1,
        AudioFootstep = 2,
        AudioSpike = 3,
        /// <summary>Direction of incoming damage, position estimated
        /// with error by the perception layer.</summary>
        DamageDirection = 4,
        /// <summary>A team-mate's death position (own team, always known).</summary>
        TeammateDeath = 5,
        AudioDefuse = 6,
        AudioReload = 7
    }

    /// <summary>One authored step. Times are seconds from round live
    /// unless named Remaining; -1 means "no bound". NodeId is a
    /// DockyardLayout node id; SecondaryNodeId is the angle/cover node
    /// a Clear or Cover step watches, empty when unused.</summary>
    [Serializable]
    public sealed class TacticalStep
    {
        public TacticalStepType Type = TacticalStepType.MoveTo;
        public string NodeId = "";
        public string SecondaryNodeId = "";
        public TacticalMovementMode Movement = TacticalMovementMode.Run;
        [Tooltip("Do not start before this many seconds of round time. -1 = no bound.")]
        public float EarliestSeconds = -1f;
        [Tooltip("Give up waiting and move on at this round time. -1 = no bound.")]
        public float LatestSeconds = -1f;
        [Tooltip("How long a Hold/Lurk/Fake step lasts once in place. 0 = until ordered otherwise.")]
        public float HoldSeconds;
        [Tooltip("WaitFor safety timeout so a dead squad mate can never deadlock a round.")]
        public float TimeoutSeconds = 12f;
        public TacticalTrigger Trigger = TacticalTrigger.None;
        public float TriggerValue;
        [Tooltip("Only the device carrier runs this step (plant steps).")]
        public bool CarrierOnly;
        [Tooltip("Hold/cover posture: crouch once arrived (b19). " +
                 "Personality patience still gates it at runtime.")]
        public bool CrouchPosture;
        public bool HasLookYaw;
        [Tooltip("Map-local yaw, 0 = +Z, when HasLookYaw; otherwise the node facing is used.")]
        public float LookYawDegrees;
        public string Note = "";
    }

    /// <summary>One seat in a plan. SlotIndex is the assignment order:
    /// with fewer bots alive the runtime fills low slots first, so slot
    /// 0 must always be the seat the plan cannot work without.</summary>
    [Serializable]
    public sealed class TacticalRoleSlot
    {
        public int SlotIndex;
        public BotRole Role = BotRole.Flex;
        [Tooltip("This seat should carry the device when the team can choose.")]
        public bool CarriesSpike;
        public List<TacticalStep> Steps = new List<TacticalStep>();
    }

    [Serializable]
    public sealed class TacticalContingencyRule
    {
        public TacticalTrigger Trigger = TacticalTrigger.EnemyContact;
        [Tooltip("Meaning follows the trigger: seconds, contact count, man difference.")]
        public float Threshold = 1f;
        public TacticalContingency Action = TacticalContingency.ContinuePlan;
        public TacticalSite TargetSite = TacticalSite.None;
        public string NodeId = "";
        [Range(0f, 1f)]
        public float Probability = 1f;
        public string Note = "";
    }

    /// <summary>
    /// One live order to one bot. An interface so the runtime can keep
    /// its own richer order type if it needs one; BotOrder below is the
    /// pooled default. TargetPosition is a place, never a person: an
    /// Investigate/Trade order carries the contact snapshot position it
    /// was issued from, and goes stale exactly like real information.
    /// </summary>
    public interface IBotOrder
    {
        BotOrderKind Kind { get; }
        int BotSlot { get; }
        string NodeId { get; }
        Vector3 TargetPosition { get; }
        TacticalMovementMode Movement { get; }
        int Priority { get; }
        long IssuedTick { get; }
        /// <summary>-1 = until replaced or completed.</summary>
        long ExpireTick { get; }
    }

    /// <summary>Reusable order object: one per bot, rewritten in place
    /// with Set() so the 8-10 Hz decision path allocates nothing.</summary>
    public sealed class BotOrder : IBotOrder
    {
        public BotOrderKind Kind { get; private set; }
        public int BotSlot { get; private set; }
        public string NodeId { get; private set; }
        public Vector3 TargetPosition { get; private set; }
        public TacticalMovementMode Movement { get; private set; }
        public int Priority { get; private set; }
        public long IssuedTick { get; private set; }
        public long ExpireTick { get; set; }
        /// <summary>Order does not move the bot before this tick
        /// (real rotation/trade hesitation, not a paper delay).</summary>
        public long StartTick { get; set; }
        /// <summary>Plan step this order came from, -1 for reactive orders.</summary>
        public int StepIndex;
        public BotRole Role;
        /// <summary>b19: hold/cover orders may demand a crouched
        /// posture once arrived; movement orders leave it false.</summary>
        public bool CrouchPosture { get; private set; }

        public BotOrder()
        {
            NodeId = "";
            BotSlot = -1;
            ExpireTick = -1;
            StepIndex = -1;
        }

        public void Set(BotOrderKind kind, int botSlot, string nodeId,
            Vector3 targetPosition, TacticalMovementMode movement,
            int priority, long issuedTick, long expireTick,
            bool crouchPosture = false)
        {
            CrouchPosture = crouchPosture;
            Kind = kind;
            BotSlot = botSlot;
            NodeId = nodeId ?? "";
            TargetPosition = targetPosition;
            Movement = movement;
            Priority = priority;
            IssuedTick = issuedTick;
            ExpireTick = expireTick;
            StartTick = issuedTick;
        }

        public void Clear()
        {
            CrouchPosture = false;
            Kind = BotOrderKind.None;
            NodeId = "";
            Priority = 0;
            ExpireTick = -1;
            StepIndex = -1;
        }

        public bool IsExpired(long tick)
        {
            return ExpireTick >= 0 && tick >= ExpireTick;
        }
    }

    /// <summary>
    /// Everything the selector may know at pick time. All of it is public
    /// or own-team information: score, round, alive counts, own economy,
    /// own personalities, and adaptive site bias the runtime derived
    /// ONLY from enemies a team-mate actually saw (positive = prefer
    /// that site; seeing the human anchor A should push SiteABias down).
    /// </summary>
    public struct TacticSelectionContext
    {
        public MatchSide Side;
        public TacticPhase Phase;
        /// <summary>None = any site; set for PostPlant/Retake and forced picks.</summary>
        public TacticalSite RequiredSite;
        public BuyStrategy Economy;
        public int RoundNumber;
        public int RoundsPerHalf;
        /// <summary>Own score minus enemy score.</summary>
        public int ScoreDifference;
        public int LossStreak;
        public int AvailablePlayers;
        public int EnemyAlive;
        public int TeamSize;
        public bool IsPistolRound;
        public bool IsLastRoundOfHalf;
        /// <summary>Mean own-team personality values, 0..1. 0.5 = neutral.</summary>
        public float TeamAggression;
        public float TeamPatience;
        public float TeamIndependence;
        /// <summary>-1..1 adaptive preference, see class summary.</summary>
        public float SiteABias;
        public float SiteBBias;

        public static TacticSelectionContext RoundStart(MatchSide side,
            BuyStrategy economy, int roundNumber)
        {
            TacticSelectionContext c = new TacticSelectionContext();
            c.Side = side;
            c.Phase = TacticPhase.Round;
            c.RequiredSite = TacticalSite.None;
            c.Economy = economy;
            c.RoundNumber = roundNumber;
            c.RoundsPerHalf = 12;
            c.AvailablePlayers = 5;
            c.EnemyAlive = 5;
            c.TeamSize = 5;
            c.TeamAggression = 0.5f;
            c.TeamPatience = 0.5f;
            c.TeamIndependence = 0.5f;
            return c;
        }
    }
}
