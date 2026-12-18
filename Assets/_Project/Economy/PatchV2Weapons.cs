using FpsTraining.Loadout;

namespace FpsTraining.Economy
{
    /// <summary>
    /// What remains of the patch-v2 weapon set after the b19 repair
    /// round removed the six primaries (Stinger/Spectre/Ares/Odin/
    /// Marshal/Outlaw) from the catalog, the match weapon array and
    /// the shop. The ids themselves survive as ItemIds/WeaponIds
    /// constants, display names and localization keys for save
    /// compatibility only; anti-resurrection tests pin that no
    /// catalog or match array contains them.
    ///
    /// Only the equipment score survives here: gift ranking still
    /// needs "how well equipped is this player already" and that
    /// question outlived the weapons it was written for.
    /// </summary>
    public static class PatchV2Items
    {
        /// <summary>How well equipped a player already is, for gift
        /// ranking (worst first): primary price dominates, armour
        /// points break ties. A kept rifle is never "worse" than a
        /// bare pistol round purse.</summary>
        public static int EquipmentScore(BuyCatalog catalog,
            PlayerState player)
        {
            if (player == null) return 0;
            int score = player.ArmorValue * 10;
            if (player.Primary != null && catalog != null)
                score += catalog.PriceOf(player.Primary.WeaponId);
            else if (player.Sidearm != null && catalog != null)
                score += catalog.PriceOf(player.Sidearm.WeaponId) / 4;
            return score;
        }
    }
}
