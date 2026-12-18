using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using FpsTraining.Stage5;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// b19 repair round: the six patch-v2 primaries are deleted
    /// (anti-resurrection pins below), half/force buys fall back to
    /// pistol+light with a restored half-buy rifle draw, bot-to-bot
    /// gifts work on every non-pistol strategy for poor bot
    /// recipients only, poor Alpha bots ask the human through
    /// AwaitHumanPayer (card click buys, refund reopens), and a
    /// planned gift's price counts against request reservation so
    /// the same credits are never promised twice.
    /// </summary>
    public sealed class PatchV2WeaponsGiftTests
    {
        private static readonly string[] RemovedSix =
        {
            "Stinger", "Spectre", "Ares", "Odin", "Marshal", "Outlaw"
        };

        private readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _made.Count; i++)
                if (_made[i] != null) Object.DestroyImmediate(_made[i]);
            _made.Clear();
        }

        private BuyCatalog Catalog()
        {
            BuyCatalog c = BuyCatalog.CreateDefault();
            _made.Add(c);
            return c;
        }

        private EconomyConfig Economy()
        {
            EconomyConfig e = EconomyConfig.CreateDefault();
            _made.Add(e);
            return e;
        }

        private static PlayerState Player(int id, int credits,
            bool human = false)
        {
            return new PlayerState(id, "P" + id, MatchTeam.Alpha,
                MatchSide.Attack, human, id) { Credits = credits };
        }

        // ---- deleted six: anti-resurrection ---------------------------

        [Test]
        public void RemovedSixDoNotResurrect()
        {
            Assert.AreEqual(0, WeaponIds.PatchV2.Length,
                "match weapon array is back to seven");
            BuyCatalog catalog = Catalog();
            BuyCatalog shipped = AssetDatabase.LoadAssetAtPath<BuyCatalog>(
                "Assets/_Project/Config/BuyCatalog.asset");
            Assert.IsNotNull(shipped);
            for (int i = 0; i < RemovedSix.Length; i++)
            {
                string id = RemovedSix[i];
                Assert.IsNull(catalog.Find(id), id + " in default catalog");
                Assert.IsNull(shipped.Find(id), id + " in shipped catalog");
                Assert.IsNull(AssetDatabase.LoadAssetAtPath<WeaponData>(
                    "Assets/_Project/Config/" + id + ".asset"),
                    id + " asset must stay deleted");
                Assert.AreEqual(-1, BotWeaponMount.IndexOfWeaponId(id),
                    id + " has no third-person model index");
                Assert.IsNotNull(DisplayNames.WeaponKey(id),
                    id + " display name kept for old saves");
            }
            Assert.AreEqual(0, catalog.ShopEntries(BuyCategory.Smg).Count);
            Assert.AreEqual(0,
                catalog.ShopEntries(BuyCategory.Heavy).Count);
            Assert.AreEqual(2900, catalog.CheapestRiflePrice);
            Assert.AreEqual(6, BotWeaponMount.IndexOfWeaponId(
                WeaponIds.StartingPistol),
                "index 6 stays the starting pistol");
            string[] shotguns = { "Bucky", "Judge", "Shorty" };
            for (int i = 0; i < shotguns.Length; i++)
                Assert.IsNull(catalog.Find(shotguns[i]),
                    shotguns[i] + " must not be sold");
        }

        // ---- bot purchasing -------------------------------------------

        private TeamBuyPlan PlanFor(List<PlayerState> players,
            System.Action<TeamBuyContext> tune)
        {
            TeamBuyContext context = new TeamBuyContext
            {
                Players = players, RoundNumber = 3, MatchSeed = 777L,
                BuyPhaseTicks = 30 * 128
            };
            if (tune != null) tune(context);
            return TeamBuyPlanner.Plan(Economy(), Catalog(), context);
        }

        private static List<PlayerState> Bots(int credits)
        {
            List<PlayerState> players = new List<PlayerState>();
            for (int i = 0; i < 5; i++) players.Add(Player(i, credits));
            return players;
        }

        private static int SpendOf(BuyCatalog catalog, PlayerBuyOrder order)
        {
            int spend = 0;
            for (int i = 0; i < order.ItemIds.Count; i++)
                spend += catalog.PriceOf(order.ItemIds[i]);
            return spend;
        }

        [Test]
        public void HalfBuyFallsBackToPistolAndLightWithinBudget()
        {
            BuyCatalog catalog = Catalog();
            for (int seed = 0; seed < 40; seed++)
            {
                TeamBuyPlan half = PlanFor(Bots(3000), c =>
                { c.LossStreak = 1; c.MatchSeed = 9000L + seed * 131L; });
                Assert.AreEqual(BuyStrategy.HalfBuy, half.Strategy);
                for (int i = 0; i < half.Orders.Count; i++)
                {
                    List<string> items = half.Orders[i].ItemIds;
                    Assert.Contains(ItemIds.LightArmor, items,
                        "half buy at 3000 is pistol + light, seed " + seed);
                    for (int j = 0; j < items.Count; j++)
                        Assert.IsTrue(items[j] == ItemIds.Sheriff ||
                                      items[j] == ItemIds.Ghost ||
                                      items[j] == ItemIds.LightArmor,
                            "no primary at this budget: " + items[j]);
                    int spend = SpendOf(catalog, half.Orders[i]);
                    Assert.LessOrEqual(spend, 1500,
                        "half-buy spend cap protects next round");
                    Assert.GreaterOrEqual(3000 - spend + 2400, 3900);
                }
            }
        }

        [Test]
        public void HalfBuyRichBotMayDrawRifle()
        {
            int rifleOrders = 0, richOrders = 0;
            for (int seed = 0; seed < 100; seed++)
            {
                List<PlayerState> players = new List<PlayerState>
                {
                    Player(0, 6000), Player(1, 6000), Player(2, 1500),
                    Player(3, 1500), Player(4, 1500)
                };
                TeamBuyPlan half = PlanFor(players, c =>
                { c.LossStreak = 1; c.MatchSeed = 7000L + seed * 37L; });
                Assert.AreEqual(BuyStrategy.HalfBuy, half.Strategy,
                    "seed " + seed);
                for (int i = 0; i < half.Orders.Count; i++)
                {
                    if (half.Orders[i].PlayerId > 1) continue;
                    richOrders++;
                    List<string> items = half.Orders[i].ItemIds;
                    if (items.Contains(ItemIds.Vandal) ||
                        items.Contains(ItemIds.Phantom))
                        rifleOrders++;
                    int spend = SpendOf(Catalog(), half.Orders[i]);
                    Assert.GreaterOrEqual(6000 - spend + 2400, 3900,
                        "rifle draw never eats next round's full buy");
                }
            }
            Assert.Greater(rifleOrders, 0,
                "the restored HalfBuyRifleChancePercent draw happens");
            Assert.Less(rifleOrders, richOrders,
                "and it is a chance, not a certainty");
        }

        [Test]
        public void ForceBuyFallsBackToPistolAndLight()
        {
            for (int seed = 0; seed < 40; seed++)
            {
                TeamBuyPlan force = PlanFor(Bots(2000), c =>
                { c.LossStreak = 2; c.MatchSeed = 5000L + seed * 97L; });
                Assert.AreEqual(BuyStrategy.ForceBuy, force.Strategy);
                for (int i = 0; i < force.Orders.Count; i++)
                {
                    List<string> items = force.Orders[i].ItemIds;
                    Assert.Contains(ItemIds.LightArmor, items);
                    for (int j = 0; j < items.Count; j++)
                        Assert.IsTrue(items[j] == ItemIds.Sheriff ||
                                      items[j] == ItemIds.Ghost ||
                                      items[j] == ItemIds.LightArmor,
                            "force below rifle money: " + items[j]);
                }
            }
        }

        [Test]
        public void FullBuyNeverFieldsRemovedPrimaries()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                TeamBuyPlan plan = PlanFor(Bots(6000), c =>
                    c.MatchSeed = 31000L + seed * 61L);
                Assert.AreEqual(BuyStrategy.FullBuy, plan.Strategy);
                for (int i = 0; i < plan.Orders.Count; i++)
                    for (int j = 0; j < plan.Orders[i].ItemIds.Count; j++)
                        for (int k = 0; k < RemovedSix.Length; k++)
                            Assert.AreNotEqual(RemovedSix[k],
                                plan.Orders[i].ItemIds[j]);
            }
        }

        // ---- GiftPlanner ----------------------------------------------

        [Test]
        public void GiftSurplusArithmeticAndStrategyGate()
        {
            Assert.AreEqual(1000, Economy().BotBuy.GiftReserveCredits,
                "b19 reserve: 2900 starved bot-to-bot gifts");
            Assert.AreEqual(2200, GiftPlanner.Surplus(9000, 3900, 2900));
            Assert.AreEqual(0, GiftPlanner.Surplus(3000, 2900, 2900));
            Assert.IsTrue(GiftPlanner.StrategyMayGift(BuyStrategy.FullBuy));
            Assert.IsTrue(GiftPlanner.StrategyMayGift(BuyStrategy.HalfBuy));
            Assert.IsTrue(GiftPlanner.StrategyMayGift(BuyStrategy.Eco),
                "b19: every non-pistol strategy may gift");
            Assert.IsTrue(GiftPlanner.StrategyMayGift(
                BuyStrategy.ForceBuy));
            Assert.IsFalse(GiftPlanner.StrategyMayGift(BuyStrategy.Pistol));
        }

        [Test]
        public void GiftItemIsRifleOnlyAndRequestedItemAsAsked()
        {
            BuyCatalog catalog = Catalog();
            BotBuyConfig buy = Economy().BotBuy;
            MatchRandom rng = new MatchRandom(42);
            string rifle = GiftPlanner.ChooseGiftItem(catalog, 2900,
                null, rng, buy);
            Assert.IsTrue(rifle == ItemIds.Vandal ||
                          rifle == ItemIds.Phantom);
            Assert.IsNull(GiftPlanner.ChooseGiftItem(catalog, 2899,
                null, rng, buy),
                "no SMG/heavy/budget-sniper ladder any more");
            Assert.AreEqual(ItemIds.Operator,
                GiftPlanner.ChooseGiftItem(catalog, 4700,
                    ItemIds.Operator, rng, buy),
                "a request is bought as asked");
            Assert.IsNull(GiftPlanner.ChooseGiftItem(catalog, 4699,
                ItemIds.Operator, rng, buy),
                "never silently downgraded");
        }

        [Test]
        public void RecipientRankingHumanFirstThenWorstEquipment()
        {
            BuyCatalog catalog = Catalog();
            LoadoutService loadout = new LoadoutService(catalog);
            PlayerState human = Player(0, 5000, true);
            human.Primary = loadout.CreateWeapon(ItemIds.Vandal);
            PlayerState bareBot = Player(1, 0);
            PlayerState vestedBot = Player(2, 0);
            vestedBot.Armor = ArmorKind.Light;
            vestedBot.ArmorValue = 25;
            List<PlayerState> recipients = new List<PlayerState>
            {
                vestedBot, bareBot, human
            };
            List<int> ranked = GiftPlanner.RankRecipients(catalog,
                recipients);
            Assert.AreEqual(2, ranked[0], "human first even better armed");
            Assert.AreEqual(1, ranked[1], "then worst equipment");
            Assert.AreEqual(0, ranked[2]);
        }

        [Test]
        public void ReservationBookLocksPreventDuplicates()
        {
            GiftReservationBook book = new GiftReservationBook();
            book.DeclareSurplus(1, 3000);
            book.DeclareSurplus(2, 3000);
            Assert.IsTrue(book.TryReserve(1, 9, 2900));
            Assert.IsFalse(book.TryReserve(2, 9, 950),
                "one recipient, one promise");
            Assert.IsFalse(book.TryReserve(1, 8, 950),
                "payer cannot promise past surplus");
            Assert.IsTrue(book.TryReserve(2, 8, 950));
            book.Release(9, 2900);
            Assert.IsTrue(book.TryReserve(1, 7, 2900),
                "released money can be promised again");
            Assert.IsFalse(book.TryReserve(3, 6, 100),
                "undeclared surplus cannot promise");
        }

        [Test]
        public void SeededDelaysAreInWindowAndReproducible()
        {
            for (long seed = 0; seed < 100; seed++)
            {
                float gift = GiftPlanner.SeededDelaySeconds(
                    new MatchRandom(seed), 1f, 8f);
                Assert.That(gift, Is.InRange(1f, 8f));
                Assert.AreEqual(gift, GiftPlanner.SeededDelaySeconds(
                    new MatchRandom(seed), 1f, 8f), 0.0001f,
                    "same seed, same delay");
                float response = GiftPlanner.SeededDelaySeconds(
                    new MatchRandom(seed + 999), 1f, 5f);
                Assert.That(response, Is.InRange(1f, 5f));
            }
        }

        [Test]
        public void DeliveryJudgement()
        {
            Assert.AreEqual(GiftDelivery.EquipDirect,
                GiftPlanner.DecideDelivery(30f, false));
            Assert.AreEqual(GiftDelivery.TossTowardRecipient,
                GiftPlanner.DecideDelivery(6f, true));
            Assert.AreEqual(GiftDelivery.DropAtBuyerFeet,
                GiftPlanner.DecideDelivery(6.01f, true));
            Vector3 toss = GiftPlanner.TossVelocity(Vector3.zero,
                new Vector3(4f, 0f, 0f));
            Assert.Greater(toss.x, 0f);
            Assert.Greater(toss.y, 0f);
        }

        [Test]
        public void PlannedGiftBotToBotOnlyAndPoorRecipientOnly()
        {
            LoadoutService loadout = new LoadoutService(Catalog());
            List<PlayerState> players = Bots(9000);
            players[0] = Player(0, 0, true);
            for (int i = 0; i < 5; i++)
                loadout.GiveStartingEquipment(players[i]);
            players[1].Primary = loadout.CreateWeapon(ItemIds.Vandal);
            players[1].Armor = ArmorKind.Heavy;
            players[1].ArmorValue = 50;
            TeamBuyPlan rich = PlanFor(players, null);
            for (int i = 0; i < rich.Orders.Count; i++)
                Assert.AreEqual(-1, rich.Orders[i].GiftRecipientId,
                    "no gift to rich bots or the human");
            players[4].Credits = 0;
            TeamBuyPlan plan = PlanFor(players, null);
            int gifts = 0;
            for (int i = 0; i < plan.Orders.Count; i++)
                if (plan.Orders[i].GiftRecipientId >= 0)
                {
                    gifts++;
                    Assert.AreEqual(4, plan.Orders[i].GiftRecipientId);
                    Assert.That(plan.Orders[i].GiftDelaySeconds,
                        Is.InRange(1f, 8f), "gift delay window");
                }
            Assert.AreEqual(1, gifts);
        }

        [Test]
        public void PlannedGiftHappensOnForceBuy()
        {
            LoadoutService loadout = new LoadoutService(Catalog());
            List<PlayerState> players = Bots(1500);
            players[0] = Player(0, 1500, true);
            players[1].Credits = 6000;
            players[4].Credits = 0;
            for (int i = 0; i < 5; i++)
                loadout.GiveStartingEquipment(players[i]);
            players[1].Primary = loadout.CreateWeapon(ItemIds.Vandal);
            players[1].Armor = ArmorKind.Heavy;
            players[1].ArmorValue = 50;
            TeamBuyPlan force = PlanFor(players, c => c.LossStreak = 2);
            Assert.AreEqual(BuyStrategy.ForceBuy, force.Strategy);
            int gifts = 0;
            for (int i = 0; i < force.Orders.Count; i++)
                if (force.Orders[i].GiftRecipientId >= 0)
                {
                    gifts++;
                    Assert.AreEqual(1, force.Orders[i].PlayerId,
                        "the surplus keeper pays");
                    Assert.AreEqual(4, force.Orders[i].GiftRecipientId,
                        "poorest bot receives, never the human");
                }
            Assert.AreEqual(1, gifts,
                "b19: force rounds gift when surplus is real");
        }

        // ---- requests through the match --------------------------------

        private MatchStateMachine NewMatch(long seed)
        {
            MatchConfig config = ScriptableObject
                .CreateInstance<MatchConfig>();
            _made.Add(config);
            MatchSettings settings = new MatchSettings
            {
                AutoBotPurchases = true, Seed = seed
            };
            MatchStateMachine match = new MatchStateMachine(config,
                Economy(), Catalog(), settings);
            match.StartMatch();
            return match;
        }

        [Test]
        public void PlayerRequestIsReservedAndFulfilledByBot()
        {
            MatchStateMachine match = NewMatch(424242L);
            PlayerState human = match.PlayerById(0);
            Assert.IsTrue(human.IsHuman);
            PlayerState rich = null;
            for (int i = 0; i < match.Players.Count; i++)
                if (!match.Players[i].IsHuman &&
                    match.Players[i].Team == human.Team)
                {
                    rich = match.Players[i];
                    break;
                }
            Assert.IsNotNull(rich);
            rich.Credits = 9000;
            WeaponRequest request = match.RequestWeapon(0,
                ItemIds.Vandal);
            Assert.IsNotNull(request);
            Assert.AreEqual(2900, request.Price);
            Assert.AreEqual(WeaponRequestState.Reserved, request.State);
            Assert.AreEqual(rich.PlayerId, request.ReservedByPayerId);
            List<RequestMarker> markers = match.RequestMarkersFor(
                human.Team);
            Assert.AreEqual(1, markers.Count);
            Assert.AreEqual(ItemIds.Vandal, markers[0].ItemId);
            Assert.IsTrue(markers[0].Reserved);
            Assert.IsFalse(markers[0].AwaitsHumanPayer);
            int payerBefore = rich.Credits;
            match.Tick(6 * match.TicksPerSecond);
            Assert.AreEqual(WeaponRequestState.Fulfilled, request.State);
            Assert.IsNotNull(human.Primary);
            Assert.AreEqual(ItemIds.Vandal, human.Primary.WeaponId);
            Assert.Less(rich.Credits, payerBefore,
                "the payer paid, not the requester");
        }

        [Test]
        public void RequestWithoutSurplusStaysPendingAndExpires()
        {
            MatchStateMachine match = NewMatch(123L);
            WeaponRequest request = match.RequestWeapon(0,
                ItemIds.Operator);
            Assert.IsNotNull(request);
            Assert.AreEqual(WeaponRequestState.Pending, request.State);
            match.Tick(2 * match.TicksPerSecond);
            Assert.AreEqual(WeaponRequestState.Pending, request.State);
            Assert.IsTrue(match.EndPhaseNow());
            Assert.AreEqual(WeaponRequestState.Expired, request.State,
                "buy phase end expires the request");
        }

        [Test]
        public void PoorBotAsksHumanCardClickBuysRefundReopens()
        {
            MatchStateMachine match = NewMatch(987654L);
            Assert.IsTrue(match.EndPhaseNow());
            Assert.IsTrue(match.ForceRoundWin(MatchTeam.Bravo));
            Assert.AreEqual(MatchPhase.RoundEnd, match.Phase);
            match.PlayerById(0).Credits = 9000;
            Assert.IsTrue(match.EndPhaseNow());
            Assert.AreEqual(2, match.RoundNumber);
            Assert.IsFalse(match.IsPistolRound);

            WeaponRequest ask = null;
            for (int i = 0; i < match.WeaponRequests.Count; i++)
                if (match.WeaponRequests[i].State ==
                    WeaponRequestState.AwaitHumanPayer)
                    ask = match.WeaponRequests[i];
            Assert.IsNotNull(ask,
                "a poor gunless Alpha bot asks the human");
            PlayerState bot = match.PlayerById(ask.RequesterId);
            Assert.IsFalse(bot.IsHuman);
            Assert.AreEqual(MatchTeam.Alpha, bot.Team);
            Assert.IsNull(bot.Primary);
            Assert.Less(bot.Credits, 2900);
            Assert.IsTrue(ask.ItemId == ItemIds.Vandal ||
                          ask.ItemId == ItemIds.Phantom);
            List<RequestMarker> markers = match.RequestMarkersFor(
                MatchTeam.Alpha);
            bool markerSeen = false;
            for (int i = 0; i < markers.Count; i++)
                if (markers[i].PlayerId == ask.RequesterId)
                {
                    markerSeen = true;
                    Assert.IsTrue(markers[i].AwaitsHumanPayer);
                    Assert.AreEqual("buy.request_click_help",
                        markers[i].LabelKey);
                }
            Assert.IsTrue(markerSeen);

            match.Tick(6 * match.TicksPerSecond);
            Assert.AreEqual(WeaponRequestState.AwaitHumanPayer,
                ask.State, "only the human's card click answers");
            Assert.IsNull(bot.Primary);

            int humanBefore = match.PlayerById(0).Credits;
            int delivered = 0;
            match.GiftDelivered += delegate(int payer, int recipient,
                string item)
            {
                if (payer == 0 && recipient == ask.RequesterId)
                    delivered++;
            };
            LoadoutTransaction tx = match.TryBuyFor(0, ask.RequesterId,
                ask.ItemId, true);
            Assert.IsTrue(tx.Success, "card click buys");
            Assert.AreEqual(WeaponRequestState.Fulfilled, ask.State);
            Assert.AreEqual(0, ask.FulfilledByPayerId);
            Assert.IsNotNull(bot.Primary);
            Assert.AreEqual(ask.ItemId, bot.Primary.WeaponId);
            Assert.AreEqual(humanBefore - 2900,
                match.PlayerById(0).Credits,
                "the human's credits paid");
            Assert.AreEqual(1, delivered, "GiftDelivered fired");

            LoadoutTransaction refund = match.TryRefundFor(0,
                ask.RequesterId, ask.ItemId);
            Assert.IsTrue(refund.Success, "second click refunds");
            Assert.AreEqual(humanBefore, match.PlayerById(0).Credits);
            Assert.IsNull(bot.Primary);
            Assert.AreEqual(WeaponRequestState.AwaitHumanPayer,
                ask.State, "refund reopens the bot's request");
        }

        [Test]
        public void PlannedGiftPriceBlocksDoubleCommitment()
        {
            MatchStateMachine match = NewMatch(13579L);
            Assert.IsTrue(match.EndPhaseNow());
            Assert.IsTrue(match.ForceRoundWin(MatchTeam.Bravo));
            Assert.AreEqual(MatchPhase.RoundEnd, match.Phase);
            match.PlayerById(0).Credits = 0;
            PlayerState payer = match.PlayerById(1);
            payer.Credits = 5100;
            payer.Primary = match.Loadout.CreateWeapon(
                ItemIds.Vandal);
            payer.Armor = ArmorKind.Heavy;
            payer.ArmorValue = 50;
            match.PlayerById(2).Credits = 0;
            for (int id = 3; id <= 4; id++)
            {
                PlayerState keeper = match.PlayerById(id);
                keeper.Credits = 0;
                keeper.Primary = match.Loadout.CreateWeapon(
                    ItemIds.Vandal);
                keeper.Armor = ArmorKind.Heavy;
                keeper.ArmorValue = 50;
            }
            Assert.IsTrue(match.EndPhaseNow());
            Assert.AreEqual(2, match.RoundNumber);
            bool giftPlanned = false;
            for (int i = 0; i < match.LastBuyPlans.Count; i++)
                for (int j = 0; j < match.LastBuyPlans[i].Orders.Count; j++)
                {
                    PlayerBuyOrder order =
                        match.LastBuyPlans[i].Orders[j];
                    if (order.PlayerId == 1 &&
                        order.GiftRecipientId == 2)
                        giftPlanned = true;
                }
            Assert.IsTrue(giftPlanned,
                "setup: payer 1 plans a gift to recipient 2");
            WeaponRequest request = match.RequestWeapon(0,
                ItemIds.Operator);
            Assert.IsNotNull(request);
            Assert.AreEqual(WeaponRequestState.Pending, request.State,
                "planned gift price counts: no double commitment");
            Assert.AreNotEqual(1, request.ReservedByPayerId);
        }
    }
}
