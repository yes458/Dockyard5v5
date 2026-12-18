using System;
using System.Collections.Generic;
using FpsTraining.Loadout;
using UnityEngine;

namespace FpsTraining.Economy
{
    public enum BuyStrategy
    {
        Pistol = 0,
        FullBuy = 1,
        HalfBuy = 2,
        ForceBuy = 3,
        Eco = 4
    }

    /// <summary>One team's situation at the top of a buy phase. Players
    /// is the whole roster, human included, because the human's money
    /// is team money when the strategy is chosen; orders are still only
    /// written for bots unless OrderForHuman asks otherwise (tests).</summary>
    public sealed class TeamBuyContext
    {
        public List<PlayerState> Players = new List<PlayerState>();
        public int RoundNumber = 1;
        public bool IsPistolRound;
        public bool IsOvertime;
        public int LossStreak;
        public bool IsLastRoundOfHalf;
        /// <summary>Either team can end the match by winning this
        /// round. Saving for a round that may not exist is not a plan.</summary>
        public bool IsMatchPoint;
        public long MatchSeed;
        public int TicksPerSecond = 128;
        /// <summary>Length of this buy phase in ticks, 0 for unknown.
        /// Delays are clamped inside it, so a shortened custom buy
        /// phase never schedules a purchase after the barriers drop;
        /// the user's 1-8 second window stands whenever it fits.</summary>
        public int BuyPhaseTicks;
        public bool OrderForHuman;
        /// <summary>Shared across both teams by the state machine so all bots in the match, not just one roster, get distinct delay ticks when the buy phase can hold them.</summary>
        public HashSet<int> UsedDelayTicks;
    }

    /// <summary>What one bot buys and the buy-phase tick it lands on.
    /// Delays are distinct ticks inside the configured window, so five
    /// bots never purchase on the same frame.</summary>
    public sealed class PlayerBuyOrder
    {
        public int PlayerId;
        public int DelayTicks;
        public float DelaySeconds;
        public List<string> ItemIds = new List<string>();
        /// <summary>Gift purchase riding on this bot's order tick:
        /// buy GiftItemId for GiftRecipientId with this bot's money.
        /// -1 / empty = no gift. Executed through TryBuyFor, so the
        /// shop rules and refund ownership are the human path's.</summary>
        public int GiftRecipientId = -1;
        public string GiftItemId = "";
        /// <summary>The gift's own seeded tick (1-8 s window), distinct
        /// from the payer's purchase tick: a bot buys its own gun,
        /// then visibly buys for a team-mate a moment later. -1 when
        /// there is no gift; execution falls back to DelayTicks.</summary>
        public int GiftDelayTicks = -1;
        public float GiftDelaySeconds;
    }

    public sealed class TeamBuyPlan
    {
        public MatchTeam Team;
        public BuyStrategy Strategy;
        public List<PlayerBuyOrder> Orders = new List<PlayerBuyOrder>();
        /// <summary>Diagnostics the debug panel can print instead of
        /// anybody re-deriving why the team saved.</summary>
        public int FullBuyCapableCount;
        public int RequiredFullBuyPlayers;
        public float HalfBuyProjectionAverage;
    }

