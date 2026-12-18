using UnityEngine;

namespace FpsTraining.Maps
{
    /// <summary>
    /// One SurfaceType's penetration defaults, as data: the material
    /// class a tagged solid falls back to when it carries no
    /// PenetrationSurface of its own, whether it can be passed at
    /// all, how its thickness is read, and how its exit looks. The
    /// class mapping (Soft wood/glass, Hard concrete, Metal
    /// metal/container, Impenetrable ground) is the specification's
    /// and marked Verified; the fixed thicknesses are project
    /// estimates for thin walls wearing deep collider boxes.
    ///
    /// Shipped assets live under Resources/SurfaceProfiles and are
    /// referenced from Runtime's PenetrationConfig; CreateDefault
    /// restates the same defaults in code so a missing asset degrades
    /// to the shipped behaviour instead of to impenetrable walls.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Surface Profile",
        fileName = "SurfaceProfile")]
    public sealed class SurfaceProfile : ScriptableObject
    {
        public SurfaceType SurfaceType;
        public PenetrationMaterialClass MaterialClass =
            PenetrationMaterialClass.Hard;
        [Tooltip("Provenance of the material-class mapping.")]
        public ConfidenceLevel MaterialClassConfidence =
            ConfidenceLevel.Verified;
        public bool Penetrable = true;
        public PenetrationThicknessMode ThicknessMode =
            PenetrationThicknessMode.Measured;
        [Tooltip("Metres charged when ThicknessMode is Fixed.")]
        public float FixedThickness = 0.05f;
        [Tooltip("Provenance of FixedThickness.")]
        public ConfidenceLevel FixedThicknessConfidence =
            ConfidenceLevel.Estimated;
        [Tooltip("Exit-particle colour for a bullet leaving this " +
                 "surface (dust, splinters, sparks by material).")]
        public Color ExitParticleColor = new Color(0.75f, 0.72f, 0.68f);
        [Tooltip("Decal size scale on this surface, 1 = config size.")]
        public float DecalScale = 1f;

        /// <summary>The shipped default for one surface type. The
        /// assets under Resources/SurfaceProfiles carry these values;
        /// this is the fallback and the test's reference, never a
        /// second tuning surface to edit instead of the asset.</summary>
        public static SurfaceProfile CreateDefault(SurfaceType type)
        {
            SurfaceProfile profile = CreateInstance<SurfaceProfile>();
            profile.SurfaceType = type;
            profile.MaterialClass = ClassFor(type);
            profile.MaterialClassConfidence = ConfidenceLevel.Verified;
            profile.Penetrable = type != SurfaceType.Ground;
            profile.FixedThicknessConfidence = ConfidenceLevel.Estimated;
            switch (type)
            {
                case SurfaceType.Container:
                    // A container collider is the whole box; the wall
                    // a bullet pays for is its steel skin.
                    profile.ThicknessMode =
                        PenetrationThicknessMode.Fixed;
                    profile.FixedThickness = 0.08f;
                    profile.ExitParticleColor =
                        new Color(0.85f, 0.55f, 0.25f);
                    break;
                case SurfaceType.Glass:
                    profile.ThicknessMode =
                        PenetrationThicknessMode.Fixed;
                    profile.FixedThickness = 0.02f;
                    profile.ExitParticleColor =
                        new Color(0.75f, 0.90f, 0.95f);
                    profile.DecalScale = 0.8f;
                    break;
                case SurfaceType.Wood:
                    profile.ExitParticleColor =
                        new Color(0.72f, 0.55f, 0.35f);
                    break;
                case SurfaceType.Metal:
                    profile.ExitParticleColor =
                        new Color(0.95f, 0.75f, 0.35f);
                    break;
                case SurfaceType.Ground:
                    profile.ExitParticleColor =
                        new Color(0.55f, 0.50f, 0.42f);
                    break;
                default: // Concrete
                    profile.ExitParticleColor =
                        new Color(0.78f, 0.76f, 0.72f);
                    break;
            }
            return profile;
        }

        /// <summary>The specification's material-class mapping, the
        /// one place it is stated in code.</summary>
        public static PenetrationMaterialClass ClassFor(SurfaceType type)
        {
            switch (type)
            {
                case SurfaceType.Wood:
                case SurfaceType.Glass:
                    return PenetrationMaterialClass.Soft;
                case SurfaceType.Metal:
                case SurfaceType.Container:
                    return PenetrationMaterialClass.Metal;
                case SurfaceType.Ground:
                    return PenetrationMaterialClass.Impenetrable;
                default:
                    return PenetrationMaterialClass.Hard;
            }
        }
    }
}
