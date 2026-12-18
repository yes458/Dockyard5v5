using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The pure half of the shared motor: speed ratio, banded deceleration,
    /// acceleration curve, air control, tagging, jump derivation and
    /// interpolation. No Physics, no Transform, no allocation - EditMode
    /// drives ten thousand ticks of this and measures the thread's managed
    /// allocation, and the same functions run inside KinematicMotor, so a
    /// green logic test is a statement about the shipped maths, not a copy.
    ///
    /// r is always horizontal speed over the weapon's BASE run speed.
    /// Walk, crouch, ADS and tagging move the target, never the
    /// denominator, so r and the error coefficient cannot jump when a
    /// stance key goes down.
    /// </summary>
    public static class MovementLogic
    {
        public static float SpeedRatio(float horizontalSpeed, float runSpeed)
        {
            return runSpeed > 0f ? horizontalSpeed / runSpeed : 0f;
        }

        /// <summary>clamp01((r - 0.25) / 0.75) with the threshold from the
        /// config: r .25 = 0, r .61 = .48, r 1 = 1. Airborne and ladder
        /// have their own flat coefficients; the motor picks.</summary>
        public static float ErrorCoefficient(float ratio, MovementConfig config)
        {
            float free = config.ErrorFreeSpeedRatio;
            float span = Mathf.Max(0.0001f, 1f - free);
            return Mathf.Clamp01((ratio - free) / span);
        }

        public static DecelerationTier TierFor(float ratio, MovementConfig config)
        {
            if (ratio <= 0f)
                return DecelerationTier.None;
            if (ratio > config.DecelerationBandHighRatio)
                return DecelerationTier.High;
            if (ratio > config.DecelerationBandLowRatio)
                return DecelerationTier.Mid;
            return DecelerationTier.Low;
        }

        public static void Rates(DecelerationMode mode, MovementConfig config,
            out float high, out float mid, out float low)
        {
            switch (mode)
            {
                case DecelerationMode.CounterStrafe:
                    high = config.CounterStrafeRateHigh;
                    mid = config.CounterStrafeRateMid;
                    low = config.CounterStrafeRateLow;
                    break;
                case DecelerationMode.ReleaseWalk:
                    high = config.ReleaseWalkRateHigh;
                    mid = config.ReleaseWalkRateMid;
                    low = config.ReleaseWalkRateLow;
                    break;
                default:
                    high = config.ReleaseRateHigh;
                    mid = config.ReleaseRateMid;
                    low = config.ReleaseRateLow;
                    break;
            }
        }

        /// <summary>
        /// Decelerate a speed ratio toward a floor over dt, exactly: when
        /// a tick crosses 0.61 or 0.25 the time spent in the upper band is
        /// solved, not stepped, and the remainder runs at the next band's
        /// rate. One 128 Hz tick can cross a boundary; a long test dt can
        /// cross both. remainingTime is what is left of dt after reaching
        /// the floor (the counter-strafe uses it to start accelerating the
        /// other way inside the same tick, so there is no dead tick and no
        /// glide tail).
        /// </summary>
        public static float DecelerateRatio(float ratio, float floor,
            DecelerationMode mode, float dt, MovementConfig config,
            out float remainingTime)
        {
            remainingTime = Mathf.Max(0f, dt);
            if (ratio <= floor || dt <= 0f)
                return ratio;
            float high, mid, low;
            Rates(mode, config, out high, out mid, out low);
            float highEdge = config.DecelerationBandHighRatio;
            float lowEdge = config.DecelerationBandLowRatio;
            while (remainingTime > 0f && ratio > floor)
            {
                float rate;
                float bandFloor;
                if (ratio > highEdge) { rate = high; bandFloor = highEdge; }
                else if (ratio > lowEdge) { rate = mid; bandFloor = lowEdge; }
                else { rate = low; bandFloor = 0f; }
                rate = Mathf.Max(0.0001f, rate);
                float stop = Mathf.Max(floor, bandFloor);
                float bandTime = (ratio - stop) / rate;
                if (bandTime >= remainingTime)
                {
                    ratio -= rate * remainingTime;
                    remainingTime = 0f;
                }
                else
                {
                    ratio = stop;
                    remainingTime -= bandTime;
                }
            }
            return Mathf.Max(floor, ratio);
        }

        /// <summary>Analytic seconds from this ratio to a full stop, for the
        /// debug panel and the table tests.</summary>
        public static float StoppingTime(float ratio, DecelerationMode mode,
            MovementConfig config)
        {
            float high, mid, low;
            Rates(mode, config, out high, out mid, out low);
            float highEdge = config.DecelerationBandHighRatio;
            float lowEdge = config.DecelerationBandLowRatio;
            float time = 0f;
            if (ratio > highEdge)
            {
                time += (ratio - highEdge) / Mathf.Max(0.0001f, high);
                ratio = highEdge;
            }
            if (ratio > lowEdge)
            {
                time += (ratio - lowEdge) / Mathf.Max(0.0001f, mid);
                ratio = lowEdge;
            }
            if (ratio > 0f)
                time += ratio / Mathf.Max(0.0001f, low);
            return time;
        }

        /// <summary>
        /// Advance a speed ratio along the acceleration profile
        /// r(t) = 1 - (1 - t/T)^p, solved by inverting the profile at the
        /// current ratio rather than stepping a derivative: rest to full
        /// is AccelerationSeconds exactly for any exponent, and picking
        /// the curve up mid-way (leaving a walk, tagging expiring) keeps
        /// the same shape.
        /// </summary>
        public static float AccelerateRatio(float ratio, float dt, MovementConfig config)
        {
            float total = Mathf.Max(0.0001f, config.AccelerationSeconds);
            float exponent = Mathf.Max(0.05f, config.AccelerationCurveExponent);
            ratio = Mathf.Clamp01(ratio);
            float elapsed = total * (1f - Mathf.Pow(1f - ratio, 1f / exponent));
            elapsed += Mathf.Max(0f, dt);
            if (elapsed >= total)
                return 1f;
            return 1f - Mathf.Pow(1f - elapsed / total, exponent);
        }

        /// <summary>g = 8h/t^2, positive. Height and air time are the tuned
        /// numbers; gravity is never stored, so the three cannot disagree.</summary>
        public static float Gravity(MovementConfig config)
        {
            float t = Mathf.Max(0.01f, config.JumpAirTimeSeconds);
            return 8f * config.JumpHeightMetres / (t * t);
        }

        /// <summary>v0 = 4h/t (= g*t/2).</summary>
        public static float JumpSpeed(MovementConfig config)
        {
            float t = Mathf.Max(0.01f, config.JumpAirTimeSeconds);
            return 4f * config.JumpHeightMetres / t;
        }

        /// <summary>Stance cap before ADS and tagging: weapon override when
        /// the profile carries one, config multiplier otherwise.</summary>
        public static float StanceSpeed(WeaponMovementProfile profile,
            MovementConfig config, bool crouching, bool walking)
        {
            float run = profile.RunSpeed > 0f ? profile.RunSpeed : config.RunSpeed;
            if (crouching)
                return profile.CrouchSpeedOverride > 0f
                    ? profile.CrouchSpeedOverride
                    : run * config.CrouchSpeedMultiplier;
            if (walking)
                return profile.WalkSpeedOverride > 0f
                    ? profile.WalkSpeedOverride
                    : run * config.WalkSpeedMultiplier;
            return run;
        }

        /// <summary>World wish direction (unit, XZ) and input magnitude
        /// from a snapshot: explicit world direction for bots, axis + yaw
        /// for the player. Zero direction means no input.</summary>
        public static Vector3 ResolveWish(MovementInputSnapshot input, out float magnitude)
        {
            Vector3 wish = input.WishDirection;
            wish.y = 0f;
            if (wish.sqrMagnitude <= 0.000001f)
            {
                float yaw = input.FacingYawDegrees * Mathf.Deg2Rad;
                Vector3 forward = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
                Vector3 right = new Vector3(forward.z, 0f, -forward.x);
                wish = right * input.MoveAxis.x + forward * input.MoveAxis.y;
            }
            magnitude = wish.magnitude;
            if (magnitude <= 0.0001f)
            {
                magnitude = 0f;
                return Vector3.zero;
            }
            wish /= magnitude;
            magnitude = Mathf.Min(1f, magnitude);
            return wish;
        }

        /// <summary>
        /// One grounded tick of horizontal velocity, component-wise against
        /// the wish direction:
        /// - no input: the whole speed decelerates on the release (or
        ///   release+walk) table, direction kept, to exactly zero;
        /// - the component against the input decelerates on the counter-
        ///   strafe table, crosses zero analytically and spends the rest
        ///   of the tick accelerating the new way (a direction change
        ///   always decays through zero first);
        /// - the sideways component decays on the counter table;
        /// - above the stance cap (walk / crouch / ADS pressed at speed)
        ///   the release+walk table brings it down to the cap;
        /// - otherwise the acceleration profile.
        /// Turning can never gain speed past the run cap it started under.
        /// </summary>
        public static Vector3 GroundVelocity(Vector3 velocity, Vector3 wish,
            float targetSpeed, float runSpeed, bool walkHeld, float dt,
            MovementConfig config, out DecelerationTier tier,
            out DecelerationMode mode)
        {
            velocity.y = 0f;
            tier = DecelerationTier.None;
            mode = DecelerationMode.Release;
            if (runSpeed <= 0f || dt <= 0f)
                return velocity;
            float speed = velocity.magnitude;

            if (wish.sqrMagnitude <= 0.000001f)
            {
                mode = walkHeld ? DecelerationMode.ReleaseWalk : DecelerationMode.Release;
                if (speed <= 0f)
                    return Vector3.zero;
                tier = TierFor(speed / runSpeed, config);
                float unused;
                float ratio = DecelerateRatio(speed / runSpeed, 0f, mode, dt,
                    config, out unused);
                return ratio <= 0f ? Vector3.zero : velocity * (ratio * runSpeed / speed);
            }

            float parallel = Vector3.Dot(velocity, wish);
            Vector3 sideways = velocity - wish * parallel;
            float sidewaysSpeed = sideways.magnitude;
            bool decelerating = false;

            if (sidewaysSpeed > 0f)
            {
                float unused;
                float ratio = DecelerateRatio(sidewaysSpeed / runSpeed, 0f,
                    DecelerationMode.CounterStrafe, dt, config, out unused);
                sideways = ratio <= 0f
                    ? Vector3.zero
                    : sideways * (ratio * runSpeed / sidewaysSpeed);
                decelerating = true;
                mode = DecelerationMode.CounterStrafe;
            }

            if (parallel < 0f)
            {
                mode = DecelerationMode.CounterStrafe;
                decelerating = true;
                float remaining;
                float ratio = DecelerateRatio(-parallel / runSpeed, 0f,
                    DecelerationMode.CounterStrafe, dt, config, out remaining);
                if (ratio > 0f)
                {
                    parallel = -ratio * runSpeed;
                }
                else
                {
                    // Through zero inside this tick: the leftover time is
                    // acceleration, not a dead stop.
                    parallel = Mathf.Min(targetSpeed,
                        AccelerateRatio(0f, remaining, config) * runSpeed);
                }
            }
            else if (parallel > targetSpeed)
            {
                mode = DecelerationMode.ReleaseWalk;
                decelerating = true;
                float unused;
                float ratio = DecelerateRatio(parallel / runSpeed,
                    targetSpeed / runSpeed, DecelerationMode.ReleaseWalk, dt,
                    config, out unused);
                parallel = ratio * runSpeed;
            }
            else if (parallel < targetSpeed)
            {
                parallel = Mathf.Min(targetSpeed,
                    AccelerateRatio(parallel / runSpeed, dt, config) * runSpeed);
            }

            if (decelerating)
                tier = TierFor(speed / runSpeed, config);
            Vector3 result = wish * parallel + sideways;
            float resultSpeed = result.magnitude;
            // Ground turning never gains past the cap it started under;
            // air-strafe excess (up to the hard cap) decays through the
            // tables above instead of being clamped away on landing.
            float hardCap = runSpeed * Mathf.Max(1f, config.HardSpeedCapMultiplier);
            float ceiling = speed <= runSpeed + 0.0001f ? runSpeed : hardCap;
            if (resultSpeed > ceiling && resultSpeed > 0f)
                result *= ceiling / resultSpeed;
            return result;
        }

        /// <summary>Wall slide: only the into-wall (normal) component is
        /// removed; tangential speed is preserved exactly. Pure, so the
        /// along-wall rule is testable without PhysX.</summary>
        public static Vector3 SlideVelocity(Vector3 velocity, Vector3 normal)
        {
            if (normal.sqrMagnitude <= 0.000001f)
                return velocity;
            normal.Normalize();
            float into = Vector3.Dot(velocity, normal);
            return into < 0f ? velocity - normal * into : velocity;
        }

        /// <summary>Corner slide: project onto the two planes'
        /// intersection line, which is what stops corner jitter when a
        /// second wall is met inside one tick.</summary>
        public static Vector3 CornerSlideVelocity(Vector3 velocity,
            Vector3 normalA, Vector3 normalB)
        {
            Vector3 line = Vector3.Cross(normalA, normalB);
            if (line.sqrMagnitude <= 0.000001f)
                return SlideVelocity(velocity, normalB);
            line.Normalize();
            return line * Vector3.Dot(velocity, line);
        }

        /// <summary>
        /// One airborne tick, Source model (spec F 2026-12-17):
        ///   currentSpeed = dot(velocity, wishDir)
        ///   addSpeed     = min(wishSpeed, AirWishSpeedCap) - currentSpeed
        ///   accelSpeed   = min(AirAccel * dt * wishFraction, addSpeed)
        /// Straight-line wish at run speed gains nothing (currentSpeed
        /// already above the 0.6 m/s cap); angled strafe gains a little,
        /// bounded by the hard cap run*HardSpeedCapMultiplier (1.2).
        /// Calibration (diagnosis mirror, greedy-optimal strafe ceiling):
        /// rifle single jump +0.147 m/s (target 0.1-0.2), knife eight
        /// chained +0.788 (target &lt;=1.0). No input returns the velocity
        /// bit-for-bit; dead-opposite input removes only AirAccel*airtime
        /// (~1.4 m/s), so the air still cannot brake to a stop.
        /// AirAccel is m/s^2 along wish (wishFraction = wishSpeed/runSpeed,
        /// 1 at full input) - a deliberate, calibrated deviation from
        /// Source's accel*wishSpeed scaling, which at 2.0 overshot the
        /// gain targets threefold in the mirror.
        /// </summary>
        public static Vector3 AirVelocity(Vector3 velocity, Vector3 wish,
            float runSpeed, float dt, MovementConfig config)
        {
            return AirVelocity(velocity, wish, runSpeed,
                runSpeed * Mathf.Max(1f, config.HardSpeedCapMultiplier),
                dt, config);
        }

        /// <summary>Air tick with an explicit hard cap. The motor passes
        /// run*HardSpeedCapMultiplier TIMES the tagging multiplier, so a
        /// tagged actor cannot air-strafe the slow back off. No input
        /// still returns the velocity bit-for-bit, even above the cap:
        /// tagging scales once on onset and the air never brakes a
        /// released stick.</summary>
        public static Vector3 AirVelocity(Vector3 velocity, Vector3 wish,
            float runSpeed, float capSpeed, float dt, MovementConfig config)
        {
            velocity.y = 0f;
            if (wish.sqrMagnitude <= 0.000001f || runSpeed <= 0f || dt <= 0f)
                return velocity;
            Vector3 wishDir = wish.normalized;
            float wishSpeed = runSpeed;
            float currentSpeed = Vector3.Dot(velocity, wishDir);
            float addSpeed = Mathf.Min(wishSpeed, config.AirWishSpeedCap)
                - currentSpeed;
            if (addSpeed > 0f)
            {
                float accelSpeed = Mathf.Min(
                    config.AirAccel * dt, addSpeed);
                velocity += wishDir * accelSpeed;
            }
            float cap = Mathf.Max(0f, capSpeed);
            float speed = velocity.magnitude;
            if (speed > cap && speed > 0f)
                velocity *= cap / speed;
            return velocity;
        }

        /// <summary>Render interpolation between the last two simulation
        /// states. Alpha is clamped: presentation may lag the simulation
        /// by up to a tick, it may never extrapolate past it, and shooting
        /// and collision always use the simulation position itself.</summary>
        /// <summary>currentStateTime is the simulation time the current
        /// state belongs to (the END of the last tick). The picture is
        /// drawn one tick behind the clock: just after a tick it shows
        /// the previous state, and it reaches the current state exactly
        /// as the next tick lands, so 144 / 240 Hz frames step evenly
        /// and never extrapolate.</summary>
        public static float InterpolationAlpha(float time, float currentStateTime,
            float fixedDeltaTime)
        {
            if (fixedDeltaTime <= 0f)
                return 1f;
            return Mathf.Clamp01(InterpolationAlphaRaw(time, currentStateTime,
                fixedDeltaTime));
        }

        /// <summary>The unclamped alpha, for the probe only. Correct
        /// fixedTime / time semantics keep this inside 0..1 on every
        /// rendered frame; a clock that is off by one tick shows up here
        /// as a distribution sitting in -1..0 or 1..2, which the clamped
        /// value would hide as a permanent 0 or 1 (a staircase at 144 /
        /// 240 Hz that offline tests, which construct their own
        /// stateTime, cannot see). PlayerMotor records the real
        /// distribution; the PlayMode probe asserts on it.</summary>
        public static float InterpolationAlphaRaw(float time, float currentStateTime,
            float fixedDeltaTime)
        {
            if (fixedDeltaTime <= 0f)
                return 1f;
            return (time - currentStateTime) / fixedDeltaTime;
        }

        public static Vector3 Interpolate(Vector3 previous, Vector3 current, float alpha)
        {
            return Vector3.Lerp(previous, current, Mathf.Clamp01(alpha));
        }
    }

    /// <summary>
    /// Tagging state: a hit schedules a slow TaggingOnsetSeconds later,
    /// lasting TaggingDurationSeconds from when it takes effect. The
    /// multiplier is what REMAINS (0.30 standard, 0.75 through a wall).
    ///
    /// Standard and through-wall hits are INDEPENDENT channels, and the
    /// effective multiplier is the heavier active one - never multiplied.
    /// That separation is the 2026-12-16 code-review fix for three ways a
    /// single pending slot lied: a second hit inside the onset window
    /// reset the delay and postponed the first hit; a weak through-wall
    /// hit refreshed the full duration of a strong slow it had not earned;
    /// and a strong hit arriving just after a weak one took effect on the
    /// weak one's clock, inside its own onset. Now: within a channel the
    /// earliest onset stands and the expiry is the latest any hit in that
    /// channel paid for (a same-channel re-hit genuinely refreshes that
    /// channel); across channels nothing refreshes or hastens anything.
    /// When the strong channel expires a still-running weak channel is
    /// what remains, which is the honest reading of two separate hits.
    /// The velocity is scaled once per tick in which the EFFECTIVE
    /// multiplier drops, by the step from the old value to the new one;
    /// expiry simply lifts the cap and the acceleration profile (ground)
    /// or the air cap (see AirVelocity) does the rest.
    /// </summary>
    public struct TaggingState
    {
        private struct Channel
        {
            public float ActiveMultiplier;
            public float ActiveRemaining;
            public float PendingMultiplier;
            public float PendingDelay;        // to the earliest onset
            public float PendingUntilExpiry;  // to the latest paid-for expiry
            public bool HasPending;

            public float Multiplier
            {
                get { return ActiveRemaining > 0f ? ActiveMultiplier : 1f; }
            }

            public void Apply(float multiplier, float onset, float duration)
            {
                if (!HasPending)
                {
                    PendingMultiplier = multiplier;
                    PendingDelay = onset;
                    PendingUntilExpiry = onset + duration;
                    HasPending = true;
                    return;
                }
                // Earliest onset stands (a later hit never postpones an
                // earlier one); the expiry extends to what this hit paid
                // for; the multiplier is the heavier of the pending hits.
                PendingMultiplier = Mathf.Min(PendingMultiplier, multiplier);
                PendingDelay = Mathf.Min(PendingDelay, onset);
                PendingUntilExpiry = Mathf.Max(PendingUntilExpiry, onset + duration);
            }

            public void Tick(float dt)
            {
                if (ActiveRemaining > 0f)
                {
                    ActiveRemaining -= dt;
                    if (ActiveRemaining <= 0f)
                    {
                        ActiveRemaining = 0f;
                        ActiveMultiplier = 1f;
                    }
                }
                if (!HasPending)
                    return;
                PendingDelay -= dt;
                PendingUntilExpiry -= dt;
                if (PendingDelay > 0f)
                    return;
                HasPending = false;
                if (PendingUntilExpiry <= 0f)
                    return; // one huge dt swallowed onset and duration alike
                ActiveMultiplier = ActiveRemaining > 0f
                    ? Mathf.Min(ActiveMultiplier, PendingMultiplier)
                    : PendingMultiplier;
                // PendingUntilExpiry already had this tick taken out of it,
                // so the slow ends onset+duration after the hit, not a
                // tick-boundary approximation of it.
                ActiveRemaining = Mathf.Max(ActiveRemaining, PendingUntilExpiry);
                PendingUntilExpiry = 0f;
            }

            public void Clear()
            {
                ActiveMultiplier = 1f;
                ActiveRemaining = 0f;
                PendingMultiplier = 1f;
                PendingDelay = 0f;
                PendingUntilExpiry = 0f;
                HasPending = false;
            }
        }

        private Channel _standard;
        private Channel _throughWall;

        public float Multiplier
        {
            get { return Mathf.Min(_standard.Multiplier, _throughWall.Multiplier); }
        }

        public bool IsActive
        {
            get { return _standard.ActiveRemaining > 0f || _throughWall.ActiveRemaining > 0f; }
        }

        public void Apply(MovementConfig config, bool throughWall)
        {
            if (config == null || !config.TaggingEnabled)
                return;
            float multiplier = throughWall
                ? config.TaggingThroughWallRemainingSpeedMultiplier
                : config.TaggingRemainingSpeedMultiplier;
            multiplier = Mathf.Clamp(multiplier, 0.01f, 1f);
            float onset = Mathf.Max(0f, config.TaggingOnsetSeconds);
            float duration = Mathf.Max(0f, config.TaggingDurationSeconds);
            if (throughWall)
                _throughWall.Apply(multiplier, onset, duration);
            else
                _standard.Apply(multiplier, onset, duration);
        }

        public void Tick(float dt, MovementConfig config, ref Vector3 horizontalVelocity)
        {
            if (dt <= 0f)
                return;
            float before = Multiplier;
            _standard.Tick(dt);
            _throughWall.Tick(dt);
            float after = Multiplier;
            if (after < before && before > 0f)
                horizontalVelocity *= after / before;
        }

        public void Clear()
        {
            _standard.Clear();
            _throughWall.Clear();
        }
    }
}