    /// <summary>
    /// Bot purchasing, one logic for team-mates and opponents alike.
    /// The planner only writes orders; the state machine executes them
    /// through LoadoutService on their tick, so a bot can never buy
    /// anything the shop would refuse a human. Planning allocates -
    /// lists, orders, a generator - and that is fine where it runs,
    /// once per team at the top of a buy phase; nothing here is on a
    /// per-tick path and the contract does not pretend otherwise.
    ///
    /// Strategy, in order. Pistol rounds draw from the weights. A full
    /// buy needs the configured fraction of the roster (four of five)
    /// able to field a rifle and armour, kept equipment counting: a
    /// survivor with a rifle and a vest is full at zero credits. A half
    /// buy needs the team average of (credits after the half-buy spend
    /// cap, plus the loss floor one more defeat would pay) to reach
    /// the threshold, which is the testable form of "spend some now,
    /// still full-buy next round". Failing both, a team on a long
    /// streak, at the end of a half or at match point forces; anyone
    /// else saves.
    /// </summary>
    public static class TeamBuyPlanner
    {
        public static TeamBuyPlan Plan(EconomyConfig config,
            BuyCatalog catalog, TeamBuyContext context)
        {
            BotBuyConfig buy = config.BotBuy;
            TeamBuyPlan plan = new TeamBuyPlan();
            List<PlayerState> players = context.Players;
            if (players == null || players.Count == 0) return plan;
            plan.Team = players[0].Team;

            int rifle = catalog.CheapestRiflePrice;
            int light = catalog.PriceOf(ItemIds.LightArmor);
            plan.RequiredFullBuyPlayers = Mathf.Clamp(
                Mathf.CeilToInt(buy.FullBuyPlayerFraction * players.Count),
                1, players.Count);
            int lossFloor = config.LossRewardForStreak(context.LossStreak + 1);
            float projection = 0f;
            for (int i = 0; i < players.Count; i++)
            {
                if (CanFieldFull(players[i], rifle, light))
                    plan.FullBuyCapableCount++;
                int spend = Math.Min(buy.HalfBuySpendCap, players[i].Credits);
                projection += players[i].Credits - spend + lossFloor;
            }
            plan.HalfBuyProjectionAverage = projection / players.Count;

            if (context.IsPistolRound)
                plan.Strategy = BuyStrategy.Pistol;
            else if (plan.FullBuyCapableCount >= plan.RequiredFullBuyPlayers)
                plan.Strategy = BuyStrategy.FullBuy;
            else if (plan.HalfBuyProjectionAverage >=
                     buy.HalfBuyNextRoundThreshold)
                plan.Strategy = BuyStrategy.HalfBuy;
            else if (context.LossStreak >= buy.ForceBuyLossStreak ||
                     context.IsLastRoundOfHalf || context.IsMatchPoint)
                plan.Strategy = BuyStrategy.ForceBuy;
            else
                plan.Strategy = BuyStrategy.Eco;

            // Seed streams: one team stream for delays, one stream per
            // bot (match / round / team / roster slot) for choices, so
            // a team-mate's purse never reshuffles this bot's taste and
            // no stream depends on frame rate or Update counts. The
            // only cross-bot coupling left is the sniper ceiling, taken
            // in roster order on purpose.
            long teamSeed = MatchRandom.DeriveSeed(context.MatchSeed,
                context.RoundNumber, (int)plan.Team);
            MatchRandom delayRng = new MatchRandom(
                MatchRandom.DeriveSeed(teamSeed, 7919, 0));
            int ticksPerSecond = Math.Max(1, context.TicksPerSecond);
            int minTick = Mathf.RoundToInt(buy.MinBuyDelaySeconds *
                                           ticksPerSecond);
            int maxTick = Mathf.RoundToInt(buy.MaxBuyDelaySeconds *
                                           ticksPerSecond);
            if (context.BuyPhaseTicks > 0)
            {
                maxTick = Math.Min(maxTick, context.BuyPhaseTicks);
                minTick = Math.Min(minTick,
                    Math.Max(0, maxTick - players.Count - 1));
            }
            if (maxTick <= minTick) maxTick = minTick + players.Count + 1;
            HashSet<int> usedTicks = context.UsedDelayTicks ?? new HashSet<int>();
            context.UsedDelayTicks = usedTicks;

            int operators = 0;
            for (int i = 0; i < players.Count; i++)
                if (players[i].Primary != null &&
                    players[i].Primary.WeaponId == ItemIds.Operator)
                    operators++;

            Wallet[] wallets = new Wallet[players.Count];
            PlayerBuyOrder[] orders = new PlayerBuyOrder[players.Count];
            for (int i = 0; i < players.Count; i++)
            {
                PlayerState player = players[i];
                wallets[i] = new Wallet(player);
                if (player.IsHuman && !context.OrderForHuman) continue;
                int delay = minTick;
                for (int attempt = 0; attempt < 64; attempt++)
                {
                    delay = delayRng.NextInt(minTick, maxTick);
                    if (!usedTicks.Contains(delay)) break;
                }
                if (usedTicks.Contains(delay))
                    for (int t = minTick; t < maxTick; t++)
                        if (!usedTicks.Contains(t)) { delay = t; break; }
                // If orders outnumber available ticks (degenerate
                // custom buy phase) duplicates are unavoidable; normal
                // phases are distinct across both teams via the shared set.
                usedTicks.Add(delay);

                PlayerBuyOrder order = new PlayerBuyOrder
                {
                    PlayerId = player.PlayerId,
                    DelayTicks = delay,
                    DelaySeconds = delay / (float)ticksPerSecond
                };
                Wallet wallet = wallets[i];
                MatchRandom rng = new MatchRandom(MatchRandom.DeriveSeed(
                    teamSeed, 104729, player.RosterIndex));
                Choose(config, catalog, plan.Strategy, wallet, rng,
                    ref operators, order.ItemIds, lossFloor);
                orders[i] = order;
                plan.Orders.Add(order);
            }
            PlanGifts(config, catalog, context, plan, players, wallets,
                orders, teamSeed);
            return plan;
        }

