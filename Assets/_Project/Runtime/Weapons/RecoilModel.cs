using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The recoil state, pure (no scene, no input devices) so validation,
    /// the EditMode tests and Tools/recoil_simulation.py run the exact
    /// formulas the game does.
    ///
    /// The direction is the one the player corrected back to on
    /// 2026-12-15 and specified in full the same evening: a deterministic
    /// per-shot pattern kicks the real camera view, and SpreadModel's cone
    /// is drawn around that kicked view. Pulling the mouse against the
    /// pattern genuinely compensates, because shots trace the camera;
    /// nothing here reads, limits or corrects mouse input, and nothing
    /// absorbs stored recoil. The pattern is the stage-3 one converted to
    /// steps in the asset, so its magnitude is the old magnitude.
    ///
    /// Timing, all of it the asset's numbers, read on every shot (a
    /// Play-mode Inspector edit lands on the next shot; no array or value
    /// is cached across shots beyond the current burst's own timing):
    /// while firing the offset chases the pattern target at
    /// RecoilKickRate (the stage-3 20/s lag is part of the feel);
    /// recoveryTime after the last shot the burst count, spray error and
    /// pattern index reset together and the offset travels back at
    /// recoilRecoverySpeed degrees per second, giving back
    /// recoverToOrigin of itself. Refire before recoveryTime and the same
    /// burst simply continues - that one rule is what makes taps and
    /// short bursts accurate and a held spray climb.
    ///
    /// Kept from the restored stage-3 implementation: time advances here,
    /// once per 128 Hz tick, before anything can fire (the camera never
    /// ticks recoil, so nothing advances it twice and no shot depends on
    /// the frame rate); each shot adds its own step scaled by ADS at that
    /// moment, so aiming mid-spray never snaps the accumulated offset;
    /// and refiring while the view is still travelling back keeps the
    /// leftover as a floor under the new burst, not a baseline it stacks
    /// on, so the view is neither yanked down to step one nor sent to
    /// double the pattern.
    ///
    /// Two 2026-12-16 additions, both asset-tuned and both leaving the
    /// stage-3 steps themselves untouched. A grounded run scales the
    /// vertical step alone (1.8 at a full run on the two rifles, eased
    /// in from the walk ratio; the yaw step and the spread radius
    /// never see it). And past the asset's deterministic opening shots
    /// a small seeded offset rides on each step, so the learnable part
    /// of the pattern is exact and the tail is not a stencil - the
    /// sustained cone still grows on top exactly as before, and the
    /// offsets are small enough (hundredths of a degree a step) that
    /// a learned pull-down stays a learned pull-down. The two-argument
    /// OnShot is the exact pattern with neither, which is what setup
    /// validation and the calibration simulations measure; the firing
    /// paths pass the shooter's movement and a seeded source.
    /// </summary>
    public sealed class RecoilModel
    {
        private Vector2 _offset;         // applied to the camera, degrees (x right, y up)
        private Vector2 _target;         // pattern target while firing
        private Vector2 _burst;          // this burst's steps, ADS scale included
        private Vector2 _leftover;       // offset still present when this burst started
        private Vector2 _recoveryTarget; // where recovery travels to
        private bool _recovering = true;
        private float _secondsSinceShot = 999f;
        // The current burst's timing, copied from the asset on its latest
        // shot: Tick has no weapon to ask, and a switch drops the burst
        // anyway, so these can never belong to another gun.
        private float _recoveryTime = 0.35f;
        private float _kickRate = 20f;
        private float _recoverySpeed = 12f;
        private float _recoverToOrigin = 1f;

        public Vector2 Offset { get { return _offset; } }
        /// <summary>The pattern target the view is chasing (the recovery
        /// destination while recovering).</summary>
        public Vector2 Target { get { return _recovering ? _recoveryTarget : _target; } }
        /// <summary>This burst's accumulated steps alone, leftover floor
        /// excluded: what the pull-down assist reports.</summary>
        public Vector2 BurstOffset { get { return _burst; } }
        public int ShotsInBurst { get; private set; }
        public float SecondsSinceShot { get { return _secondsSinceShot; } }
        public bool IsRecovering { get { return _recovering; } }

        /// <summary>The vertical recoil scale for one shot at one speed
        /// ratio: 1 standing, quiet-walking, crouching and airborne,
        /// easing linearly from the weapon's own walk ratio to the
        /// asset's RunningVerticalRecoilMultiplier at r 1 (1.8 on the
        /// Vandal and Phantom; every other shipped asset carries 1, so
        /// it answers 1 at any speed). Eased rather than switched, so
        /// no speed a player can cross makes the kick jump, and read off
        /// r - actual speed over the fixed baseline run speed - so an
        /// ADS run at r 0.74 kicks part of the way, honestly, instead
        /// of being redefined as a full run. Pitch only, wherever it is
        /// used: not the yaw step and not the spread radius.</summary>
        public static float RunningVerticalRecoilScale(WeaponData weapon,
            float speedRatio, bool grounded)
        {
            if (weapon == null || weapon.IsMelee || !grounded)
                return 1f;
            float full = weapon.RunningVerticalRecoilMultiplier > 0f
                ? weapon.RunningVerticalRecoilMultiplier : 1f;
            if (full == 1f)
                return 1f;
            float walkRatio = weapon.RunSpeed > 0f && weapon.WalkSpeed > 0f
                ? Mathf.Clamp(weapon.WalkSpeed / weapon.RunSpeed, 0f, 0.95f)
                : 0.6f;
            return Mathf.Lerp(1f, full, Mathf.Clamp01(
                (speedRatio - walkRatio) / (1f - walkRatio)));
        }

        /// <summary>Whether the shot with this burst index carries the
        /// seeded tail offset (and so spends exactly two draws): past
        /// the asset's deterministic opening, with an amplitude to
        /// draw. One rule for the model and anything counting draws.</summary>
        public static bool HasPatternOffset(WeaponData weapon,
            int shotsInBurst)
        {
            return weapon != null &&
                shotsInBurst >= Mathf.Max(0, weapon.DeterministicRecoilShots) &&
                (weapon.RecoilRandomPitchDegrees > 0f ||
                 weapon.RecoilRandomYawDegrees > 0f);
        }

        /// <summary>The exact pattern: no running scale, no seeded tail.
        /// Setup validation and the calibration simulations measure the
        /// stage-3 steps through here.</summary>
        public void OnShot(WeaponData weapon, float scale)
        {
            OnShot(weapon, scale, 1f, null);
        }

        /// <summary>Land one shot's recoil, after the shot itself, so shot
        /// one is never thrown off by its own kick. Scale is the ADS
        /// multiplier for this one step; there is no crouch term.
        /// VerticalScale is RunningVerticalRecoilScale for the shooter's
        /// movement on this tick and touches the pitch step alone.
        /// PatternRandom, when given, adds the asset's small seeded
        /// offset to steps past its deterministic opening - exactly two
        /// draws on every such shot, none before it, so a seeded burst
        /// repeats shot for shot and the opening is the asset pattern
        /// whatever the seed. A burst cannot outgrow the magazine, which
        /// is what bounds a pattern tail that repeats its last step and
        /// the offsets riding on it.</summary>
        public void OnShot(WeaponData weapon, float scale,
            float verticalScale, SeededRandom patternRandom)
        {
            if (weapon == null || weapon.IsMelee ||
                weapon.RecoilSteps == null || weapon.RecoilSteps.Length == 0)
                return;
            if (weapon.MagazineSize > 0 && ShotsInBurst >= weapon.MagazineSize)
                return;

            if (ShotsInBurst == 0)
            {
                _burst = Vector2.zero;
                _leftover = _offset;
            }
            RecoilStep step = weapon.GetRecoilStep(ShotsInBurst);
            float randomPitch = 0f;
            float yaw = step.yawKick;
            if (patternRandom != null &&
                HasPatternOffset(weapon, ShotsInBurst))
            {
                randomPitch = (patternRandom.NextFloat() * 2f - 1f) *
                    Mathf.Max(0f, weapon.RecoilRandomPitchDegrees);
                yaw += (patternRandom.NextFloat() * 2f - 1f) *
                    Mathf.Max(0f, weapon.RecoilRandomYawDegrees);
            }
            float ads = Mathf.Max(0f, scale);
            // The running scale touches this shot's pitchKick alone -
            // not the seeded offset, not the yaw, and it lands here,
            // before Combine, so a leftover the view is still carrying
            // is never amplified by a running shot.
            _burst += new Vector2(yaw * ads,
                (step.pitchKick * Mathf.Max(0f, verticalScale) +
                 randomPitch) * ads);
            _target = Combine(_leftover, _burst);

            _recoveryTime = Mathf.Max(0f, weapon.recoveryTime);
            _kickRate = Mathf.Max(0.01f, weapon.RecoilKickRate);
            _recoverySpeed = Mathf.Max(0f, weapon.recoilRecoverySpeed);
            _recoverToOrigin = Mathf.Clamp01(weapon.recoverToOrigin);
            _recovering = false;
            ShotsInBurst++;
            _secondsSinceShot = 0f;
        }

        /// <summary>The leftover as a floor, not a baseline: the climb is
        /// whichever is higher, and the drift blends across as the new
        /// pattern catches up. A zero leftover returns the burst itself,
        /// which is the stage-3 absolute pattern point.</summary>
        private static Vector2 Combine(Vector2 leftover, Vector2 burst)
        {
            if (leftover.y <= 0.001f)
                return burst;
            float caughtUp = Mathf.Clamp01(burst.y / leftover.y);
            return new Vector2(
                Mathf.Lerp(leftover.x, burst.x, caughtUp),
                Mathf.Max(leftover.y, burst.y));
        }

        /// <summary>One simulation tick. WeaponController calls this first
        /// thing in FixedUpdate and nothing else calls it, so recoil time
        /// is 128 Hz simulation time at any frame rate, and a shot later
        /// in the same tick traces the offset as of that tick.</summary>
        public void Tick(float dt)
        {
            if (dt <= 0f)
                return;
            _secondsSinceShot += dt;

            if (ShotsInBurst > 0 && _secondsSinceShot >= _recoveryTime)
                DropBurst(false);

            if (_recovering)
            {
                _offset = Vector2.MoveTowards(_offset, _recoveryTarget,
                    _recoverySpeed * dt);
            }
            else
            {
                float blend = 1f - Mathf.Exp(-_kickRate * dt);
                _offset = Vector2.Lerp(_offset, _target, blend);
            }
        }

        /// <summary>The burst is over: recoveryTime passed, or the weapon
        /// was switched or reloaded. The count (and with it the spray
        /// error and pattern index) resets now; the offset travels back
        /// at recoilRecoverySpeed. A natural recovery gives back
        /// recoverToOrigin of the offset; a switch or reload always
        /// returns to the origin, so no gun inherits another's residue.</summary>
        public void DropBurst(bool toOrigin)
        {
            ShotsInBurst = 0;
            _target = Vector2.zero;
            _burst = Vector2.zero;
            _leftover = Vector2.zero;
            _recoveryTarget = toOrigin
                ? Vector2.zero
                : _offset * (1f - _recoverToOrigin);
            _recovering = true;
        }

        /// <summary>Teleport / mode reset only: no recoil at all.</summary>
        public void Reset()
        {
            DropBurst(true);
            _offset = Vector2.zero;
            _recoveryTarget = Vector2.zero;
            _secondsSinceShot = 999f;
        }
    }
}
