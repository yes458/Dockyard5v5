using System;
using System.Collections.Generic;
using System.IO;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Stage 2 match logic, the part EditMode can honestly judge: the
    /// integer-tick state machine, adjudication, the money table,
    /// purchases and refunds, bot buy planning, statistics and the JSON
    /// on disk. Expected values are hand-written from the specification
    /// and the 2026-12-16 rules check, never recomputed with the code
    /// under test. Nothing here proves a scene, a bot body, a menu click
    /// or a frame rate; those belong to PlayMode and the real window.
    /// </summary>
    public sealed class MatchStage2Tests
    {
        private readonly List<UnityEngine.Object> _made =
            new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _made.Count; i++)
                if (_made[i] != null) UnityEngine.Object.DestroyImmediate(_made[i]);
            _made.Clear();
        }

        private MatchConfig Config()
        {
            MatchConfig c = ScriptableObject.CreateInstance<MatchConfig>();
            _made.Add(c);
            return c;
        }

        private EconomyConfig Economy()
        {
            EconomyConfig e = EconomyConfig.CreateDefault();
            _made.Add(e);
            return e;
        }

        private BuyCatalog Catalog()
        {
            BuyCatalog c = BuyCatalog.CreateDefault();
            _made.Add(c);
            return c;
        }

        private MatchStateMachine NewMatch(Action<MatchSettings> tune)
        {
            MatchSettings settings = new MatchSettings
            {
                AutoBotPurchases = false, Seed = 424242L
            };
            if (tune != null) tune(settings);
            MatchStateMachine match = new MatchStateMachine(Config(),
                Economy(), Catalog(), settings);
            match.StartMatch();
            return match;
        }

        private MatchStateMachine NewMatch() { return NewMatch(null); }

        private static void GoLive(MatchStateMachine match)
        {
            Assert.AreEqual(MatchPhase.BuyPhase, match.Phase);
            Assert.IsTrue(match.EndPhaseNow());
            Assert.AreEqual(MatchPhase.RoundLive, match.Phase);
        }

        /// <summary>Force a round and walk through whatever pause
        /// follows, ending in the next buy phase or match end.</summary>
        private static void WinRound(MatchStateMachine match, MatchTeam team)
        {
            Assert.IsTrue(match.ForceRoundWin(team),
                "force in " + match.Phase + " round " + match.RoundNumber);
            if (match.Phase == MatchPhase.RoundEnd) match.EndPhaseNow();
            if (match.Phase == MatchPhase.Halftime) match.EndPhaseNow();
        }

        private static PlayerState Human(MatchStateMachine match)
        {
            return match.PlayerById(0);
        }

        private static void KillAll(MatchStateMachine match, MatchSide side)
        {
            for (int i = 0; i < match.Players.Count; i++)
                if (match.Players[i].Side == side && match.Players[i].Alive)
                    match.ReportDeath(match.Players[i].PlayerId, -1, "",
                        Vector3.zero);
        }

        [Test]
        public void PollutedBatchSettingsCannotStartAHumanMatch()
        {
            // Exact 2026-12-16 failure: a fairness/batch run persisted
            // BotOnlyMatch=true, setup loaded it, slot 0 became a bot
            // and the player motor stayed in the empty range.
            MatchSettings polluted = MatchSettings.FromJson(
                new MatchSettings { BotOnlyMatch = true, Seed = 777L,
                    Format = MatchFormat.Short }.ToJson());
            Assert.IsTrue(polluted.BotOnlyMatch);
            MatchSettings human = polluted.AsHumanMatch();
            Assert.IsFalse(human.BotOnlyMatch);
            List<PlayerState> roster = MatchRoster.Create(human, "You");
            Assert.AreEqual(10, roster.Count);
            Assert.IsTrue(roster[0].IsHuman);
            int humans = 0, allyBots = 0, enemyBots = 0;
            for (int i = 0; i < roster.Count; i++)
                if (roster[i].IsHuman) humans++;
                else if (roster[i].Team == MatchTeam.Alpha) allyBots++;
                else enemyBots++;
            Assert.AreEqual(1, humans);
            Assert.AreEqual(4, allyBots);
            Assert.AreEqual(5, enemyBots);
        }

        // ---- configuration ---------------------------------------------

        [Test]
        public void CatalogIsTheCheckedTable()
        {
            BuyCatalog catalog = Catalog();
            Assert.IsEmpty(catalog.Problems());
            Assert.AreEqual(500, catalog.PriceOf(ItemIds.Ghost));
            Assert.AreEqual(800, catalog.PriceOf(ItemIds.Sheriff));
            Assert.AreEqual(2900, catalog.PriceOf(ItemIds.Vandal));
            Assert.AreEqual(2900, catalog.PriceOf(ItemIds.Phantom));
            Assert.AreEqual(4700, catalog.PriceOf(ItemIds.Operator));
            Assert.AreEqual(400, catalog.PriceOf(ItemIds.LightArmor));
            Assert.AreEqual(1000, catalog.PriceOf(ItemIds.HeavyArmor));
            Assert.IsFalse(catalog.Find(ItemIds.StartingPistol).InShop);
            string[] ids =
            {
                ItemIds.StartingPistol, ItemIds.Ghost, ItemIds.Sheriff,
                ItemIds.Vandal, ItemIds.Phantom, ItemIds.Operator
            };
            int[] magazines = { 12, 13, 6, 25, 30, 5 };
            int[] reserves = { 36, 39, 24, 50, 60, 10 };
            for (int i = 0; i < ids.Length; i++)
            {
                Assert.AreEqual(magazines[i],
                    catalog.Find(ids[i]).MagazineSize, ids[i]);
                Assert.AreEqual(reserves[i],
                    catalog.Find(ids[i]).ReserveAmmo, ids[i]);
            }
            Assert.AreEqual(25, catalog.ArmorPoints(ArmorKind.Light));
            Assert.AreEqual(50, catalog.ArmorPoints(ArmorKind.Heavy));
            Assert.IsFalse(catalog.LightToHeavyPaysDifferenceOnly,
                "no source supports a cross-round upgrade discount");
        }

        [Test]
        public void ConfigDefaultsAndLegacyMigration()
        {
            MatchConfig config = Config();
            EconomyConfig economy = Economy();
            BuyCatalog catalog = Catalog();
            Assert.IsEmpty(config.Problems());
            Assert.IsEmpty(economy.Problems());
            Assert.AreEqual(128, config.TicksPerSecond);
            Assert.AreEqual(45f, config.FirstRoundBuyPhaseSeconds);
            Assert.AreEqual(45f, config.OvertimeFirstBuyPhaseSeconds);
            Assert.AreEqual(30f, config.OvertimeLaterBuyPhaseSeconds);
            Assert.IsFalse(config.OvertimeKeepsEquipment);
            Assert.IsTrue(config.OvertimeFirstRoundSwapSides);
            Assert.IsFalse(economy.TimeoutAttackersAliveFullLoss,
                "official patch: unplanted survivors get the flat 1000");

            config.StartingCredits = 900;
            config.VandalPrice = 2700;
            config.LossStreakRewards = new[] { 1800, 2300, 2800 };
            MatchConfigMigration.CopyLegacyEconomy(config, economy);
            MatchConfigMigration.CopyLegacyPrices(config, catalog);
            Assert.AreEqual(900, economy.StartingCredits);
            Assert.AreEqual(2300, economy.LossRewardForStreak(2));
            Assert.AreEqual(2700, catalog.PriceOf(ItemIds.Vandal));
            Assert.AreEqual(9000, economy.MaxCredits,
                "fields with no stage 1 ancestor keep stage 2 defaults");
        }

        [Test]
        public void EffectiveFormatsValidateOnTheirOwnNumbers()
        {
            MatchConfig config = Config();
            EconomyConfig economy = Economy();
            MatchSettings shortSettings = MatchSettings.ShortPreset();
            EffectiveMatchFormat f = shortSettings.Resolve(config, economy);
            Assert.AreEqual(7, f.RoundsToWin);
            Assert.AreEqual(6, f.RoundsPerHalf);
            Assert.IsEmpty(f.Problems());
            MatchSettings custom = new MatchSettings
            {
                Format = MatchFormat.Custom, CustomRoundsToWin = 4,
                CustomRoundsPerHalf = 6
            };
            Assert.IsEmpty(custom.Resolve(config, economy).Problems(),
                "winning inside the first half is a legal custom format");
        }

        // ---- state machine timing ---------------------------------------

        [Test]
        public void PhaseClocksAreWholeTicks()
        {
            MatchStateMachine match = NewMatch();
            Assert.AreEqual(MatchPhase.BuyPhase, match.Phase);
            Assert.AreEqual(45 * 128, match.ClockTicksRemaining,
                "first round of the half buys for 45");
            Assert.IsTrue(match.IsPistolRound);
            GoLive(match);
            Assert.AreEqual(100 * 128, match.ClockTicksRemaining);
            match.Tick(128);
            Assert.AreEqual(99 * 128, match.ClockTicksRemaining);

            Assert.IsTrue(match.DebugPlant(0, -1));
            int frozen = match.RoundClockTicksRemaining;
            Assert.AreEqual(45 * 128, match.ClockTicksRemaining,
                "the detonation clock replaces the round clock");
            match.Tick(128);
            Assert.AreEqual(frozen, match.RoundClockTicksRemaining,
                "the round clock stopped on the plant");
            Assert.AreEqual(44 * 128, match.ClockTicksRemaining);

            Assert.IsTrue(match.DebugDefuse(-1));
            match.Tick();
            Assert.AreEqual(MatchPhase.RoundEnd, match.Phase);
            Assert.AreEqual(5 * 128, match.ClockTicksRemaining);
            match.Tick(5 * 128);
            Assert.AreEqual(MatchPhase.BuyPhase, match.Phase);
            Assert.AreEqual(30 * 128, match.ClockTicksRemaining,
                "an ordinary round buys for 30");
            Assert.AreEqual(2, match.RoundNumber);
        }

        [Test]
        public void DamageIsRefusedOutsideTheLiveRound()
        {
            MatchStateMachine match = NewMatch();
            Assert.IsFalse(match.ApplyDamage(0, 100, 50, 0,
                ItemIds.Ghost, false, Vector3.zero).Applied, "buy phase");
            GoLive(match);
            Assert.IsTrue(match.ApplyDamage(0, 100, 50, 0,
                ItemIds.Ghost, false, Vector3.zero).Applied);
            Assert.IsFalse(match.ApplyDamage(0, 1, 50, 0,
                ItemIds.Ghost, false, Vector3.zero).Applied,
                "friendly fire off");
            match.ForceRoundWin(MatchTeam.Alpha);
            Assert.IsFalse(match.ApplyDamage(0, 100, 50, 0,
                ItemIds.Ghost, false, Vector3.zero).Applied, "round end");
        }

        // ---- adjudication ------------------------------------------------

        [Test]
        public void EliminationTimeoutAndPlantedAttackersDead()
        {
            MatchStateMachine a = NewMatch();
            GoLive(a);
            KillAll(a, MatchSide.Defense);
            a.Tick();
            Assert.AreEqual(1, a.Score(MatchTeam.Alpha));
            Assert.AreEqual(MatchRoundEndReason.DefendersEliminated,
                a.LastRound.Reason);

            MatchStateMachine b = NewMatch();
            GoLive(b);
            KillAll(b, MatchSide.Attack);
            b.Tick();
            Assert.AreEqual(MatchRoundEndReason.AttackersEliminated,
                b.LastRound.Reason);

            MatchStateMachine c = NewMatch(s => s.RoundSecondsOverride = 1f);
            GoLive(c);
            c.Tick(128);
            Assert.AreEqual(MatchRoundEndReason.TimeExpired,
                c.LastRound.Reason);
            Assert.AreEqual(1, c.Score(MatchTeam.Bravo));

            MatchStateMachine d = NewMatch();
            GoLive(d);
            Assert.IsTrue(d.DebugPlant(1, -1));
            KillAll(d, MatchSide.Attack);
            d.Tick(10);
            Assert.AreEqual(MatchPhase.RoundLive, d.Phase,
                "planted and attackers dead plays on");
            Assert.IsTrue(d.DebugDetonate());
            d.Tick();
            Assert.AreEqual(MatchRoundEndReason.Detonation,
                d.LastRound.Reason);
            Assert.AreEqual(1, d.Score(MatchTeam.Alpha));
        }

        [Test]
        public void SameTickBatchResolvesOnceByTheTable()
        {
            // Detonation and defuse both true in one submitted batch:
            // the table says detonation, and exactly one record lands.
            MatchStateMachine match = NewMatch();
            GoLive(match);
            match.DebugPlant(0, -1);
            match.DebugDetonate();
            Assert.IsFalse(match.DebugDefuse(-1),
                "the stub refuses a defuse after detonation");
            KillAll(match, MatchSide.Defense);
            match.Tick();
            Assert.AreEqual(MatchRoundEndReason.Detonation,
                match.LastRound.Reason);
            Assert.AreEqual(1, match.History.Count);
            match.Tick(10);
            Assert.IsFalse(match.ForceRoundWin(MatchTeam.Bravo));
            Assert.AreEqual(1, match.History.Count, "settled exactly once");
            Assert.AreEqual(1, match.Score(MatchTeam.Alpha));

            // A defuse submitted before the detonation boundary wins.
            MatchStateMachine boundary = NewMatch();
            GoLive(boundary);
            boundary.DebugPlant(0, -1);
            boundary.Tick(45 * 128 - 1);
            Assert.AreEqual(MatchPhase.RoundLive, boundary.Phase);
            Assert.IsTrue(boundary.DebugDefuse(-1));
            boundary.Tick();
            Assert.AreEqual(MatchRoundEndReason.Defused,
                boundary.LastRound.Reason);

            // A plant on the last tick stops the clock instead of timing out.
            MatchStateMachine last = NewMatch(s => s.RoundSecondsOverride = 1f);
            GoLive(last);
            last.Tick(127);
            Assert.IsTrue(last.DebugPlant(0, -1));
            last.Tick(10);
            Assert.AreEqual(MatchPhase.RoundLive, last.Phase);
        }

        // ---- economy ------------------------------------------------------

        private static RoundIncomeContext Income(bool won, bool alive,
            bool attacker, int streak)
        {
            return new RoundIncomeContext
            {
                Won = won, AliveAtEnd = alive, IsAttacker = attacker,
                LossStreakBefore = streak, KillRewardEnabled = true
            };
        }

        [Test]
        public void MoneyTableByHand()
        {
            EconomyConfig e = Economy();
            PlayerState p = new PlayerState(0, "p", MatchTeam.Alpha,
                MatchSide.Attack, true, 0) { Credits = 1000 };

            IncomeBreakdown win = EconomyLogic.Calculate(e, p,
                Income(true, true, true, 2));
            Assert.AreEqual(3000, win.Base);
            Assert.AreEqual(0, win.LossStreakAfter, "a win clears the streak");

            Assert.AreEqual(1900, EconomyLogic.Calculate(e, p,
                Income(false, false, true, 0)).Base);
            Assert.AreEqual(2400, EconomyLogic.Calculate(e, p,
                Income(false, false, true, 1)).Base);
            Assert.AreEqual(2900, EconomyLogic.Calculate(e, p,
                Income(false, false, true, 2)).Base);
            Assert.AreEqual(2900, EconomyLogic.Calculate(e, p,
                Income(false, false, true, 7)).Base, "3+ holds");

            // Official case: attacker alive, unplanted, on the clock.
            RoundIncomeContext timeout = Income(false, true, true, 2);
            timeout.IsTimeout = true;
            timeout.KillsThisRound = 2;
            IncomeBreakdown survivor = EconomyLogic.Calculate(e, p, timeout);
            Assert.AreEqual(1000, survivor.Base);
            Assert.AreEqual(IncomeBaseKind.LossAlive, survivor.BaseKind);
            Assert.AreEqual(400, survivor.KillCredits);
            Assert.AreEqual(3, survivor.LossStreakAfter,
                "the streak grows even for a survivor");

            // Defender alive at detonation: the other documented 1000.
            RoundIncomeContext boom = Income(false, true, false, 0);
            boom.IsDetonation = true;
            boom.TeamPlanted = true;
            Assert.AreEqual(1000, EconomyLogic.Calculate(e, p, boom).Base);

            // Planted, defused, alive: normal streak plus the plant 300.
            RoundIncomeContext defused = Income(false, true, true, 1);
            defused.TeamPlanted = true;
            IncomeBreakdown planted = EconomyLogic.Calculate(e, p, defused);
            Assert.AreEqual(2400, planted.Base);
            Assert.AreEqual(300, planted.PlantCredits);

            RoundIncomeContext defuseWin = Income(true, true, false, 0);
            defuseWin.DefusedByPlayer = true;
            defuseWin.TeamPlanted = true;
            IncomeBreakdown dw = EconomyLogic.Calculate(e, p, defuseWin);
            Assert.AreEqual(0, dw.DefuseCredits, "a defuse pays the win only");
            Assert.AreEqual(0, dw.PlantCredits, "defenders get no plant money");

            p.Credits = 8500;
            RoundIncomeContext rich = Income(true, true, true, 0);
            rich.KillsThisRound = 3;
            rich.TeamPlanted = true;
            IncomeBreakdown capped = EconomyLogic.Calculate(e, p, rich);
            Assert.AreEqual(3900, capped.Gross);
            Assert.AreEqual(500, capped.Credited);
            Assert.AreEqual(3400, capped.TruncatedByCap);
            Assert.AreEqual(9000, capped.CreditsAfter);

            RoundIncomeContext ot = Income(false, false, true, 2);
            ot.IsOvertime = true;
            ot.KillsThisRound = 4;
            Assert.AreEqual(0, EconomyLogic.Calculate(e, p, ot).Gross,
                "overtime sets credits, it pays no income");
        }

        [Test]
        public void MinNextFormulaAndTrueFloor()
        {
            EconomyConfig e = Economy();
            MinNextCredits normal = EconomyLogic.MinimumNext(e, 1000, 1,
                NextRoundSituation.Normal, 800, true);
            Assert.AreEqual(3400, normal.Amount, "1000 + streak-2 2400");
            Assert.AreEqual(2000, normal.AbsoluteFloor,
                "alive in a survivor case only pays 1000");
            Assert.AreEqual(9000, EconomyLogic.MinimumNext(e, 8000, 2,
                NextRoundSituation.Normal, 800, false).Amount);
            Assert.AreEqual(800, EconomyLogic.MinimumNext(e, 7000, 2,
                NextRoundSituation.HalfStart, 800, true).Amount);
            Assert.AreEqual(5000, EconomyLogic.MinimumNext(e, 100, 0,
                NextRoundSituation.Overtime, 800, true).Amount);
            MinNextCredits mayEnd = EconomyLogic.MinimumNext(e, 1000, 0,
                NextRoundSituation.MatchMayEnd, 800, true);
            Assert.AreEqual(2900, mayEnd.Amount);
            Assert.IsTrue(mayEnd.IsFormulaOnly);
        }

        [Test]
        public void IncomeLandsAtTheNextBuyPhase()
        {
            MatchStateMachine match = NewMatch();
            GoLive(match);
            match.ApplyDamage(0, 100, 100, 0, ItemIds.Ghost, false,
                Vector3.zero);
            match.ForceRoundWin(MatchTeam.Alpha);
            Assert.AreEqual(800, Human(match).Credits,
                "computed at round end, not yet paid");
            match.EndPhaseNow();
            Assert.AreEqual(800 + 3000 + 200, Human(match).Credits);
            Assert.AreEqual(4000, Human(match).RoundStartCredits);
            Assert.IsTrue(match.History[0].Players[0].Income.Applied);
        }

        // ---- purchases and refunds ----------------------------------------

        [Test]
        public void BuyStatesAndRefundRestoresTheSameInstance()
        {
            MatchStateMachine match = NewMatch();
            PlayerState human = Human(match);
            long startingId = human.Sidearm.InstanceId;
            Assert.AreEqual(BuyStatus.Purchasable,
                match.OfferFor(0, ItemIds.Ghost).Status);
            Assert.AreEqual(BuyStatus.InsufficientCredits,
                match.OfferFor(0, ItemIds.Vandal).Status);
            Assert.AreEqual(BuyStatus.NotInShop,
                match.OfferFor(0, ItemIds.StartingPistol).Status);
            Assert.IsFalse(match.TryBuy(0, ItemIds.Ghost, false).Success,
                "outside the buy zone");

            LoadoutTransaction bought = match.TryBuy(0, ItemIds.Ghost, true);
            Assert.IsTrue(bought.Success);
            Assert.AreEqual(300, human.Credits);
            Assert.AreNotEqual(0, bought.CreatedDropId,
                "the starting pistol fell at the buyer's feet");
            Assert.AreEqual(BuyStatus.Refundable,
                match.OfferFor(0, ItemIds.Ghost).Status);

            Assert.IsTrue(match.TryRefund(0, ItemIds.Ghost).Success);
            Assert.AreEqual(800, human.Credits);
            Assert.AreEqual(startingId, human.Sidearm.InstanceId,
                "the same instance came back, not a copy");
            Assert.AreEqual(0, match.Loadout.ActiveDrops().Count);
            Assert.IsFalse(match.TryRefund(0, ItemIds.Ghost).Success,
                "a transaction refunds at most once");

            GoLive(match);
            Assert.IsFalse(match.TryBuy(0, ItemIds.Ghost, true).Success,
                "no buying in a live round");
        }

        [Test]
        public void RefundAfterPickupNeverCopies()
        {
            MatchStateMachine match = NewMatch();
            PlayerState human = Human(match);
            human.Credits = 6000;
            match.TryBuy(0, ItemIds.Vandal, true);
            long vandalId = human.Primary.InstanceId;
            LoadoutTransaction swap = match.TryBuy(0, ItemIds.Phantom, true);
            Assert.IsTrue(swap.Success);
            // A team-mate takes the dropped Vandal.
            Assert.IsTrue(match.TryPickup(1, swap.CreatedDropId).Success);
            Assert.AreEqual(vandalId, match.PlayerById(1).Primary.InstanceId);
            Assert.IsFalse(match.TryPickup(2, swap.CreatedDropId).Success,
                "the same drop cannot be taken twice");

            Assert.IsTrue(match.TryRefund(0, ItemIds.Phantom).Success);
            Assert.IsNull(human.Primary,
                "the taken Vandal is not resurrected");
            Assert.AreEqual(vandalId, match.PlayerById(1).Primary.InstanceId);

            // Sidearm version: a fresh starting pistol, a new instance.
            long startingId = human.Sidearm.InstanceId;
            LoadoutTransaction ghost = match.TryBuy(0, ItemIds.Ghost, true);
            match.TryPickup(1, ghost.CreatedDropId);
            Assert.IsTrue(match.TryRefund(0, ItemIds.Ghost).Success);
            Assert.AreEqual(ItemIds.StartingPistol, human.Sidearm.WeaponId);
            Assert.AreNotEqual(startingId, human.Sidearm.InstanceId);
        }

        [Test]
        public void DroppedOrOldPurchasesDoNotRefund()
        {
            MatchStateMachine match = NewMatch();
            PlayerState human = Human(match);
            human.Credits = 6000;
            match.TryBuy(0, ItemIds.Vandal, true);
            match.Loadout.DropEquipped(human, EquipmentSlot.Primary,
                match.RoundNumber, Vector3.zero);
            Assert.AreEqual(TransactionResult.NotEquippedAnymore,
                match.TryRefund(0, ItemIds.Vandal).Result,
                "given away is given away");

            MatchStateMachine later = NewMatch();
            Human(later).Credits = 6000;
            later.TryBuy(0, ItemIds.Vandal, true);
            WinRound(later, MatchTeam.Alpha);
            Assert.AreEqual(TransactionResult.NothingToRefund,
                later.TryRefund(0, ItemIds.Vandal).Result,
                "a carried gun is not refundable");
        }

        [Test]
        public void ArmourRules()
        {
            int health, armour;
            LoadoutService.SplitDamage(100, 50, 66, out health, out armour);
            Assert.AreEqual(50, armour, "the vest absorbs only what it has");
            Assert.AreEqual(50, health);
            LoadoutService.SplitDamage(40, 50, 66, out health, out armour);
            Assert.AreEqual(26, armour, "66 percent rounded half up");
            Assert.AreEqual(14, health);

            // Carried light pays full heavy.
            MatchStateMachine carried = NewMatch();
            PlayerState h = Human(carried);
            h.Credits = 5000;
            h.Armor = ArmorKind.Light;
            h.ArmorValue = 20;
            Assert.AreEqual(1000,
                carried.OfferFor(0, ItemIds.HeavyArmor).Price);

            // Light bought this phase nets out, refunds unwind in order.
            MatchStateMachine same = NewMatch();
            PlayerState s = Human(same);
            s.Credits = 5000;
            same.TryBuy(0, ItemIds.LightArmor, true);
            Assert.AreEqual(600, same.OfferFor(0, ItemIds.HeavyArmor).Price);
            same.TryBuy(0, ItemIds.HeavyArmor, true);
            Assert.AreEqual(4000, s.Credits, "one heavy vest, net");
            same.TryRefund(0, ItemIds.HeavyArmor);
            Assert.AreEqual(ArmorKind.Light, s.Armor);
            same.TryRefund(0, ItemIds.LightArmor);
            Assert.AreEqual(5000, s.Credits);
            Assert.AreEqual(ArmorKind.None, s.Armor);

            // Damaged same vest at full price; battered snapshot on refund;
            // heavy blocks light; a full vest is simply equipped.
            MatchStateMachine hurt = NewMatch();
            PlayerState v = Human(hurt);
            v.Credits = 5000;
            v.Armor = ArmorKind.Heavy;
            v.ArmorValue = 7;
            Assert.AreEqual(BuyStatus.Blocked,
                hurt.OfferFor(0, ItemIds.LightArmor).Status);
            Assert.AreEqual(1000, hurt.OfferFor(0, ItemIds.HeavyArmor).Price);
            hurt.TryBuy(0, ItemIds.HeavyArmor, true);
            Assert.AreEqual(50, v.ArmorValue, "replaced, never added");
            hurt.TryRefund(0, ItemIds.HeavyArmor);
            Assert.AreEqual(7, v.ArmorValue, "the battered snapshot returns");
            v.ArmorValue = 50;
            Assert.AreEqual(BuyStatus.Equipped,
                hurt.OfferFor(0, ItemIds.HeavyArmor).Status);
        }

        [Test]
        public void UnlimitedCreditsCannotBeFarmedByRefunds()
        {
            MatchStateMachine match = NewMatch(s => s.UnlimitedCredits = true);
            Assert.IsTrue(match.TryBuy(0, ItemIds.Operator, true).Success);
            Assert.AreEqual(9000, Human(match).Credits);
            Assert.IsTrue(match.TryRefund(0, ItemIds.Operator).Success);
            Assert.AreEqual(9000, Human(match).Credits);
        }

        // ---- bot purchasing ------------------------------------------------

        private List<PlayerState> Bots(int credits)
        {
            List<PlayerState> players = new List<PlayerState>();
            LoadoutService loadout = new LoadoutService(Catalog());
            for (int i = 0; i < 5; i++)
            {
                PlayerState p = new PlayerState(i, "bot" + i,
                    MatchTeam.Alpha, MatchSide.Attack, false, i)
                {
                    Credits = credits
                };
                loadout.GiveStartingEquipment(p);
                players.Add(p);
            }
            return players;
        }

        private TeamBuyPlan PlanFor(List<PlayerState> players,
            Action<TeamBuyContext> tune)
        {
            TeamBuyContext context = new TeamBuyContext
            {
                Players = players, RoundNumber = 3, MatchSeed = 777L,
                BuyPhaseTicks = 30 * 128
            };
            if (tune != null) tune(context);
            return TeamBuyPlanner.Plan(Economy(), Catalog(), context);
        }

        [Test]
        public void PistolRoundDistributionOver1000Bots()
        {
            int ghost = 0, vest = 0, sheriff = 0;
            for (int seed = 0; seed < 200; seed++)
            {
                TeamBuyPlan plan = PlanFor(Bots(800), c =>
                {
                    c.IsPistolRound = true;
                    c.RoundNumber = 1;
                    c.MatchSeed = 100000L + seed * 7919L;
                });
                Assert.AreEqual(BuyStrategy.Pistol, plan.Strategy);
                for (int i = 0; i < plan.Orders.Count; i++)
                {
                    Assert.AreEqual(1, plan.Orders[i].ItemIds.Count);
                    string item = plan.Orders[i].ItemIds[0];
                    if (item == ItemIds.Ghost) ghost++;
                    else if (item == ItemIds.LightArmor) vest++;
                    else if (item == ItemIds.Sheriff) sheriff++;
                    else Assert.Fail("pistol round bought " + item);
                }
            }
            Assert.AreEqual(1000, ghost + vest + sheriff);
            // Weights 50/30/20; bands are about four standard deviations
            // of a 1000 draw, fixed seeds make the run reproducible.
            Assert.That(ghost, Is.InRange(430, 570), "ghost " + ghost);
            Assert.That(vest, Is.InRange(240, 360), "vest " + vest);
            Assert.That(sheriff, Is.InRange(145, 255), "sheriff " + sheriff);
        }

        [Test]
        public void TeamStrategiesByHand()
        {
            Assert.AreEqual(BuyStrategy.FullBuy,
                PlanFor(Bots(3900), null).Strategy, "rifle plus heavy");
            Assert.AreEqual(BuyStrategy.FullBuy,
                PlanFor(Bots(3300), null).Strategy, "rifle plus light");
            List<PlayerState> fourRich = Bots(3900);
            fourRich[4].Credits = 0;
            Assert.AreEqual(BuyStrategy.FullBuy,
                PlanFor(fourRich, null).Strategy, "four of five is enough");
            // 3000, one loss in: (3000-1500 cap) + 2400 floor = 3900.
            Assert.AreEqual(BuyStrategy.HalfBuy,
                PlanFor(Bots(3000), c => c.LossStreak = 1).Strategy);
            Assert.AreEqual(BuyStrategy.Eco,
                PlanFor(Bots(1500), null).Strategy);
            Assert.AreEqual(BuyStrategy.ForceBuy,
                PlanFor(Bots(1500), c => c.LossStreak = 2).Strategy);
            Assert.AreEqual(BuyStrategy.ForceBuy,
                PlanFor(Bots(1500), c => c.IsLastRoundOfHalf = true).Strategy);
            Assert.AreEqual(BuyStrategy.ForceBuy,
                PlanFor(Bots(1500), c => c.IsMatchPoint = true).Strategy);

            // P1-a regression: classification and orders share one
            // budget. 3000/loss1 projects (3000-1500)+2400=3900, so no
            // order may spend 2900 on a rifle and break the promise.
            BuyCatalog prices = Catalog();
            for (int seed = 0; seed < 60; seed++)
            {
                TeamBuyPlan half = PlanFor(Bots(3000), c =>
                { c.LossStreak = 1; c.MatchSeed = 9000L + seed * 131L; });
                Assert.AreEqual(BuyStrategy.HalfBuy, half.Strategy);
                for (int i = 0; i < half.Orders.Count; i++)
                {
                    int spend = 0;
                    for (int j = 0; j < half.Orders[i].ItemIds.Count; j++)
                        spend += prices.PriceOf(half.Orders[i].ItemIds[j]);
                    Assert.LessOrEqual(spend, 1500, "half order spend");
                    Assert.GreaterOrEqual(3000 - spend + 2400, 3900,
                        "next-round floor after half buy");
                }
                // One rich bot may exceed the cap only while keeping
                // the same next-round threshold.
                List<PlayerState> mixed = Bots(3000); mixed[0].Credits = 5000;
                TeamBuyPlan mixedPlan = PlanFor(mixed, c =>
                { c.LossStreak = 1; c.MatchSeed = 7000L + seed * 17L; });
                Assert.AreEqual(BuyStrategy.HalfBuy, mixedPlan.Strategy);
                for (int i = 0; i < mixedPlan.Orders.Count; i++)
                {
                    int spend = 0;
                    for (int j = 0; j < mixedPlan.Orders[i].ItemIds.Count; j++)
                        spend += prices.PriceOf(mixedPlan.Orders[i].ItemIds[j]);
                    int start = mixedPlan.Orders[i].PlayerId == 0 ? 5000 : 3000;
                    Assert.IsTrue(spend <= 1500 || start - spend + 2400 >= 3900,
                        "over-cap half buy must still full-buy next round");
                }
            }
            TeamBuyPlan eco = PlanFor(Bots(1500), null);
            for (int i = 0; i < eco.Orders.Count; i++)
                Assert.IsEmpty(eco.Orders[i].ItemIds, "an eco saves");
            TeamBuyPlan full = PlanFor(Bots(3900), null);
            for (int i = 0; i < full.Orders.Count; i++)
            {
                Assert.AreEqual(2, full.Orders[i].ItemIds.Count);
                Assert.AreEqual(ItemIds.HeavyArmor, full.Orders[i].ItemIds[1]);
            }
        }

        [Test]
        public void BotDelaysSeedsAndSniperCeiling()
        {
            TeamBuyPlan a = PlanFor(Bots(5000), null);
            HashSet<int> ticks = new HashSet<int>();
            for (int i = 0; i < a.Orders.Count; i++)
            {
                Assert.IsTrue(ticks.Add(a.Orders[i].DelayTicks),
                    "no two bots buy on the same tick");
                Assert.That(a.Orders[i].DelaySeconds, Is.InRange(1f, 8f));
            }
            TeamBuyPlan again = PlanFor(Bots(5000), null);
            for (int i = 0; i < a.Orders.Count; i++)
            {
                Assert.AreEqual(a.Orders[i].DelayTicks,
                    again.Orders[i].DelayTicks);
                CollectionAssert.AreEqual(a.Orders[i].ItemIds,
                    again.Orders[i].ItemIds, "same seed, same plan");
            }
            TeamBuyPlan squeezed = PlanFor(Bots(5000),
                c => c.BuyPhaseTicks = 3 * 128);
            for (int i = 0; i < squeezed.Orders.Count; i++)
                Assert.LessOrEqual(squeezed.Orders[i].DelayTicks, 3 * 128,
                    "a short buy phase clamps the delays inside itself");

            // P1-b: shared set makes delays distinct across teams.
            HashSet<int> shared = new HashSet<int>();
            TeamBuyPlan alpha = PlanFor(Bots(5000), c => c.UsedDelayTicks = shared);
            List<PlayerState> bravo = Bots(5000);
            for (int i = 0; i < bravo.Count; i++) { bravo[i].Team = MatchTeam.Bravo; bravo[i].PlayerId = 100 + i; }
            TeamBuyPlan beta = PlanFor(bravo, c => c.UsedDelayTicks = shared);
            HashSet<int> all = new HashSet<int>();
            for (int i = 0; i < alpha.Orders.Count; i++) Assert.IsTrue(all.Add(alpha.Orders[i].DelayTicks));
            for (int i = 0; i < beta.Orders.Count; i++) Assert.IsTrue(all.Add(beta.Orders[i].DelayTicks), "cross-team tick collision");
            Assert.AreEqual(10, all.Count);
            for (int seed = 0; seed < 40; seed++)
            {
                TeamBuyPlan rich = PlanFor(Bots(9000),
                    c => c.MatchSeed = seed * 104729L + 5);
                int snipers = 0;
                for (int i = 0; i < rich.Orders.Count; i++)
                    if (rich.Orders[i].ItemIds.Contains(ItemIds.Operator))
                        snipers++;
                Assert.LessOrEqual(snipers, 1, "one sniper per team");
            }
        }

        [Test]
        public void KeptEquipmentIsNotReboughtAndBotsBuyInAMatch()
        {
            List<PlayerState> players = Bots(5000);
            LoadoutService loadout = new LoadoutService(Catalog());
            players[0].Primary = loadout.CreateWeapon(ItemIds.Vandal);
            players[0].Armor = ArmorKind.Heavy;
            players[0].ArmorValue = 50;
            TeamBuyPlan plan = PlanFor(players, null);
            Assert.IsEmpty(plan.Orders[0].ItemIds);

            MatchStateMachine match = NewMatch(s => s.AutoBotPurchases = true);
            match.Tick(8 * 128 + 1);
            int spent = 0;
            for (int i = 0; i < match.Players.Count; i++)
                if (!match.Players[i].IsHuman && match.Players[i].Credits < 800)
                    spent++;
            Assert.AreEqual(9, spent, "every bot bought inside 1-8 seconds");
            Assert.AreEqual(800, Human(match).Credits,
                "the planner never spends the human's money");
        }

        [Test]
        public void SameSeedReplaysAMatch()
        {
            string[] fingerprints = new string[2];
            for (int run = 0; run < 2; run++)
            {
                MatchStateMachine match = NewMatch(s =>
                {
                    s.AutoBotPurchases = true;
                    s.Seed = 20261216L;
                });
                match.Tick(9 * 128);
                WinRound(match, MatchTeam.Bravo);
                match.Tick(9 * 128);
                string text = "";
                for (int i = 0; i < match.Players.Count; i++)
                    text += match.Players[i].Credits + ":" +
                            match.Players[i].BestWeaponId + ":" +
                            match.Players[i].ArmorValue + ";";
                fingerprints[run] = text;
            }
            Assert.AreEqual(fingerprints[0], fingerprints[1]);
        }

        // ---- inheritance and ammunition ------------------------------------

        [Test]
        public void SurvivorsKeepTheDeadAreReissued()
        {
            MatchStateMachine match = NewMatch();
            PlayerState human = Human(match);
            human.Credits = 6000;
            match.TryBuy(0, ItemIds.Vandal, true);
            match.TryBuy(0, ItemIds.HeavyArmor, true);
            PlayerState ally = match.PlayerById(1);
            ally.Credits = 6000;
            match.TryBuy(1, ItemIds.Phantom, true);
            match.TryBuy(1, ItemIds.Ghost, true);
            GoLive(match);
            human.ArmorValue = 18;
            human.Primary.Magazine = 9;
            match.ReportDeath(1, 100, ItemIds.Vandal, Vector3.one);
            Assert.AreEqual(3, match.Loadout.ActiveDrops().Count,
                "primary and bought sidearm fell, plus the buy-phase drop");
            WinRound(match, MatchTeam.Alpha);

            Assert.AreEqual(ItemIds.Vandal, human.Primary.WeaponId);
            Assert.AreEqual(18, human.ArmorValue,
                "armour durability is inherited");
            Assert.IsNull(ally.Primary);
            Assert.AreEqual(ItemIds.StartingPistol, ally.Sidearm.WeaponId);
            Assert.AreEqual(ArmorKind.None, ally.Armor);
            Assert.IsNotNull(ally.Melee);
            Assert.AreEqual(0, match.Loadout.ActiveDrops().Count,
                "the ground is swept at reset");
            Assert.AreEqual(100, ally.Health);
        }

        [Test]
        public void AmmunitionTrialFireRefillAndPickup()
        {
            MatchStateMachine match = NewMatch();
            PlayerState human = Human(match);
            human.Credits = 6000;
            match.TryBuy(0, ItemIds.Vandal, true);
            for (int i = 0; i < 5; i++)
                Assert.IsTrue(LoadoutService.TryFire(human.Primary));
            Assert.AreEqual(20, human.Primary.Magazine,
                "trial fire spends real rounds");
            GoLive(match);
            Assert.AreEqual(25, human.Primary.Magazine,
                "the round starts refilled by config");
            Assert.AreEqual(50, human.Primary.Reserve);
            human.Primary.Magazine = 3;
            Assert.AreEqual(22, match.Loadout.Reload(human.Primary));
            Assert.AreEqual(28, human.Primary.Reserve);

            human.Primary.Magazine = 4;
            human.Primary.Reserve = 6;
            match.ReportDeath(0, 100, ItemIds.Ghost, Vector3.zero);
            DroppedWeapon drop = null;
            List<DroppedWeapon> active = match.Loadout.ActiveDrops();
            for (int i = 0; i < active.Count; i++)
                if (active[i].Weapon.WeaponId == ItemIds.Vandal)
                    drop = active[i];
            Assert.IsNotNull(drop);
            Assert.IsTrue(match.TryPickup(1, drop.DropId).Success);
            Assert.AreEqual(4, match.PlayerById(1).Primary.Magazine,
                "ammunition rides with the instance");
            Assert.AreEqual(6, match.PlayerById(1).Primary.Reserve);
        }

        // ---- statistics and scoreboard --------------------------------------

        [Test]
        public void AssistsFirstKillAdrAndMvp()
        {
            MatchStateMachine match = NewMatch();
            GoLive(match);
            match.ApplyDamage(1, 100, 40, 0, ItemIds.Ghost, false,
                Vector3.zero);
            match.Tick(4 * 128);
            DamageOutcome kill = match.ApplyDamage(0, 100, 999, 0,
                ItemIds.Ghost, true, Vector3.zero);
            Assert.IsTrue(kill.Died);
            Assert.AreEqual(60, kill.HealthDamage, "overkill is clamped");
            Assert.AreEqual(1, match.PlayerById(1).Assists,
                "damage four seconds before the kill assists");
            Assert.AreEqual(1, Human(match).FirstKills);
            Assert.AreEqual(1, match.PlayerById(100).FirstDeaths);
            Assert.IsTrue(kill.Kill.Headshot);

            // Six seconds is outside the window.
            match.ApplyDamage(1, 101, 40, 0, ItemIds.Ghost, false,
                Vector3.zero);
            match.Tick(6 * 128);
            match.ApplyDamage(0, 101, 60, 0, ItemIds.Ghost, false,
                Vector3.zero);
            Assert.AreEqual(1, match.PlayerById(1).Assists);
            Assert.AreEqual(120f, match.Adr(Human(match)), 0.001f,
                "120 applied damage in the one live round");
            WinRound(match, MatchTeam.Alpha);
            Assert.AreEqual(0, match.History[0].MvpPlayerId);
            Assert.AreEqual(120f, match.Adr(Human(match)), 0.001f,
                "the buy phase does not dilute the denominator");
        }

        [Test]
        public void ScoreboardHidesEnemyEquipmentAndLiveCredits()
        {
            MatchStateMachine match = NewMatch();
            match.PlayerById(100).Credits = 800;
            match.TryBuy(100, ItemIds.Sheriff, true);
            List<ScoreboardRow> rows = match.ScoreboardFor(MatchTeam.Alpha);
            ScoreboardRow enemy = rows.Find(r => r.PlayerId == 100);
            ScoreboardRow ally = rows.Find(r => r.PlayerId == 1);
            Assert.AreEqual(800, enemy.RoundStartCredits,
                "the frozen pre-purchase snapshot");
            Assert.AreEqual(-1, enemy.Credits, "live purse removed");
            Assert.AreEqual("", enemy.WeaponId);
            Assert.AreEqual(-1, enemy.ArmorValue);
            Assert.AreEqual(800, ally.Credits);
            Assert.AreEqual(ItemIds.StartingPistol, ally.WeaponId);
        }

        // ---- halves, overtime, formats ---------------------------------------

        [Test]
        public void HalfTimeSwapsResetsAndClearsStreaks()
        {
            MatchStateMachine match = NewMatch();
            Human(match).Credits = 6000;
            match.TryBuy(0, ItemIds.Vandal, true);
            for (int i = 0; i < 11; i++) WinRound(match, MatchTeam.Bravo);
            Assert.AreEqual(3, Math.Min(3, match.LossStreak(MatchTeam.Alpha)));
            Assert.IsTrue(match.ForceRoundWin(MatchTeam.Bravo));
            match.EndPhaseNow();
            Assert.AreEqual(MatchPhase.Halftime, match.Phase);
            Assert.AreEqual(8 * 128, match.ClockTicksRemaining);
            match.EndPhaseNow();
            Assert.AreEqual(13, match.RoundNumber);
            Assert.AreEqual(MatchSide.Defense, Human(match).Side);
            Assert.AreEqual(800, Human(match).Credits);
            Assert.IsNull(Human(match).Primary);
            Assert.AreEqual(0, match.LossStreak(MatchTeam.Alpha));
            Assert.AreEqual(45 * 128, match.ClockTicksRemaining,
                "the second half also buys for 45");
            Assert.IsTrue(match.History[11].Players[0].Income.SwallowedByReset);
        }

        [Test]
        public void FirstToThirteenEndsIt()
        {
            MatchStateMachine match = NewMatch();
            for (int i = 0; i < 12; i++) WinRound(match, MatchTeam.Alpha);
            Assert.AreEqual(MatchPhase.BuyPhase, match.Phase,
                "12-0 at the half is not over");
            WinRound(match, MatchTeam.Alpha);
            Assert.AreEqual(MatchPhase.MatchEnd, match.Phase);
            Assert.AreEqual(0, match.WinnerTeam);
            Assert.AreEqual(13, match.History.Count);
            Assert.IsTrue(
                match.History[12].Players[0].Income.NotAppliedMatchEnd);
        }

        [Test]
        public void OvertimeLeadTwoSwapAndSetCredits()
        {
            MatchStateMachine match = NewMatch();
            for (int i = 0; i < 12; i++) WinRound(match, MatchTeam.Alpha);
            for (int i = 0; i < 12; i++) WinRound(match, MatchTeam.Bravo);
            Assert.IsTrue(match.IsOvertime, "12:12");
            Assert.AreEqual(25, match.RoundNumber);
            Assert.AreEqual(45 * 128, match.ClockTicksRemaining,
                "first overtime round buys for 45 (low-confidence default)");
            Assert.AreEqual(MatchSide.Attack, Human(match).Side,
                "first overtime round swaps again (unverified default)");
            for (int i = 0; i < match.Players.Count; i++)
            {
                Assert.AreEqual(5000, match.Players[i].Credits);
                Assert.IsNull(match.Players[i].Primary,
                    "equipment cleared each overtime round by default");
            }
            match.TryBuy(0, ItemIds.Vandal, true);
            WinRound(match, MatchTeam.Alpha);
            Assert.AreEqual(MatchPhase.BuyPhase, match.Phase,
                "a one-round lead is not enough");
            Assert.AreEqual(30 * 128, match.ClockTicksRemaining,
                "later overtime rounds buy for 30 by default");
            Assert.AreEqual(MatchSide.Defense, Human(match).Side,
                "sides swap every overtime round");
            Assert.AreEqual(5000, Human(match).Credits,
                "set again, balance and income discarded");
            Assert.IsNull(Human(match).Primary);
            WinRound(match, MatchTeam.Alpha);
            Assert.AreEqual(MatchPhase.MatchEnd, match.Phase);
            Assert.AreEqual(14, match.Score(MatchTeam.Alpha));
            Assert.AreEqual(12, match.Score(MatchTeam.Bravo));
        }

        [Test]
        public void ShortAndCustomFormats()
        {
            MatchStateMachine shortMatch = NewMatch(
                s => s.Format = MatchFormat.Short);
            for (int i = 0; i < 6; i++) WinRound(shortMatch, MatchTeam.Alpha);
            Assert.AreEqual(7, shortMatch.RoundNumber);
            Assert.AreEqual(MatchSide.Defense, Human(shortMatch).Side);
            WinRound(shortMatch, MatchTeam.Alpha);
            Assert.AreEqual(MatchPhase.MatchEnd, shortMatch.Phase);
            Assert.AreEqual(7, shortMatch.Score(MatchTeam.Alpha));

            MatchStateMachine tied = NewMatch(s => s.Format = MatchFormat.Short);
            for (int i = 0; i < 6; i++) WinRound(tied, MatchTeam.Alpha);
            for (int i = 0; i < 6; i++) WinRound(tied, MatchTeam.Bravo);
            Assert.IsTrue(tied.IsOvertime, "6:6");

            MatchStateMachine noOt = NewMatch(s =>
            {
                s.Format = MatchFormat.Short;
                s.OvertimeEnabled = false;
            });
            for (int i = 0; i < 6; i++) WinRound(noOt, MatchTeam.Alpha);
            for (int i = 0; i < 6; i++) WinRound(noOt, MatchTeam.Bravo);
            Assert.AreEqual(MatchPhase.MatchEnd, noOt.Phase);
            Assert.IsTrue(noOt.IsDraw);

            MatchStateMachine small = NewMatch(s =>
            {
                s.TeamSize = 2;
                s.Side = SideChoice.Defense;
                s.StartingCreditsOverride = 1500;
            });
            Assert.AreEqual(4, small.Players.Count);
            Assert.AreEqual(MatchSide.Defense, Human(small).Side);
            Assert.AreEqual(1500, Human(small).Credits);
        }

        [Test]
        public void DebugJumpsAndCarrier()
        {
            MatchStateMachine match = NewMatch();
            Assert.AreNotEqual(-1, match.Spike.CarrierPlayerId);
            Assert.IsTrue(match.PlayerById(match.Spike.CarrierPlayerId)
                .HasDevice);
            GoLive(match);
            Assert.IsTrue(match.DebugCarrierDied());
            Assert.IsTrue(match.Spike.DeviceDropped);
            Assert.IsTrue(match.SkipToOvertime());
            Assert.AreEqual(12, match.Score(MatchTeam.Alpha));
            Assert.AreEqual(5000, Human(match).Credits);
            match.AddCredits(0, 99999);
            Assert.AreEqual(9000, Human(match).Credits, "debug money caps too");
        }

        // ---- persistence -------------------------------------------------------

        [Test]
        public void JsonSurvivesTheDiskAndCorruptionIsKept()
        {
            MatchStateMachine match = NewMatch(s => s.Format = MatchFormat.Short);
            GoLive(match);
            match.ApplyDamage(1, 100, 40, 0, ItemIds.Ghost, false,
                Vector3.zero);
            match.ApplyDamage(0, 100, 60, 0, ItemIds.Ghost, true,
                Vector3.zero);
            match.DebugPlant(1, -1);
            WinRound(match, MatchTeam.Alpha);
            for (int i = 0; i < 5; i++) WinRound(match, MatchTeam.Alpha);
            WinRound(match, MatchTeam.Alpha);
            Assert.AreEqual(MatchPhase.MatchEnd, match.Phase);

            string path = Path.Combine(Path.GetTempPath(),
                "match-stage2-test-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                MatchSave.SaveAtomic(path,
                    MatchSave.Capture(match, "2026-12-16T15:30:00+08:00"));
                string error;
                MatchSaveData back = MatchSave.Load(path, out error);
                Assert.IsNotNull(back, error);
                Assert.AreEqual(1, back.SchemaVersion);
                Assert.AreEqual(7, back.ScoreAlpha);
                Assert.AreEqual(7, back.Rounds.Count);
                Assert.AreEqual(10, back.Players.Count);
                Assert.IsTrue(back.Rounds[0].Planted);
                Assert.AreEqual(1, back.Rounds[0].PlantedSite);
                Assert.AreEqual(1, back.Rounds[0].Kills.Count);
                Assert.AreEqual(300,
                    back.Rounds[0].Players[0].Income.PlantCredits);
                Assert.AreEqual(424242L, back.Seed);
                Assert.AreEqual(MatchFormat.Short, back.Settings.Format);

                File.WriteAllText(path, "{ not json");
                Assert.IsNull(MatchSave.Load(path, out error));
                Assert.IsTrue(File.Exists(path + ".corrupt.bak"));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".corrupt.bak"))
                    File.Delete(path + ".corrupt.bak");
                if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
            }
        }

        [Test]
        public void SettingsPresetRoundTrips()
        {
            MatchSettings settings = new MatchSettings
            {
                PresetName = "Friday", Format = MatchFormat.Custom,
                CustomRoundsToWin = 9, CustomRoundsPerHalf = 8,
                TeamSize = 4, Seed = 99L, DisableKillReward = true
            };
            MatchSettings back = MatchSettings.FromJson(settings.ToJson());
            Assert.AreEqual("Friday", back.PresetName);
            Assert.AreEqual(9, back.CustomRoundsToWin);
            Assert.AreEqual(4, back.TeamSize);
            Assert.AreEqual(99L, back.Seed);
            Assert.IsTrue(back.DisableKillReward);
        }
    }
}
