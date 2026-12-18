using System;
using System.Collections.Generic;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The shared movement contract (2026-12-16): one input snapshot, one
    /// weapon profile, one state vocabulary for the player and every bot.
    /// SurfaceType is FpsTraining.Maps' - Runtime already references Maps,
    /// so there is no second copy of that enum. The prose contract for the
    /// bot / range / weapon workers is Tools/movement-core-contract-2026-12-16.md.
    /// </summary>
    public enum MovementState
    {
        Standing = 0,
        Walking = 1,   // quiet walk held, grounded
        Crouching = 2,
        Airborne = 3,
        Ladder = 4
    }

    /// <summary>Which deceleration band r is in (debug readout). High is
    /// r above 0.61, Mid 0.25..0.61, Low below 0.25; None when the tick
    /// was not a deceleration tick.</summary>
    public enum DecelerationTier
    {
        None = 0,
        High = 1,
        Mid = 2,
        Low = 3
    }

    /// <summary>The three ways to stop, each with its own rate table in
    /// MovementConfig. Release defaults to the ReleaseWalk numbers.</summary>
    public enum DecelerationMode
    {
        CounterStrafe = 0,
        ReleaseWalk = 1,
        Release = 2
    }

    /// <summary>Round freeze / buy phase / cutscene locks. Movement stops
    /// the motor where it stands; Fire is read through KinematicMotor.CanFire
    /// by whoever owns the trigger (a ladder blocks fire the same way).</summary>
    [Flags]
    public enum MovementLock
    {
        None = 0,
        Movement = 1,
        Fire = 2,
        All = Movement | Fire
    }

    /// <summary>
    /// One tick of intent. A plain struct returned by value from a class
    /// implementation, so sampling never boxes and never allocates.
    ///
    /// Discrete presses (JumpPressed, InteractPressed) are EDGE events:
    /// the implementation latches them when they happen (rendered frame,
    /// AI decision) and Sample() consumes and clears them, so a press at
    /// 240 fps is never lost between ticks and one press at 60 fps never
    /// fires on two ticks. Held state is a snapshot.
    ///
    /// Direction: WishDirection (world, XZ) wins when non-zero - that is
    /// the bot path, steering target straight in. Otherwise the motor
    /// builds it from MoveAxis and FacingYawDegrees, which is the player
    /// path (yaw cached from the last rendered frame's mouse).
    /// </summary>
    public struct MovementInputSnapshot
    {
        /// <summary>x = strafe (-1..1), y = forward (-1..1).</summary>
        public Vector2 MoveAxis;
        /// <summary>World-space desired direction, Y ignored. Magnitude
        /// above 1 is clamped; below 1 scales the target speed.</summary>
        public Vector3 WishDirection;
        /// <summary>Degrees, 0 facing +Z, clockwise from above (Unity yaw).</summary>
        public float FacingYawDegrees;
        /// <summary>Degrees, positive looking down. Presentation / ladder
        /// hints only; the motor's climb axis is explicit below.</summary>
        public float LookPitchDegrees;
        /// <summary>+1 climb up, -1 down, on a ladder. The player maps
        /// forward/back onto it; a bot sets it directly.</summary>
        public float ClimbAxis;
        public bool Walk;
        public bool Crouch;
        public bool JumpPressed;
        /// <summary>Jump key held (HoldToAutoHop reads this; default off
        /// in MovementConfig, so held alone never jumps).</summary>
        public bool JumpHeld;
        /// <summary>Jump presses arriving this tick, each queued
        /// separately by the motor (wheel notches included). 0 or 1 for
        /// bots/tests; JumpPressed mirrors Count &gt; 0.</summary>
        public int JumpPressCount;
        /// <summary>Game time of the earliest press in JumpPressCount,
        /// so the buffer window runs from the press, not the tick.</summary>
        public double JumpPressTime;
        /// <summary>Latest press in the count; the motor spreads the
        /// queue expiries between earliest and latest so a same-tick
        /// burst does not share one start time.</summary>
        public double JumpPressTimeLast;
        public bool InteractPressed;
        public bool InteractHeld;
    }

    /// <summary>Optional timed sampling: the player input resolves
    /// timestamped events up to the tick's own time. Bots keep the
    /// untimed Sample(); the motor prefers this when offered.</summary>
    public interface ITimedMovementInput : IMovementInput
    {
        MovementInputSnapshot SampleAt(double tickTime);
    }

    /// <summary>Player and bots implement this and feed the same
    /// KinematicMotor. Implementations are classes, never structs, so the
    /// interface call cannot box in the hot path.</summary>
    public interface IMovementInput
    {
        MovementInputSnapshot Sample();
    }

    /// <summary>A settable input for bots, tests and the movement range's
    /// one-click probes: write the held fields, latch presses, the motor
    /// consumes. The bot planner owns one of these per bot.</summary>
    public sealed class ManualMovementInput : IMovementInput
    {
        public MovementInputSnapshot Held;
        private bool _jumpLatched;
        private bool _interactLatched;

        public void PressJump() { _jumpLatched = true; }
        public void PressInteract() { _interactLatched = true; }

        public MovementInputSnapshot Sample()
        {
            MovementInputSnapshot snapshot = Held;
            snapshot.JumpPressed = _jumpLatched || Held.JumpPressed;
            snapshot.InteractPressed = _interactLatched || Held.InteractPressed;
            _jumpLatched = false;
            _interactLatched = false;
            Held.JumpPressed = false;
            Held.InteractPressed = false;
            return snapshot;
        }
    }

    /// <summary>
    /// What the weapon in hand does to movement. RunSpeed is the base the
    /// whole model hangs off (r's fixed denominator). Walk / crouch come
    /// from MovementConfig's multipliers (0.6 / 0.5) UNLESS an override
    /// here is above zero, in which case that absolute speed is used and
    /// is the asset's responsibility to report. ADS: AdsSpeedMultiplier is
    /// the weapon's own (rifles about 0.74, Operator 0.76 - never cross-
    /// applied), gated by AdsSlowEnabled and eased by AimAmount; sidearms
    /// never aim, so their AimAmount simply stays 0.
    /// </summary>
    public struct WeaponMovementProfile
    {
        public float RunSpeed;
        public float WalkSpeedOverride;
        public float CrouchSpeedOverride;
        public float AdsSpeedMultiplier;
        public bool AdsSlowEnabled;
        public float AimAmount;

        public static WeaponMovementProfile Run(float runSpeed)
        {
            return new WeaponMovementProfile
            {
                RunSpeed = runSpeed,
                AdsSpeedMultiplier = 1f,
                AdsSlowEnabled = false,
                AimAmount = 0f
            };
        }

        /// <summary>Effective ADS factor right now, 1 when not aiming or
        /// when the weapon has the slow switched off.</summary>
        public float EffectiveAdsMultiplier
        {
            get
            {
                if (!AdsSlowEnabled || AimAmount <= 0f)
                    return 1f;
                float multiplier = AdsSpeedMultiplier > 0f ? AdsSpeedMultiplier : 1f;
                return Mathf.Lerp(1f, multiplier, Mathf.Clamp01(AimAmount));
            }
        }
    }

    /// <summary>One audible step (or landing): what was stood on, how loud,
    /// where. Quiet walk, crouch and air raise nothing at all.</summary>
    public struct FootstepEvent
    {
        public SurfaceType Surface;
        public float Loudness;
        public Vector3 Position;
        public bool Landing;
    }

}
