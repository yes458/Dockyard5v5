using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// One bot difficulty, fully tunable in its ScriptableObject asset
    /// under Config (BotEasy / BotMedium / BotHard / BotExpert /
    /// BotCustom, and any further preset made from the Create menu).
    /// Nothing here is a weapon number: damage, spread, recoil, fire
    /// rate, magazine, reload and carry speed all stay in the six
    /// WeaponData assets the player uses, so a difficulty can only make
    /// a bot slower or sloppier, never give it a different gun.
    ///
    /// The field defaults are the Medium preset, so a preset created
    /// from the menu starts somewhere sane; the checked-in assets are
    /// the runtime source, and BotCatalog only writes one when it is
    /// missing, from the same BotDefaults factory, so a hand-tuned
    /// asset is never overwritten by Setup.
    ///
    /// Every value is an estimate chosen for training feel, not a
    /// measurement of any real game or player; the tooltips say so.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Bot Difficulty Preset",
        fileName = "BotDifficulty")]
    public sealed class BotDifficultyPreset : ScriptableObject
    {
        [Tooltip("Name shown in the bot settings panel.")]
        public string DisplayName = "Medium";

        [Header("Reaction (seconds, first true line of sight to acting)")]
        [Tooltip("Fastest reaction. Clamped at runtime to " +
                 "BotConfig's reaction floor (0.16 s, patch v2) " +
                 "whatever this says. Estimate.")]
        public float ReactionMinSeconds = 0.35f;
        [Tooltip("Slowest reaction. Estimate.")]
        public float ReactionMaxSeconds = 0.50f;
        [Tooltip("Delay before a bot that was shot from outside its " +
                 "view turns toward the shot. Also floored at 0.18 s. " +
                 "Estimate.")]
        public float RetaliationDelaySeconds = 0.35f;

        [Header("Aim")]
        [Tooltip("Turn speed, degrees per second, yaw and pitch " +
                 "combined. The aim never snaps. Estimate.")]
        public float TurnSpeedDegrees = 280f;
        [Tooltip("Legacy mirror of TrackingErrorDegrees (Gaussian " +
                 "sigma, degrees), kept for old readers/assets. " +
                 "Estimate.")]
        public float AimNoiseDegrees = 1.1f;
        [Tooltip("headIntent: chance an acquisition's intent part " +
                 "is the head, 0-1 (patch v2; drawn once per " +
                 "acquisition, never per shot). Estimate.")]
        public float HeadTendency = 0.14f;
        /// <summary>Patch v2 name for HeadTendency (serialized name
        /// kept so existing assets load unchanged).</summary>
        public float HeadIntent { get { return HeadTendency; } }
        [Tooltip("First-shot Gaussian aim sigma, degrees per axis, " +
                 "at 10 m against a still target. Patch v2 spec " +
                 "table for Hard and up; Estimated below that.")]
        public float FirstShotErrorDegrees = 1.8f;
        [Tooltip("Tracking Gaussian aim sigma, degrees per axis, " +
                 "for follow-up shots. AimNoiseDegrees mirrors this " +
                 "for legacy readers. Estimate.")]
        public float TrackingErrorDegrees = 1.1f;
        [Tooltip("Patch v2 tracking factor (Hard 2.0 ... Apex 0.7); " +
                 "TrackingDelaySeconds is derived as factor*0.04 s. " +
                 "Spec value, interpretation Estimated.")]
        public float TrackingFactor = 2.8f;
        [Tooltip("Fraction of the tracking-delay lag compensated " +
                 "by leading a moving target, 0-1. Never 1: the " +
                 "lead always carries error. Estimate.")]
        public float LeadFactor = 0.55f;
        [Tooltip("Lead error as a fraction of the lead applied, " +
                 "Gaussian. Estimate.")]
        public float LeadErrorFraction = 0.35f;
        [Tooltip("How far the aim error re-centres toward a fresh " +
                 "sample after each shot, 0-1 (micro-correction). " +
                 "Estimate.")]
        public float MicroCorrectionFactor = 0.45f;
        [Tooltip("Placement/settle seconds the orders layer should " +
                 "allow before expecting this bot set on an angle " +
                 "(patch v2: Master 1.2, Apex 0.8). Spec value.")]
        public float PlacementSettleSeconds = 2.0f;
        [Tooltip("Reload proactively at or under this magazine " +
                 "fraction when not in contact, 0-1. Estimate.")]
        public float ReloadMagazineFraction = 0.25f;
        [Tooltip("Verified = spec/measured number, Estimated = " +
                 "awaiting batch calibration (patch v2 marking).")]
        public TuningConfidence Confidence = TuningConfidence.Estimated;
        [Tooltip("How old the tracked player position is, seconds. " +
                 "A strafing player is chased where they were, not " +
                 "where they are. Estimate.")]
        public float TrackingDelaySeconds = 0.16f;
        [Tooltip("Fraction of the initial turn error the aim " +
                 "overshoots by before correcting. Estimate.")]
        public float OvershootFraction = 0.25f;
        [Tooltip("Overshoot cap, degrees. Estimate.")]
        public float OvershootMaxDegrees = 3f;
        [Tooltip("The bot only fires once its aim is this close to " +
                 "the point it believes in, degrees. Estimate.")]
        public float FireThresholdDegrees = 0.8f;

        [Header("Weapon handling")]
        [Tooltip("Chance a rifle bot counter-strafes to a stop " +
                 "before firing, 0-1. A bot that does not stop " +
                 "fires with the weapon's full movement spread. " +
                 "Estimate.")]
        public float CounterStrafeProbability = 0.35f;
        [Tooltip("Fraction of the recoil offset the bot pulls " +
                 "against, 0-1. Never 1 in the shipped presets and " +
                 "always lagged, so recoil really moves the shots. " +
                 "Estimate.")]
        public float RecoilControlFactor = 0.40f;
        [Tooltip("How far behind the recoil the pull-down is, " +
                 "seconds. Estimate.")]
        public float RecoilControlLagSeconds = 0.25f;
        [Tooltip("Burst discipline 0-1: scales the pause between " +
                 "bursts and taps (disciplined bots reset sooner " +
                 "and re-engage cleaner). Burst lengths themselves " +
                 "come from BotConfig's distance bands. Estimate.")]
        public float BurstDiscipline = 0.50f;
        [Tooltip("Chance a bot crouches for an engagement, 0-1. " +
                 "Estimate.")]
        public float CrouchProbability = 0.15f;
        [Tooltip("Chance a bot uses ADS past BotConfig's ADS " +
                 "distance, 0-1. The Operator always scopes. " +
                 "Estimate.")]
        public float AdsProbability = 0.40f;
    }
}
