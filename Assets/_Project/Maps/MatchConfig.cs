using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Maps
{
    /// <summary>Ways a round can end. The switches in MatchConfig say
    /// which of these are live; no round logic exists in stage 1.</summary>
    public enum RoundEndReason
    {
        Elimination = 0,
        Detonation = 1,
        Defused = 2,
        TimeExpired = 3
    }

    /// <summary>
    /// Match format and timers: first to 13, sides swap after 12,
    /// overtime at 12:12, the short format, and every clock. Since
    /// stage 2 (2026-12-16) this asset owns only that. Money flowing
    /// in lives in EconomyConfig and prices in BuyCatalog, so a number
    /// has exactly one live home; the economy and price fields below
    /// are the stage 1 table kept serialized, hidden and unread by
    /// stage 2 logic, so the shipped asset and its tests keep loading
    /// and the Editor migration (MatchConfigMigration in the Match
    /// assembly) can copy whatever was tuned here into the two new
    /// assets once, at first generation. Editing a legacy field after
    /// that changes nothing, which is why they are hidden.
    ///
    /// Every number is a tunable starting point from the specification,
    /// not a claim about any shipped game's official values. Switches
    /// marked unverified carry the specification default while the
    /// parallel rules check runs; a correction is an asset edit. New
    /// fields are absent from the stage 1 asset YAML on purpose: Unity
    /// keeps the class default for a field the file does not name, so
    /// the old asset plays the stage 2 defaults until the Editor
    /// generator rewrites it.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Match Config", fileName = "MatchConfig")]
    public sealed class MatchConfig : ScriptableObject
    {
        [Header("Match shape")]
        public int RoundsToWin = 13;
        public int RoundsPerHalf = 12;
        public bool SwapSidesAfterHalf = true;
        public bool OvertimeEnabled = true;
        [Tooltip("Score at which overtime starts, per side: 12 means 12:12. " +
                 "Stage 2 derives the trigger from the effective half " +
                 "length, so the short format goes to overtime at 6:6; " +
                 "this stays as the standard-format record and Problems " +
                 "keeps the two agreeing.")]
        public int OvertimeTriggerWins = 12;
        /// <summary>Legacy stage 1 money; EconomyConfig.OvertimeCredits
        /// is the live field. Kept serialized for the old asset.</summary>
        [HideInInspector] public int OvertimeStartingCredits = 5000;

        [Header("Short format")]
        [Tooltip("The short match: first to 7, swap after 6, overtime " +
                 "at 6:6. Custom formats come from the match settings.")]
        public int ShortRoundsToWin = 7;
        public int ShortRoundsPerHalf = 6;

        [Header("Overtime")]
        [Tooltip("Rounds of lead that end overtime. Lead 2, a swap " +
                 "every round and credits set each round are the " +
                 "officially documented parts (rules check 2026-12-16); " +
                 "the first-round side, equipment and buy lengths below " +
                 "are not, and are low-confidence project defaults.")]
        public int OvertimeLeadRequired = 2;
        [Tooltip("Sides swap every overtime round.")]
        public bool OvertimeSwapEveryRound = true;
        [Tooltip("UNVERIFIED, low confidence: swap sides again entering " +
                 "the first overtime round, relative to the second half. " +
                 "Public sources do not settle it.")]
        public bool OvertimeFirstRoundSwapSides = true;
        [Tooltip("UNVERIFIED, low confidence. Off (the default) reissues " +
                 "starting equipment every overtime round, matching the " +
                 "documented full reset of credits; on keeps equipment " +
                 "by the normal survivor rule, which was the original " +
                 "specification default before the rules check.")]
        public bool OvertimeKeepsEquipment = false;
        [Tooltip("0 means overtime runs until somebody leads. A positive " +
                 "ceiling ends a still-tied match as a draw.")]
        public int OvertimeMaxRounds = 0;

        [Header("Timers (seconds)")]
        public float BuyPhaseSeconds = 30f;
        [Tooltip("Buy phase of the first round of each half.")]
        public float FirstRoundBuyPhaseSeconds = 45f;
        [Tooltip("UNVERIFIED, low confidence: sources disagree between " +
                 "45 throughout, 45 only first, and 30 throughout. The " +
                 "project default is first 45, later 30; setting both " +
                 "to 45 restores the original specification.")]
        public float OvertimeFirstBuyPhaseSeconds = 45f;
        public float OvertimeLaterBuyPhaseSeconds = 30f;
        public float RoundSeconds = 100f;
        [Tooltip("After a round is decided: movement yes, damage no. " +
                 "Second-hand sources say about 7 seconds with fighting " +
                 "still possible; 5 and no damage is the specification's " +
                 "stage 2 simplification, kept configurable.")]
        public float RoundEndSeconds = 5f;
        [Tooltip("The swap-and-reset pause between halves. No separate " +
                 "published half-time length was found; this is a project " +
                 "buffer, skippable and configurable.")]
        public float HalftimeSeconds = 8f;
        public float PlantSeconds = 4f;
        [Tooltip("From a completed plant to detonation.")]
        public float DetonationSeconds = 45f;
        public float DefuseSeconds = 7f;
        [Tooltip("Defuse progress kept once this much is done, so a " +
                 "second attempt resumes from here instead of zero.")]
        public float DefuseCheckpointSeconds = 3.5f;
        public bool DefuseKeepsProgress = true;
        [Tooltip("The round clock stops when the device is planted; " +
                 "only the detonation timer runs after that.")]
        public bool StopClockOnPlant = true;

        [Header("Round end conditions")]
        public bool EliminationEndsRound = true;
        public bool DetonationEndsRound = true;
        public bool DefuseEndsRound = true;
        public bool TimeExpiryEndsRound = true;

        [Header("Round rules")]
        [Tooltip("The match clock. The state machine counts whole ticks " +
                 "and never reads wall time, so a seeded match replays " +
                 "exactly; 128 matches the shared movement motor.")]
        public int TicksPerSecond = 128;
        [Tooltip("Magazine and reserve refilled when a round goes live. " +
                 "Buy-phase trial fire spends real rounds either way; " +
                 "with this on the round still starts full.")]
        public bool RefillAmmoAtRoundStart = true;
        [Tooltip("A survivor keeps the vest's remaining points. Off " +
                 "restores the kept vest to full each round. Rules " +
                 "check pending.")]
        public bool KeepArmorDurabilityOnSurvive = true;
        [Tooltip("Damage this many seconds or less before a team-mate's " +
                 "kill earns an assist. An estimate, tunable.")]
        public float AssistWindowSeconds = 5f;
        [Tooltip("Death drops primary and bought sidearm (specification). " +
                 "Off drops only the primary, or the sidearm when there " +
                 "is no primary, which one second-hand source describes.")]
        public bool DeathDropsBothGuns = true;
        [Tooltip("Scoreboard: enemies show the credits they held when " +
                 "the round's buy phase opened, frozen before purchases " +
                 "(consistent second-hand sources).")]
        public bool ShowEnemyRoundStartCredits = true;
        [Tooltip("Scoreboard: enemy current weapon and armour. Off by " +
                 "default, inferred rather than officially stated; on " +
                 "is the debug/full-information view.")]
        public bool ShowEnemyCurrentEquipment = false;

        // ---- Legacy stage 1 table, hidden and unread by stage 2 ----
        // EconomyConfig owns the money below and BuyCatalog the prices.
        // These stay serialized so the shipped asset loads unchanged and
        // the one-time Editor migration can copy tuned values across.
        [Header("Economy (credits, legacy)")]
        [Tooltip("First round of each half.")]
        [HideInInspector] public int StartingCredits = 800;
        [HideInInspector] public int KillReward = 200;
        [Tooltip("Paid to every attacker when the device is planted.")]
        [HideInInspector] public int PlantTeamReward = 300;
        [Tooltip("Deliberately zero in the specification: defusing " +
                 "pays the win reward and nothing on top.")]
        [HideInInspector] public int DefuseReward = 0;
        [HideInInspector] public int WinReward = 3000;
        [Tooltip("Loss pay by consecutive losses, first loss first. " +
                 "Longer streaks keep the last value.")]
        [HideInInspector] public int[] LossStreakRewards = { 1900, 2400, 2900 };
        [Tooltip("Losing the round but staying alive pays this " +
                 "instead of the streak value.")]
        [HideInInspector] public int LossAliveReward = 1000;
        [Tooltip("Credits reset to the half start when sides swap.")]
        [HideInInspector] public bool ResetCreditsOnSideSwap = true;

        [Header("Prices (credits, legacy)")]
        [HideInInspector] public int LightArmorPrice = 400;
        [HideInInspector] public int HeavyArmorPrice = 1000;
        [HideInInspector] public int VandalPrice = 2900;
        [HideInInspector] public int PhantomPrice = 2900;
        [HideInInspector] public int SheriffPrice = 800;
        [HideInInspector] public int GhostPrice = 500;
        [HideInInspector] public int OperatorPrice = 4700;
        [HideInInspector] public int KnifePrice = 0;
        [Tooltip("Placeholder until a starting pistol exists as a weapon.")]
        [HideInInspector] public string StartingPistolId = "StartingPistolPlaceholder";
        [HideInInspector] public int StartingPistolPrice = 0;

        public bool EndsRound(RoundEndReason reason)
        {
            switch (reason)
            {
                case RoundEndReason.Elimination: return EliminationEndsRound;
                case RoundEndReason.Detonation: return DetonationEndsRound;
                case RoundEndReason.Defused: return DefuseEndsRound;
                default: return TimeExpiryEndsRound;
            }
        }

        /// <summary>Loss pay for a streak of this many consecutive
        /// losses (1-based), clamped to the table.</summary>
        public int LossRewardForStreak(int consecutiveLosses)
        {
            if (LossStreakRewards == null || LossStreakRewards.Length == 0)
                return 0;
            int index = Mathf.Clamp(consecutiveLosses - 1, 0,
                LossStreakRewards.Length - 1);
            return LossStreakRewards[index];
        }

        /// <summary>Internal consistency only: a checkpoint past the
        /// defuse time or a negative price is a typo, and tests should
        /// catch it before a match does.</summary>
        public List<string> Problems()
        {
            List<string> problems = new List<string>();
            if (RoundsToWin <= RoundsPerHalf)
                problems.Add("RoundsToWin must exceed RoundsPerHalf");
            if (OvertimeEnabled && OvertimeTriggerWins != RoundsPerHalf)
                problems.Add("overtime trigger should be the half length");
            if (DefuseCheckpointSeconds < 0f ||
                DefuseCheckpointSeconds >= DefuseSeconds)
                problems.Add("defuse checkpoint must sit inside the defuse time");
            if (BuyPhaseSeconds <= 0f || RoundSeconds <= 0f ||
                PlantSeconds <= 0f || DetonationSeconds <= 0f ||
                DefuseSeconds <= 0f)
                problems.Add("every timer must be positive");
            if (LossStreakRewards == null || LossStreakRewards.Length == 0)
                problems.Add("loss streak table is empty");
            else
                for (int i = 1; i < LossStreakRewards.Length; i++)
                    if (LossStreakRewards[i] < LossStreakRewards[i - 1])
                        problems.Add("loss streak pay goes down at index " + i);
            int[] money =
            {
                StartingCredits, KillReward, PlantTeamReward, DefuseReward,
                WinReward, LossAliveReward, OvertimeStartingCredits,
                LightArmorPrice, HeavyArmorPrice, VandalPrice, PhantomPrice,
                SheriffPrice, GhostPrice, OperatorPrice, KnifePrice,
                StartingPistolPrice
            };
            for (int i = 0; i < money.Length; i++)
                if (money[i] < 0)
                    problems.Add("a credit value is negative at index " + i);
            if (string.IsNullOrEmpty(StartingPistolId))
                problems.Add("starting pistol placeholder has no id");
            if (ShortRoundsToWin <= ShortRoundsPerHalf ||
                ShortRoundsPerHalf <= 0)
                problems.Add("short format must win past its half length");
            if (OvertimeLeadRequired <= 0 || OvertimeMaxRounds < 0)
                problems.Add("overtime lead must be positive, ceiling not negative");
            if (FirstRoundBuyPhaseSeconds <= 0f ||
                OvertimeFirstBuyPhaseSeconds <= 0f ||
                OvertimeLaterBuyPhaseSeconds <= 0f || RoundEndSeconds < 0f ||
                HalftimeSeconds < 0f)
                problems.Add("buy timers must be positive, pauses not negative");
            if (TicksPerSecond <= 0)
                problems.Add("ticks per second must be positive");
            if (AssistWindowSeconds < 0f)
                problems.Add("assist window is negative");
            return problems;
        }
    }
}
