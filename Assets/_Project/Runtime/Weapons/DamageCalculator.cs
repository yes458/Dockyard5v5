using UnityEngine;

namespace FpsTraining
{
    /// <summary>Armour a target (or the player) can be given. None is the
    /// default everywhere; the points live in
    /// <see cref="DamageCalculator.ArmorPoints"/> and nowhere else.</summary>
    public enum ArmorTier
    {
        None,
        Light,
        Heavy
    }

    /// <summary>
    /// Where one hit came from, for tagging: a direct bullet, a bullet
    /// that came through a wall, or a melee swing. The movement side
    /// owns what a tag does (the 2026-12-16 contract: a standard hit
    /// slows the victim by 70 percent - 30 percent of speed left - a
    /// through-wall hit by 25 percent, the heavier tag wins rather
    /// than multiplying, the duration refreshes, and normal
    /// acceleration takes over when it ends); this struct only says
    /// which kind of hit landed, so no motor ever has to guess from a
    /// damage number. ThroughWall is set from PenetrationSolver's
    /// trace when a bullet passed at least one layer, on every
    /// firing path (player, match bots, training bots).
    /// The default struct is a direct bullet, which is what the older
    /// ApplyDamage shapes mean.
    /// </summary>
    public struct BulletSource
    {
        public bool ThroughWall;
        public bool Melee;

        public static BulletSource Direct
        {
            get { return new BulletSource(); }
        }

        public static BulletSource Penetrating
        {
            get { return new BulletSource { ThroughWall = true }; }
        }

        public static BulletSource Knife
        {
            get { return new BulletSource { Melee = true }; }
        }
    }

    /// <summary>
    /// The whole damage rule, pure and allocation-free: a distance
    /// staircase read off the weapon's asset, and the armour split. No
    /// weapon number appears here - the table is the asset's, this class
    /// only says how a table is read - and no LINQ or string is touched,
    /// so a shot on the 128 Hz tick costs a short loop.
    ///
    /// The staircase takes the first step whose MaxDistance the distance
    /// is less than or equal to, so a boundary distance itself (the Phantom's
    /// 20.0, a sidearm's 30.0) belongs to the nearer, stronger step; past the last step
    /// the last step still applies. Damage stays the asset's int end to
    /// end: never interpolated, and scaled by one thing only - the
    /// knife asset's backstab multiplier, on a melee hit from behind.
    /// </summary>
    public static class DamageCalculator
    {
        /// <summary>Index of the step a distance lands on, or -1 when
        /// there is no table at all (null or empty).</summary>
        public static int GetRangeIndex(DamageRange[] ranges, float distance)
        {
            if (ranges == null || ranges.Length == 0)
                return -1;
            for (int i = 0; i < ranges.Length; i++)
            {
                if (distance <= ranges[i].MaxDistance)
                    return i;
            }
            return ranges.Length - 1;
        }

        public static int GetRangeIndex(WeaponData weapon, float distance)
        {
            return weapon == null ? -1 : GetRangeIndex(weapon.DamageRanges, distance);
        }

        /// <summary>Whole-number damage for a zone at a distance. 0 when
        /// there is no table.</summary>
        public static int GetDamage(DamageRange[] ranges, HitZone zone, float distance)
        {
            int index = GetRangeIndex(ranges, distance);
            if (index < 0)
                return 0;
            DamageRange range = ranges[index];
            return zone == HitZone.Head ? range.Head
                : zone == HitZone.Legs ? range.Legs
                : range.Body;
        }

        public static int GetDamage(WeaponData weapon, HitZone zone, float distance)
        {
            return weapon == null ? 0 : GetDamage(weapon.DamageRanges, zone, distance);
        }

        /// <summary>
        /// Behind, horizontally: the angle between the victim's own
        /// facing and the direction from the victim to the attacker,
        /// both flattened (0 degrees attacker dead ahead, 90 side-on,
        /// 180 dead behind), at or past the knife asset's
        /// BackstabMinAngleDegrees - the boundary itself counts.
        /// Only a melee weapon with a real multiplier can ever answer
        /// true, so a gun hit from behind is never a backstab
        /// whatever its asset says. Coincident roots or a zero facing
        /// answer false rather than inventing a back.
        /// </summary>
        public static bool IsBackstab(WeaponData weapon,
            Vector3 victimForward, Vector3 victimPosition,
            Vector3 attackerPosition)
        {
            if (weapon == null || !weapon.IsMelee ||
                weapon.BackstabDamageMultiplier <= 1f)
                return false;
            Vector3 facing = victimForward;
            facing.y = 0f;
            Vector3 toAttacker = attackerPosition - victimPosition;
            toAttacker.y = 0f;
            if (facing.sqrMagnitude < 0.000001f ||
                toAttacker.sqrMagnitude < 0.000001f)
                return false;
            float angle = Vector3.Angle(facing, toAttacker);
            // A hair of slack so an attacker placed exactly on the
            // boundary by trigonometry is not lost to float rounding;
            // far under anything a player could aim at.
            return angle + 0.001f >= weapon.BackstabMinAngleDegrees;
        }

        /// <summary>
        /// One hit's raw whole-number damage before armour: the
        /// staircase (or the knife's heavy number), times the knife
        /// asset's backstab multiplier when - and only when - this is
        /// a melee backstab. The multiplier lands on the raw damage
        /// first; SplitArmor then splits the doubled number exactly
        /// as it splits any other hit. Guns pass through unscaled.
        /// </summary>
        public static int GetHitDamage(WeaponData weapon, HitZone zone,
            float distance, bool heavy, bool backstab)
        {
            if (weapon == null)
                return 0;
            int damage = heavy ? weapon.HeavyDamage
                : GetDamage(weapon, zone, distance);
            if (backstab && weapon.IsMelee &&
                weapon.BackstabDamageMultiplier > 1f)
                damage = Mathf.RoundToInt(
                    damage * weapon.BackstabDamageMultiplier);
            return damage;
        }

        public static int ArmorPoints(ArmorTier tier)
        {
            return tier == ArmorTier.Light ? 25
                : tier == ArmorTier.Heavy ? 50
                : 0;
        }

        /// <summary>
        /// Split one hit between armour and health. With armour up, the
        /// armour's share is (damage*66 + 50) / 100 in integer arithmetic
        /// - 66 percent, rounded half up - and health takes the rest.
        /// Armour thinner than its share absorbs only what it has and
        /// everything it could not absorb goes to health, so
        /// healthDamage + armorDamage is always the damage that came in:
        /// armour moves damage, it never deletes or invents any. No
        /// armour, or no damage, and health simply takes it all (a
        /// non-positive hit splits to nothing).
        /// </summary>
        public static void SplitArmor(int damage, int armor,
            out int healthDamage, out int armorDamage)
        {
            if (damage <= 0)
            {
                healthDamage = 0;
                armorDamage = 0;
                return;
            }
            if (armor <= 0)
            {
                healthDamage = damage;
                armorDamage = 0;
                return;
            }
            int share = (damage * 66 + 50) / 100;
            armorDamage = share < armor ? share : armor;
            healthDamage = damage - armorDamage;
        }
    }
}
