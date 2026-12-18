using System;
using UnityEngine;

namespace FpsTraining.Loadout
{
    /// <summary>
    /// Shared vocabulary for the stage 2 match loadout, deliberately
    /// free of Runtime, Maps and weapon assets. A weapon is known here
    /// only by its stable string id; the Runtime adapter resolves that
    /// id to its WeaponData asset, viewmodel and sounds. That decoupling
    /// is what lets purchase, refund, drop and economy logic run (and
    /// be tested) without a scene, and it means the catalog can never
    /// hold a WeaponData reference. All names and numbers are original
    /// configuration for this project; nothing is copied from any
    /// shipped game's assets.
    ///
    /// A team is the persistent roster (Alpha never becomes Bravo);
    /// a side is what that roster is playing this half. Score, loss
    /// streaks and statistics hang off the team, spawns and the device
    /// hang off the side, and keeping the two apart is what makes a
    /// half-time swap a side flip instead of a roster rewrite.
    /// </summary>
    public enum MatchTeam
    {
        Alpha = 0,
        Bravo = 1
    }

    public enum MatchSide
    {
        Attack = 0,
        Defense = 1
    }

    public static class MatchSides
    {
        public static MatchSide Other(MatchSide side)
        {
            return side == MatchSide.Attack
                ? MatchSide.Defense : MatchSide.Attack;
        }

        public static MatchTeam Other(MatchTeam team)
        {
            return team == MatchTeam.Alpha
                ? MatchTeam.Bravo : MatchTeam.Alpha;
        }
    }

    /// <summary>Where a piece of equipment lives on a player. Device is
    /// the stage 3 explosive slot, present as a flag on PlayerState so
    /// the HUD and scoreboard can reserve the space now.</summary>
    public enum EquipmentSlot
    {
        None = 0,
        Primary = 1,
        Sidearm = 2,
        Melee = 3,
        Device = 4,
        Armor = 5
    }

    /// <summary>Buy menu columns, in display order. NotForSale entries
    /// (the starting pistol, the knife) still live in the catalog so
    /// ammo and slot data have exactly one home.</summary>
    public enum BuyCategory
    {
        Sidearm = 0,
        Rifle = 1,
        Sniper = 2,
        Armor = 3,
        NotForSale = 4,
        // Patch v2 appended; serialized values above unchanged.
        Smg = 5,
        Heavy = 6
    }

    /// <summary>Armour kinds for the match. Runtime has its own
    /// ArmorTier for the training ranges with the same 0/1/2 values;
    /// this assembly may not reference Runtime, so the adapter casts
    /// by value and the values must never drift apart.</summary>
    public enum ArmorKind
    {
        None = 0,
        Light = 1,
        Heavy = 2
    }

    /// <summary>The stable weapon and item ids. These strings are the
    /// contract between the catalog asset, saved match JSON and the
    /// Runtime WeaponData adapter; renaming one is a save break.</summary>
    public static class ItemIds
    {
        public const string StartingPistol = "StartingPistol";
        public const string Ghost = "Ghost";
        public const string Sheriff = "Sheriff";
        public const string Vandal = "Vandal";
        public const string Phantom = "Phantom";
        public const string Operator = "Operator";
        public const string Knife = "Knife";
        public const string LightArmor = "LightArmor";
        public const string HeavyArmor = "HeavyArmor";
        // Patch v2 weapons (internal ids; display names are original).
        public const string Stinger = "Stinger";
        public const string Spectre = "Spectre";
        public const string Ares = "Ares";
        public const string Odin = "Odin";
        public const string Marshal = "Marshal";
        public const string Outlaw = "Outlaw";
    }

    /// <summary>
    /// One physical weapon: an id plus the rounds actually in it.
    /// Instance identity matters - a refund is only legal while the
    /// exact instance bought is still equipped, and a dropped weapon
    /// carries its own half-empty magazine to whoever picks it up -
    /// so this is a class, instances are never cloned by the logic,
    /// and InstanceId is allocated by the owning LoadoutService so a
    /// seeded match hands out the same ids every run.
    /// </summary>
    [Serializable]
    public sealed class WeaponInstance
    {
        public long InstanceId;
        public string WeaponId = "";
        public int Magazine;
        public int Reserve;

        public WeaponInstance() { }

        public WeaponInstance(long instanceId, string weaponId,
            int magazine, int reserve)
        {
            InstanceId = instanceId;
            WeaponId = weaponId;
            Magazine = magazine;
            Reserve = reserve;
        }

        public int TotalRounds { get { return Magazine + Reserve; } }

        public override string ToString()
        {
            return WeaponId + "#" + InstanceId + " " + Magazine + "/" +
                   Reserve;
        }
    }

    public enum DropState
    {
        /// <summary>On the ground, can be picked up.</summary>
        Active = 0,
        /// <summary>Taken by somebody. Kept in the ledger so a refund
        /// can prove the replaced weapon is gone instead of copying
        /// it back into existence.</summary>
        PickedUp = 1,
        /// <summary>Removed by a refund restore or a round reset.</summary>
        Removed = 2
    }

