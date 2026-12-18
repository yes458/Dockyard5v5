using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Loadout
{
    /// <summary>
    /// The shop table and the one home of prices, slots and ammunition
    /// capacities for the match. MatchConfig owns the format and the
    /// timers, EconomyConfig owns the money that flows in, this asset
    /// owns what money buys - a number appears in exactly one of the
    /// three. The stage 1 price fields still serialized on MatchConfig
    /// are legacy: the Editor migration copies them here once when the
    /// catalog asset is first generated, and stage 2 logic never reads
    /// them again.
    ///
    /// Magazine sizes match the six Runtime weapon assets as checked
    /// 2026-12-16 (25/30/5/13/6, knife 0); the Runtime adapter must
    /// assert catalog and WeaponData agree instead of trusting either.
    /// Reserve ammunition is the specification's starting table
    /// (Vandal 50, Phantom 60, Sheriff 24, Ghost 39, Operator 10),
    /// still awaiting the parallel rules check, so it is data here and
    /// a correction is an asset edit, not a code change. The starting
    /// pistol has no WeaponData yet; 12/36 is a configurable placeholder
    /// for the integration task to settle with its asset, at price 0
    /// and never in the shop.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Buy Catalog",
        fileName = "BuyCatalog")]
    public sealed class BuyCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string ItemId = "";
            public string DisplayName = "";
            public BuyCategory Category;
            public EquipmentSlot Slot;
            public int Price;
            public bool InShop = true;
            [Tooltip("Weapons only. Must agree with the WeaponData asset.")]
            public int MagazineSize;
            [Tooltip("Reserve rounds a fresh weapon carries.")]
            public int ReserveAmmo;
            [Tooltip("Armour entries only.")]
            public ArmorKind Armor;
            public int ArmorValue;
            [Tooltip("Buy-menu shortcut key label, empty for none. " +
                     "Runtime maps the label to a real key.")]
            public string Shortcut = "";
            public int SortOrder;

            public bool IsArmor { get { return Slot == EquipmentSlot.Armor; } }
            public bool IsWeapon
            {
                get
                {
                    return Slot == EquipmentSlot.Primary ||
                           Slot == EquipmentSlot.Sidearm ||
                           Slot == EquipmentSlot.Melee;
                }
            }
        }

        public List<Entry> Entries = DefaultEntries();

        [Header("Armour rules")]
        [Tooltip("Percent of a hit armour absorbs while it has points " +
                 "left. Runtime DamageCalculator carries the same 66 " +
                 "for the ranges; the adapter asserts they agree.")]
        public int ArmorAbsorptionPercent = 66;
        [Tooltip("A light vest CARRIED from an earlier round discounts " +
                 "heavy to the difference. OFF by the rules check: no " +
                 "source supports a cross-round upgrade discount, so " +
                 "carried light pays the full heavy price. Light bought " +
                 "this same buy phase always nets out (pay the difference, " +
                 "refunds unwind in order) - that is refund arithmetic, " +
                 "not an upgrade discount. On restores the original " +
                 "specification default.")]
        public bool LightToHeavyPaysDifferenceOnly = false;
        [Tooltip("A damaged vest may be bought again at full price to " +
                 "restore it. Off means damaged armour is kept as is.")]
        public bool AllowDamagedArmorRepurchase = true;
        [Tooltip("Wearing heavy armour, even battered, blocks buying " +
                 "light. A downgrade is never a repair.")]
        public bool HeavyBlocksLight = true;

        public Entry Find(string itemId)
        {
            if (Entries == null || string.IsNullOrEmpty(itemId)) return null;
            for (int i = 0; i < Entries.Count; i++)
                if (Entries[i] != null && Entries[i].ItemId == itemId)
                    return Entries[i];
            return null;
        }

        public int PriceOf(string itemId)
        {
            Entry entry = Find(itemId);
            return entry != null ? entry.Price : 0;
        }

        /// <summary>Full points of an armour kind, from the catalog so
        /// a tuned vest is tuned in one place.</summary>
        public int ArmorPoints(ArmorKind kind)
        {
            if (kind == ArmorKind.None || Entries == null) return 0;
            for (int i = 0; i < Entries.Count; i++)
                if (Entries[i] != null && Entries[i].IsArmor &&
                    Entries[i].Armor == kind)
                    return Entries[i].ArmorValue;
            return 0;
        }

        /// <summary>Shop entries of one category in display order. A
        /// fresh list: buy-menu drawing, never a hot path.</summary>
        public List<Entry> ShopEntries(BuyCategory category)
        {
            List<Entry> list = new List<Entry>();
            if (Entries != null)
                for (int i = 0; i < Entries.Count; i++)
                    if (Entries[i] != null && Entries[i].InShop &&
                        Entries[i].Category == category)
                        list.Add(Entries[i]);
            list.Sort(delegate(Entry a, Entry b)
            {
                return a.SortOrder.CompareTo(b.SortOrder);
            });
            return list;
        }

        /// <summary>Cheapest rifle in the shop; the bot planner derives
        /// its full-buy thresholds from this plus armour instead of
        /// restating 3300/3900 as magic numbers.</summary>
        public int CheapestRiflePrice
        {
            get
            {
                int best = int.MaxValue;
                if (Entries != null)
                    for (int i = 0; i < Entries.Count; i++)
                        if (Entries[i] != null && Entries[i].InShop &&
                            Entries[i].Category == BuyCategory.Rifle)
                            best = Math.Min(best, Entries[i].Price);
                return best == int.MaxValue ? 0 : best;
            }
        }

        public List<string> Problems()
        {
            List<string> problems = new List<string>();
            if (Entries == null || Entries.Count == 0)
            {
                problems.Add("catalog is empty");
                return problems;
            }
            string[] required =
            {
                ItemIds.StartingPistol, ItemIds.Ghost, ItemIds.Sheriff,
                ItemIds.Vandal, ItemIds.Phantom, ItemIds.Operator,
                ItemIds.Knife, ItemIds.LightArmor, ItemIds.HeavyArmor
            };
            for (int i = 0; i < required.Length; i++)
                if (Find(required[i]) == null)
                    problems.Add("missing entry " + required[i]);
            for (int i = 0; i < Entries.Count; i++)
            {
                Entry e = Entries[i];
                if (e == null) { problems.Add("null entry " + i); continue; }
                if (string.IsNullOrEmpty(e.ItemId))
                    problems.Add("entry " + i + " has no id");
                for (int j = i + 1; j < Entries.Count; j++)
                    if (Entries[j] != null && Entries[j].ItemId == e.ItemId)
                        problems.Add("duplicate id " + e.ItemId);
                if (e.Price < 0) problems.Add(e.ItemId + " has a negative price");
                if (e.IsWeapon && e.Slot != EquipmentSlot.Melee &&
                    e.MagazineSize <= 0)
                    problems.Add(e.ItemId + " has no magazine");
                if (e.ReserveAmmo < 0)
                    problems.Add(e.ItemId + " has negative reserve ammo");
                if (e.IsArmor && (e.Armor == ArmorKind.None || e.ArmorValue <= 0))
                    problems.Add(e.ItemId + " is armour without points");
            }
            Entry starting = Find(ItemIds.StartingPistol);
            if (starting != null && (starting.InShop || starting.Price != 0))
                problems.Add("the starting pistol is free and not in the shop");
            if (ArmorAbsorptionPercent < 0 || ArmorAbsorptionPercent > 100)
                problems.Add("armour absorption must be a percent");
            return problems;
        }

        /// <summary>A fresh catalog with the specification defaults, for
        /// the Editor asset generator and for tests. The generator may
        /// then copy the legacy stage 1 prices over it once; see
        /// MatchConfigMigration in the Match assembly.</summary>
        public static BuyCatalog CreateDefault()
        {
            BuyCatalog catalog = CreateInstance<BuyCatalog>();
            catalog.ApplyDefaults();
            return catalog;
        }

        public void ApplyDefaults()
        {
            Entries = DefaultEntries();
            ArmorAbsorptionPercent = 66;
            LightToHeavyPaysDifferenceOnly = false;
            AllowDamagedArmorRepurchase = true;
            HeavyBlocksLight = true;
        }

        public static List<Entry> DefaultEntries()
        {
            return new List<Entry>
            {
                Weapon(ItemIds.StartingPistol, "Starting Pistol",
                    BuyCategory.NotForSale, EquipmentSlot.Sidearm, 0, false,
                    12, 36, "", 0),
                Weapon(ItemIds.Ghost, "Ghost", BuyCategory.Sidearm,
                    EquipmentSlot.Sidearm, 500, true, 13, 39, "1", 10),
                Weapon(ItemIds.Sheriff, "Sheriff", BuyCategory.Sidearm,
                    EquipmentSlot.Sidearm, 800, true, 6, 24, "2", 11),
                Weapon(ItemIds.Vandal, "Vandal", BuyCategory.Rifle,
                    EquipmentSlot.Primary, 2900, true, 25, 50, "3", 20),
                Weapon(ItemIds.Phantom, "Phantom", BuyCategory.Rifle,
                    EquipmentSlot.Primary, 2900, true, 30, 60, "4", 21),
                Weapon(ItemIds.Operator, "Operator", BuyCategory.Sniper,
                    EquipmentSlot.Primary, 4700, true, 5, 10, "5", 30),
                Weapon(ItemIds.Knife, "Knife", BuyCategory.NotForSale,
                    EquipmentSlot.Melee, 0, false, 0, 0, "", 40),
                new Entry
                {
                    ItemId = ItemIds.LightArmor, DisplayName = "Light Armor",
                    Category = BuyCategory.Armor, Slot = EquipmentSlot.Armor,
                    Price = 400, InShop = true, Armor = ArmorKind.Light,
                    ArmorValue = 25, Shortcut = "6", SortOrder = 50
                },
                new Entry
                {
                    ItemId = ItemIds.HeavyArmor, DisplayName = "Heavy Armor",
                    Category = BuyCategory.Armor, Slot = EquipmentSlot.Armor,
                    Price = 1000, InShop = true, Armor = ArmorKind.Heavy,
                    ArmorValue = 50, Shortcut = "7", SortOrder = 51
                }
            };
        }

        private static Entry Weapon(string id, string name,
            BuyCategory category, EquipmentSlot slot, int price, bool inShop,
            int magazine, int reserve, string shortcut, int sortOrder)
        {
            return new Entry
            {
                ItemId = id, DisplayName = name, Category = category,
                Slot = slot, Price = price, InShop = inShop,
                MagazineSize = magazine, ReserveAmmo = reserve,
                Shortcut = shortcut, SortOrder = sortOrder
            };
        }
    }
}
