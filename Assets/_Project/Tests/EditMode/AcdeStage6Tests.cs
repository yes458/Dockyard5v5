using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Match;
using FpsTraining.Stage5;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FpsTraining.Tests
{
    /// <summary>
    /// 2026-12-17 A/C/D/E logic that EditMode can judge without a
    /// scene: micro-holding maths and stationary windows, G-drop
    /// loadout rules, gift purchases and bot gift planning, carrier
    /// draw, buy-phase carrier prompt and voluntary-drop pickup grace.
    /// Scene wiring (right-click raycast, escort pathing, HUD layout)
    /// still needs the real window; nothing here claims it.
    /// </summary>
    public sealed class AcdeStage6Tests
    {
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

        private static BuyContext Context()
        {
            return new BuyContext(3, 9000, false);
        }

        // ---- A: holding maths ------------------------------------------

        [Test]
        public void LongTimedHoldsAreCappedByPatience()
        {
            Assert.AreEqual(6.5f,
                TacticalLogic.EffectiveHoldSeconds(20f, false, 0f), 0.001f);
            Assert.AreEqual(11f,
                TacticalLogic.EffectiveHoldSeconds(20f, false, 1f), 0.001f);
            Assert.AreEqual(8f,
                TacticalLogic.EffectiveHoldSeconds(8f, false, 0.5f), 0.001f,
                "short authored holds are untouched");
            Assert.AreEqual(0f,
                TacticalLogic.EffectiveHoldSeconds(0f, false, 0.5f),
                "indefinite defence holds keep their meaning");
            Assert.AreEqual(20f,
                TacticalLogic.EffectiveHoldSeconds(20f, true, 0f),
                "final steps are not truncated");
            Assert.Less(TacticalLogic.EffectiveWaitTimeoutSeconds(12f, 0.5f),
                12f);
        }

        [Test]
        public void MicroOffsetsStayLocalAndDeterministic()
        {
            Assert.AreEqual(Vector3.zero,
                TacticalLogic.MicroOffset(0, 123, 40f, 1.2f));
            for (int cycle = 1; cycle <= 24; cycle++)
            {
                Vector3 a = TacticalLogic.MicroOffset(cycle, 123, 40f, 1.2f);
                Vector3 b = TacticalLogic.MicroOffset(cycle, 123, 40f, 1.2f);
                Assert.AreEqual(a, b, "same cycle, same offset");
                Assert.LessOrEqual(a.magnitude, 1.51f,
                    "peek stays in the anchor neighbourhood");
                Assert.AreEqual(0f, a.y, 0.001f);
            }
            float anchor = TacticalLogic.MicroMovePeriodSeconds(
                0.5f, 0.5f, BotRole.Anchor);
            float entry = TacticalLogic.MicroMovePeriodSeconds(
                0.5f, 0.5f, BotRole.Entry);
            Assert.Greater(anchor, entry,
                "anchors shift less often than entry bots");
            Assert.That(entry, Is.InRange(2.35f, 4.6f));
        }

        [Test]
        public void StationaryTrackerTimesOnlyRealStillness()
        {
            StationaryTracker tracker = new StationaryTracker();
            float done = -1f;
            for (int tick = 0; tick <= 128 * 4; tick++)
                done = tracker.Update(Vector3.zero, tick, true, 128);
            Assert.AreEqual(-1f, done, "window still open while holding");
            done = tracker.Update(new Vector3(1f, 0f, 0f),
                128 * 4 + 1, true, 128);
            Assert.AreEqual(4f, done, 0.05f);
            Assert.AreEqual(2, StationaryTracker.BucketFor(done));

            // Travel never becomes a stationary window.
            tracker.Reset();
            for (int tick = 0; tick < 128 * 3; tick++)
                Assert.AreEqual(-1f, tracker.Update(
                    new Vector3(tick * 0.05f, 0f, 0f), tick, true, 128));

            int[] buckets = { 10, 20, 10, 0, 0 };
            float median = StationaryTracker.EstimatePercentile(
                buckets, 0.5f);
            float p90 = StationaryTracker.EstimatePercentile(
                buckets, 0.9f);
            Assert.That(median, Is.InRange(2f, 4f));
            Assert.That(p90, Is.InRange(4f, 6f));
            Assert.AreEqual(-1f, StationaryTracker.EstimatePercentile(
                new int[5], 0.5f));
        }

        [Test]
        public void EscortPointIsBesideAndBehindCarrier()
        {
            Vector3 at = TacticalLogic.EscortOffset(Vector3.zero,
                new Vector3(0f, 0f, 30f), 1);
            Assert.AreEqual(3.2f, at.x, 0.001f);
            Assert.AreEqual(-1.7f, at.z, 0.001f);
            Vector3 other = TacticalLogic.EscortOffset(Vector3.zero,
                new Vector3(0f, 0f, 30f), -1);
            Assert.AreEqual(-3.2f, other.x, 0.001f);
        }

        // ---- C: drop weapon ---------------------------------------------

        [Test]
        public void DropWeaponDefaultsToGAndPlaceTargetMoved()
        {
            Key[] keys = KeyBindings.Defaults();
            Assert.AreEqual(27, KeyBindings.ActionCount);
            Assert.AreEqual(Key.G, keys[(int)BindableAction.DropWeapon]);
            Assert.AreEqual(Key.T, keys[(int)BindableAction.PlaceTarget]);
            for (int i = 0; i < keys.Length; i++)
                for (int j = i + 1; j < keys.Length; j++)
                    Assert.AreNotEqual(keys[i], keys[j],
                        "defaults distinct at " + i + "/" + j);
        }

        [Test]
        public void StartingPistolDropsAndTeamMatePicksItUp()
        {
            LoadoutService loadout = new LoadoutService(Catalog());
            PlayerState human = Player(0, 800, true);
            PlayerState mate = Player(1, 800);
            loadout.GiveStartingEquipment(human);
            loadout.GiveStartingEquipment(mate);
            mate.Sidearm = null;
            long instance = human.Sidearm.InstanceId;
            human.Sidearm.Magazine = 7;

            DroppedWeapon drop = loadout.DropEquipped(human,
                EquipmentSlot.Sidearm, 3, Vector3.zero);
            Assert.IsNotNull(drop);
            Assert.IsNull(human.Sidearm,
                "dropped slot stays empty, no pistol resurrection");
            Assert.IsTrue(loadout.TryPickup(mate, drop.DropId, 3).Success);
            Assert.AreEqual(instance, mate.Sidearm.InstanceId);
            Assert.AreEqual(7, mate.Sidearm.Magazine,
                "the dropped magazine travels with the gun");

            // Knife can never be dropped, by slot or by id.
            Assert.IsNull(loadout.DropEquipped(human,
                EquipmentSlot.Melee, 3, Vector3.zero));
            human.Primary = loadout.CreateWeapon(ItemIds.Knife);
            Assert.IsNull(loadout.DropEquipped(human,
                EquipmentSlot.Primary, 3, Vector3.zero));
        }

        [Test]
        public void DroppedBoughtGunCannotBeRefunded()
        {
            LoadoutService loadout = new LoadoutService(Catalog());
            PlayerState p = Player(0, 9000, true);
            loadout.GiveStartingEquipment(p);
            Assert.IsTrue(loadout.TryBuy(p, ItemIds.Vandal,
                Context()).Success);
            Assert.IsNotNull(loadout.DropEquipped(p,
                EquipmentSlot.Primary, 3, Vector3.zero));
            Assert.IsFalse(loadout.TryRefund(p, ItemIds.Vandal,
                Context()).Success);
            Assert.AreEqual(6100, p.Credits, "no refund money appeared");
        }

        // ---- D: gift purchases ------------------------------------------

        [Test]
        public void GiftDeductsPayerEquipsRecipientAndRefundsPayer()
        {
            LoadoutService loadout = new LoadoutService(Catalog());
            PlayerState payer = Player(0, 9000, true);
            PlayerState mate = Player(1, 100);
            loadout.GiveStartingEquipment(payer);
            loadout.GiveStartingEquipment(mate);

            Assert.IsTrue(loadout.TryBuyFor(payer, mate, ItemIds.Vandal,
                Context()).Success);
            Assert.AreEqual(6100, payer.Credits);
            Assert.AreEqual(100, mate.Credits, "recipient purse untouched");
            Assert.AreEqual(ItemIds.Vandal, mate.Primary.WeaponId);
            Assert.IsTrue(loadout.HasRefundableGift(payer, mate,
                ItemIds.Vandal, 3));

            // No duplicate gift, and the recipient cannot refund a
            // purchase that is not theirs.
            Assert.IsFalse(loadout.TryBuyFor(payer, mate, ItemIds.Vandal,
                Context()).Success);
            Assert.AreEqual(6100, payer.Credits);
            Assert.IsFalse(loadout.TryRefund(mate, ItemIds.Vandal,
                Context()).Success);

            Assert.IsTrue(loadout.TryRefund(payer, mate, ItemIds.Vandal,
                Context()).Success);
            Assert.AreEqual(9000, payer.Credits, "money returns to payer");
            Assert.IsNull(mate.Primary, "gift unwound on recipient");
        }

        [Test]
        public void GiftRefundAfterRecipientDropsItDoesNotCopy()
        {
            LoadoutService loadout = new LoadoutService(Catalog());
            PlayerState payer = Player(0, 9000, true);
            PlayerState mate = Player(1, 0);
            PlayerState third = Player(2, 0);
            loadout.GiveStartingEquipment(payer);
            loadout.GiveStartingEquipment(mate);
            loadout.GiveStartingEquipment(third);
            Assert.IsTrue(loadout.TryBuyFor(payer, mate, ItemIds.Phantom,
                Context()).Success);
            DroppedWeapon drop = loadout.DropEquipped(mate,
                EquipmentSlot.Primary, 3, Vector3.zero);
            Assert.IsTrue(loadout.TryPickup(third, drop.DropId, 3).Success);
            Assert.IsFalse(loadout.TryRefund(payer, mate, ItemIds.Phantom,
                Context()).Success);
            Assert.AreEqual(6100, payer.Credits);
            Assert.AreEqual(ItemIds.Phantom, third.Primary.WeaponId,
                "exactly one copy exists, with the third player");
            Assert.IsNull(mate.Primary);
        }

        [Test]
        public void GiftArmorChainPaysDifferenceOnly()
        {
            LoadoutService loadout = new LoadoutService(Catalog());
            PlayerState payer = Player(0, 9000, true);
            PlayerState mate = Player(1, 0);
            loadout.GiveStartingEquipment(payer);
            loadout.GiveStartingEquipment(mate);
            Assert.IsTrue(loadout.TryBuyFor(payer, mate,
                ItemIds.LightArmor, Context()).Success);
            Assert.AreEqual(8600, payer.Credits);
            Assert.IsTrue(loadout.TryBuyFor(payer, mate,
                ItemIds.HeavyArmor, Context()).Success);
            Assert.AreEqual(8000, payer.Credits,
                "light gift nets into heavy like a self purchase");
            Assert.AreEqual(ArmorKind.Heavy, mate.Armor);
        }

        [Test]
        public void RichBotPlansGiftForPoorTeamMateOnlyWithReserve()
        {
            LoadoutService loadout = new LoadoutService(Catalog());
            List<PlayerState> players = new List<PlayerState>();
            for (int i = 0; i < 5; i++)
            {
                PlayerState p = Player(i, i == 4 ? 0 : 9000);
                loadout.GiveStartingEquipment(p);
                players.Add(p);
            }
            // Payer already fields rifle+heavy, so the whole purse is
            // surplus; the other rich bots spend theirs on themselves.
            players[0].Primary = loadout.CreateWeapon(ItemIds.Vandal);
            players[0].Armor = ArmorKind.Heavy;
            players[0].ArmorValue = 50;
            TeamBuyPlan plan = TeamBuyPlanner.Plan(Economy(), Catalog(),
                new TeamBuyContext
                {
                    Players = players, RoundNumber = 3, MatchSeed = 777L,
                    BuyPhaseTicks = 30 * 128
                });
            Assert.AreEqual(BuyStrategy.FullBuy, plan.Strategy);
            int gifts = 0;
            for (int i = 0; i < plan.Orders.Count; i++)
                if (plan.Orders[i].GiftRecipientId >= 0)
                {
                    gifts++;
                    Assert.AreEqual(4, plan.Orders[i].GiftRecipientId);
                    Assert.IsTrue(plan.Orders[i].GiftItemId ==
                        ItemIds.Vandal ||
                        plan.Orders[i].GiftItemId == ItemIds.Phantom);
                }
            Assert.AreEqual(1, gifts, "one gift, to the poor team-mate");

            // b19: Eco may gift too (reserve 1000 guards it); the
            // rich keeper still arms one poor bot, never the human.
            for (int i = 1; i < 5; i++) players[i].Credits = 0;
            TeamBuyPlan eco = TeamBuyPlanner.Plan(Economy(), Catalog(),
                new TeamBuyContext
                {
                    Players = players, RoundNumber = 3, MatchSeed = 777L,
                    BuyPhaseTicks = 30 * 128
                });
            Assert.AreEqual(BuyStrategy.Eco, eco.Strategy);
            int ecoGifts = 0;
            for (int i = 0; i < eco.Orders.Count; i++)
                if (eco.Orders[i].GiftRecipientId >= 0)
                {
                    ecoGifts++;
                    Assert.AreNotEqual(0,
                        eco.Orders[i].GiftRecipientId);
                }
            Assert.AreEqual(1, ecoGifts);
        }

        // ---- E: carrier --------------------------------------------------

        [Test]
        public void CarrierDrawIsReproducibleAndIncludesHumanIndex()
        {
            for (int round = 1; round <= 25; round++)
                Assert.AreEqual(
                    MatchStateMachine.PickCarrierIndex(20261216L, round, 5),
                    MatchStateMachine.PickCarrierIndex(20261216L, round, 5));
            int humanIndex = 0;
            int total = 0;
            for (long seed = 0; seed < 200; seed++)
                for (int round = 1; round <= 25; round++)
                {
                    int index = MatchStateMachine.PickCarrierIndex(
                        seed, round, 5);
                    Assert.That(index, Is.InRange(0, 4));
                    if (index == 0) humanIndex++;
                    total++;
                }
            // Uniform over five attackers: about 1000 of 5000.
            Assert.That(humanIndex, Is.InRange(800, 1200),
                "human index drawn " + humanIndex + "/" + total);
        }

        [Test]
        public void BuyPhasePromptNamesTheCarrier()
        {
            ObjectiveFacts5 facts = new ObjectiveFacts5
            {
                Phase = MatchPhase.BuyPhase, Side = MatchSide.Attack,
                Alive = true, Carrying = true, PlantedSite = -1
            };
            ObjectivePrompt5 prompt = ObjectivePrompts5.Resolve(facts,
                "4", "F", "B", "A", "B-site");
            Assert.AreEqual(ObjectiveKind5.Carry, prompt.Kind);
            Assert.AreEqual("objective.carry_buy", prompt.LocalizationKey);
            Assert.AreEqual("B", prompt.Argument);
            facts.Carrying = false;
            Assert.AreEqual("hud.buy_hint", ObjectivePrompts5.Resolve(
                facts, "4", "F", "B", "A", "B-site").LocalizationKey);
        }

        [Test]
        public void VoluntaryDropIsNotAutoPickedBackUp()
        {
            SpikeConfig config = SpikeConfig.CreateDefault();
            _made.Add(config);
            SpikeController spike = new SpikeController(config, 128);
            spike.Reset(0);
            Assert.IsTrue(spike.VoluntaryDrop(0, Vector3.zero));
            Assert.IsFalse(spike.TryPickup(0, true, true, 0.5f),
                "dropper auto-pickup is in grace");
            Assert.IsTrue(spike.TryPickup(1, true, true, 0.5f),
                "a team-mate may take it at once");

            SpikeController manual = new SpikeController(config, 128);
            manual.Reset(0);
            Assert.IsTrue(manual.VoluntaryDrop(0, Vector3.zero));
            Assert.IsTrue(manual.TryPickup(0, true, true, 0.5f, true),
                "explicit interact always retrieves it");

            SpikeController later = new SpikeController(config, 128);
            later.Reset(0);
            Assert.IsTrue(later.VoluntaryDrop(0, Vector3.zero));
            for (int i = 0; i < 128 * 3; i++) later.Tick();
            Assert.IsTrue(later.TryPickup(0, true, true, 0.5f),
                "grace expires");
        }
    }
}
