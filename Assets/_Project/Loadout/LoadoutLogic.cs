using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Loadout
{
    /// <summary>
    /// Purchases, refunds, drops, pickups and ammunition for one match.
    /// An instance, not statics, because weapon and drop ids must be
    /// handed out deterministically per match and the drop ledger is
    /// match state: a refund has to be able to prove whether the
    /// replaced weapon is still lying where it fell.
    ///
    /// The anti-copy rules, in one place. A weapon refund needs the
    /// exact bought instance still equipped; the weapon it replaced
    /// comes back only if its drop is still Active (the drop is then
    /// Removed), and if somebody picked that drop up the primary slot
    /// ends empty and the sidearm slot ends with a fresh starting
    /// pistol - the picked-up instance is never duplicated. Armour
    /// refunds restore the pre-purchase snapshot, battered points and
    /// all. Refunds are same-round only, and under unlimited credits
    /// the price paid is recorded as 0 so a refund returns 0.
    ///
    /// Buying over a weapon drops the old one at the buyer's feet,
    /// starting pistol included; death drops primary and sidearm but
    /// never the starting pistol or the knife. Trial fire in the buy
    /// phase spends real rounds through TryFire; whether the round
    /// then starts refilled is the match config's call, applied by
    /// the state machine through RefillAll.
    /// </summary>
    public sealed class LoadoutService
    {
        public readonly BuyCatalog Catalog;
        /// <summary>Every drop this round, taken and removed ones
        /// included, until ClearDrops at the next reset.</summary>
        public readonly List<DroppedWeapon> Drops = new List<DroppedWeapon>();
        /// <summary>Ground pool ceiling. Past it the oldest active drop
        /// is removed, so a long buy phase of purchase churn cannot
        /// grow the Runtime pool without bound.</summary>
        public int MaxActiveDrops = 32;
        /// <summary>Specification default; off drops only the primary
        /// (or the bought sidearm when there is no primary). The match
        /// copies MatchConfig.DeathDropsBothGuns in at construction.</summary>
        public bool DeathDropsBothGuns = true;

        private long _nextInstanceId = 1;
        private long _nextDropId = 1;
        private long _nextTransactionId = 1;

        public LoadoutService(BuyCatalog catalog)
        {
            Catalog = catalog != null ? catalog : BuyCatalog.CreateDefault();
        }

        // ---- weapons and ammunition ------------------------------------

        public WeaponInstance CreateWeapon(string weaponId)
        {
            BuyCatalog.Entry entry = Catalog.Find(weaponId);
            return new WeaponInstance(_nextInstanceId++, weaponId,
                entry != null ? entry.MagazineSize : 0,
                entry != null ? entry.ReserveAmmo : 0);
        }

        /// <summary>Half-start and fresh-roster equipment: starting
        /// pistol and knife, no primary, no armour, no device.</summary>
        public void GiveStartingEquipment(PlayerState player)
        {
            player.Primary = null;
            player.Sidearm = CreateWeapon(ItemIds.StartingPistol);
            if (player.Melee == null)
                player.Melee = CreateWeapon(ItemIds.Knife);
            player.Armor = ArmorKind.None;
            player.ArmorValue = 0;
            player.HasDevice = false;
        }

        /// <summary>A survivor who dropped everything still starts the
        /// next round with the starting pistol and the knife.</summary>
        public void EnsureBasics(PlayerState player)
        {
            if (player.Sidearm == null)
                player.Sidearm = CreateWeapon(ItemIds.StartingPistol);
            if (player.Melee == null)
                player.Melee = CreateWeapon(ItemIds.Knife);
        }

        public static bool TryFire(WeaponInstance weapon)
        {
            if (weapon == null || weapon.Magazine <= 0) return false;
            weapon.Magazine--;
            return true;
        }

        /// <summary>Move reserve rounds into the magazine. Returns how
        /// many moved; 0 means full, dry or a knife, and the caller
        /// decides whether a reload animation is owed.</summary>
        public int Reload(WeaponInstance weapon)
        {
            if (weapon == null) return 0;
            BuyCatalog.Entry entry = Catalog.Find(weapon.WeaponId);
            if (entry == null) return 0;
            int moved = Math.Min(entry.MagazineSize - weapon.Magazine,
                weapon.Reserve);
            if (moved <= 0) return 0;
            weapon.Magazine += moved;
            weapon.Reserve -= moved;
            return moved;
        }

        public void Refill(WeaponInstance weapon)
        {
            if (weapon == null) return;
            BuyCatalog.Entry entry = Catalog.Find(weapon.WeaponId);
            if (entry == null) return;
            weapon.Magazine = entry.MagazineSize;
            weapon.Reserve = entry.ReserveAmmo;
        }

        public void RefillAll(PlayerState player)
        {
            Refill(player.Primary);
            Refill(player.Sidearm);
        }

        /// <summary>
        /// The armour split: armour takes the catalog percent of a hit,
        /// rounded half up in integer arithmetic, capped at the points
        /// it has; health takes everything else, so the two always sum
        /// to the damage that came in. With the default 66 this is
        /// exactly Runtime DamageCalculator.SplitArmor, which stays the
        /// firing path; this copy exists so match logic and tests need
        /// no Runtime reference, and the adapter asserts the percent.
        /// </summary>
        public static void SplitDamage(int damage, int armorValue,
            int absorptionPercent, out int healthDamage, out int armorDamage)
        {
            healthDamage = 0;
            armorDamage = 0;
            if (damage <= 0) return;
            if (armorValue <= 0) { healthDamage = damage; return; }
            int share = (damage * absorptionPercent + 50) / 100;
            armorDamage = Math.Min(share, armorValue);
            healthDamage = damage - armorDamage;
        }

        // ---- offers -----------------------------------------------------

        public BuyOffer Offer(PlayerState player, string itemId,
            BuyContext context)
        {
            BuyOffer offer = new BuyOffer { ItemId = itemId };
            BuyCatalog.Entry entry = Catalog.Find(itemId);
            if (entry == null)
            {
                offer.Status = BuyStatus.UnknownItem;
                return offer;
            }
            offer.Price = entry.Price;
            if (!entry.InShop)
            {
                offer.Status = BuyStatus.NotInShop;
                offer.Reason = BuyBlockReason.NotForSale;
                return offer;
            }
            if (!player.Alive)
            {
                offer.Status = BuyStatus.Blocked;
                offer.Reason = BuyBlockReason.PlayerDead;
                return offer;
            }

            PurchaseRecord record = LatestRecord(player, player.PlayerId,
                itemId, context.RoundNumber);
            if (record != null && RecordStillEquipped(player, entry, record))
            {
                offer.Status = BuyStatus.Refundable;
                offer.Price = record.PricePaid;
                offer.RefundAmount = record.PricePaid;
                return offer;
            }

            int price = entry.Price;
            if (entry.IsArmor)
            {
                if (player.Armor == ArmorKind.Heavy &&
                    entry.Armor == ArmorKind.Light && Catalog.HeavyBlocksLight)
                {
                    offer.Status = BuyStatus.Blocked;
                    offer.Reason = BuyBlockReason.HeavyArmorEquipped;
                    return offer;
                }
                if (player.Armor == entry.Armor)
                {
                    if (player.ArmorValue >= entry.ArmorValue)
                    {
                        offer.Status = BuyStatus.Equipped;
                        offer.Reason = BuyBlockReason.AlreadyFullArmor;
                        return offer;
                    }
                    if (!Catalog.AllowDamagedArmorRepurchase)
                    {
                        offer.Status = BuyStatus.Blocked;
                        offer.Reason =
                            BuyBlockReason.DamagedArmorRepurchaseDisabled;
                        return offer;
                    }
                    // Damaged same vest: full price restores it.
                }
                else if (player.Armor == ArmorKind.Light &&
                         entry.Armor == ArmorKind.Heavy)
                {
                    // Carried light pays full heavy by default (no source
                    // supports a cross-round discount). Light bought THIS
                    // buy phase nets out: pay the difference, and the two
                    // records unwind in order on refund, so the net is
                    // one heavy vest either way.
                    PurchaseRecord lightNow = LatestRecord(player,
                        player.PlayerId, ItemIds.LightArmor,
                        context.RoundNumber);
                    if (Catalog.LightToHeavyPaysDifferenceOnly ||
                        (lightNow != null &&
                         lightNow.ArmorBought == ArmorKind.Light))
                        price = Math.Max(0, entry.Price -
                            Catalog.PriceOf(ItemIds.LightArmor));
                }
            }
            else
            {
                WeaponInstance worn = player.WeaponIn(entry.Slot);
                if (worn != null && worn.WeaponId == entry.ItemId)
                {
                    offer.Status = BuyStatus.Equipped;
                    offer.Reason = BuyBlockReason.SameWeaponEquipped;
                    return offer;
                }
            }

            offer.Price = context.UnlimitedCredits ? 0 : price;
            offer.Status = context.UnlimitedCredits || player.Credits >= price
                ? BuyStatus.Purchasable : BuyStatus.InsufficientCredits;
            return offer;
        }

        /// <summary>What buying itemId FOR a team-mate would do: the
        /// recipient's equipment decides equipped/armour rules and the
        /// effective price, the payer's purse decides affordability.
        /// A recipient-side Refundable (they bought it themself) reads
        /// as Equipped here - a gift never duplicates a gun the
        /// recipient already holds, which is also the anti-repeat rule
        /// for a second gift of the same item.</summary>
        public BuyOffer OfferFor(PlayerState payer, PlayerState recipient,
            string itemId, BuyContext context)
        {
            BuyOffer offer = Offer(recipient, itemId, context);
            if (offer.Status == BuyStatus.Refundable)
            {
                offer.Status = BuyStatus.Equipped;
                offer.RefundAmount = 0;
                return offer;
            }
            // Light bought as a gift this phase nets into heavy the
            // same way a self purchase does; Offer() only saw the
            // recipient's own records.
            BuyCatalog.Entry entry = Catalog.Find(itemId);
            if (entry != null && entry.IsArmor &&
                entry.Armor == ArmorKind.Heavy &&
                recipient.Armor == ArmorKind.Light &&
                !context.UnlimitedCredits &&
                LatestRecord(payer, recipient.PlayerId,
                    ItemIds.LightArmor, context.RoundNumber) != null)
                offer.Price = System.Math.Max(0, entry.Price -
                    Catalog.PriceOf(ItemIds.LightArmor));
            if (offer.Status == BuyStatus.Purchasable ||
                offer.Status == BuyStatus.InsufficientCredits)
                offer.Status = context.UnlimitedCredits ||
                    payer.Credits >= offer.Price
                    ? BuyStatus.Purchasable
                    : BuyStatus.InsufficientCredits;
            return offer;
        }

        // ---- buy and refund ---------------------------------------------

        public LoadoutTransaction TryBuy(PlayerState player, string itemId,
            BuyContext context)
        {
            return TryBuyCore(player, player, itemId, context);
        }

        /// <summary>Buy for a team-mate: payer pays, recipient receives,
        /// the purchase record (and any refund) belongs to the payer,
        /// the replaced weapon drops at the recipient's feet. Same
        /// anti-copy rules as a self purchase, judged on the
        /// recipient's slots. Team membership is the caller's check
        /// (this layer has no roster); payer == recipient is a plain
        /// self purchase.</summary>
        public LoadoutTransaction TryBuyFor(PlayerState payer,
            PlayerState recipient, string itemId, BuyContext context)
        {
            if (payer == null || recipient == null)
                return LoadoutTransaction.Fail(
                    TransactionResult.Blocked, itemId);
            if (payer.PlayerId == recipient.PlayerId)
                return TryBuyCore(payer, payer, itemId, context);
            return TryBuyCore(payer, recipient, itemId, context);
        }

        private LoadoutTransaction TryBuyCore(PlayerState payer,
            PlayerState recipient, string itemId, BuyContext context)
        {
            BuyCatalog.Entry entry = Catalog.Find(itemId);
            if (entry == null)
                return LoadoutTransaction.Fail(
                    TransactionResult.UnknownItem, itemId);
            BuyOffer offer = OfferFor(payer, recipient, itemId, context);
            switch (offer.Status)
            {
                case BuyStatus.NotInShop:
                    return LoadoutTransaction.Fail(
                        TransactionResult.NotInShop, itemId);
                case BuyStatus.InsufficientCredits:
                    return LoadoutTransaction.Fail(
                        TransactionResult.InsufficientCredits, itemId);
                case BuyStatus.Equipped:
                case BuyStatus.Refundable:
                    return LoadoutTransaction.Fail(
                        TransactionResult.Equipped, itemId);
                case BuyStatus.Blocked:
                    return LoadoutTransaction.Fail(
                        offer.Reason == BuyBlockReason.PlayerDead
                            ? TransactionResult.PlayerDead
                            : TransactionResult.Blocked, itemId);
            }

            payer.Credits -= offer.Price;
            PurchaseRecord record = new PurchaseRecord
            {
                TransactionId = _nextTransactionId++,
                RecipientPlayerId = recipient.PlayerId,
                RoundNumber = context.RoundNumber,
                ItemId = itemId,
                PricePaid = offer.Price,
                IsArmor = entry.IsArmor
            };
            LoadoutTransaction done = new LoadoutTransaction
            {
                Result = TransactionResult.Done,
                ItemId = itemId,
                CreditsDelta = -offer.Price
            };

            if (entry.IsArmor)
            {
                record.ArmorBefore = recipient.Armor;
                record.ArmorValueBefore = recipient.ArmorValue;
                record.ArmorBought = entry.Armor;
                recipient.Armor = entry.Armor;
                recipient.ArmorValue = entry.ArmorValue;
            }
            else
            {
                WeaponInstance replaced = recipient.WeaponIn(entry.Slot);
                WeaponInstance bought = CreateWeapon(itemId);
                recipient.SetWeapon(entry.Slot, bought);
                record.PurchasedInstanceId = bought.InstanceId;
                if (replaced != null)
                {
                    DroppedWeapon drop = AddDrop(replaced, entry.Slot,
                        recipient.PlayerId, context.RoundNumber,
                        recipient.LastKnownPosition, true);
                    record.ReplacedDropId = drop.DropId;
                    done.CreatedDropId = drop.DropId;
                }
            }
            payer.Purchases.Add(record);
            return done;
        }

        public LoadoutTransaction TryRefund(PlayerState player, string itemId,
            BuyContext context)
        {
            return TryRefund(player, player, itemId, context);
        }

        /// <summary>Refund a purchase the payer made for the recipient
        /// (recipient == payer for a self purchase): the instance must
        /// still be equipped ON THE RECIPIENT, the replaced weapon is
        /// restored to the recipient only while its drop is still
        /// Active, and the money returns to the payer. Only the payer
        /// can refund a gift; the recipient's own list holds no record
        /// of it, so their refund attempt finds nothing.</summary>
        public LoadoutTransaction TryRefund(PlayerState payer,
            PlayerState recipient, string itemId, BuyContext context)
        {
            BuyCatalog.Entry entry = Catalog.Find(itemId);
            if (entry == null)
                return LoadoutTransaction.Fail(
                    TransactionResult.UnknownItem, itemId);
            PurchaseRecord record = LatestRecord(payer, recipient.PlayerId,
                itemId, context.RoundNumber);
            if (record == null)
                return LoadoutTransaction.Fail(
                    TransactionResult.NothingToRefund, itemId);
            if (!RecordStillEquipped(recipient, entry, record))
                return LoadoutTransaction.Fail(
                    TransactionResult.NotEquippedAnymore, itemId);

            LoadoutTransaction done = new LoadoutTransaction
            {
                Result = TransactionResult.Done, ItemId = itemId
            };
            if (record.IsArmor)
            {
                recipient.Armor = record.ArmorBefore;
                recipient.ArmorValue = record.ArmorValueBefore;
            }
            else
            {
                recipient.SetWeapon(entry.Slot, null);
                DroppedWeapon drop = FindDrop(record.ReplacedDropId);
                if (drop != null && drop.State == DropState.Active)
                {
                    // Still lying there: the same instance comes back
                    // and the drop leaves the world.
                    drop.State = DropState.Removed;
                    recipient.SetWeapon(entry.Slot, drop.Weapon);
                    done.RemovedDropId = drop.DropId;
                }
                else if (entry.Slot == EquipmentSlot.Sidearm)
                {
                    // Taken (or never existed): a fresh starting
                    // pistol, never a copy of the taken instance.
                    recipient.Sidearm = CreateWeapon(ItemIds.StartingPistol);
                }
                // Primary taken or never replaced: the slot stays empty.
            }
            record.Refunded = true;
            int before = payer.Credits;
            payer.Credits += record.PricePaid;
            if (context.CreditsCap > 0)
                payer.Credits = Math.Min(context.CreditsCap, payer.Credits);
            done.CreditsDelta = payer.Credits - before;
            return done;
        }

        private static PurchaseRecord LatestRecord(PlayerState payer,
            int recipientPlayerId, string itemId, int roundNumber)
        {
            for (int i = payer.Purchases.Count - 1; i >= 0; i--)
            {
                PurchaseRecord r = payer.Purchases[i];
                // -1 is a pre-gift record: the payer themself received it.
                bool recipientMatches =
                    r.RecipientPlayerId == recipientPlayerId ||
                    (r.RecipientPlayerId < 0 &&
                     recipientPlayerId == payer.PlayerId);
                if (!r.Refunded && recipientMatches &&
                    r.ItemId == itemId && r.RoundNumber == roundNumber)
                    return r;
            }
            return null;
        }

        /// <summary>True when the payer holds a live gift record for
        /// this recipient+item whose instance the recipient still
        /// wears - the shop's right-click then refunds instead of
        /// buying a second copy.</summary>
        public bool HasRefundableGift(PlayerState payer,
            PlayerState recipient, string itemId, int roundNumber)
        {
            if (payer == null || recipient == null) return false;
            BuyCatalog.Entry entry = Catalog.Find(itemId);
            if (entry == null) return false;
            PurchaseRecord record = LatestRecord(payer,
                recipient.PlayerId, itemId, roundNumber);
            return record != null &&
                   RecordStillEquipped(recipient, entry, record);
        }

        private static bool RecordStillEquipped(PlayerState player,
            BuyCatalog.Entry entry, PurchaseRecord record)
        {
            if (record.IsArmor)
                return player.Armor == record.ArmorBought;
            WeaponInstance worn = player.WeaponIn(entry.Slot);
            return worn != null &&
                   worn.InstanceId == record.PurchasedInstanceId;
        }

        // ---- drops ------------------------------------------------------

        public DroppedWeapon FindDrop(long dropId)
        {
            if (dropId == 0) return null;
            for (int i = 0; i < Drops.Count; i++)
                if (Drops[i].DropId == dropId) return Drops[i];
            return null;
        }

        public List<DroppedWeapon> ActiveDrops()
        {
            List<DroppedWeapon> list = new List<DroppedWeapon>();
            for (int i = 0; i < Drops.Count; i++)
                if (Drops[i].State == DropState.Active) list.Add(Drops[i]);
            return list;
        }

        public DroppedWeapon AddDrop(WeaponInstance weapon,
            EquipmentSlot slot, int originPlayerId, int roundNumber,
            Vector3 position, bool fromPurchase)
        {
            int active = 0;
            for (int i = 0; i < Drops.Count; i++)
                if (Drops[i].State == DropState.Active) active++;
            if (MaxActiveDrops > 0 && active >= MaxActiveDrops)
                for (int i = 0; i < Drops.Count; i++)
                    if (Drops[i].State == DropState.Active)
                    {
                        Drops[i].State = DropState.Removed;
                        break;
                    }
            DroppedWeapon drop = new DroppedWeapon
            {
                DropId = _nextDropId++,
                Weapon = weapon,
                Slot = slot,
                OriginPlayerId = originPlayerId,
                RoundNumber = roundNumber,
                Position = position,
                FromPurchase = fromPurchase
            };
            Drops.Add(drop);
            return drop;
        }

        /// <summary>Interact pickup: the dropped instance, ammunition
        /// and all, goes into its slot and whatever was there falls at
        /// the same spot. The taken drop stays in the ledger as
        /// PickedUp so a later refund cannot resurrect it.</summary>
        public LoadoutTransaction TryPickup(PlayerState player, long dropId,
            int roundNumber)
        {
            DroppedWeapon drop = FindDrop(dropId);
            if (drop == null || drop.State != DropState.Active)
                return LoadoutTransaction.Fail(
                    TransactionResult.DropNotActive, "");
            if (!player.Alive)
                return LoadoutTransaction.Fail(
                    TransactionResult.PlayerDead, drop.Weapon.WeaponId);
            WeaponInstance replaced = player.WeaponIn(drop.Slot);
            player.SetWeapon(drop.Slot, drop.Weapon);
            drop.State = DropState.PickedUp;
            LoadoutTransaction done = new LoadoutTransaction
            {
                Result = TransactionResult.Done,
                ItemId = drop.Weapon.WeaponId,
                RemovedDropId = drop.DropId
            };
            if (replaced != null)
                done.CreatedDropId = AddDrop(replaced, drop.Slot,
                    player.PlayerId, roundNumber, drop.Position,
                    false).DropId;
            return done;
        }

        /// <summary>Voluntary drop of a gun slot (G in a match). The
        /// knife and the device never come through here. The starting
        /// pistol CAN be dropped for a team-mate; the slot stays empty
        /// until a pickup, and EnsureBasics reissues one next round if
        /// the player survives - death drops still exclude it, so a
        /// corpse never leaves a free pistol.</summary>
        public DroppedWeapon DropEquipped(PlayerState player,
            EquipmentSlot slot, int roundNumber, Vector3 position)
        {
            if (slot != EquipmentSlot.Primary &&
                slot != EquipmentSlot.Sidearm)
                return null;
            WeaponInstance weapon = player.WeaponIn(slot);
            if (weapon == null || weapon.WeaponId == ItemIds.Knife)
                return null;
            player.SetWeapon(slot, null);
            return AddDrop(weapon, slot, player.PlayerId, roundNumber,
                position, false);
        }

        /// <summary>Death drops: primary and bought sidearm fall with
        /// their ammunition; the starting pistol and knife do not. The
        /// gun slots end empty either way - the next round's reset
        /// decides what a dead player is reissued.</summary>
        public List<DroppedWeapon> DropOnDeath(PlayerState player,
            int roundNumber, Vector3 position)
        {
            List<DroppedWeapon> fallen = new List<DroppedWeapon>();
            if (player.Primary != null)
                fallen.Add(AddDrop(player.Primary, EquipmentSlot.Primary,
                    player.PlayerId, roundNumber, position, false));
            if (player.Sidearm != null &&
                player.Sidearm.WeaponId != ItemIds.StartingPistol &&
                (DeathDropsBothGuns || fallen.Count == 0))
                fallen.Add(AddDrop(player.Sidearm, EquipmentSlot.Sidearm,
                    player.PlayerId, roundNumber, position, false));
            player.Primary = null;
            player.Sidearm = null;
            return fallen;
        }

        /// <summary>Round reset: the ground is swept and the ledger
        /// starts empty, so no drop id from an earlier round resolves.</summary>
        public void ClearDrops()
        {
            Drops.Clear();
        }
    }
}
