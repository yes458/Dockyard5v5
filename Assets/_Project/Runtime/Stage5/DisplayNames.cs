using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Maps;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// The one bridge from internal ids to player-visible text. Internal
    /// ids (WeaponIds / ItemIds / "Dockyard" / enum names) are save data,
    /// asset names and simulation identity, so they never change and
    /// never reach the screen; everything a player reads goes
    /// id -&gt; localization key here -&gt; text in the JSON tables.
    ///
    /// The weapon display names are original dockyard names, deliberately
    /// not any other game's: Vandal=Anchor Rifle, Phantom=Mistlane Rifle,
    /// Operator=Beacon Bolt Rifle, Ghost=Tide Pistol,
    /// Sheriff=Harbor Revolver, Knife=Mooring Claw,
    /// StartingPistol=Duty Pistol, and the device is the Pulse Core.
    /// Patch v2 adds Thorn SMG, Nightwatch SMG, Anvil Machine Gun,
    /// Stormeye Machine Gun, Mast Rifle and Twinborn Rifle.
    /// An EditMode test asserts none of the internal names appear in
    /// either language's display strings.
    ///
    /// Extending: add the id/key row here and the key to BOTH JSON
    /// tables. An unmapped id returns a null key and the *Name helpers
    /// fall back to the id itself, logged by Localization only when a
    /// key exists but the text does not - an unmapped id is a code bug
    /// the tests catch for every id the game ships.
    /// </summary>
    public static class DisplayNames
    {
        private static readonly Dictionary<string, string> WeaponKeys =
            new Dictionary<string, string>
            {
                { WeaponIds.Vandal, "weapon.vandal" },
                { WeaponIds.Phantom, "weapon.phantom" },
                { WeaponIds.Operator, "weapon.operator" },
                { WeaponIds.Ghost, "weapon.ghost" },
                { WeaponIds.Sheriff, "weapon.sheriff" },
                { WeaponIds.Knife, "weapon.knife" },
                { WeaponIds.StartingPistol, "weapon.starting_pistol" },
                // Patch v2: original dockyard names, never the internal
                // ids (Thorn/Nightwatch/Anvil/Stormeye/Mast/Twinborn).
                { WeaponIds.Stinger, "weapon.stinger" },
                { WeaponIds.Spectre, "weapon.spectre" },
                { WeaponIds.Ares, "weapon.ares" },
                { WeaponIds.Odin, "weapon.odin" },
                { WeaponIds.Marshal, "weapon.marshal" },
                { WeaponIds.Outlaw, "weapon.outlaw" },
            };

        private static readonly Dictionary<string, string> ItemKeys =
            new Dictionary<string, string>
            {
                { ItemIds.LightArmor, "item.light_armor" },
                { ItemIds.HeavyArmor, "item.heavy_armor" },
            };

        private static readonly Dictionary<string, string> MapKeys =
            new Dictionary<string, string>
            {
                { "Dockyard", "map.dockyard" },
                { "Range", "map.range" },
                { "MovementRange", "map.movement_range" },
                { "Movement_Range", "map.movement_range" },
            };

        private static readonly Dictionary<string, string> ModeKeys =
            new Dictionary<string, string>
            {
                { "Match", "mode.match" },
                { "Range", "mode.range" },
                { "Clicking", "mode.clicking" },
                { "Tracking", "mode.tracking" },
                { "Peek", "mode.peek" },
                { "Duel", "mode.duel" },
                { "FreePractice", "mode.free_practice" },
                { "BotRange", "mode.bot_range" },
                { "WeaponViewer", "mode.weapon_viewer" },
                { "Benchmark", "mode.benchmark" },
            };

        // Indexed by MapRegion; the enum is append-only map data.
        private static readonly string[] RegionKeys =
        {
            "region.atk_spawn", "region.atk_yard", "region.a_long",
            "region.a_short", "region.site_a", "region.mid",
            "region.mid_link", "region.b_short", "region.b_tunnel",
            "region.site_b", "region.def_yard", "region.def_spawn"
        };

        // Indexed by BindableAction (append-only, see KeyBindings).
        private static readonly string[] ActionKeys =
        {
            "action.forward", "action.back", "action.left", "action.right",
            "action.jump", "action.crouch", "action.walk", "action.reload",
            "action.slot_primary", "action.slot_sidearm", "action.slot_knife",
            "action.cycle_primary", "action.cycle_sidearm",
            "action.place_target", "action.remove_last_target",
            "action.clear_targets", "action.distance_down",
            "action.distance_up", "action.size_down", "action.size_up",
            "action.speed_down", "action.speed_up", "action.inspect",
            "action.slot_spike", "action.drop_spike", "action.drop_weapon",
            "action.previous_weapon"
        };

        public static string WeaponKey(string weaponId)
        {
            string key;
            return weaponId != null && WeaponKeys.TryGetValue(weaponId, out key)
                ? key : null;
        }

        /// <summary>Weapons and armour in one call, for the buy menu and
        /// kill feed, which hold ItemIds.</summary>
        public static string ItemKey(string itemId)
        {
            string key = WeaponKey(itemId);
            if (key != null) return key;
            return itemId != null && ItemKeys.TryGetValue(itemId, out key)
                ? key : null;
        }

        public static string MapKey(string mapId)
        {
            string key;
            return mapId != null && MapKeys.TryGetValue(mapId, out key)
                ? key : null;
        }

        public static string ModeKey(string modeId)
        {
            string key;
            return modeId != null && ModeKeys.TryGetValue(modeId, out key)
                ? key : null;
        }

        public static string ModeKey(TrainingModeId mode)
        {
            return ModeKey(mode.ToString());
        }

        public static string RegionKey(MapRegion region)
        {
            int index = (int)region;
            return index >= 0 && index < RegionKeys.Length
                ? RegionKeys[index] : "region.unknown";
        }

        public static string ActionKey(BindableAction action)
        {
            int index = (int)action;
            return index >= 0 && index < ActionKeys.Length
                ? ActionKeys[index] : null;
        }

        public static string SideKey(MatchSide side)
        {
            return side == MatchSide.Attack ? "side.attack" : "side.defense";
        }

        public static string TeamKey(MatchTeam team)
        {
            return team == MatchTeam.Alpha ? "side.alpha" : "side.bravo";
        }

        public static string WeaponName(string weaponId)
        {
            return TextOrId(WeaponKey(weaponId), weaponId);
        }

        public static string WeaponDescription(string weaponId)
        {
            string key = WeaponKey(weaponId);
            return key == null ? "" : Localization.Get(key + ".desc");
        }

        public static string ItemName(string itemId)
        {
            return TextOrId(ItemKey(itemId), itemId);
        }

        public static string MapName(string mapId)
        {
            return TextOrId(MapKey(mapId), mapId);
        }

        public static string ModeName(string modeId)
        {
            return TextOrId(ModeKey(modeId), modeId);
        }

        public static string ModeName(TrainingModeId mode)
        {
            return TextOrId(ModeKey(mode), mode.ToString());
        }

        public static string RegionName(MapRegion region)
        {
            return Localization.Get(RegionKey(region));
        }

        public static string ActionName(BindableAction action)
        {
            return TextOrId(ActionKey(action), action.ToString());
        }

        public static string SideName(MatchSide side)
        {
            return Localization.Get(SideKey(side));
        }

        public static string TeamName(MatchTeam team)
        {
            return Localization.Get(TeamKey(team));
        }

        /// <summary>Every key this class can hand out, for the Editor
        /// check and tests. Allocates; not a hot path.</summary>
        public static List<string> AllKeys()
        {
            List<string> keys = new List<string>();
            keys.AddRange(WeaponKeys.Values);
            foreach (string key in WeaponKeys.Values) keys.Add(key + ".desc");
            keys.AddRange(ItemKeys.Values);
            keys.AddRange(MapKeys.Values);
            keys.AddRange(ModeKeys.Values);
            keys.AddRange(RegionKeys);
            keys.Add("region.unknown");
            keys.AddRange(ActionKeys);
            keys.Add("side.attack");
            keys.Add("side.defense");
            keys.Add("side.alpha");
            keys.Add("side.bravo");
            return keys;
        }

        private static string TextOrId(string key, string id)
        {
            if (key != null) return Localization.Get(key);
            return id ?? "";
        }
    }
}
