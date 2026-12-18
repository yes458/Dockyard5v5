using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Patch-v2 weapon mechanisms as pure functions over WeaponData:
    /// spool (Ares/Odin), ADS burst timing (Stinger), scoped spread
    /// (Marshal/Outlaw) and per-shell reload state (Marshal/Outlaw).
    /// No state lives here and nothing allocates, so the firing path
    /// (WeaponController / WeaponActionState, other owners) can call
    /// these on the 128 Hz tick and EditMode tests can pin the curves
    /// without a scene.
    ///
    /// Wiring contract for the firing path:
    /// - Spool: track continuous-fire seconds per weapon (reset after
    ///   recoveryTime without firing, like the burst count), ask
    ///   SpoolRateAt for the interval of the NEXT shot and
    ///   SpoolSpreadMultiplierAt for the cone scale. A weapon without
    ///   HasSpool answers its plain FireRate / 1, so the call is safe
    ///   unconditionally.
    /// - Burst: while aiming with AdsBurstEnabled, after each shot ask
    ///   BurstDelayAfterShot(shotsFiredInThisBurst); when it returns
    ///   the cooldown the burst counter resets. Hip fire never bursts.
    /// - Scope: while aiming a Scope weapon, replace the base spread
    ///   with ScopeBaseSpread(speedRatio); movement/spray errors still
    ///   add on top through SpreadModel as today.
    /// - Per-shell reload: ReloadShellsLoadedAt / ReloadTimeForShells
    ///   drive the ammo state; firing is legal once at least
    ///   ReloadShellsPerCycle shells are in (CanFireDuringReload).
    /// </summary>
    public static class WeaponMechanisms
    {
        // ---- spool ---------------------------------------------------

        /// <summary>0 at trigger pull, 1 at full spool. Aiming an
        /// AdsStartsAtMaxSpool weapon (Odin) is full spool immediately,
        /// whatever the trigger history.</summary>
        public static float SpoolFraction(WeaponData weapon,
            float continuousFireSeconds, bool aiming)
        {
            if (weapon == null || !weapon.HasSpool) return 0f;
            if (aiming && weapon.AdsStartsAtMaxSpool) return 1f;
            if (weapon.SpoolTimeSeconds <= 0f) return 1f;
            return Mathf.Clamp01(
                Mathf.Max(0f, continuousFireSeconds) /
                weapon.SpoolTimeSeconds);
        }

        /// <summary>Rounds per second at this point of the ramp. Linear
        /// in time (Estimated curve shape; endpoints are the asset's
        /// start/max). Non-spool weapons answer FireRate.</summary>
        public static float SpoolRateAt(WeaponData weapon,
            float continuousFireSeconds, bool aiming)
        {
            if (weapon == null) return 0f;
            if (!weapon.HasSpool) return weapon.FireRate;
            float start = weapon.SpoolStartFireRate > 0f
                ? weapon.SpoolStartFireRate : weapon.FireRate;
            float max = Mathf.Max(start, weapon.SpoolMaxFireRate);
            return Mathf.Lerp(start, max,
                SpoolFraction(weapon, continuousFireSeconds, aiming));
        }

        /// <summary>Seconds until the next shot may leave.</summary>
        public static float SpoolIntervalAt(WeaponData weapon,
            float continuousFireSeconds, bool aiming)
        {
            float rate = SpoolRateAt(weapon, continuousFireSeconds, aiming);
            return rate > 0f ? 1f / rate : float.PositiveInfinity;
        }

        /// <summary>Cone scale from spooling: the Ares tightens as it
        /// spins up (start multiplier above 1, end below 1); the Odin
        /// ships 1/1 and only its rate ramps. Non-spool answers 1.</summary>
        public static float SpoolSpreadMultiplierAt(WeaponData weapon,
            float continuousFireSeconds, bool aiming)
        {
            if (weapon == null || !weapon.HasSpool) return 1f;
            float start = weapon.SpoolSpreadStartMultiplier > 0f
                ? weapon.SpoolSpreadStartMultiplier : 1f;
            float end = weapon.SpoolSpreadEndMultiplier > 0f
                ? weapon.SpoolSpreadEndMultiplier : 1f;
            return Mathf.Lerp(start, end,
                SpoolFraction(weapon, continuousFireSeconds, aiming));
        }

        // ---- ADS burst ------------------------------------------------

        public static bool BurstsWhileAiming(WeaponData weapon)
        {
            return weapon != null && weapon.AdsBurstEnabled &&
                   weapon.AdsBurstShots > 1 &&
                   WeaponData.CanAimDownSights(weapon);
        }

        /// <summary>Delay before the next shot may fire, given how many
        /// shots of the current burst have already left (1-based: pass
        /// 1 after the first). Inside the burst this is the shot
        /// interval; after the last burst shot it is the cooldown, and
        /// the caller resets its burst counter to 0. A weapon that does
        /// not burst answers its plain fire interval.</summary>
        public static float BurstDelayAfterShot(WeaponData weapon,
            int shotsFiredInBurst)
        {
            if (!BurstsWhileAiming(weapon))
                return weapon != null ? weapon.FireInterval
                    : float.PositiveInfinity;
            if (shotsFiredInBurst >= weapon.AdsBurstShots)
                return Mathf.Max(0f, weapon.AdsBurstCooldown);
            return Mathf.Max(0.001f, weapon.AdsBurstShotInterval);
        }

        /// <summary>True when the shot just fired completed a burst, so
        /// the next trigger pull starts a fresh one after the cooldown.</summary>
        public static bool BurstComplete(WeaponData weapon,
            int shotsFiredInBurst)
        {
            return BurstsWhileAiming(weapon) &&
                   shotsFiredInBurst >= weapon.AdsBurstShots;
        }

        /// <summary>Time from a burst's first shot to the moment the
        /// next burst may start: (shots-1) intervals plus the cooldown.
        /// The Stinger asset is tuned so this is about 0.47 s (the
        /// public 2.118 bursts/s), marked Estimated on the asset.</summary>
        public static float BurstCycleSeconds(WeaponData weapon)
        {
            if (!BurstsWhileAiming(weapon)) return 0f;
            return (weapon.AdsBurstShots - 1) *
                   Mathf.Max(0.001f, weapon.AdsBurstShotInterval) +
                   Mathf.Max(0f, weapon.AdsBurstCooldown);
        }

        // ---- scope ----------------------------------------------------

        /// <summary>Base cone while scoped. Standing (speed ratio at or
        /// below the movement model's accurate band, r &lt;= 0.25) the
        /// asset's AdsBaseSpread applies - exactly 0 on Marshal/Outlaw,
        /// so a settled scope shot goes where the crosshair is. Moving
        /// past that band the flat ScopeMovingSpreadDegrees applies
        /// instead, easing in across r 0.25..0.5 so there is no cliff
        /// at the boundary. Non-scope weapons answer AdsBaseSpread.</summary>
        public static float ScopeBaseSpread(WeaponData weapon,
            float speedRatio)
        {
            if (weapon == null) return 0f;
            if (weapon.AimMode != WeaponAimMode.Scope ||
                weapon.ScopeMovingSpreadDegrees <= 0f)
                return weapon.AdsBaseSpread;
            float t = Mathf.Clamp01((speedRatio - 0.25f) / 0.25f);
            return Mathf.Lerp(weapon.AdsBaseSpread,
                weapon.ScopeMovingSpreadDegrees, t);
        }

        // ---- per-shell reload -----------------------------------------

        public static bool ReloadsPerShell(WeaponData weapon)
        {
            return weapon != null && weapon.ReloadPerShell &&
                   weapon.ReloadPerShellTime > 0f &&
                   weapon.MagazineSize > 0;
        }

        /// <summary>Seconds to load this many shells (clamped to the
        /// magazine). The Outlaw loads one barrel per cycle, so one
        /// shell is half its full reload, not all of it.</summary>
        public static float ReloadTimeForShells(WeaponData weapon,
            int shells)
        {
            if (!ReloadsPerShell(weapon))
                return weapon != null ? weapon.ReloadTime : 0f;
            int n = Mathf.Clamp(shells, 0, weapon.MagazineSize);
            return n * weapon.ReloadPerShellTime;
        }

        /// <summary>Shells in the gun after this many seconds of an
        /// uninterrupted reload that started with startShells loaded,
        /// capped by magazine and by the reserve actually available.</summary>
        public static int ReloadShellsLoadedAt(WeaponData weapon,
            int startShells, int reserveAvailable, float elapsedSeconds)
        {
            if (weapon == null) return 0;
            int cap = Mathf.Min(weapon.MagazineSize,
                Mathf.Max(0, startShells) + Mathf.Max(0, reserveAvailable));
            if (!ReloadsPerShell(weapon))
                return elapsedSeconds >= weapon.ReloadTime ? cap
                    : Mathf.Clamp(startShells, 0, cap);
            int loaded = Mathf.Max(0, startShells) + Mathf.FloorToInt(
                Mathf.Max(0f, elapsedSeconds) / weapon.ReloadPerShellTime);
            return Mathf.Min(cap, loaded);
        }

        /// <summary>May the player interrupt this reload and fire?
        /// Per-shell weapons: yes once a full cycle of shells is in
        /// (the Outlaw after one barrel). Everything else: only when
        /// the reload has finished, which the caller already knows -
        /// this answers false so no caller invents an early shot.</summary>
        public static bool CanFireDuringReload(WeaponData weapon,
            int shellsLoaded)
        {
            if (!ReloadsPerShell(weapon)) return false;
            int cycle = Mathf.Max(1, weapon.ReloadShellsPerCycle);
            return shellsLoaded >= cycle;
        }

        // ---- damage arithmetic (tests / buy-menu readouts) ------------

        /// <summary>Shots of flat damage to empty a health+armour pool
        /// (100 / 125 / 150). Armour absorption moves damage between
        /// pools, it never deletes it, so the pool total is the right
        /// denominator. 0 damage answers int.MaxValue, never 0.</summary>
        public static int ShotsToKill(int damagePerShot, int pool)
        {
            if (damagePerShot <= 0) return int.MaxValue;
            if (pool <= 0) return 0;
            return (pool + damagePerShot - 1) / damagePerShot;
        }
    }
}
