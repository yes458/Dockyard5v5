using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// One shot's spread, taken apart. Base, Movement and Spray are cone
    /// half-angles in degrees AFTER the ADS scaling that applies to each
    /// (base lerps to the weapon's ADS base, movement and spray take the
    /// ADS multiplier), so the debug panel's three lines always add up:
    /// Total = (Base + Movement + Spray) * PostureMultiplier.
    /// </summary>
    public struct SpreadBreakdown
    {
        public float Base;
        public float Movement;
        public float Spray;
        public float PostureMultiplier;
        public float Total;
    }

    /// <summary>
    /// The movement error as state: the last tick's speed ratio,
    /// coefficient, grounded flag and error, read straight off the
    /// motor's actual horizontal speed. Nothing lags and nothing
    /// decays on a second timer (the pre-2026-12-16 recovery decay is
    /// gone): the motor's own deceleration is the only stop there is,
    /// so the tick the speed reaches a quarter of the weapon's run
    /// speed is the tick the movement error is exactly zero, and the
    /// tick it leaves the ground is the tick the airborne error
    /// applies. The class and its Tick shape stay because the player
    /// and every bot already tick one of these per simulation tick and
    /// the shot then reads one consistent snapshot; dt is accepted
    /// and deliberately unused. Ticked once per 128 Hz simulation
    /// tick by WeaponController (and by BotCombatState for a bot).
    /// </summary>
    public sealed class MovementErrorState
    {
        /// <summary>Movement error, degrees, before ADS and posture.</summary>
        public float Current { get; private set; }
        /// <summary>r: horizontal speed over the weapon's fixed baseline
        /// run speed. Not clamped above 1, so a debug readout can show
        /// an over-speed if one ever exists; the coefficient clamps.</summary>
        public float SpeedRatio { get; private set; }
        /// <summary>clamp01((r - 0.25) / 0.75) grounded; airborne, the
        /// config's flat airborne coefficient, the same number the motor
        /// debug readout shows. The error itself is the asset's flat
        /// airborne degrees either way.</summary>
        public float ErrorCoefficient { get; private set; }
        public bool IsGrounded { get; private set; }

        public MovementErrorState()
        {
            IsGrounded = true;
        }

        public void Reset()
        {
            Current = 0f;
            SpeedRatio = 0f;
            ErrorCoefficient = 0f;
            IsGrounded = true;
        }

        public float Tick(WeaponData weapon, float horizontalSpeed,
            bool grounded, bool crouching, float dt)
        {
            return Tick(weapon, horizontalSpeed, grounded, crouching, dt, null);
        }

        /// <summary>The tick with the motor's own config, so the accurate
        /// threshold and the airborne coefficient are MovementLogic's
        /// numbers, never a second copy that a retune could part from.
        /// A null config means the shipped threshold.</summary>
        public float Tick(WeaponData weapon, float horizontalSpeed,
            bool grounded, bool crouching, float dt, MovementConfig config)
        {
            SpeedRatio = SpreadModel.SpeedRatio(weapon, horizontalSpeed);
            ErrorCoefficient = grounded
                ? SpreadModel.MovementErrorCoefficient(SpeedRatio, config)
                : config != null ? config.AirborneErrorCoefficient : 1f;
            IsGrounded = grounded;
            Current = SpreadModel.TargetMovementError(weapon,
                horizontalSpeed, grounded, crouching, config);
            return Current;
        }
    }

    /// <summary>
    /// The whole spread model as pure functions over a WeaponData asset,
    /// so the firing path, the crosshair, the debug panel, setup
    /// validation and the EditMode tests can never disagree. Every number
    /// is the asset's; this class holds formulas only.
    ///
    /// Final half-angle = (base + movement + spray) * posture.
    /// - Base is the standing first shot: small but not zero for the
    ///   rifles, lerping to the weapon's own ADS base as the aim comes up.
    ///   The Operator's ADS base is 0, so a fully scoped, stationary shot
    ///   is exact, while its hip base is large.
    /// - Movement is one speed-ratio rule (2026-12-16), never anchors
    ///   per stance: r is horizontal speed over the weapon's fixed
    ///   baseline run speed - not the walk, crouch, ADS or tagged speed
    ///   of the moment, so no stance change can jump r - the coefficient
    ///   is clamp01((r - 0.25) / 0.75) and the grounded error is that
    ///   coefficient times the asset's run error. At or under r 0.25 the
    ///   movement error is exactly 0, at the 0.61 deceleration mark the
    ///   coefficient is 0.48, at a full run 1. Quiet-walking (r 0.60)
    ///   and crouching (r 0.50) fall out of the same line, crouching
    ///   then taking the posture factor; the air is one large flat
    ///   error independent of r, jumping in place included. No decay
    ///   timer sits on top of the motor's stop.
    /// - Spray is the asset's per-shot array (index = shots already fired
    ///   in this burst, so element 0 is the first shot's 0), clamped to
    ///   the last element past the array and capped at maxSprayError.
    ///   The burst itself lives in RecoilModel: refire before
    ///   recoveryTime and the count (and this error) keeps climbing, wait
    ///   it out and both reset together, which is why taps and short
    ///   bursts are more accurate than a held spray.
    /// - Posture multiplies the sum: standing and crouching factors are
    ///   both the asset's.
    /// ADS also slows the fire rate and the feet, each by its own asset
    /// multiplier with its own switch; those two functions live here so
    /// the controller and the tests read one rule.
    /// </summary>
    public static class SpreadModel
    {
        /// <summary>r at and under which a grounded shot carries no
        /// movement error at all, and draws centre-biased.</summary>
        public const float ShippedErrorFreeSpeedRatio = 0.25f;

        /// <summary>r: horizontal speed over the weapon's fixed
        /// baseline RunSpeed. The denominator never follows walk,
        /// crouch, ADS or tagging, so entering any of them at one
        /// actual speed leaves r exactly where it was. 0 with no
        /// weapon or no run speed to divide by.</summary>
        public static float SpeedRatio(WeaponData weapon,
            float horizontalSpeed)
        {
            if (weapon == null || weapon.RunSpeed <= 0f)
                return 0f;
            return Mathf.Max(0f, horizontalSpeed) / weapon.RunSpeed;
        }

        /// <summary>clamp01((r - 0.25) / 0.75): 0 at r 0.25, 0.48 at
        /// r 0.61, 1 at r 1 and past it. The one coefficient the motor
        /// debug readout, the spread and the tests all mean.</summary>
        public static float MovementErrorCoefficient(float speedRatio)
        {
            return MovementErrorCoefficient(speedRatio, null);
        }

        /// <summary>The coefficient with the motor's config: literally
        /// MovementLogic.ErrorCoefficient, so the spread, the motor and
        /// the debug panel cannot disagree after a threshold retune.
        /// Null keeps the shipped 0.25 for pure callers with no motor
        /// (validation, tests, a bot whose agent wired no config).</summary>
        public static float MovementErrorCoefficient(float speedRatio,
            MovementConfig config)
        {
            if (config != null)
                return MovementLogic.ErrorCoefficient(speedRatio, config);
            return Mathf.Clamp01((speedRatio - ShippedErrorFreeSpeedRatio) /
                (1f - ShippedErrorFreeSpeedRatio));
        }

        /// <summary>The movement error at one actual speed, degrees.
        /// Crouching is accepted for the call shape every caller
        /// already has and changes nothing here: a crouching player's
        /// speed is lower, which the ratio already sees, and the
        /// posture factor in Compute is crouching's own term. Giving
        /// crouch a second anchor as well would count it twice.</summary>
        public static float TargetMovementError(WeaponData weapon,
            float horizontalSpeed, bool grounded, bool crouching)
        {
            return TargetMovementError(weapon, horizontalSpeed, grounded,
                crouching, null);
        }

        public static float TargetMovementError(WeaponData weapon,
            float horizontalSpeed, bool grounded, bool crouching,
            MovementConfig config)
        {
            if (weapon == null || weapon.IsMelee)
                return 0f;
            if (!grounded)
                return Mathf.Max(0f, weapon.AirborneSpread);
            return Mathf.Max(0f, weapon.RunMovementSpread) *
                MovementErrorCoefficient(
                    SpeedRatio(weapon, horizontalSpeed), config);
        }

        /// <summary>Spray error for a shot with this many already fired in
        /// the burst. The array is read on every call, never copied, so an
        /// Inspector edit in Play mode lands on the next shot.</summary>
        public static float SprayError(WeaponData weapon, int shotsInBurst)
        {
            if (weapon == null || weapon.IsMelee ||
                weapon.SprayErrorByShot == null ||
                weapon.SprayErrorByShot.Length == 0)
                return 0f;
            int index = Mathf.Clamp(shotsInBurst, 0,
                weapon.SprayErrorByShot.Length - 1);
            return Mathf.Clamp(weapon.SprayErrorByShot[index], 0f,
                Mathf.Max(0f, weapon.maxSprayError));
        }

        public static SpreadBreakdown Compute(WeaponData weapon,
            float movementError, bool crouching, int shotsInBurst,
            float aimAmount)
        {
            SpreadBreakdown result = new SpreadBreakdown();
            result.PostureMultiplier = 1f;
            if (weapon == null || weapon.IsMelee)
                return result;
            float aim = Mathf.Clamp01(aimAmount);
            float adsScale = Mathf.Lerp(1f, weapon.AdsSpreadMultiplier, aim);
            result.Base = Mathf.Max(0f, Mathf.Lerp(weapon.HipBaseSpread,
                weapon.AdsBaseSpread, aim));
            result.Movement = Mathf.Max(0f, movementError) * adsScale;
            result.Spray = SprayError(weapon, shotsInBurst) * adsScale;
            result.PostureMultiplier = crouching
                ? weapon.CrouchSpreadMultiplier
                : weapon.StandingSpreadMultiplier;
            result.Total = (result.Base + result.Movement + result.Spray) *
                result.PostureMultiplier;
            return result;
        }

        /// <summary>The same sum with the movement error read straight
        /// off the speed: validation and tests that ask "what is running
        /// worth" without ticking a state. Identical to the ticked path,
        /// because the state holds no lag of its own.</summary>
        public static SpreadBreakdown ComputeForSpeed(WeaponData weapon,
            float horizontalSpeed, bool grounded, bool crouching,
            int shotsInBurst, float aimAmount)
        {
            return Compute(weapon,
                TargetMovementError(weapon, horizontalSpeed, grounded, crouching),
                crouching, shotsInBurst, aimAmount);
        }

        /// <summary>Seconds between shots, ADS included. Aiming is the
        /// latched/held state, not the eased amount, so the cadence a held
        /// spray settles into is one number, and the switch turns the whole
        /// penalty off without touching the multiplier.</summary>
        public static float FireInterval(WeaponData weapon, bool aiming)
        {
            float interval = weapon.FireInterval;
            if (aiming && weapon.AdsFireRateEnabled)
                interval /= Mathf.Clamp(weapon.AdsFireRateMultiplier, 0.05f, 4f);
            return interval;
        }

        /// <summary>Feet while aiming, eased with the aim amount so the
        /// slowdown arrives with the gun; 1 when the switch is off.</summary>
        public static float MoveSpeedMultiplier(WeaponData weapon, float aimAmount)
        {
            if (weapon == null || !weapon.AdsMoveSlowEnabled)
                return 1f;
            return Mathf.Lerp(1f, weapon.AdsMoveSpeedMultiplier,
                Mathf.Clamp01(aimAmount));
        }

        /// <summary>Accurate, for the cone draw: grounded with a zero
        /// movement coefficient (r at or under 0.25). That is the whole
        /// threshold - the same line that zeroes the movement error -
        /// so a shot is never centre-biased while still paying movement
        /// error, and never area-uniform once the error is gone. The
        /// air is never accurate, however slow.</summary>
        public static bool IsAccurate(float errorCoefficient, bool grounded)
        {
            return grounded && errorCoefficient <= 0f;
        }

        /// <summary>One bullet's offset inside the cone, degrees (x
        /// right, y up), drawn the way the shooter's movement says:
        /// moving or airborne, area-uniform over the disc
        /// (radius = R * sqrt(u), mean radius 2R/3, a quarter of shots
        /// inside R/2); accurate, centre-biased by the asset's radial
        /// exponent (the shipped 1: radius = R * u, mean radius R/2,
        /// half the shots inside R/2). The cone's half-angle is the
        /// same either way and the magnitude never exceeds it; only
        /// where inside it the bullet lands changes. Both draws spend
        /// exactly two seeded numbers, so a sequence is repeatable
        /// shot for shot whatever the shooter did.</summary>
        public static Vector2 SampleOffset(SeededRandom random,
            WeaponData weapon, float spreadDegrees,
            float errorCoefficient, bool grounded)
        {
            if (random == null || spreadDegrees <= 0f)
                return Vector2.zero;
            if (!IsAccurate(errorCoefficient, grounded))
                return random.InsideUnitCircle() * spreadDegrees;
            float exponent = weapon != null &&
                weapon.StationarySpreadRadialExponent > 0f
                    ? weapon.StationarySpreadRadialExponent : 1f;
            return random.InsideUnitCircleBiased(exponent) * spreadDegrees;
        }

        /// <summary>The area-uniform draw alone, for calibration code
        /// that wants the moving distribution without a shooter. The
        /// firing paths use the overload above, which knows whether
        /// the shooter was accurate.</summary>
        public static Vector2 SampleOffset(SeededRandom random, float spreadDegrees)
        {
            if (random == null || spreadDegrees <= 0f)
                return Vector2.zero;
            return random.InsideUnitCircle() * spreadDegrees;
        }

        /// <summary>
        /// Turn the view direction by an angular offset, exactly: the
        /// angle between the result and forward is the offset's magnitude,
        /// not a tangent approximation of it. The recoil is already in
        /// forward (the camera carries it), so the order a shot is built
        /// in is recoil view, then this cone, then the raycast.
        /// </summary>
        public static Vector3 ApplyCone(Vector3 forward, Vector3 right,
            Vector3 up, Vector2 offsetDegrees)
        {
            float angle = offsetDegrees.magnitude;
            if (angle <= 0.000001f)
                return forward;
            float radians = angle * Mathf.Deg2Rad;
            Vector3 sideways = (right * (offsetDegrees.x / angle) +
                up * (offsetDegrees.y / angle));
            return (forward * Mathf.Cos(radians) +
                sideways * Mathf.Sin(radians)).normalized;
        }
    }
}
