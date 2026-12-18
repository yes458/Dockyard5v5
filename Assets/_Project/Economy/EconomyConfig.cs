using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Economy
{
    /// <summary>
    /// How bots decide a buy, as data. Weights and thresholds are the
    /// specification's starting values, not claims about any shipped
    /// game; full-buy money is derived from the catalog (cheapest rifle
    /// plus armour) so a price edit moves the planner with it.
    /// </summary>
    [Serializable]
    public sealed class BotBuyConfig
    {
        [Header("Pistol round weights")]
        public int PistolGhostWeight = 50;
        [Tooltip("Keep the starting pistol, buy light armour.")]
        public int PistolArmorWeight = 30;
        public int PistolSheriffWeight = 20;

        [Header("Team strategy")]
        [Tooltip("Fraction of the roster that must be able to field a " +
                 "rifle and armour for a full buy: 0.8 is four of five.")]
        public float FullBuyPlayerFraction = 0.8f;
        [Tooltip("Half-buy projection: each player is assumed to spend " +
                 "at most this, and the team average of what remains " +
                 "plus the loss floor must reach the threshold below.")]
        public int HalfBuySpendCap = 1500;
        public int HalfBuyNextRoundThreshold = 3900;
        [Tooltip("Loss streak at which a team that cannot full or half " +
                 "buy forces instead of saving.")]
        public int ForceBuyLossStreak = 2;
        [Tooltip("On an eco, a player at or above this may still take " +
                 "light armour.")]
        public int EcoLightArmorCredits = 2000;

        [Header("Taste")]
        [Range(0, 100)] public int VandalPreferencePercent = 55;
        [Tooltip("Credits at which a full-buy bot may consider the " +
                 "sniper: the sniper plus heavy armour with defaults.")]
        public int OperatorMinCredits = 5700;
        [Range(0, 100)] public int OperatorChancePercent = 35;
        public int MaxOperatorsPerTeam = 1;
        [Tooltip("Half buy: chance a bot who can afford a bare rifle " +
                 "takes it instead of a pistol and light armour.")]
        [Range(0, 100)] public int HalfBuyRifleChancePercent = 40;
        [Tooltip("A kept vest at or below this is repaired on a full " +
                 "buy when the money is there.")]
        public int ArmorRepairThreshold = 25;

        [Header("Gift purchases (buying for a team-mate)")]
        [Tooltip("Estimated (b19 repair): a bot gifts a rifle only " +
                 "when, after its own planned spend and the gift, at " +
                 "least this much remains. Was 2900 (a full rifle), " +
                 "which starved bot-to-bot gifts entirely; 1000 keeps " +
                 "a light-buy cushion without blocking the gift.")]
        public int GiftReserveCredits = 1000;

        [Tooltip("Volunteered gift delay window, seeded. The gift " +
                 "lands on its own tick inside this window, distinct " +
                 "from the payer's own purchase tick.")]
        public float GiftMinDelaySeconds = 1f;
        public float GiftMaxDelaySeconds = 8f;
        [Tooltip("Player weapon-request response window, seeded: a bot " +
                 "answers a request this long after it appears.")]
        public float RequestResponseMinSeconds = 1f;
        public float RequestResponseMaxSeconds = 5f;

        [Header("Timing")]
        [Tooltip("Bot purchases land on distinct ticks inside this " +
                 "window of the buy phase, seeded per match and round.")]
        public float MinBuyDelaySeconds = 1f;
        public float MaxBuyDelaySeconds = 8f;
    }

    /// <summary>
    /// The one home of match money flowing in: starting credits, cap,
    /// win and loss pay, kill and plant rewards, overtime money and the
    /// bot buy table. Prices live in BuyCatalog, format and timers in
    /// MatchConfig; the stage 1 economy fields still serialized on
    /// MatchConfig are legacy, copied here once by the Editor migration
    /// and never read by stage 2 logic.
    ///
    /// Switches marked unverified are the specification defaults while
    /// the parallel rules check runs. They are fields, not code, so a
    /// correction is an asset edit plus a note in the contract.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Economy Config",
        fileName = "EconomyConfig")]
    public sealed class EconomyConfig : ScriptableObject
    {
        [Header("Credits")]
        [Tooltip("First round of each half.")]
        public int StartingCredits = 800;
        public int MaxCredits = 9000;
        public int WinReward = 3000;
        [Tooltip("Loss pay by consecutive losses, first loss first. " +
                 "Longer streaks keep the last value.")]
        public int[] LossStreakRewards = { 1900, 2400, 2900 };
        [Tooltip("The flat survivor payment, only in the two documented " +
                 "cases: attackers alive in an unplanted loss, defenders " +
                 "alive when the device detonates. A planted round lost " +
                 "to a defuse pays the normal streak. Kill money stacking " +
                 "on top is a project assumption, not verified text.")]
        public int LossAliveReward = 1000;
        public int KillReward = 200;
        [Tooltip("Paid to every attacker when the device is planted, " +
                 "alive or not.")]
        public int PlantTeamReward = 300;
        [Tooltip("Deliberately zero: defusing pays the win and nothing " +
                 "on top.")]
        public int DefuseReward = 0;
        [Tooltip("Set, not added, every overtime round. No streaks, no " +
                 "carried income.")]
        public int OvertimeCredits = 5000;

        [Header("Rule switches (defaults, rules check pending)")]
        [Tooltip("OFF by the rules check: an official patch note pays " +
                 "attackers alive in an unplanted loss the flat alive " +
                 "amount instead of the streak. On restores the original " +
                 "specification's full-streak timeout payment.")]
        public bool TimeoutAttackersAliveFullLoss = false;
        [Tooltip("Loss streaks clear at half time with the credits. " +
                 "Second-hand evidence only.")]
        public bool ClearLossStreakAtHalf = true;

        public BotBuyConfig BotBuy = new BotBuyConfig();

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

        public List<string> Problems()
        {
            List<string> problems = new List<string>();
            if (StartingCredits < 0 || MaxCredits <= 0 ||
                StartingCredits > MaxCredits)
                problems.Add("starting credits must sit inside the cap");
            if (LossStreakRewards == null || LossStreakRewards.Length == 0)
                problems.Add("loss streak table is empty");
            else
                for (int i = 1; i < LossStreakRewards.Length; i++)
                    if (LossStreakRewards[i] < LossStreakRewards[i - 1])
                        problems.Add("loss streak pay goes down at index " + i);
            int[] money =
            {
                WinReward, LossAliveReward, KillReward, PlantTeamReward,
                DefuseReward, OvertimeCredits
            };
            for (int i = 0; i < money.Length; i++)
                if (money[i] < 0)
                    problems.Add("a credit value is negative at index " + i);
            if (OvertimeCredits > MaxCredits)
                problems.Add("overtime credits exceed the cap");
            if (BotBuy == null)
                problems.Add("bot buy table is missing");
            else
            {
                if (BotBuy.PistolGhostWeight + BotBuy.PistolArmorWeight +
                    BotBuy.PistolSheriffWeight <= 0)
                    problems.Add("pistol round weights sum to nothing");
                if (BotBuy.FullBuyPlayerFraction <= 0f ||
                    BotBuy.FullBuyPlayerFraction > 1f)
                    problems.Add("full buy fraction must be inside 0..1");
                if (BotBuy.MinBuyDelaySeconds < 0f ||
                    BotBuy.MaxBuyDelaySeconds <= BotBuy.MinBuyDelaySeconds)
                    problems.Add("bot buy delay window is empty");
                if (BotBuy.MaxOperatorsPerTeam < 0)
                    problems.Add("operator ceiling is negative");
                if (BotBuy.GiftReserveCredits < 0)
                    problems.Add("gift reserve is negative");
                if (BotBuy.GiftMinDelaySeconds < 0f ||
                    BotBuy.GiftMaxDelaySeconds < BotBuy.GiftMinDelaySeconds)
                    problems.Add("gift delay window is empty");
                if (BotBuy.RequestResponseMinSeconds < 0f ||
                    BotBuy.RequestResponseMaxSeconds <
                    BotBuy.RequestResponseMinSeconds)
                    problems.Add("request response window is empty");
            }
            return problems;
        }

        public static EconomyConfig CreateDefault()
        {
            EconomyConfig config = CreateInstance<EconomyConfig>();
            config.ApplyDefaults();
            return config;
        }

        public void ApplyDefaults()
        {
            StartingCredits = 800;
            MaxCredits = 9000;
            WinReward = 3000;
            LossStreakRewards = new[] { 1900, 2400, 2900 };
            LossAliveReward = 1000;
            KillReward = 200;
            PlantTeamReward = 300;
            DefuseReward = 0;
            OvertimeCredits = 5000;
            TimeoutAttackersAliveFullLoss = false;
            ClearLossStreakAtHalf = true;
            BotBuy = new BotBuyConfig();
        }
    }
}
