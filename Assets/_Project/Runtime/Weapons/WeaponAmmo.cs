using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// One weapon instance's ammunition, detached from whoever holds it:
    /// what a drop on the floor carries, what a pickup hands back, what a
    /// round reset restores and what a save file writes. The player's live
    /// copy stays in WeaponActionStateMachine (the one owner of the tick);
    /// this struct is only the value that crosses a boundary, so a drop
    /// can never alias the magazine still in somebody's hands.
    /// </summary>
    [Serializable]
    public struct WeaponAmmoState
    {
        /// <summary>WeaponIds value, never a display name or an index.</summary>
        public string WeaponId;
        public int Magazine;
        public int Reserve;

        public WeaponAmmoState(string weaponId, int magazine, int reserve)
        {
            WeaponId = weaponId;
            Magazine = magazine;
            Reserve = reserve;
        }

        public bool IsEmpty { get { return Magazine <= 0 && Reserve <= 0; } }
    }

    /// <summary>
    /// The reserve arithmetic, pure and shared: the player's action state
    /// machine runs it on the 128 Hz tick, and a bot's combat state or a
    /// drop pool can run exactly the same transfer instead of restating
    /// "take what fits, no more than is there" a second time.
    ///
    /// Two policies, one switch. Infinite reserve is the training modes
    /// as they always were: a completed reload fills the magazine whole
    /// and the reserve number is never spent, read or allowed to refuse
    /// a reload. Finite reserve is a match: a reload moves only the
    /// rounds that fit and only the rounds that exist, an empty reserve
    /// refuses the reload (manual and automatic alike, so an empty gun
    /// does not loop an auto-reload it cannot feed), and a partly fed
    /// magazine is a real state - 3 in the gun and 5 behind it reloads
    /// to 8 and 0, never to a full magazine.
    ///
    /// Rounds left in the magazine are kept, not thrown away with the
    /// old magazine: the transfer tops up, which is both the reference
    /// rule and the only reading under which a tactical reload costs
    /// time rather than ammunition.
    /// </summary>
    public static class WeaponAmmoLogic
    {
        /// <summary>A freshly bought / issued weapon: full magazine, full
        /// reserve, both off the asset. The knife is 0 / 0.</summary>
        public static WeaponAmmoState Full(WeaponData weapon)
        {
            if (weapon == null)
                return new WeaponAmmoState("", 0, 0);
            return new WeaponAmmoState(weapon.WeaponId,
                MagazineSizeOf(weapon), ReserveSizeOf(weapon));
        }

        public static int MagazineSizeOf(WeaponData weapon)
        {
            return weapon == null || weapon.IsMelee
                ? 0 : Mathf.Max(0, weapon.MagazineSize);
        }

        public static int ReserveSizeOf(WeaponData weapon)
        {
            return weapon == null || weapon.IsMelee
                ? 0 : Mathf.Max(0, weapon.ReserveAmmo);
        }

        /// <summary>Clamp a state a caller assembled (a save, a drop, a
        /// debug grant) to what the asset can hold. Over-full is trimmed,
        /// never honoured: a pickup must not be a way to carry more than
        /// the weapon was issued with.</summary>
        public static WeaponAmmoState Clamp(WeaponData weapon,
            WeaponAmmoState state)
        {
            state.Magazine = Mathf.Clamp(state.Magazine, 0,
                MagazineSizeOf(weapon));
            state.Reserve = Mathf.Clamp(state.Reserve, 0,
                ReserveSizeOf(weapon));
            return state;
        }

        /// <summary>Whether a reload has anything to do: room in the
        /// magazine and, under a finite reserve, a round to move.</summary>
        public static bool CanReload(int magazine, int reserve,
            int magazineSize, bool finiteReserve)
        {
            return magazineSize > 0 && magazine < magazineSize &&
                (!finiteReserve || reserve > 0);
        }

        /// <summary>One completed reload. Infinite: the magazine fills and
        /// the reserve is returned untouched. Finite: min(room, reserve)
        /// rounds move. Returns the rounds moved (the whole refill under
        /// an infinite reserve), for a caller that wants to log it.</summary>
        public static int ReloadTransfer(int magazine, int reserve,
            int magazineSize, bool finiteReserve,
            out int newMagazine, out int newReserve)
        {
            magazine = Mathf.Clamp(magazine, 0, Mathf.Max(0, magazineSize));
            reserve = Mathf.Max(0, reserve);
            int room = Mathf.Max(0, magazineSize - magazine);
            int moved = finiteReserve ? Mathf.Min(room, reserve) : room;
            newMagazine = magazine + moved;
            newReserve = finiteReserve ? reserve - moved : reserve;
            return moved;
        }
    }
}
