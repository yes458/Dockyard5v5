using System.Collections.Generic;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>A weapon's wallbang strength. None is the knife (and
    /// any asset that never opted in): it does not participate, a
    /// wall stops it exactly as before. The shipped tiers are the
    /// specification's - Classic (StartingPistol) Low, Ghost /
    /// Vandal / Phantom Medium, Sheriff / Operator High - and each
    /// weapon asset marks that Verified beside the field.</summary>
    public enum PenetrationTier
    {
        None = 0,
        Low = 1,
        Medium = 2,
        High = 3
    }

    /// <summary>What a stopped or passing bullet leaves on a surface.
    /// BulletHole: it went through (entry and exit both). Crater: it
    /// stopped here. Decided by PenetrationLogic from the current
    /// weapon's tier and the thickness it met.</summary>
    public enum PenetrationDecalKind
    {
        BulletHole = 0,
        Crater = 1
    }

    /// <summary>
    /// Every wallbang number that is not a weapon's own, as one
    /// asset: the thickness ceiling table (material class by tier),
    /// the retention curve's two ends, how many layers a bullet may
    /// pass, whether a player stops it, and the feedback sizes.
    /// Thickness ceilings and retention are Estimated project values;
    /// the tier assignment they are indexed by is Verified on each
    /// weapon asset.
    ///
    /// Loaded from Resources/PenetrationConfig at first use so no
    /// scene builder has to wire it; a missing asset falls back to
    /// CreateDefault, which restates the shipped table, rather than
    /// to no penetration. SurfaceProfiles rides along by reference:
    /// one per SurfaceType, the defaults an unannotated tagged solid
    /// falls back to.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Penetration Config",
        fileName = "PenetrationConfig")]
    public sealed class PenetrationConfig : ScriptableObject
    {
        [Header("Thickness ceilings, metres (Low / Medium / High)")]
        [Tooltip("Soft (wood, glass). Estimated.")]
        public float[] SoftMaxThickness = { 0.30f, 0.60f, 1.00f };
        [Tooltip("Hard (concrete). 0 = that tier never passes. Estimated.")]
        public float[] HardMaxThickness = { 0f, 0.40f, 0.90f };
        [Tooltip("Metal (metal, container). Only High passes. Estimated.")]
        public float[] MetalMaxThickness = { 0f, 0f, 0.30f };
        [Tooltip("Provenance of the three ceiling rows above.")]
        public TuningConfidence ThicknessConfidence =
            TuningConfidence.Estimated;

        [Header("Retention")]
        [Tooltip("Damage fraction kept through a near-zero thickness.")]
        public float RetentionNear = 0.90f;
        [Tooltip("Damage fraction kept at exactly the ceiling.")]
        public float RetentionFar = 0.50f;
        [Tooltip("Provenance of the retention curve.")]
        public TuningConfidence RetentionConfidence =
            TuningConfidence.Estimated;

        [Header("Bullet behaviour")]
        [Tooltip("Layers one bullet may pass; the next surface stops it.")]
        public int MaxPenetrations = 3;
        [Tooltip("On: the first player met ends the bullet. Off: it " +
                 "continues past, damaging each player in line.")]
        public bool StopsAtPlayer = true;
        [Tooltip("Metres past the exit face the ray resumes, so the " +
                 "same collider is never re-hit.")]
        public float ExitOffset = 0.01f;
        [Tooltip("A stopped bullet whose thickness is within this " +
                 "multiple of its ceiling leaves a large crater " +
                 "(nearly through); thicker, or a ceiling of 0, " +
                 "leaves a small one.")]
        public float CraterThicknessRatio = 1.5f;
        [Tooltip("How far past a Fixed-thickness entry the solver " +
                 "looks for the real exit face, for decals/particles " +
                 "only. Gameplay resumes at the fixed thickness.")]
        public float FixedExitProbeDistance = 4f;

        [Header("Feedback")]
        [Tooltip("Bullet-hole decal size, metres.")]
        public float BulletHoleDecalSize = 0.055f;
        [Tooltip("Crater decal size at full (nearly-through) scale.")]
        public float CraterDecalSize = 0.13f;
        [Range(0f, 1f)] public float BulletHoleDecalAlpha = 0.95f;
        [Range(0f, 1f)] public float CraterDecalAlpha = 0.85f;
        [Tooltip("Exit-particle count per penetrated layer.")]
        public int ExitParticleCount = 10;
        public float ExitParticleSpeed = 2.2f;
        public float ExitParticleLifetime = 0.45f;
        public float ExitParticleSize = 0.035f;

        [Header("Surface defaults")]
        [Tooltip("One per SurfaceType, in enum order. Empty slots " +
                 "fall back to SurfaceProfile.CreateDefault.")]
        public SurfaceProfile[] Profiles = new SurfaceProfile[0];

        private static PenetrationConfig _current;

        /// <summary>The live config: the Resources asset when it
        /// exists, the shipped defaults when it does not. Cached for
        /// the process; tests may install their own through
        /// SetCurrentForTests and must restore null afterwards.</summary>
        public static PenetrationConfig Current
        {
            get
            {
                if (_current == null)
                {
                    _current = Resources.Load<PenetrationConfig>(
                        "PenetrationConfig");
                    if (_current == null)
                        _current = CreateDefault();
                }
                return _current;
            }
        }

        public static void SetCurrentForTests(PenetrationConfig config)
        {
            _current = config;
        }

        /// <summary>The shipped table in code: the fallback when the
        /// Resources asset is missing and the reference the asset is
        /// tested against. Edit the asset to tune; edit here only
        /// when the shipped default itself changes.</summary>
        public static PenetrationConfig CreateDefault()
        {
            PenetrationConfig config =
                CreateInstance<PenetrationConfig>();
            config.SoftMaxThickness = new[] { 0.30f, 0.60f, 1.00f };
            config.HardMaxThickness = new[] { 0f, 0.40f, 0.90f };
            config.MetalMaxThickness = new[] { 0f, 0f, 0.30f };
            config.ThicknessConfidence = TuningConfidence.Estimated;
            config.RetentionNear = 0.90f;
            config.RetentionFar = 0.50f;
            config.RetentionConfidence = TuningConfidence.Estimated;
            config.MaxPenetrations = 3;
            config.StopsAtPlayer = true;
            config.ExitOffset = 0.01f;
            config.CraterThicknessRatio = 1.5f;
            config.FixedExitProbeDistance = 4f;
            return config;
        }

        /// <summary>Ceiling for one material class at one tier, 0
        /// when that tier never passes that class (and for tier
        /// None, Impenetrable, or a malformed row).</summary>
        public float MaxThickness(PenetrationMaterialClass material,
            PenetrationTier tier)
        {
            if (tier == PenetrationTier.None)
                return 0f;
            float[] row;
            switch (material)
            {
                case PenetrationMaterialClass.Soft:
                    row = SoftMaxThickness; break;
                case PenetrationMaterialClass.Hard:
                    row = HardMaxThickness; break;
                case PenetrationMaterialClass.Metal:
                    row = MetalMaxThickness; break;
                default:
                    return 0f;
            }
            int index = (int)tier - 1;
            if (row == null || index < 0 || index >= row.Length)
                return 0f;
            return Mathf.Max(0f, row[index]);
        }

        /// <summary>The profile for one surface type: the asset's
        /// slot when wired and matching, else the shipped default.
        /// Cold path (the solver caches per collider); the default
        /// instance is created per call only when unwired.</summary>
        public SurfaceProfile ProfileFor(SurfaceType type)
        {
            int index = (int)type;
            if (Profiles != null && index >= 0 && index < Profiles.Length &&
                Profiles[index] != null &&
                Profiles[index].SurfaceType == type)
                return Profiles[index];
            return SurfaceProfile.CreateDefault(type);
        }

        /// <summary>Self-check shared by tests and validation: rows
        /// whole and non-negative, retention ordered inside 0..1,
        /// behaviour numbers sane, profiles (when wired) one per
        /// type in order.</summary>
        public List<string> Problems()
        {
            List<string> problems = new List<string>();
            CheckRow(problems, "Soft", SoftMaxThickness);
            CheckRow(problems, "Hard", HardMaxThickness);
            CheckRow(problems, "Metal", MetalMaxThickness);
            if (RetentionNear < 0f || RetentionNear > 1f ||
                RetentionFar < 0f || RetentionFar > 1f)
                problems.Add("retention outside 0..1");
            if (RetentionFar > RetentionNear)
                problems.Add("retention far above near");
            if (MaxPenetrations < 0)
                problems.Add("maxPenetrations negative");
            if (ExitOffset <= 0f)
                problems.Add("exit offset not positive");
            if (CraterThicknessRatio < 1f)
                problems.Add("crater ratio below 1");
            if (BulletHoleDecalSize <= 0f || CraterDecalSize <= 0f)
                problems.Add("decal size not positive");
            if (Profiles != null)
                for (int i = 0; i < Profiles.Length; i++)
                    if (Profiles[i] != null &&
                        (int)Profiles[i].SurfaceType != i)
                        problems.Add("profile slot " + i + " holds " +
                            Profiles[i].SurfaceType);
            return problems;
        }

        private static void CheckRow(List<string> problems, string name,
            float[] row)
        {
            if (row == null || row.Length != 3)
            {
                problems.Add(name + " ceiling row is not Low/Medium/High");
                return;
            }
            for (int i = 0; i < row.Length; i++)
                if (row[i] < 0f)
                    problems.Add(name + " ceiling " + i + " negative");
        }
    }
}