    /// <summary>A weapon lying in the world. Position is plain data the
    /// caller supplies (the buyer's feet, the corpse); the Runtime drop
    /// pool mirrors Active drops into GameObjects and never invents a
    /// drop of its own.</summary>
    public sealed class DroppedWeapon
    {
        public long DropId;
        public WeaponInstance Weapon;
        public EquipmentSlot Slot;
        public int OriginPlayerId = -1;
        public int RoundNumber;
        public Vector3 Position;
        public DropState State = DropState.Active;
        /// <summary>True when this drop exists because a purchase
        /// replaced the weapon; only such drops can be restored by a
        /// refund, and only while still Active.</summary>
        public bool FromPurchase;
    }

    /// <summary>What the buy menu should draw for one item and one
    /// player, and what a purchase attempt would do. Refundable wins
    /// over Equipped: an item bought this buy phase shows its refund.</summary>
    public enum BuyStatus
    {
        Purchasable = 0,
        InsufficientCredits = 1,
        Equipped = 2,
        Refundable = 3,
        /// <summary>Legal item, illegal right now (heavy armour blocks
        /// light, damaged armour repurchase switched off, dead).</summary>
        Blocked = 4,
        NotInShop = 5,
        UnknownItem = 6
    }

    public enum BuyBlockReason
    {
        None = 0,
        PlayerDead = 1,
        HeavyArmorEquipped = 2,
        DamagedArmorRepurchaseDisabled = 3,
        AlreadyFullArmor = 4,
        SameWeaponEquipped = 5,
        NotForSale = 6
    }

    /// <summary>One priced offer. Price is the effective price for this
    /// player right now (the light-to-heavy difference, zero under
    /// unlimited credits), never just the catalog sticker.</summary>
    public struct BuyOffer
    {
        public string ItemId;
        public BuyStatus Status;
        public BuyBlockReason Reason;
        public int Price;
        /// <summary>Credits a refund of this item would return, when
        /// Status is Refundable; otherwise 0.</summary>
        public int RefundAmount;
    }

    /// <summary>
    /// The circumstances of a purchase the catalog cannot know: which
    /// round's buy phase this is (refunds are same-round only), the
    /// credit cap the economy owns (0 or less means no cap here) and
    /// whether the match setting made credits unlimited. Under
    /// unlimited credits the recorded price paid is 0, so refunding
    /// can never farm credits.
    /// </summary>
    public struct BuyContext
    {
        public int RoundNumber;
        public int CreditsCap;
        public bool UnlimitedCredits;

        public BuyContext(int roundNumber, int creditsCap,
            bool unlimitedCredits)
        {
            RoundNumber = roundNumber;
            CreditsCap = creditsCap;
            UnlimitedCredits = unlimitedCredits;
        }
    }

    public enum TransactionResult
    {
        Done = 0,
        UnknownItem = 1,
        NotInShop = 2,
        InsufficientCredits = 3,
        Equipped = 4,
        Blocked = 5,
        PlayerDead = 6,
        /// <summary>Refund asked for something not bought this round.</summary>
        NothingToRefund = 7,
        /// <summary>The bought instance is no longer equipped (dropped,
        /// replaced or in somebody else's hands).</summary>
        NotEquippedAnymore = 8,
        DropNotActive = 9
    }

    /// <summary>Outcome of a buy, refund or pickup, with the drop the
    /// Runtime pool should now show (or stop showing). DropId 0 means
    /// no drop was created.</summary>
    public struct LoadoutTransaction
    {
        public TransactionResult Result;
        public string ItemId;
        public int CreditsDelta;
        public long CreatedDropId;
        public long RemovedDropId;

        public bool Success { get { return Result == TransactionResult.Done; } }

        public static LoadoutTransaction Fail(TransactionResult result,
            string itemId)
        {
            return new LoadoutTransaction
            {
                Result = result, ItemId = itemId
            };
        }
    }

    /// <summary>
    /// One refundable purchase. Weapons remember the instance bought
    /// and the drop the replaced weapon became; armour remembers the
    /// exact kind and value worn before, so a refund restores a
    /// battered 7-point light vest, not a fresh one. Records stay in
    /// the player's list for the round so a chain (buy rifle, buy
    /// sniper over it, refund sniper, refund rifle) unwinds in order.
    /// </summary>
    public sealed class PurchaseRecord
    {
        /// <summary>Unique per purchase in the match. A record refunds
        /// at most once (Refunded), so a repeated or raced refund call
        /// finds nothing instead of paying twice.</summary>
        public long TransactionId;
        /// <summary>Who received the item. -1 on records written before
        /// gift purchases existed means the payer themself; a gift
        /// record lives in the PAYER's list (refund returns to the
        /// payer) while the instance lives on the recipient, so
        /// RecordStillEquipped must be judged on the recipient.</summary>
        public int RecipientPlayerId = -1;
        public int RoundNumber;
        public string ItemId = "";
        public int PricePaid;
        public bool IsArmor;
        public long PurchasedInstanceId;
        public long ReplacedDropId;
        public ArmorKind ArmorBefore;
        public int ArmorValueBefore;
        public ArmorKind ArmorBought;
        public bool Refunded;
    }
}