        /// <summary>
        /// Second pass: a bot with real surplus buys a primary for a
        /// team-mate who cannot field one (GiftPlanner owns the rule;
        /// this pass only feeds it wallets and writes orders). The
        /// execution layer re-checks the reserve against actual
        /// credits so a diverged order cannot overspend. Armour stays
        /// a personal/right-click choice, never a volunteered gift.
        /// </summary>
        private static void PlanGifts(EconomyConfig config,
            BuyCatalog catalog, TeamBuyContext context, TeamBuyPlan plan,
            List<PlayerState> players, Wallet[] wallets,
            PlayerBuyOrder[] orders, long teamSeed)
        {
            // Every strategy except Pistol may gift (b19); the
            // reserve gate decides affordability. See GiftPlanner:
            // surplus = credits - own planned spend - reserve;
            // bot recipients only, worst equipment first; reservation
            // locks stop duplicate promises; seeded 1-8 s gift delay.
            if (!GiftPlanner.StrategyMayGift(plan.Strategy))
                return;
            BotBuyConfig buy = config.BotBuy;
            int ticksPerSecond = Math.Max(1, context.TicksPerSecond);

            // Recipients (b19): alive BOT team-mates whose planned
            // wallet still has no primary AND who cannot buy the
            // cheapest rifle themselves (credits below its price).
            // The human is never a volunteered recipient - the human
            // asks by request, and poor bots ask the human back
            // through AwaitHumanPayer requests.
            int cheapestRifle = catalog.CheapestRiflePrice;
            List<PlayerState> needy = new List<PlayerState>();
            List<int> needyIndex = new List<int>();
            for (int i = 0; i < players.Count; i++)
            {
                if (!players[i].Alive || players[i].IsHuman) continue;
                if (wallets[i].PrimaryId != null) continue;
                if (players[i].Credits >= cheapestRifle) continue;
                needy.Add(players[i]);
                needyIndex.Add(i);
            }
            if (needy.Count == 0) return;
            List<int> ranked = GiftPlanner.RankRecipients(catalog, needy);

            GiftReservationBook book = new GiftReservationBook();
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].IsHuman || orders[i] == null) continue;
                if (wallets[i].PrimaryId == null) continue;
                int surplus = GiftPlanner.Surplus(wallets[i].StartCredits,
                    wallets[i].Spent, buy.GiftReserveCredits);
                book.DeclareSurplus(players[i].PlayerId, surplus);
            }

            for (int r = 0; r < ranked.Count; r++)
            {
                int recipientIndex = needyIndex[ranked[r]];
                PlayerState recipient = players[recipientIndex];
                // Richest surplus payer first, roster order on ties, so
                // the poorest rich bot is not drained for the first ask.
                int bestPayer = -1;
                int bestSurplus = -1;
                string bestItem = null;
                for (int i = 0; i < players.Count; i++)
                {
                    if (i == recipientIndex) continue;
                    if (players[i].IsHuman || orders[i] == null) continue;
                    if (orders[i].GiftRecipientId >= 0) continue;
                    if (wallets[i].PrimaryId == null) continue;
                    int surplus = GiftPlanner.Surplus(
                        wallets[i].StartCredits, wallets[i].Spent,
                        buy.GiftReserveCredits) -
                        book.PromisedBy(players[i].PlayerId);
                    if (surplus <= bestSurplus) continue;
                    MatchRandom rng = new MatchRandom(
                        MatchRandom.DeriveSeed(teamSeed, 208099,
                            players[i].RosterIndex));
                    string item = GiftPlanner.ChooseGiftItem(catalog,
                        surplus, null, rng, buy);
                    if (item == null) continue;
                    bestPayer = i;
                    bestSurplus = surplus;
                    bestItem = item;
                }
                if (bestPayer < 0) continue;
                int price = catalog.PriceOf(bestItem);
                if (!book.TryReserve(players[bestPayer].PlayerId,
                        recipient.PlayerId, price))
                    continue;
                PlayerBuyOrder order = orders[bestPayer];
                order.GiftRecipientId = recipient.PlayerId;
                order.GiftItemId = bestItem;
                MatchRandom delayRng = new MatchRandom(
                    MatchRandom.DeriveSeed(teamSeed, 309121,
                        players[bestPayer].RosterIndex));
                float delay = GiftPlanner.SeededDelaySeconds(delayRng,
                    buy.GiftMinDelaySeconds, buy.GiftMaxDelaySeconds);
                int delayTicks = Mathf.RoundToInt(delay * ticksPerSecond);
                if (context.BuyPhaseTicks > 0)
                    delayTicks = Math.Min(delayTicks,
                        Math.Max(0, context.BuyPhaseTicks - 1));
                order.GiftDelayTicks = delayTicks;
                order.GiftDelaySeconds = delayTicks / (float)ticksPerSecond;
                wallets[bestPayer].Credits -= price;
                wallets[bestPayer].Spent += price;
            }
        }

        /// <summary>Rifle and armour, kept or buyable. A kept primary
        /// with any vest counts; a kept primary bare needs light armour
        /// money; no primary needs the cheapest rifle plus light (3300
        /// with defaults, 3900 being the heavy version of the same).</summary>
        public static bool CanFieldFull(PlayerState player, int riflePrice,
            int lightArmorPrice)
        {
            if (player.Primary != null)
                return (player.Armor != ArmorKind.None &&
                        player.ArmorValue > 0) ||
                       player.Credits >= lightArmorPrice;
            return player.Credits >= riflePrice + lightArmorPrice;
        }

        /// <summary>A player's money and equipment as the planner spends
        /// it on paper, so an order is affordable item by item in the
        /// order it will be executed.</summary>
        private sealed class Wallet
        {
            public int Credits;
            public int StartCredits;
            public int Spent;
            public bool BoughtLightThisPhase;
            public string PrimaryId;
            public string SidearmId;
            public ArmorKind Armor;
            public int ArmorValue;

            public Wallet(PlayerState p)
            {
                Credits = p.Credits;
                StartCredits = p.Credits;
                PrimaryId = p.Primary != null ? p.Primary.WeaponId : null;
                SidearmId = p.Sidearm != null ? p.Sidearm.WeaponId : null;
                Armor = p.Armor;
                ArmorValue = p.ArmorValue;
            }
        }

        private static bool TryAdd(BuyCatalog catalog, Wallet wallet,
            List<string> items, string itemId, int spendLimit = int.MaxValue)
        {
            BuyCatalog.Entry entry = catalog.Find(itemId);
            if (entry == null) return false;
            int price = entry.Price;
            if (entry.IsArmor && entry.Armor == ArmorKind.Heavy &&
                wallet.Armor == ArmorKind.Light &&
                (catalog.LightToHeavyPaysDifferenceOnly || wallet.BoughtLightThisPhase))
                price = Math.Max(0, price -
                    catalog.PriceOf(ItemIds.LightArmor));
            if (wallet.Credits < price || (long)wallet.Spent + price > spendLimit) return false;
            wallet.Credits -= price;
            wallet.Spent += price;
            if (itemId == ItemIds.LightArmor) wallet.BoughtLightThisPhase = true;
            if (entry.IsArmor)
            {
                wallet.Armor = entry.Armor;
                wallet.ArmorValue = entry.ArmorValue;
            }
            else if (entry.Slot == EquipmentSlot.Primary)
                wallet.PrimaryId = itemId;
            else if (entry.Slot == EquipmentSlot.Sidearm)
                wallet.SidearmId = itemId;
            items.Add(itemId);
            return true;
        }

        private static string Rifle(BotBuyConfig buy, MatchRandom rng)
        {
            return rng.Chance(buy.VandalPreferencePercent)
                ? ItemIds.Vandal : ItemIds.Phantom;
        }

        private static void ArmorUp(BuyCatalog catalog, BotBuyConfig buy,
            Wallet wallet, List<string> items, bool preferHeavy, int spendLimit = int.MaxValue)
        {
            if (wallet.Armor == ArmorKind.None)
            {
                if (preferHeavy && TryAdd(catalog, wallet, items,
                        ItemIds.HeavyArmor, spendLimit))
                    return;
                TryAdd(catalog, wallet, items, ItemIds.LightArmor, spendLimit);
            }
            else if (wallet.Armor == ArmorKind.Light && preferHeavy)
            {
                TryAdd(catalog, wallet, items, ItemIds.HeavyArmor, spendLimit);
            }
            else if (wallet.Armor == ArmorKind.Heavy && preferHeavy &&
                     wallet.ArmorValue <= buy.ArmorRepairThreshold &&
                     catalog.AllowDamagedArmorRepurchase)
            {
                TryAdd(catalog, wallet, items, ItemIds.HeavyArmor, spendLimit);
            }
        }

        private static void Choose(EconomyConfig config, BuyCatalog catalog,
            BuyStrategy strategy, Wallet wallet, MatchRandom rng,
            ref int operators, List<string> items, int lossFloor)
        {
            BotBuyConfig buy = config.BotBuy;
            switch (strategy)
            {
                case BuyStrategy.Pistol:
                {
                    int total = buy.PistolGhostWeight + buy.PistolArmorWeight +
                                buy.PistolSheriffWeight;
                    int roll = rng.NextInt(Math.Max(1, total));
                    if (roll < buy.PistolGhostWeight)
                    {
                        if (!TryAdd(catalog, wallet, items, ItemIds.Ghost))
                            TryAdd(catalog, wallet, items, ItemIds.LightArmor);
                    }
                    else if (roll < buy.PistolGhostWeight +
                                    buy.PistolArmorWeight)
                    {
                        TryAdd(catalog, wallet, items, ItemIds.LightArmor);
                    }
                    else if (!TryAdd(catalog, wallet, items, ItemIds.Sheriff))
                    {
                        // Only a custom starting purse gets here.
                        if (!TryAdd(catalog, wallet, items, ItemIds.Ghost))
                            TryAdd(catalog, wallet, items, ItemIds.LightArmor);
                    }
                    break;
                }
                case BuyStrategy.FullBuy:
                {
                    if (wallet.PrimaryId == null)
                    {
                        bool sniper = operators < buy.MaxOperatorsPerTeam &&
                            wallet.Credits >= buy.OperatorMinCredits &&
                            rng.Chance(buy.OperatorChancePercent);
                        if (sniper && TryAdd(catalog, wallet, items,
                                ItemIds.Operator))
                            operators++;
                        else if (!TryAdd(catalog, wallet, items,
                                     Rifle(buy, rng)))
                            PistolAndLight(catalog, wallet, items);
                    }
                    ArmorUp(catalog, buy, wallet, items, true);
                    break;
                }
                case BuyStrategy.HalfBuy:
                {
                    // One budget, same口径 as classification: normally
                    // HalfBuySpendCap; a richer bot may exceed it only
                    // by the amount that still leaves
                    // credits-spend+lossFloor at or above
                    // HalfBuyNextRoundThreshold.
                    int keepFull = wallet.StartCredits + lossFloor -
                                   buy.HalfBuyNextRoundThreshold;
                    int budget = Math.Max(0, Math.Min(wallet.StartCredits,
                        Math.Max(buy.HalfBuySpendCap, keepFull)));
                    if (wallet.PrimaryId != null)
                    {
                        ArmorUp(catalog, buy, wallet, items, false, budget);
                    }
                    else if (budget >= catalog.CheapestRiflePrice &&
                             rng.Chance(buy.HalfBuyRifleChancePercent) &&
                             TryAdd(catalog, wallet, items,
                                 Rifle(buy, rng), budget))
                    {
                        // b19 restored rifle draw: a richer half-buy
                        // bot whose budget (which already protects
                        // next round's full buy) reaches a bare rifle
                        // may take it at the configured chance, then
                        // light armour with what budget remains.
                        if (wallet.Armor == ArmorKind.None)
                            TryAdd(catalog, wallet, items,
                                ItemIds.LightArmor, budget);
                    }
                    else
                    {
                        PistolAndLight(catalog, wallet, items, budget);
                    }
                    break;
                }
                case BuyStrategy.ForceBuy:
                {
                    // The strongest thing the money reaches, armour with
                    // whatever is left. Nothing is saved on purpose.
                    // Rifle money buys a rifle; below that the pistol
                    // fallback (the SMG/budget-sniper draw left with
                    // the six removed primaries).
                    bool boughtPrimary = wallet.PrimaryId != null;
                    if (!boughtPrimary &&
                        wallet.Credits >= catalog.CheapestRiflePrice)
                        boughtPrimary = TryAdd(catalog, wallet, items,
                            Rifle(buy, rng));
                    if (!boughtPrimary &&
                        (wallet.SidearmId == ItemIds.StartingPistol ||
                         wallet.SidearmId == null))
                    {
                        if (!TryAdd(catalog, wallet, items,
                                ItemIds.Sheriff))
                            TryAdd(catalog, wallet, items, ItemIds.Ghost);
                    }
                    ArmorUp(catalog, buy, wallet, items, boughtPrimary);
                    break;
                }
                default: // Eco
                {
                    if (wallet.Armor == ArmorKind.None &&
                        wallet.Credits >= buy.EcoLightArmorCredits)
                        TryAdd(catalog, wallet, items, ItemIds.LightArmor);
                    break;
                }
            }
        }

        private static void PistolAndLight(BuyCatalog catalog, Wallet wallet,
            List<string> items, int spendLimit = int.MaxValue)
        {
            if (wallet.SidearmId == ItemIds.StartingPistol ||
                wallet.SidearmId == null)
                if (!TryAdd(catalog, wallet, items, ItemIds.Sheriff, spendLimit))
                    TryAdd(catalog, wallet, items, ItemIds.Ghost, spendLimit);
            if (wallet.Armor == ArmorKind.None)
                TryAdd(catalog, wallet, items, ItemIds.LightArmor, spendLimit);
        }
    }
}
