using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The wallbang arithmetic, pure and allocation-free: whether a
    /// tier passes a material at a thickness, what fraction of the
    /// damage survives each layer, how layers multiply together,
    /// what whole-number damage finally lands, and which decal a
    /// surface earns. No physics and no scene here - the solver
    /// measures, this decides - so EditMode can judge every number
    /// the specification names without a wall to shoot.
    ///
    /// Retention is Lerp(RetentionNear, RetentionFar,
    /// thickness / ceiling): a skin keeps 90 percent, a wall at
    /// exactly its ceiling keeps 50, and each layer multiplies the
    /// running fraction by its retention and by the weapon's own
    /// PenetrationDamageMultiplier. The distance staircase is read
    /// at the bullet's total travel first (DamageCalculator, the
    /// caller's job); this class only scales that whole number.
    /// </summary>
    public static class PenetrationLogic
    {
        /// <summary>The shipped tier for a weapon id, the table the
        /// assets carry (Verified). Unknown ids and the knife are
        /// None: a weapon that never opted in does not wallbang.
        /// Classic is the StartingPistol asset.</summary>
        public static PenetrationTier TierForWeaponId(string weaponId)
        {
            switch (weaponId)
            {
                case WeaponIds.StartingPistol:
                    return PenetrationTier.Low;
                case WeaponIds.Ghost:
                case WeaponIds.Vandal:
                case WeaponIds.Phantom:
                    return PenetrationTier.Medium;
                case WeaponIds.Sheriff:
                case WeaponIds.Operator:
                    return PenetrationTier.High;
                default:
                    return PenetrationTier.None;
            }
        }

        /// <summary>Material class for a tagged surface type (the
        /// specification's mapping, stated in SurfaceProfile).</summary>
        public static PenetrationMaterialClass ClassFor(SurfaceType type)
        {
            return SurfaceProfile.ClassFor(type);
        }

        /// <summary>May this tier pass this material at this
        /// thickness, penetrable flag and layer budget aside? A
        /// ceiling of 0 never passes, and exactly the ceiling does.</summary>
        public static bool CanPass(PenetrationConfig config,
            PenetrationTier tier, PenetrationMaterialClass material,
            float thickness)
        {
            if (config == null || tier == PenetrationTier.None)
                return false;
            float ceiling = config.MaxThickness(material, tier);
            return ceiling > 0f && thickness <= ceiling;
        }

        /// <summary>Damage fraction kept through one layer:
        /// Lerp(near, far, thickness / ceiling), the ratio clamped
        /// so a stopped bullet's would-be retention never inverts.
        /// A ceiling of 0 keeps nothing.</summary>
        public static float Retention(PenetrationConfig config,
            float thickness, float ceiling)
        {
            if (config == null || ceiling <= 0f)
                return 0f;
            float ratio = Mathf.Clamp01(thickness / ceiling);
            return Mathf.Lerp(config.RetentionNear, config.RetentionFar,
                ratio);
        }

        /// <summary>One layer's multiplier on the running damage:
        /// retention times the weapon's own penetration multiplier
        /// (1 on every shipped asset).</summary>
        public static float LayerMultiplier(PenetrationConfig config,
            WeaponData weapon, float thickness, float ceiling)
        {
            float weaponFactor = weapon != null
                ? Mathf.Max(0f, weapon.PenetrationDamageMultiplier)
                : 1f;
            return Retention(config, thickness, ceiling) * weaponFactor;
        }

        /// <summary>Whole-number damage after penetration: the
        /// staircase number at total travel, scaled and rounded,
        /// never below 1 while the unscaled hit would have hurt -
        /// a bullet that arrived does not round to a miss. Armour
        /// and headshot zone are downstream and unchanged.</summary>
        public static int ScaledDamage(int baseDamage, float multiplier)
        {
            if (baseDamage <= 0 || multiplier <= 0f)
                return 0;
            int scaled = Mathf.RoundToInt(baseDamage * multiplier);
            return scaled < 1 ? 1 : scaled;
        }

        /// <summary>Which decal a surface earns, from the current
        /// weapon's tier and the thickness it met: through is a
        /// small bullet hole; stopped is a crater, large when the
        /// wall was within CraterThicknessRatio of passable for
        /// this tier (nearly through - the read a player learns
        /// from), small when it never stood a chance. Scale is the
        /// config size multiplier the pool applies.</summary>
        public static PenetrationDecalKind DecalFor(
            PenetrationConfig config, PenetrationTier tier,
            PenetrationMaterialClass material, float thickness,
            bool penetrated, out float scale)
        {
            if (penetrated)
            {
                scale = 1f;
                return PenetrationDecalKind.BulletHole;
            }
            float ceiling = config != null
                ? config.MaxThickness(material, tier) : 0f;
            float ratio = config != null ? config.CraterThicknessRatio : 1.5f;
            bool nearly = ceiling > 0f && thickness <= ceiling * ratio;
            scale = nearly ? 1f : 0.55f;
            return PenetrationDecalKind.Crater;
        }

        /// <summary>Decal size and alpha for one kind at one scale,
        /// config numbers with the surface profile's own scale on
        /// top. The settings surface is the config asset.</summary>
        public static void DecalPresentation(PenetrationConfig config,
            PenetrationDecalKind kind, float scale, float profileScale,
            out float size, out float alpha)
        {
            if (config == null)
            {
                size = 0.07f;
                alpha = 1f;
                return;
            }
            bool hole = kind == PenetrationDecalKind.BulletHole;
            size = (hole ? config.BulletHoleDecalSize
                    : config.CraterDecalSize) *
                Mathf.Max(0f, scale) * Mathf.Max(0f, profileScale);
            alpha = Mathf.Clamp01(hole ? config.BulletHoleDecalAlpha
                : config.CraterDecalAlpha);
        }
    }
}
