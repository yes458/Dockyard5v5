using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>What one bot does with its feet. External is the peek
    /// mode's attempt flow: ModeManager names the point (hidden or
    /// exposed) and the bot walks there on the shared motor like
    /// everybody else - since 2026-12-16 nobody owns a trajectory.</summary>
    public enum BotBehaviorKind
    {
        Standing,
        Strafe,
        Retaliate,
        PeekWide,
        PeekShoulder,
        PeekJiggle,
        HoldAngle,
        Rush,
        Duel,
        External
    }

    /// <summary>Serialized in run settings / match settings as an
    /// int. Patch v2 appends Master/Apex AFTER Random so every
    /// existing save keeps its meaning: Easy 0, Medium 1, Hard 2,
    /// Expert 3, Custom 4, Random 5, Master 6, Apex 7. Preset
    /// arrays are indexed by BotSystem.PresetFor's mapping, never
    /// by casting this enum to an array index directly.</summary>
    public enum BotDifficultyChoice
    {
        Easy = 0,
        Medium = 1,
        Hard = 2,
        Expert = 3,
        Custom = 4,
        Random = 5,
        Master = 6,
        Apex = 7
    }

    /// <summary>Which of the player's hits the bot statistics count.
    /// Damage itself is never filtered, only the bookkeeping.</summary>
    public enum BotStatFilter
    {
        All,
        HeadOnly,
        BodyOnly
    }

    /// <summary>
    /// One peek style's shape: how far past the cover edge the bot
    /// steps, how long it stays out and how long it hides between
    /// tries. All four styles run the same PeekCycle state machine in
    /// BotLogic; only these numbers differ, so retuning a style is an
    /// Inspector edit, not code. Estimates, for training feel.
    /// </summary>
    [Serializable]
    public sealed class PeekTuning
    {
        [Tooltip("Metres the bot's root travels past the cover edge " +
                 "into the open. Estimate.")]
        public float ExposeMetres = 2.2f;
        [Tooltip("Shortest time held out in the open, seconds. Estimate.")]
        public float HoldMinSeconds = 0.8f;
        [Tooltip("Longest time held out, seconds. Estimate.")]
        public float HoldMaxSeconds = 1.4f;
        [Tooltip("Shortest hidden wait between tries, seconds. Estimate.")]
        public float HideMinSeconds = 0.7f;
        [Tooltip("Longest hidden wait, seconds. Estimate.")]
        public float HideMaxSeconds = 1.6f;
        [Tooltip("Random sideways jitter added to the exposed " +
                 "position each try, metres either way. Estimate.")]
        public float PositionJitterMetres = 0.35f;
        [Tooltip("True for Hold Angle: the bot steps to the angle " +
                 "once and stays there, repositioning only after a " +
                 "long hold, instead of cycling in and out.")]
        public bool StaysOut;
    }

    /// <summary>
    /// Everything about bots that is not a difficulty and not a weapon:
    /// senses, body, movement, burst bands, peek styles, the pool and
    /// the performance probe. One asset, Config/BotConfig.asset; the
    /// field defaults below are what BotCatalog writes when the asset
    /// is missing, and an existing asset is never overwritten.
    ///
    /// Body hitbox dimensions are deliberately not restated here: bots
    /// wear the colliders HumanoidBuilder builds and the player's
    /// analytic head/body/legs volumes (BotLogic.PlayerBody) read the
    /// same HumanoidHitboxes constants, so both sides are the same
    /// size by construction.
    ///
    /// Estimates throughout, marked per field.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Bot Config", fileName = "BotConfig")]
    public sealed class BotConfig : ScriptableObject
    {
        [Header("Senses")]
        [Tooltip("Horizontal field of view, degrees. 103 is the " +
                 "player's own default horizontal FOV.")]
        public float HorizontalFovDegrees = 103f;
        [Tooltip("Vertical field of view, degrees, about what 103 " +
                 "horizontal leaves on a 16:9 screen. Estimate.")]
        public float VerticalFovDegrees = 71f;
        [Tooltip("Furthest a bot can see the player, metres. Estimate.")]
        public float SightRangeMetres = 80f;
        [Tooltip("Running footsteps and landings are heard inside " +
                 "this, metres (about 20, the 2026-12-16 movement " +
                 "specification). Quiet walk and crouch make no event " +
                 "at all, so there is nothing to hear.")]
        public float HearingRangeMetres = 20f;
        [Tooltip("Hearing on unless the run settings turn it off.")]
        public bool HearingEnabledByDefault = true;
        [Tooltip("Perception runs at most this many 128 Hz ticks " +
                 "apart per bot, staggered across the pool. Reaction " +
                 "timing starts at the first tick line of sight is " +
                 "really true, never backdated.")]
        public int PerceptionIntervalTicks = 2;
        [Tooltip("How long a bot remembers roughly where the player " +
                 "was after losing sight, seconds. It never fires " +
                 "on memory. Estimate.")]
        public float MemorySeconds = 2.5f;
        [Tooltip("A heard footstep only gives a direction this " +
                 "imprecise, degrees either way. Estimate.")]
        public float HearingBearingErrorDegrees = 18f;
        [Tooltip("Hard reaction floor, seconds (patch v2: 0.16). " +
                 "No preset, override or retaliation reacts faster, " +
                 "whatever it asks for. Verified spec value.")]
        public float ReactionFloorSeconds = 0.16f;

        [Header("Body")]
        [Tooltip("Eye height standing, metres; the player's own.")]
        public float EyeHeight = 1.62f;
        [Tooltip("Eye height crouched, metres. Live bots read the " +
                 "motor's own eye height; this is the pure simulation's.")]
        public float CrouchEyeHeight = 1.1f;
        [Tooltip("Crouched body height as a fraction of standing: " +
                 "MovementConfig's 1.3 / 1.8. A live bot scales the " +
                 "one Body transform (mesh and hitboxes together) by " +
                 "its motor's capsule height every tick, and the " +
                 "player's analytic body by theirs; this number is " +
                 "the boolean-crouch callers' (simulations, tests). " +
                 "Keep it equal to CrouchingHeight / StandingHeight.")]
        public float CrouchHeightScale = 0.7222f;
        [Tooltip("Default health; the run settings can change it.")]
        public float DefaultHealth = 100f;
        [Tooltip("Default respawn delay, seconds.")]
        public float DefaultRespawnSeconds = 1f;
        [Tooltip("Player respawn delay in the bot range, seconds. Estimate.")]
        public float PlayerRespawnSeconds = 1.2f;

        [Header("Movement (the motor is MovementConfig's, speeds WeaponData's)")]
        // Pre-2026-12-16, when a bot integrated its own velocity.
        // Kept serialised so an old asset loads and can be rolled
        // back; nothing reads them - acceleration and the three
        // deceleration tables live in MovementConfig, once, for the
        // player and every bot.
        [HideInInspector] public float Acceleration = 90f;
        [HideInInspector] public float Deceleration = 55f;
        [Tooltip("At or under this horizontal speed, m/s, a bot " +
                 "that chose to counter-strafe may fire. Estimate.")]
        public float CounterStrafeSpeedThreshold = 0.35f;
        [Tooltip("Strafe behaviour: half-width of the lane, metres. Estimate.")]
        public float StrafeAmplitudeMetres = 2.2f;
        [Tooltip("Strafe behaviour: shortest random stop, seconds. Estimate.")]
        public float StrafeStopMinSeconds = 0.25f;
        [Tooltip("Strafe behaviour: longest random stop, seconds. Estimate.")]
        public float StrafeStopMaxSeconds = 0.8f;
        [Tooltip("Rush behaviour stops closing inside this, metres. Estimate.")]
        public float RushStopDistanceMetres = 6f;
        [Tooltip("1v1: reload behind cover at or under this magazine " +
                 "fraction when the player is not visible. Estimate.")]
        public float DuelLowAmmoFraction = 0.25f;
        [Tooltip("1v1: shortest hold on an angle before moving, seconds. Estimate.")]
        public float DuelHoldMinSeconds = 0.8f;
        [Tooltip("1v1: longest hold, seconds. Estimate.")]
        public float DuelHoldMaxSeconds = 2.2f;
        [Tooltip("Wanting to move and getting nowhere this long, " +
                 "seconds, counts as blocked: the bot jumps once, " +
                 "and if it is still blocked the behaviour picks " +
                 "again. Bots collide with cover now, so this is a " +
                 "real state, not a safety net. Estimate.")]
        public float BlockedSeconds = 0.6f;
        [Tooltip("A blocked bot jumps before giving up on the goal " +
                 "(a crate under the 1 m jump is a route, a wall is " +
                 "not). The jump is the player's jump, same motor.")]
        public bool JumpWhenBlocked = true;

        [Header("Planning (a planner only ever names a point)")]
        [Tooltip("NavMesh path queries at most this often per bot, " +
                 "seconds, staggered across the pool. Planning is " +
                 "slowed down; the 128 Hz motor never is.")]
        public float NavMeshReplanSeconds = 0.25f;
        [Tooltip("A NavMesh goal must move this far, metres, before " +
                 "it is worth a new path.")]
        public float NavMeshGoalMoveMetres = 1f;
        [Tooltip("Snap distance onto the NavMesh, metres, for a bot " +
                 "knocked off it and for a goal beside it.")]
        public float NavMeshSnapMetres = 2f;
        [Tooltip("A waypoint node this close, metres, counts as " +
                 "passed; the bot runs through nodes, it only plants " +
                 "at the goal.")]
        public float WaypointReachMetres = 0.35f;

        [Header("Fire control (rates and magazines come from WeaponData)")]
        [Tooltip("Inside this, metres, automatics spray and " +
                 "semi-automatics fire as fast as the weapon allows. Estimate.")]
        public float CloseRangeMetres = 10f;
        [Tooltip("Between close and this, metres, bursts; beyond, " +
                 "single taps. Estimate.")]
        public float MidRangeMetres = 25f;
        [Tooltip("Shortest mid-range burst, shots.")]
        public int MidBurstMinShots = 3;
        [Tooltip("Longest mid-range burst, shots.")]
        public int MidBurstMaxShots = 5;
        [Tooltip("Pause between mid bursts before discipline scaling, " +
                 "seconds. Estimate.")]
        public float BurstPauseSeconds = 0.38f;
        [Tooltip("Pause between far taps before discipline scaling, " +
                 "seconds. Estimate.")]
        public float TapPauseSeconds = 0.50f;
        [Tooltip("ADS is only considered past this, metres. Estimate.")]
        public float AdsMinDistanceMetres = 22f;
        [Tooltip("The Operator must be fully scoped and settled this " +
                 "long before firing, seconds. Estimate.")]
        public float ScopeSettleSeconds = 0.35f;
        [Tooltip("How fast the acquisition overshoot dies away, " +
                 "per second (exponential). Estimate.")]
        public float OvershootDecayPerSecond = 6f;
        [Tooltip("Aim noise re-rolls this often while tracking, " +
                 "seconds, so a bot is not wrong by one fixed " +
                 "offset forever. Estimate.")]
        public float NoiseResampleSeconds = 0.45f;

        [Header("Peek styles")]
        public PeekTuning Wide = new PeekTuning();
        public PeekTuning Shoulder = new PeekTuning
        {
            ExposeMetres = 0.55f, HoldMinSeconds = 0.15f,
            HoldMaxSeconds = 0.28f, HideMinSeconds = 0.45f,
            HideMaxSeconds = 1.0f, PositionJitterMetres = 0.12f
        };
        public PeekTuning Jiggle = new PeekTuning
        {
            ExposeMetres = 0.95f, HoldMinSeconds = 0.08f,
            HoldMaxSeconds = 0.16f, HideMinSeconds = 0.12f,
            HideMaxSeconds = 0.30f, PositionJitterMetres = 0.20f
        };
        public PeekTuning HoldAngle = new PeekTuning
        {
            ExposeMetres = 0.75f, HoldMinSeconds = 2.5f,
            HoldMaxSeconds = 4.5f, HideMinSeconds = 0.4f,
            HideMaxSeconds = 0.9f, PositionJitterMetres = 0.25f,
            StaysOut = true
        };

        [Header("Pool, defaults, probe")]
        [Tooltip("Hard pool capacity. Bots are built once, on demand " +
                 "up to this, before a session starts; the tick " +
                 "never instantiates.")]
        public int PoolCapacity = 50;
        [Tooltip("Weapon index (Vandal, Phantom, Operator, Ghost, " +
                 "Sheriff, Knife) for the existing peek and 1v1 modes.")]
        public int ModeWeaponIndex = 0;
        [Tooltip("Master seed when the run settings carry none.")]
        public int DefaultSeed = 20261215;
        [Tooltip("Crosshair within this angle of a peek point when " +
                 "the bot comes out counts as pre-aimed, degrees. Estimate.")]
        public float PreAimAngleDegrees = 2.5f;
        [Tooltip("Performance probe warm-up before sampling, seconds.")]
        public float PerfWarmupSeconds = 2f;
        [Tooltip("Performance probe sampling window, seconds.")]
        public float PerfSampleSeconds = 10f;

        public PeekTuning PeekFor(BotBehaviorKind behavior)
        {
            if (behavior == BotBehaviorKind.PeekShoulder) return Shoulder;
            if (behavior == BotBehaviorKind.PeekJiggle) return Jiggle;
            if (behavior == BotBehaviorKind.HoldAngle) return HoldAngle;
            return Wide;
        }
    }

    /// <summary>
    /// A preset's numbers copied out, with the run settings' overrides
    /// already applied. Agents and the simulation read this, never the
    /// asset, so an in-game override cannot write back into a
    /// ScriptableObject and a Play-mode Inspector edit lands on the
    /// next spawn rather than mid-burst.
    /// </summary>
    public struct BotSkill
    {
        public float ReactionMinSeconds;
        public float ReactionMaxSeconds;
        public float RetaliationDelaySeconds;
        public float TurnSpeedDegrees;
        public float AimNoiseDegrees;
        public float HeadTendency;
        public float TrackingDelaySeconds;
        public float OvershootFraction;
        public float OvershootMaxDegrees;
        public float FireThresholdDegrees;
        public float CounterStrafeProbability;
        public float RecoilControlFactor;
        public float RecoilControlLagSeconds;
        public float BurstDiscipline;
        public float CrouchProbability;
        public float AdsProbability;
        // Patch v2 aim model (see BotDifficultyPreset tooltips).
        public float HeadIntent;
        public float FirstShotErrorDegrees;
        public float TrackingErrorDegrees;
        public float TrackingFactor;
        public float LeadFactor;
        public float LeadErrorFraction;
        public float MicroCorrectionFactor;
        public float PlacementSettleSeconds;
        public float ReloadMagazineFraction;
        public TuningConfidence Confidence;

        public static BotSkill From(BotDifficultyPreset preset)
        {
            BotSkill s = new BotSkill();
            if (preset == null)
                preset = BotDefaults.MediumValues();
            s.ReactionMinSeconds = preset.ReactionMinSeconds;
            s.ReactionMaxSeconds = preset.ReactionMaxSeconds;
            s.RetaliationDelaySeconds = preset.RetaliationDelaySeconds;
            s.TurnSpeedDegrees = preset.TurnSpeedDegrees;
            s.AimNoiseDegrees = preset.AimNoiseDegrees;
            s.HeadTendency = preset.HeadTendency;
            s.TrackingDelaySeconds = preset.TrackingDelaySeconds;
            s.OvershootFraction = preset.OvershootFraction;
            s.OvershootMaxDegrees = preset.OvershootMaxDegrees;
            s.FireThresholdDegrees = preset.FireThresholdDegrees;
            s.CounterStrafeProbability = preset.CounterStrafeProbability;
            s.RecoilControlFactor = preset.RecoilControlFactor;
            s.RecoilControlLagSeconds = preset.RecoilControlLagSeconds;
            s.BurstDiscipline = preset.BurstDiscipline;
            s.CrouchProbability = preset.CrouchProbability;
            s.AdsProbability = preset.AdsProbability;
            s.HeadIntent = preset.HeadIntent;
            // Assets written before patch v2 carry zeroes in the new
            // fields; fall back to the legacy noise / sane defaults
            // rather than a laser or a statue.
            s.FirstShotErrorDegrees = preset.FirstShotErrorDegrees > 0f
                ? preset.FirstShotErrorDegrees
                : Mathf.Max(0.1f, preset.AimNoiseDegrees);
            s.TrackingErrorDegrees = preset.TrackingErrorDegrees > 0f
                ? preset.TrackingErrorDegrees
                : Mathf.Max(0.05f, preset.AimNoiseDegrees);
            s.TrackingFactor = preset.TrackingFactor;
            s.LeadFactor = preset.LeadFactor;
            s.LeadErrorFraction = preset.LeadErrorFraction;
            s.MicroCorrectionFactor = preset.MicroCorrectionFactor;
            s.PlacementSettleSeconds = preset.PlacementSettleSeconds;
            s.ReloadMagazineFraction = preset.ReloadMagazineFraction;
            s.Confidence = preset.Confidence;
            return s;
        }
    }

    /// <summary>
    /// The one place the shipped preset numbers live in code, used by
    /// BotCatalog to write a missing asset and by tests to check the
    /// checked-in assets still say what the specification says. The
    /// assets are the runtime source; this never runs over an
    /// existing one.
    /// </summary>
    public static class BotDefaults
    {
        public static BotDifficultyPreset MediumValues()
        {
            return Fill(ScriptableObject.CreateInstance<BotDifficultyPreset>(),
                BotDifficultyChoice.Medium);
        }

        public static BotDifficultyPreset Fill(BotDifficultyPreset p,
            BotDifficultyChoice choice)
        {
            // Patch v2 table. Hard and up: reaction mean+-spread,
            // first-shot sigma, tracking factor, head intent, recoil
            // control and counter-strafe are the spec 3.2 values
            // (Verified); turn/overshoot/threshold/lead/micro and
            // Easy/Medium are Estimated, calibrated so the static
            // 10 m headshot rate lands in band (diagnosis report).
            // AimNoiseDegrees mirrors TrackingErrorDegrees.
            switch (choice)
            {
                case BotDifficultyChoice.Easy:
                    p.DisplayName = "Easy";
                    p.ReactionMinSeconds = 0.60f; p.ReactionMaxSeconds = 0.90f;
                    p.RetaliationDelaySeconds = 0.55f;
                    p.TurnSpeedDegrees = 150f; p.AimNoiseDegrees = 1.6f;
                    p.HeadTendency = 0.04f; p.TrackingDelaySeconds = 0.28f;
                    p.OvershootFraction = 0.35f; p.OvershootMaxDegrees = 4f;
                    p.FireThresholdDegrees = 1.4f;
                    p.CounterStrafeProbability = 0.05f;
                    p.RecoilControlFactor = 0.15f;
                    p.RecoilControlLagSeconds = 0.35f;
                    p.BurstDiscipline = 0.15f; p.CrouchProbability = 0.05f;
                    p.AdsProbability = 0.15f;
                    p.FirstShotErrorDegrees = 2.6f;
                    p.TrackingErrorDegrees = 1.6f; p.TrackingFactor = 7.0f;
                    p.LeadFactor = 0.25f; p.LeadErrorFraction = 0.60f;
                    p.MicroCorrectionFactor = 0.25f;
                    p.PlacementSettleSeconds = 2.6f;
                    p.ReloadMagazineFraction = 0.10f;
                    p.Confidence = TuningConfidence.Estimated;
                    break;
                case BotDifficultyChoice.Hard:
                    p.DisplayName = "Hard";
                    p.ReactionMinSeconds = 0.20f; p.ReactionMaxSeconds = 0.28f;
                    p.RetaliationDelaySeconds = 0.24f;
                    p.TurnSpeedDegrees = 460f; p.AimNoiseDegrees = 0.75f;
                    p.HeadTendency = 0.25f; p.TrackingDelaySeconds = 0.08f;
                    p.OvershootFraction = 0.15f; p.OvershootMaxDegrees = 2f;
                    p.FireThresholdDegrees = 0.45f;
                    p.CounterStrafeProbability = 0.70f;
                    p.RecoilControlFactor = 0.50f;
                    p.RecoilControlLagSeconds = 0.15f;
                    p.BurstDiscipline = 0.80f; p.CrouchProbability = 0.25f;
                    p.AdsProbability = 0.60f;
                    p.FirstShotErrorDegrees = 1.2f;
                    p.TrackingErrorDegrees = 0.75f; p.TrackingFactor = 2.0f;
                    p.LeadFactor = 0.65f; p.LeadErrorFraction = 0.30f;
                    p.MicroCorrectionFactor = 0.55f;
                    p.PlacementSettleSeconds = 1.6f;
                    p.ReloadMagazineFraction = 0.30f;
                    p.Confidence = TuningConfidence.Verified;
                    break;
                case BotDifficultyChoice.Expert:
                    p.DisplayName = "Expert";
                    p.ReactionMinSeconds = 0.18f; p.ReactionMaxSeconds = 0.24f;
                    p.RetaliationDelaySeconds = 0.21f;
                    p.TurnSpeedDegrees = 700f; p.AimNoiseDegrees = 0.50f;
                    p.HeadTendency = 0.30f; p.TrackingDelaySeconds = 0.056f;
                    p.OvershootFraction = 0.08f; p.OvershootMaxDegrees = 1f;
                    p.FireThresholdDegrees = 0.30f;
                    p.CounterStrafeProbability = 0.85f;
                    p.RecoilControlFactor = 0.65f;
                    p.RecoilControlLagSeconds = 0.08f;
                    p.BurstDiscipline = 1.0f; p.CrouchProbability = 0.30f;
                    p.AdsProbability = 0.70f;
                    p.FirstShotErrorDegrees = 0.8f;
                    p.TrackingErrorDegrees = 0.50f; p.TrackingFactor = 1.4f;
                    p.LeadFactor = 0.75f; p.LeadErrorFraction = 0.22f;
                    p.MicroCorrectionFactor = 0.65f;
                    p.PlacementSettleSeconds = 1.4f;
                    p.ReloadMagazineFraction = 0.35f;
                    p.Confidence = TuningConfidence.Verified;
                    break;
                case BotDifficultyChoice.Master:
                    p.DisplayName = "Master";
                    p.ReactionMinSeconds = 0.175f; p.ReactionMaxSeconds = 0.225f;
                    p.RetaliationDelaySeconds = 0.20f;
                    p.TurnSpeedDegrees = 820f; p.AimNoiseDegrees = 0.35f;
                    p.HeadTendency = 0.33f; p.TrackingDelaySeconds = 0.04f;
                    p.OvershootFraction = 0.05f; p.OvershootMaxDegrees = 0.7f;
                    p.FireThresholdDegrees = 0.22f;
                    p.CounterStrafeProbability = 0.93f;
                    p.RecoilControlFactor = 0.80f;
                    p.RecoilControlLagSeconds = 0.06f;
                    p.BurstDiscipline = 1.0f; p.CrouchProbability = 0.32f;
                    p.AdsProbability = 0.75f;
                    p.FirstShotErrorDegrees = 0.55f;
                    p.TrackingErrorDegrees = 0.35f; p.TrackingFactor = 1.0f;
                    p.LeadFactor = 0.82f; p.LeadErrorFraction = 0.16f;
                    p.MicroCorrectionFactor = 0.72f;
                    p.PlacementSettleSeconds = 1.2f;
                    p.ReloadMagazineFraction = 0.40f;
                    p.Confidence = TuningConfidence.Verified;
                    break;
                case BotDifficultyChoice.Apex:
                    p.DisplayName = "Apex";
                    p.ReactionMinSeconds = 0.16f; p.ReactionMaxSeconds = 0.20f;
                    p.RetaliationDelaySeconds = 0.18f;
                    p.TurnSpeedDegrees = 950f; p.AimNoiseDegrees = 0.22f;
                    p.HeadTendency = 0.36f; p.TrackingDelaySeconds = 0.028f;
                    p.OvershootFraction = 0.03f; p.OvershootMaxDegrees = 0.5f;
                    p.FireThresholdDegrees = 0.16f;
                    p.CounterStrafeProbability = 0.98f;
                    p.RecoilControlFactor = 0.90f;
                    p.RecoilControlLagSeconds = 0.045f;
                    p.BurstDiscipline = 1.0f; p.CrouchProbability = 0.35f;
                    p.AdsProbability = 0.80f;
                    p.FirstShotErrorDegrees = 0.35f;
                    p.TrackingErrorDegrees = 0.22f; p.TrackingFactor = 0.7f;
                    p.LeadFactor = 0.88f; p.LeadErrorFraction = 0.12f;
                    p.MicroCorrectionFactor = 0.80f;
                    p.PlacementSettleSeconds = 0.8f;
                    p.ReloadMagazineFraction = 0.45f;
                    p.Confidence = TuningConfidence.Verified;
                    break;
                default: // Medium, and Custom starts as Medium
                    p.DisplayName = choice == BotDifficultyChoice.Custom
                        ? "Custom" : "Medium";
                    p.ReactionMinSeconds = 0.35f; p.ReactionMaxSeconds = 0.50f;
                    p.RetaliationDelaySeconds = 0.35f;
                    p.TurnSpeedDegrees = 280f; p.AimNoiseDegrees = 1.1f;
                    p.HeadTendency = 0.14f; p.TrackingDelaySeconds = 0.16f;
                    p.OvershootFraction = 0.25f; p.OvershootMaxDegrees = 3f;
                    p.FireThresholdDegrees = 0.8f;
                    p.CounterStrafeProbability = 0.35f;
                    p.RecoilControlFactor = 0.40f;
                    p.RecoilControlLagSeconds = 0.25f;
                    p.BurstDiscipline = 0.50f; p.CrouchProbability = 0.15f;
                    p.AdsProbability = 0.40f;
                    p.FirstShotErrorDegrees = 1.8f;
                    p.TrackingErrorDegrees = 1.1f; p.TrackingFactor = 4.0f;
                    p.LeadFactor = 0.45f; p.LeadErrorFraction = 0.45f;
                    p.MicroCorrectionFactor = 0.40f;
                    p.PlacementSettleSeconds = 2.0f;
                    p.ReloadMagazineFraction = 0.20f;
                    p.Confidence = TuningConfidence.Estimated;
                    break;
            }
            return p;
        }
    }

    /// <summary>
    /// One bot-range run as the settings panel leaves it. Plain
    /// serializable fields with a schema version, so PlayerPrefs, the
    /// named-preset file and the history record all carry the same
    /// shape and an old or hand-edited file normalises instead of
    /// breaking. Overrides are -1 for "use the preset".
    /// </summary>
    [Serializable]
    public sealed class BotRunSettings
    {
        public const int CurrentVersion = 1;
        public const int WeaponRandom = 6;
        public const int BehaviorTestAll = 9; // after Duel, panel only

        public int version = CurrentVersion;
        public int count = 5;
        public float distanceMetres = 20f;
        public int difficulty = (int)BotDifficultyChoice.Medium;
        public int weapon = 0; // 0-5, or WeaponRandom
        public int behavior = (int)BotBehaviorKind.Strafe;
        public float health = 100f;
        public int armorTier = (int)ArmorTier.None;
        public float respawnSeconds = 1f;
        public bool firingEnabled = true;
        public bool invulnerable;
        public bool outline = true;
        public bool hearing = true;
        public int statFilter = (int)BotStatFilter.All;
        public int seed = 20261215;
        public float reactionOverride = -1f;   // seconds, both ends
        public float turnOverride = -1f;       // degrees per second
        public float noiseOverride = -1f;      // degrees
        public float headOverride = -1f;       // 0-1

        public BotRunSettings Clone()
        {
            return (BotRunSettings)MemberwiseClone();
        }

        public void Normalize(int poolCapacity)
        {
            version = CurrentVersion;
            count = Mathf.Clamp(count, 1, Mathf.Max(1, poolCapacity));
            if (!(distanceMetres > 0f) || float.IsInfinity(distanceMetres))
                distanceMetres = 20f;
            distanceMetres = Mathf.Clamp(distanceMetres, 3f, 55f);
            difficulty = Mathf.Clamp(difficulty, 0,
                (int)BotDifficultyChoice.Apex);
            weapon = Mathf.Clamp(weapon, 0, WeaponRandom);
            behavior = Mathf.Clamp(behavior, 0, BehaviorTestAll);
            health = Mathf.Clamp(health > 0f ? health : 100f, 1f, 1000f);
            armorTier = Mathf.Clamp(armorTier, 0, (int)ArmorTier.Heavy);
            respawnSeconds = Mathf.Clamp(
                respawnSeconds >= 0f ? respawnSeconds : 1f, 0f, 30f);
            statFilter = Mathf.Clamp(statFilter, 0,
                (int)BotStatFilter.BodyOnly);
            reactionOverride = Clean(reactionOverride, 0.16f, 2f);
            turnOverride = Clean(turnOverride, 30f, 1500f);
            noiseOverride = Clean(noiseOverride, 0f, 8f);
            headOverride = Clean(headOverride, 0f, 1f);
        }

        private static float Clean(float value, float min, float max)
        {
            if (value < 0f || float.IsNaN(value) || float.IsInfinity(value))
                return -1f;
            return Mathf.Clamp(value, min, max);
        }

        /// <summary>The preset's skill with this run's overrides on
        /// top. A reaction override sets both ends of the interval,
        /// still floored at 0.18 s by the sampler.</summary>
        public BotSkill SkillFor(BotDifficultyPreset preset)
        {
            BotSkill s = BotSkill.From(preset);
            if (reactionOverride >= 0f)
            {
                s.ReactionMinSeconds = reactionOverride;
                s.ReactionMaxSeconds = reactionOverride;
            }
            if (turnOverride >= 0f) s.TurnSpeedDegrees = turnOverride;
            if (noiseOverride >= 0f) s.AimNoiseDegrees = noiseOverride;
            if (headOverride >= 0f)
            {
                s.HeadTendency = headOverride;
                s.HeadIntent = headOverride;
            }
            return s;
        }
    }
}
