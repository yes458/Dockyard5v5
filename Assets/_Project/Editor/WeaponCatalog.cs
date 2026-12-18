using System;
using UnityEditor;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// The six weapons, loaded from their ScriptableObject assets under
    /// Config - and only loaded. The assets are the tuning: damage
    /// staircase, fire rate, magazine, reload, equip, spread and the
    /// version-4 recoil step patterns all live there, in version control beside
    /// the code, and no editor code restates, generates or migrates any of
    /// it. That is deliberate. A generator that also knows the numbers is
    /// a second copy that can disagree with the asset the game actually
    /// plays, and a migration that re-applies fields to an existing asset
    /// can quietly overwrite the one place the truth was supposed to be.
    ///
    /// So a missing asset is an error, thrown here with its path, never a
    /// freshly invented weapon with default (empty, zero) fields. Tune a
    /// weapon by editing its asset; restore a deleted one from version
    /// control.
    ///
    /// Order matters to the scene builder's viewmodels and is also the cycle
    /// order: Vandal, Phantom, Operator, Ghost, Sheriff, Knife.
    ///
    /// The starting pistol (match stage 2) is a seventh asset loaded
    /// separately and appended, never inserted: CreateAll still returns
    /// exactly the six Stage2Validation, the range cycle, the bot
    /// settings (6 is WeaponRandom) and the viewmodel presentations are
    /// built on, and a match scene wires CreateMatchWeapons instead.
    /// </summary>
    internal static class WeaponCatalog
    {
        private static readonly string[] Names =
        {
            "Vandal", "Phantom", "Operator", "Ghost", "Sheriff", "Knife"
        };

        /// <summary>The name is historical (it once created what was
        /// missing); it loads the six assets or throws.</summary>
        public static WeaponData[] CreateAll(string root)
        {
            WeaponData[] weapons = new WeaponData[Names.Length];
            for (int i = 0; i < Names.Length; i++)
            {
                string path = root + "/Config/" + Names[i] + ".asset";
                weapons[i] = AssetDatabase.LoadAssetAtPath<WeaponData>(path);
                if (weapons[i] == null)
                    throw new InvalidOperationException(
                        "Weapon asset missing: " + path + ". The asset is the " +
                        "only copy of this weapon's tuning; restore it from " +
                        "version control instead of generating a replacement.");
            }
            return weapons;
        }

        private static WeaponData Load(string root, string name)
        {
            string path = root + "/Config/" + name + ".asset";
            WeaponData weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(path);
            if (weapon == null)
                throw new InvalidOperationException(
                    "Weapon asset missing: " + path + ". The asset is the " +
                    "only copy of this weapon's tuning; restore it from " +
                    "version control instead of generating a replacement.");
            return weapon;
        }

        /// <summary>The original simplified starting pistol, or a throw
        /// with its path - a match must not quietly start everybody on
        /// the Ghost because an asset went missing.</summary>
        public static WeaponData LoadStartingPistol(string root)
        {
            return Load(root, WeaponIds.StartingPistol);
        }

        /// <summary>Match array size since the b19 repair round
        /// removed the six patch-v2 primaries: the six range weapons
        /// plus the starting pistol at index 6. Index map: 0 Vandal,
        /// 1 Phantom, 2 Operator, 3 Ghost, 4 Sheriff, 5 Knife,
        /// 6 StartingPistol. The removed ids stay as constants for
        /// save compatibility only; anti-resurrection tests pin this
        /// count and the empty WeaponIds.PatchV2.</summary>
        public const int MatchWeaponCount = 7;

        /// <summary>The six in catalogue order plus the starting
        /// pistol at index 6: the array a match scene hands
        /// WeaponController and WeaponViewmodels (seven roots).</summary>
        public static WeaponData[] CreateMatchWeapons(string root)
        {
            WeaponData[] six = CreateAll(root);
            WeaponData[] weapons = new WeaponData[MatchWeaponCount];
            System.Array.Copy(six, weapons, six.Length);
            weapons[six.Length] = LoadStartingPistol(root);
            return weapons;
        }
    }
}
