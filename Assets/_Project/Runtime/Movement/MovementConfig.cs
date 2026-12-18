using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Every movement number in one asset (2026-12-16 shared kinematic
    /// motor). Controllers read these fields and the per-weapon
    /// <see cref="WeaponMovementProfile"/> overrides; no speed, rate or
    /// distance is hard-coded in the motor. The deceleration / tagging
    /// figures are the ones the user specified (described by the user as
    /// published tactical-shooter values; not independently verified
    /// online, and the README says so).
    ///
    /// Speed model: r = horizontal speed / the CURRENT WEAPON'S BASE RUN
    /// SPEED (fixed denominator - never the walk / crouch / ADS cap, so a
    /// stance switch cannot make r jump). Deceleration rates are in
    /// speed-ratio per second over three bands of r, integrated
    /// analytically inside a tick so crossing 0.61 / 0.25 mid-tick spends
    /// the remainder at the next band's rate:
    ///   counter-strafe  7.1 / 7.4 / 4.5  -> 0.61 at .055, 0.25 at .104, 0 at .159 s
    ///   release + walk  6.0 / 8.0 / 4.2  -> 0.61 at .065, 0.25 at .110, 0 at .170 s
    ///   release only    defaults to the release+walk table, own fields.
    /// Jump gravity is derived, never stored: g = 8h/t^2, v0 = 4h/t for
    /// height h and total air time t (see MovementLogic).
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Movement Config", fileName = "MovementConfig")]
    public sealed class MovementConfig : ScriptableObject
    {
        /// <summary>0 = pre-2026-12-16 asset (CharacterController tuning).
        /// EnsureDefaults migrates the fields whose meaning changed once;
        /// fields added later keep their initialisers on an old asset.</summary>
        [HideInInspector] public int MovementTuningVersion;

        [Header("Speeds (fallback run speed; carry speed is per weapon)")]
        public float RunSpeed = 5.4f;
        [Tooltip("Legacy absolute fallback, kept for old assets. The motor " +
                 "derives walk from WalkSpeedMultiplier unless a weapon " +
                 "profile carries an explicit override.")]
        public float WalkSpeed = 3.24f;
        [Tooltip("Legacy absolute fallback; see WalkSpeed.")]
        public float CrouchSpeed = 2.7f;
        [Tooltip("Quiet walk as a fraction of the weapon's run speed.")]
        public float WalkSpeedMultiplier = 0.6f;
        [Tooltip("Crouch as a fraction of the weapon's run speed.")]
        public float CrouchSpeedMultiplier = 0.5f;

        [Header("Deceleration bands (r = speed / weapon run speed)")]
        public float DecelerationBandHighRatio = 0.61f;
        public float DecelerationBandLowRatio = 0.25f;
        [Tooltip("Counter-strafe, r above 0.61, ratio per second.")]
        public float CounterStrafeRateHigh = 7.1f;
        public float CounterStrafeRateMid = 7.4f;
        public float CounterStrafeRateLow = 4.5f;
        [Tooltip("No input + walk held, r above 0.61, ratio per second.")]
        public float ReleaseWalkRateHigh = 6.0f;
        public float ReleaseWalkRateMid = 8.0f;
        public float ReleaseWalkRateLow = 4.2f;
        [Tooltip("No input only. Defaults to the release+walk table.")]
        public float ReleaseRateHigh = 6.0f;
        public float ReleaseRateMid = 8.0f;
        public float ReleaseRateLow = 4.2f;
        [Tooltip("Input within this many degrees of dead opposite the " +
                 "velocity counts as a counter-strafe for the debug " +
                 "readout; the velocity maths is component-wise either way.")]
        public float CounterStrafeAngleDegrees = 120f;

        [Header("Acceleration")]
        [Tooltip("Seconds from rest to full run speed on the curve below.")]
        public float AccelerationSeconds = 0.15f;
        [Tooltip("1 = linear; above 1 = fast start easing into the cap. " +
                 "The profile is integrated exactly, so full speed lands " +
                 "at AccelerationSeconds whatever this says.")]
        public float AccelerationCurveExponent = 1.4f;

        [Header("Movement error")]
        [Tooltip("r at or below this is fully accurate.")]
        public float ErrorFreeSpeedRatio = 0.25f;
        [Tooltip("Flat airborne error coefficient (independent of r).")]
        public float AirborneErrorCoefficient = 1f;
        [Tooltip("Flat ladder error coefficient. Firing is blocked on a " +
                 "ladder anyway; this is for the debug readout.")]
        public float LadderErrorCoefficient = 1f;

        [Header("Vertical / jump (gravity derived: g = 8h/t^2)")]
        public float JumpHeightMetres = 1.0f;
        public float JumpAirTimeSeconds = 0.7f;
        [Tooltip("Legacy pre-spec-F air control; superseded by " +
                 "AirWishSpeedCap/AirAccel, kept for old assets.")]
        public float AirControlMultiplier = 0.15f;
        [Tooltip("Seconds after landing before another jump. 0 by design: " +
                 "landing may jump again the same tick, and the run-speed " +
                 "cap is what stops bunny-hop gain, not a lockout.")]
        public float LandingJumpLockout = 0f;
        [Tooltip("A jump pressed this early before touchdown still jumps " +
                 "on landing. Spec F (2026-12-17): 0.10 s, and presses " +
                 "queue instead of overwriting one slot. Estimate, not " +
                 "a published value.")]
        public float JumpBufferSeconds = 0.10f;
        [Tooltip("Fall speed (m/s) a landing must exceed to be audible.")]
        public float AudibleLandingFallSpeed = 3f;

        [Header("Feel patch 2026-12-17 (spec F; estimates unless noted)")]
        [Tooltip("Opposite keys together: Neutral reads 0 (default), " +
                 "LastInputWins takes the most recent press.")]
        public SocdMode Socd = SocdMode.Neutral;
        [Tooltip("Hold jump to auto-hop on every landing. Default OFF: " +
                 "chained jumps are timed presses / wheel notches.")]
        public bool HoldToAutoHop = false;
        [Tooltip("Ticks after landing where ground friction is skipped " +
                 "while speed is above run speed, so a buffered re-jump " +
                 "keeps its air-strafe gain. 1-2 by spec.")]
        public int BhopGraceTicks = 2;
        [Tooltip("Source air model: wish-direction speed cap, m/s. " +
                 "addSpeed = cap - dot(velocity, wishDir); no gain when " +
                 "already faster along wish. Estimate.")]
        public float AirWishSpeedCap = 0.6f;
        [Tooltip("Source air model: acceleration along wish, m/s^2, " +
                 "capped by addSpeed each tick. Calibrated in the " +
                 "diagnosis mirror: rifle single jump +0.147 m/s " +
                 "(target 0.1-0.2), knife 8 chained +0.788 (<=1.0), " +
                 "greedy-optimal strafe ceiling, not a human measure.")]
        public float AirAccel = 2.0f;
        [Tooltip("Hard horizontal speed cap as a multiple of the " +
                 "weapon's run speed. Air strafing may exceed run " +
                 "speed up to this; ground friction then decays it.")]
        public float HardSpeedCapMultiplier = 1.2f;
        [Tooltip("Consecutive failed ground probes before grounded is " +
                 "lost (snap distance stays GroundSnapDistance 0.3 m). " +
                 "2-3 by spec; seams stop flickering.")]
        public int GroundLeaveConfirmTicks = 2;
        [Tooltip("Penetration-recovery passes per tick, hard cap 4.")]
        public int PenetrationRecoveryIterations = 4;
        [Tooltip("Hit normal.y below this while rising is a ceiling: " +
                 "vertical velocity clears, horizontal is kept.")]
        public float CeilingNormalY = -0.35f;
        [Tooltip("Wheel notches queue jump presses, one per notch, " +
                 "never merged. OFF by default because the wheel also " +
                 "cycles weapon slots; ON suppresses slot cycling.")]
        public bool WheelJumpEnabled = false;
        [Tooltip("Mouse-wheel units per notch (Windows reports 120).")]
        public float WheelUnitsPerNotch = 120f;
        [Tooltip("Jump-peek training (Feel_Test covers 1.0/1.2/1.5 m): " +
                 "master switch for peek assists/readouts.")]
        public bool JumpPeekEnabled = true;
        [Tooltip("Silent jump-peek: landing with walk held scales " +
                 "landing loudness by this. Estimate.")]
        public float SilentJumpPeekLandingLoudnessMultiplier = 0.25f;
        [Tooltip("Bot jump-peek probability, Hard. Mirrored into " +
                 "AIDifficultyPreset.JumpPeekProbability (b19 wired).")]
        public float BotJumpPeekProbabilityHard = 0.05f;
        [Tooltip("Bot jump-peek probability, Expert. Mirrored into " +
                 "AIDifficultyPreset.JumpPeekProbability (b19 wired).")]
        public float BotJumpPeekProbabilityExpert = 0.10f;
        [Tooltip("Camera smoothing seconds. 0 = raw counts, no delay, " +
                 "by spec; anything above 0 is a deliberate trade.")]
        public float CameraSmoothingSeconds = 0f;
        [Tooltip("Look-history depth, seconds of yaw/pitch kept for " +
                 "tick-time sampling (about 100 ms by spec).")]
        public float LookHistorySeconds = 0.12f;
        [Tooltip("Player accumulator: max 128 Hz ticks per frame.")]
        public int MaxTicksPerFrame = 4;

        [Header("Capsule / eye (m)")]
        public float StandingHeight = 1.8f;
        public float CrouchingHeight = 1.3f;
        [Tooltip("About 1.6; the project's long-standing 1.62 is kept so " +
                 "calibration-wall sight lines do not move.")]
        public float StandingEyeHeight = 1.62f;
        public float CrouchingEyeHeight = 1.1f;
        public float Radius = 0.35f;
        [Tooltip("Seconds for a full crouch or stand, capsule and eye together.")]
        public float CrouchTransitionSeconds = 0.15f;

        [Header("Collision")]
        [Tooltip("Gap kept from every surface, so a cast never starts " +
                 "exactly touching (PhysX reports nothing for a shape " +
                 "that already overlaps).")]
        public float SkinWidth = 0.02f;
        [Tooltip("Collide-and-slide iterations per tick, hard cap.")]
        public int MaxSlideIterations = 4;
        [Tooltip("Highest ledge walked up without jumping. Above it is a wall.")]
        public float StepHeight = 0.4f;
        [Tooltip("How far past a riser face the step-top probe looks.")]
        public float StepProbeDepth = 0.08f;
        [Tooltip("A hit normal with y at or below this is wall-like enough " +
                 "to try a step; steep slopes (50 degrees is y=0.64) never " +
                 "get stepped up.")]
        public float StepWallMaxNormalY = 0.35f;
        [Tooltip("Down-step / down-slope ground snap, only when previously " +
                 "grounded, not jumping and not rising.")]
        public float GroundSnapDistance = 0.3f;
        [Tooltip("Steepest walkable slope. Steeper is slid down, never stood on.")]
        public float MaxSlopeDegrees = 45f;
        [Tooltip("The ground cast starts this far above the feet so an " +
                 "exactly-touching capsule still reports its floor.")]
        public float GroundProbeLift = 0.1f;

        [Header("Ladder")]
        public float LadderClimbSpeed = 3f;
        [Tooltip("Horizontal distance from the ladder volume at which " +
                 "pushing toward it (or interact) attaches.")]
        public float LadderAttachDistance = 0.45f;
        [Tooltip("Seconds after jumping off before the same ladder can " +
                 "grab again.")]
        public float LadderReattachCooldown = 0.35f;
        public float LadderJumpOutSpeed = 2.2f;
        [Tooltip("Fraction of the normal jump speed kept when jumping off.")]
        public float LadderJumpSpeedMultiplier = 0.6f;

        [Header("Actor vs actor")]
        [Tooltip("Horizontal speed an actor is slid off another's head " +
                 "with. A head is never ground.")]
        public float ActorHeadSlideSpeed = 2.5f;
        [Tooltip("Feet within this far below another's head top still " +
                 "count as landing on the head, not as a side hit.")]
        public float ActorHeadContactTolerance = 0.25f;

        [Header("Tagging (hit slow). Multipliers are what REMAINS")]
        public bool TaggingEnabled = true;
        [Tooltip("Standard hit: slowed BY 70%, so 30% of speed remains.")]
        public float TaggingRemainingSpeedMultiplier = 0.30f;
        [Tooltip("Through-wall hit: slowed BY 25%, so 75% remains. No " +
                 "penetrating ballistics exist yet; the interface is ready.")]
        public float TaggingThroughWallRemainingSpeedMultiplier = 0.75f;
        public float TaggingDurationSeconds = 0.4f;
        [Tooltip("Delay between the hit and the slow taking effect.")]
        public float TaggingOnsetSeconds = 0.05f;

        [Header("Footsteps")]
        [Tooltip("Metres of ground actually covered per running step.")]
        public float FootstepStrideMetres = 1.7f;
        [Tooltip("Loudness carried by the footstep event (1 = full run). " +
                 "Hearing range itself is the bots' config (about 20 m).")]
        public float FootstepLoudness = 1f;
        public float LandingLoudness = 1f;

        [Header("Camera presentation (no head bob, ever)")]
        [Tooltip("Landing dip depth at a full jump landing, metres.")]
        public float LandingDipMetres = 0.07f;
        [Tooltip("Fall speed that earns the full dip; scaled below it.")]
        public float LandingDipFullFallSpeed = 5.7f;
        public float LandingDipSeconds = 0.22f;
        [Tooltip("SmoothDamp time for grounded vertical presentation " +
                 "(steps, slopes). Airborne Y is never smoothed.")]
        public float VerticalSmoothSeconds = 0.06f;

        [Header("Legacy (pre-2026-12-16, unused by the kinematic motor)")]
        public float GroundAcceleration = 90f;
        public float GroundDeceleration = 55f;
        public float Gravity = -15.5f;
        public float JumpSpeed = 4.7f;
        public float GroundedStickSpeed = -3f;

        private void OnEnable()
        {
            EnsureDefaults();
        }

        /// <summary>One-time migration of an asset serialised before the
        /// shared motor: the fields that already existed keep their old
        /// serialised values on load (crouch 1.25, jump lockout 0.12, old
        /// absolute walk/crouch), so they are moved to the new spec here
        /// exactly once. A fresh asset runs the same path onto the same
        /// numbers. Later Inspector tuning is never overwritten.</summary>
        public void EnsureDefaults()
        {
            if (MovementTuningVersion >= 2)
                return;
            if (MovementTuningVersion == 1)
            {
                // Spec F migration: new fields may load as 0/false on a
                // v1 asset; set them once. JumpBufferSeconds moves
                // 0.12 -> 0.10 (the spec value); everything else the
                // user tuned stays.
                JumpBufferSeconds = 0.10f;
                Socd = SocdMode.Neutral;
                HoldToAutoHop = false;
                BhopGraceTicks = 2;
                AirWishSpeedCap = 0.6f;
                AirAccel = 2.0f;
                HardSpeedCapMultiplier = 1.2f;
                GroundLeaveConfirmTicks = 2;
                PenetrationRecoveryIterations = 4;
                CeilingNormalY = -0.35f;
                WheelJumpEnabled = false;
                WheelUnitsPerNotch = 120f;
                JumpPeekEnabled = true;
                SilentJumpPeekLandingLoudnessMultiplier = 0.25f;
                BotJumpPeekProbabilityHard = 0.05f;
                BotJumpPeekProbabilityExpert = 0.10f;
                CameraSmoothingSeconds = 0f;
                LookHistorySeconds = 0.12f;
                MaxTicksPerFrame = 4;
                MovementTuningVersion = 2;
                return;
            }
            // Every field of the new model, not only the ones that changed
            // meaning: an asset serialised before these fields existed may
            // load them as 0 / false, and a 0 walk multiplier or a disabled
            // tagging flag must never be how the new motor first runs.
            WalkSpeedMultiplier = 0.6f;
            CrouchSpeedMultiplier = 0.5f;
            DecelerationBandHighRatio = 0.61f;
            DecelerationBandLowRatio = 0.25f;
            CounterStrafeRateHigh = 7.1f;
            CounterStrafeRateMid = 7.4f;
            CounterStrafeRateLow = 4.5f;
            ReleaseWalkRateHigh = 6.0f;
            ReleaseWalkRateMid = 8.0f;
            ReleaseWalkRateLow = 4.2f;
            ReleaseRateHigh = 6.0f;
            ReleaseRateMid = 8.0f;
            ReleaseRateLow = 4.2f;
            CounterStrafeAngleDegrees = 120f;
            AccelerationSeconds = 0.15f;
            AccelerationCurveExponent = 1.4f;
            ErrorFreeSpeedRatio = 0.25f;
            AirborneErrorCoefficient = 1f;
            LadderErrorCoefficient = 1f;
            JumpHeightMetres = 1.0f;
            JumpAirTimeSeconds = 0.7f;
            AirControlMultiplier = 0.15f;
            LandingJumpLockout = 0f;
            JumpBufferSeconds = 0.10f;
            AudibleLandingFallSpeed = 3f;
            CrouchingHeight = 1.3f;
            CrouchingEyeHeight = 1.1f;
            CrouchTransitionSeconds = 0.15f;
            SkinWidth = 0.02f;
            MaxSlideIterations = 4;
            StepHeight = 0.4f;
            StepProbeDepth = 0.08f;
            StepWallMaxNormalY = 0.35f;
            GroundSnapDistance = 0.3f;
            MaxSlopeDegrees = 45f;
            GroundProbeLift = 0.1f;
            LadderClimbSpeed = 3f;
            LadderAttachDistance = 0.45f;
            LadderReattachCooldown = 0.35f;
            LadderJumpOutSpeed = 2.2f;
            LadderJumpSpeedMultiplier = 0.6f;
            ActorHeadSlideSpeed = 2.5f;
            ActorHeadContactTolerance = 0.25f;
            TaggingEnabled = true;
            TaggingRemainingSpeedMultiplier = 0.30f;
            TaggingThroughWallRemainingSpeedMultiplier = 0.75f;
            TaggingDurationSeconds = 0.4f;
            TaggingOnsetSeconds = 0.05f;
            FootstepStrideMetres = 1.7f;
            FootstepLoudness = 1f;
            LandingLoudness = 1f;
            LandingDipMetres = 0.07f;
            LandingDipFullFallSpeed = 5.7f;
            LandingDipSeconds = 0.22f;
            VerticalSmoothSeconds = 0.06f;
            WalkSpeed = RunSpeed * WalkSpeedMultiplier;
            CrouchSpeed = RunSpeed * CrouchSpeedMultiplier;
            MovementTuningVersion = 2;
        }
    }
}
