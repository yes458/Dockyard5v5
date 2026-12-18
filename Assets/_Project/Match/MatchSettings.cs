using System;
using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining.Match
{
    public enum MatchFormat
    {
        Standard = 0,
        Short = 1,
        Custom = 2
    }

    public enum SideChoice
    {
        Attack = 0,
        Defense = 1,
        Random = 2
    }

    /// <summary>
    /// The format one match actually runs, resolved from the config
    /// asset plus the player's settings. Validation lives here, on the
    /// effective numbers, not on the asset: a custom format must be
    /// judged by whether it can end, not by the standard 13/12
    /// relationship the asset's own Problems() guards.
    /// </summary>
    public struct EffectiveMatchFormat
    {
        public int RoundsToWin;
        public int RoundsPerHalf;
        public bool OvertimeEnabled;
        public float BuyPhaseSeconds;
        public float FirstRoundBuyPhaseSeconds;
        public float RoundSeconds;
        public int StartingCredits;

        public List<string> Problems()
        {
            List<string> problems = new List<string>();
            if (RoundsToWin <= 0) problems.Add("rounds to win must be positive");
            if (RoundsPerHalf <= 0) problems.Add("half length must be positive");
            if (BuyPhaseSeconds <= 0f || FirstRoundBuyPhaseSeconds <= 0f ||
                RoundSeconds <= 0f)
                problems.Add("phase timers must be positive");
            if (StartingCredits < 0)
                problems.Add("starting credits are negative");
            // RoundsToWin at or below the half length is legal: the match
            // simply ends in the first half, and a tied exhausted
            // regulation is the only road to overtime either way.
            return problems;
        }
    }

    /// <summary>
    /// One match setup, serializable as a named preset. Overrides are
    /// -1 for "use the config asset", so a preset saved today does not
    /// freeze yesterday's tuning into itself. Difficulty is an index
    /// into Runtime's BotDifficultyChoice (0 Easy, 1 Medium, 2 Hard,
    /// 3 Expert, 4 Custom, 5 Random) because this assembly may not
    /// reference Runtime; the adapter casts and clamps.
    /// </summary>
    [Serializable]
    public sealed class MatchSettings
    {
        public string PresetName = "Standard";
        public MatchFormat Format = MatchFormat.Standard;
        public SideChoice Side = SideChoice.Attack;
        [Tooltip("Players per team, 1 to 5. The human is one of Alpha.")]
        public int TeamSize = 5;
        public int AllyDifficultyIndex = 1;
        public int EnemyDifficultyIndex = 1;
        [Tooltip("Team-brain level, separate from aim: 0 Easy 1 Medium 2 Hard 3 Expert.")]
        public int AllyTacticalIndex = 1;
        public int EnemyTacticalIndex = 1;
        [Tooltip("Adaptive AI: only nodes where the human was actually seen.")]
        public bool AdaptiveAI = true;
        public bool TacticalAI = true;
        [Tooltip("Batch simulation only: slot 0 is a bot too. Never set by the setup UI.")]
        public bool BotOnlyMatch;
        public string MapId = "Dockyard";
        public long Seed = 20261216L;

        public int CustomRoundsToWin = 13;
        public int CustomRoundsPerHalf = 12;
        public bool OvertimeEnabled = true;
        public int StartingCreditsOverride = -1;
        public float BuyPhaseSecondsOverride = -1f;
        public float FirstRoundBuyPhaseSecondsOverride = -1f;
        public float RoundSecondsOverride = -1f;

        public bool UnlimitedCredits;
        public bool DisableKillReward;
        [Tooltip("Skip the round-end pause. Presentation only: score, " +
                 "income and history are settled before the skip.")]
        public bool SkipRoundEndDelay;
        public bool FriendlyFire;
        [Tooltip("The state machine executes bot buy orders on their " +
                 "seeded tick. Off leaves the plans readable but unspent, " +
                 "which is what logic tests want.")]
        public bool AutoBotPurchases = true;
        [Tooltip("Scoreboard shows enemy live credits and equipment. " +
                 "Debug only; normal play uses the config's snapshot rule.")]
        public bool DebugFullInformation;

        public MatchSettings Normalize()
        {
            TeamSize = Mathf.Clamp(TeamSize, 1, 5);
            // Aim: 0-3 Easy..Expert, 4 Custom, 5 Random, 6 Master,
            // 7 Apex (patch v2). Tactical: 0-3, 4 Master, 5 Apex.
            AllyDifficultyIndex = Mathf.Clamp(AllyDifficultyIndex, 0, 7);
            EnemyDifficultyIndex = Mathf.Clamp(EnemyDifficultyIndex, 0, 7);
            AllyTacticalIndex = Mathf.Clamp(AllyTacticalIndex, 0, 5);
            EnemyTacticalIndex = Mathf.Clamp(EnemyTacticalIndex, 0, 5);
            CustomRoundsToWin = Math.Max(1, CustomRoundsToWin);
            CustomRoundsPerHalf = Math.Max(1, CustomRoundsPerHalf);
            if (string.IsNullOrEmpty(MapId)) MapId = "Dockyard";
            return this;
        }

        /// <summary>The only settings shape a person may start.
        /// BotOnlyMatch is a batch/probe switch, never a user option:
        /// an older build persisted batch settings into PlayerPrefs,
        /// so every human door sanitises what it loaded instead of
        /// trusting disk. Without this slot 0 is a bot, nobody
        /// teleports the player motor, and the person is left in the
        /// empty range while ten bots play on Dockyard.</summary>
        public MatchSettings AsHumanMatch()
        {
            BotOnlyMatch = false;
            return Normalize();
        }

        public EffectiveMatchFormat Resolve(MatchConfig config,
            EconomyConfig economy)
        {
            Normalize();
            EffectiveMatchFormat f = new EffectiveMatchFormat();
            switch (Format)
            {
                case MatchFormat.Short:
                    f.RoundsToWin = config.ShortRoundsToWin;
                    f.RoundsPerHalf = config.ShortRoundsPerHalf;
                    break;
                case MatchFormat.Custom:
                    f.RoundsToWin = CustomRoundsToWin;
                    f.RoundsPerHalf = CustomRoundsPerHalf;
                    break;
                default:
                    f.RoundsToWin = config.RoundsToWin;
                    f.RoundsPerHalf = config.RoundsPerHalf;
                    break;
            }
            f.OvertimeEnabled = OvertimeEnabled && config.OvertimeEnabled;
            f.BuyPhaseSeconds = BuyPhaseSecondsOverride > 0f
                ? BuyPhaseSecondsOverride : config.BuyPhaseSeconds;
            f.FirstRoundBuyPhaseSeconds =
                FirstRoundBuyPhaseSecondsOverride > 0f
                ? FirstRoundBuyPhaseSecondsOverride
                : config.FirstRoundBuyPhaseSeconds;
            f.RoundSeconds = RoundSecondsOverride > 0f
                ? RoundSecondsOverride : config.RoundSeconds;
            f.StartingCredits = StartingCreditsOverride >= 0
                ? Math.Min(StartingCreditsOverride, economy.MaxCredits)
                : economy.StartingCredits;
            return f;
        }

        /// <summary>The human team's opening side. Random draws from the
        /// match seed alone, so a seed replays its coin flip.</summary>
        public MatchSide ResolveOpeningSide()
        {
            if (Side == SideChoice.Attack) return MatchSide.Attack;
            if (Side == SideChoice.Defense) return MatchSide.Defense;
            MatchRandom rng = new MatchRandom(
                MatchRandom.DeriveSeed(Seed, 31337, 0));
            return rng.NextInt(2) == 0 ? MatchSide.Attack : MatchSide.Defense;
        }

        public string ToJson()
        {
            return JsonUtility.ToJson(Normalize(), true);
        }

        public static MatchSettings FromJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return new MatchSettings();
            try
            {
                MatchSettings s = JsonUtility.FromJson<MatchSettings>(json);
                return s != null ? s.Normalize() : new MatchSettings();
            }
            catch (Exception)
            {
                return new MatchSettings();
            }
        }

        public static MatchSettings ShortPreset()
        {
            return new MatchSettings
            {
                PresetName = "Short", Format = MatchFormat.Short
            };
        }
    }

    /// <summary>
    /// The one-time stage 1 to stage 2 asset migration, for the Editor
    /// generator: when EconomyConfig or BuyCatalog is first created,
    /// copy whatever was tuned in MatchConfig's now-legacy fields over
    /// the defaults. Never called at runtime, never on an asset that
    /// already exists - the generator creates only what is missing, so
    /// re-running it cannot stomp tuning. Fields with no stage 1
    /// ancestor (cap, ammunition, bot table, switches) keep the stage 2
    /// defaults, and the legacy starting-pistol placeholder id is not
    /// carried over: ItemIds.StartingPistol is the stable id now.
    /// </summary>
    public static class MatchConfigMigration
    {
        public static void CopyLegacyEconomy(MatchConfig legacy,
            EconomyConfig economy)
        {
            if (legacy == null || economy == null) return;
            economy.StartingCredits = legacy.StartingCredits;
            economy.KillReward = legacy.KillReward;
            economy.PlantTeamReward = legacy.PlantTeamReward;
            economy.DefuseReward = legacy.DefuseReward;
            economy.WinReward = legacy.WinReward;
            if (legacy.LossStreakRewards != null &&
                legacy.LossStreakRewards.Length > 0)
                economy.LossStreakRewards =
                    (int[])legacy.LossStreakRewards.Clone();
            economy.LossAliveReward = legacy.LossAliveReward;
            economy.OvertimeCredits = legacy.OvertimeStartingCredits;
        }

        public static void CopyLegacyPrices(MatchConfig legacy,
            BuyCatalog catalog)
        {
            if (legacy == null || catalog == null) return;
            Set(catalog, ItemIds.LightArmor, legacy.LightArmorPrice);
            Set(catalog, ItemIds.HeavyArmor, legacy.HeavyArmorPrice);
            Set(catalog, ItemIds.Vandal, legacy.VandalPrice);
            Set(catalog, ItemIds.Phantom, legacy.PhantomPrice);
            Set(catalog, ItemIds.Sheriff, legacy.SheriffPrice);
            Set(catalog, ItemIds.Ghost, legacy.GhostPrice);
            Set(catalog, ItemIds.Operator, legacy.OperatorPrice);
            Set(catalog, ItemIds.Knife, legacy.KnifePrice);
            Set(catalog, ItemIds.StartingPistol, legacy.StartingPistolPrice);
        }

        private static void Set(BuyCatalog catalog, string itemId, int price)
        {
            BuyCatalog.Entry entry = catalog.Find(itemId);
            if (entry != null) entry.Price = price;
        }
    }
}
