using System;
using UnityEngine;

namespace FpsTraining
{
    public enum WeaponCategory
    {
        Primary,
        Sidearm,
        Melee
    }

    public enum WeaponFireMode
    {
        Automatic,
        SemiAutomatic,
        BoltAction,
        Melee
    }

    public enum WeaponAimMode
    {
        None,
        /// <summary>Small magnification (rifles only: sidearms never
        /// aim down sights, whatever an asset says - see
        /// <see cref="WeaponData.CanAimDownSights"/>).</summary>
        Ads,
        /// <summary>2.5x scope that has to settle (Operator).</summary>
        Scope
        // Click or hold is the player's setting (AimInputMode), not the
        // weapon's, so it is deliberately not expressed here. The numeric
        // values are unchanged, so existing assets keep their meaning.
    }

    /// <summary>Stable weapon ids: the Config asset names, never a
    /// display string and never an array position a caller has to guess.
    /// The first six are the range catalogue in its fixed order (indices
    /// 0-5 wherever the six appear); the starting pistol is a seventh
    /// asset appended after them in a match, so no range index, bot
    /// setting (6 is BotRunSettings.WeaponRandom there) or viewmodel
    /// presentation moves. Loadout / economy code that must not reference
    /// Runtime carries these strings and the Runtime adapter resolves
    /// them through WeaponController.IndexOfWeaponId.</summary>
    public static class WeaponIds
    {
        public const string Vandal = "Vandal";
        public const string Phantom = "Phantom";
        public const string Operator = "Operator";
        public const string Ghost = "Ghost";
        public const string Sheriff = "Sheriff";
        public const string Knife = "Knife";
        /// <summary>Original simplified starting pistol (stage 2). Not in
        /// the range rotation, not in the shop; see its asset.</summary>
        public const string StartingPistol = "StartingPistol";
        // Patch v2 primaries, appended after the starting pistol in a
        // match array (indices 7-12); never inserted into the six, so
        // BotRunSettings.WeaponRandom (6, a bot-range settings value,
        // not a match index) and every range index keep their meaning.
        public const string Stinger = "Stinger";
        public const string Spectre = "Spectre";
        public const string Ares = "Ares";
        public const string Odin = "Odin";
        public const string Marshal = "Marshal";
        public const string Outlaw = "Outlaw";

        /// <summary>The six patch-v2 ids in match-array order.</summary>
        /// <summary>Empty since the b19 repair round removed the six
        /// patch-v2 primaries (Stinger/Spectre/Ares/Odin/Marshal/
        /// Outlaw). The constants above and this array stay so old
        /// saves, display names and localization keys still resolve;
        /// nothing may re-add an id here without a catalog entry, a
        /// weapon asset and a viewmodel root (anti-resurrection tests
        /// pin the empty array).</summary>
        public static readonly string[] PatchV2 = new string[0];

        public static bool IsPatchV2(string weaponId)
        {
            for (int i = 0; i < PatchV2.Length; i++)
                if (PatchV2[i] == weaponId) return true;
            return false;
        }
    }

    /// <summary>How much to trust a number on an asset. Unspecified is
    /// the pre-patch-v2 assets (their tooltips carry the provenance);
    /// patch-v2 assets mark core stats and mechanism numbers separately
    /// so an estimated spool time never borrows the damage table's
    /// verified status.</summary>
    public enum TuningConfidence
    {
        Unspecified = 0,
        Verified = 1,
        Estimated = 2
    }

    /// <summary>Bot purchasing / positioning tendencies as data, so the
    /// planner and tactical layer read a tag instead of hard-coding an
    /// id list in two places. LongSightline: worth more on a long angle
    /// (Marshal/Outlaw/Operator class). Suppression: sustained fire
    /// through a choke (Ares/Odin class). CloseRange: half/force buy
    /// value at short range (the SMGs).</summary>
    [System.Flags]
    public enum BotWeaponRole
    {
        None = 0,
        CloseRange = 1,
        LongSightline = 2,
        Suppression = 4
    }

    /// <summary>Which synthesised clip EffectsPool plays. All clips are
    /// generated in code; there is no sampled or third-party audio. Six
    /// values on purpose: EffectsPool indexes its clips by this enum and
    /// KillThemes maps it, so the starting pistol reuses the pistol clip
    /// at its own volume and pitch rather than growing a seventh value
    /// those tables do not have.</summary>
    public enum WeaponSound
    {
        Rifle,
        SuppressedRifle,
        Revolver,
        SuppressedPistol,
        Sniper,
        Knife
    }

    /// <summary>
    /// One step of a weapon's distance table: whole-number damage per zone
    /// up to and including <see cref="MaxDistance"/> metres. Steps are
    /// checked in order by <see cref="DamageCalculator"/> and a distance
    /// past the last step still uses the last step, so falloff is a
    /// staircase, never an interpolation, and a weapon with no falloff
    /// simply has one step. Damage is int because the table is: nothing
    /// downstream rounds a weapon's damage.
    /// </summary>
    [Serializable]
    public struct DamageRange
    {
        public float MaxDistance;
        public int Head;
        public int Body;
        public int Legs;

        public DamageRange(float maxDistance, int head, int body, int legs)
        {
            MaxDistance = maxDistance;
            Head = head;
            Body = body;
            Legs = legs;
        }
    }

    /// <summary>
    /// One shot's recoil kick, degrees: pitchKick up positive, yawKick
    /// right positive. The pattern is these steps in shot order, converted
    /// from the stage-3 cumulative points (step n = point n - point n-1),
    /// so a burst held in one aim state climbs exactly where the old
    /// pattern climbed, and editing one step in Play mode changes the
    /// next shot that reads it.
    /// </summary>
    [Serializable]
    public struct RecoilStep
    {
        public float pitchKick;
        public float yawKick;

        public RecoilStep(float pitch, float yaw)
        {
            pitchKick = pitch;
            yawKick = yaw;
        }
    }

    /// <summary>
    /// One weapon, fully tunable in its ScriptableObject asset. The asset
    /// under Config is the only place a weapon's numbers live: this class
    /// defaults every field empty or zero and no runtime or editor code
    /// restates a weapon's damage, so a missing asset fails loudly in
    /// WeaponCatalog instead of quietly playing like some other gun. The
    /// numbers in the assets are reference values for the tactical shooter
    /// this trainer imitates; every model, sound and texture in the project
    /// is original and procedural.
    ///
    /// Spread is a cone half-angle in degrees and is computed by
    /// <see cref="SpreadModel"/>, never stored: (base + movement + spray)
    /// times posture. The rifles' standing first shot is small but not
    /// zero; the Operator is the deliberate exception both ways, a large
    /// hip cone and a scoped base of exactly zero.
    ///
    /// Movement error (2026-12-16) is one speed-ratio rule in
    /// <see cref="SpreadModel"/>: r is horizontal speed over this
    /// weapon's fixed baseline RunSpeed (never the walk / crouch / ADS
    /// speed of the moment, so changing stance cannot jump r), the
    /// coefficient is clamp01((r - 0.25) / 0.75), and the grounded
    /// error is that coefficient times RunMovementSpread. The air has
    /// its own flat error. There is no second recovery timer on top of
    /// the motor's own stop.
    ///
    /// Estimate, needs calibration: the run and airborne errors, the
    /// pistols' bases and spray arrays, the recoil recovery times and
    /// speeds and the ADS penalties below are starting estimates to be
    /// tuned on the calibration wall, and the tooltips say so field by
    /// field. The rifles' first-shot and ADS bases, spray caps, carry
    /// speeds and running vertical recoil are the values the player
    /// specified.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Weapon Data", fileName = "Weapon")]
    public sealed class WeaponData : ScriptableObject
    {
        public string DisplayName = "";
        [Tooltip("Stable id (WeaponIds), the Config asset name. Display " +
                 "text may change; this may not. Empty on an asset made " +
                 "in a test, which nothing resolves by id.")]
        public string WeaponId = "";
        [Tooltip("In the training range's B / V cycle, the calibration " +
                 "wall's reach and the bot range's weapon list. True on " +
                 "the six range weapons; false on the starting pistol, " +
                 "which only a match loadout can put in hand.")]
        public bool InRangeRotation = true;
        public WeaponCategory Category;
        public WeaponFireMode FireMode;
        public WeaponAimMode AimMode;
        public WeaponSound Sound;

        [Header("Damage")]
        [Tooltip("Distance staircase, ascending MaxDistance, whole-number " +
                 "damage per zone. The knife has one flat step.")]
        public DamageRange[] DamageRanges = new DamageRange[0];
        public float Range;

        [Header("Cycling")]
        [Tooltip("Rounds (or light knife swings) per second.")]
        public float FireRate;
        [Tooltip("0 for the knife (no magazine, no reload).")]
        public int MagazineSize;
        [Tooltip("Full reserve behind the magazine, rounds (the HUD's " +
                 "second number in a match). Only a finite-reserve mode " +
                 "spends it: the training modes reload from an infinite " +
                 "reserve exactly as before, whatever this says. 0 for " +
                 "the knife.")]
        public int ReserveAmmo;
        public float ReloadTime;
        [Tooltip("Seconds after switching to this weapon before it can fire.")]
        public float EquipTime;
        [Tooltip("Seconds without firing before the burst count, spray " +
                 "error and pattern index reset and the view recovers. " +
                 "Refire sooner and the burst keeps accumulating. " +
                 "Estimate, needs calibration.")]
        public float recoveryTime;
        [Tooltip("Bolt-cycle seconds after each shot. Operator only; 0 elsewhere.")]
        public float BoltTime;

        [Header("Melee (knife only)")]
        [Tooltip("Right-click heavy attack: flat damage in every zone. 0 on guns.")]
        public int HeavyDamage;
        public float HeavyRange;
        public float HeavyAttackInterval;
        [Tooltip("Knife only: raw damage factor for a hit from behind, " +
                 "applied before armour. Guns never read it, whatever " +
                 "it says. 0 or 1 means no bonus.")]
        public float BackstabDamageMultiplier;
        [Tooltip("Knife only: smallest horizontal angle, degrees, " +
                 "between the victim's facing and the direction from " +
                 "the victim to the attacker that still counts as " +
                 "behind (0 dead ahead, 90 side-on, 180 dead behind). " +
                 "The boundary itself counts.")]
        public float BackstabMinAngleDegrees;

        [Header("Movement overrides (carry speeds, m/s)")]
        [Tooltip("Baseline run speed while this weapon is out, and the " +
                 "fixed denominator of the speed ratio r. ADS, walk, " +
                 "crouch and tagging slow the feet without moving it.")]
        public float RunSpeed;
        [Tooltip("Quiet-walk override. The shipped assets carry 0.60 x " +
                 "run exactly; 0 or less means the movement config's " +
                 "default walk multiplier applies instead.")]
        public float WalkSpeed;
        [Tooltip("Crouch override. The shipped assets carry 0.50 x run " +
                 "exactly; 0 or less means the movement config's " +
                 "default crouch multiplier applies instead.")]
        public float CrouchSpeed;

        [Header("Spread (cone half-angle, degrees)")]
        [Tooltip("Standing hip first shot. Rifles: small but not zero. " +
                 "Operator hip is large. Pistol values are estimates, " +
                 "needs calibration.")]
        public float HipBaseSpread;
        [Tooltip("Fully aimed standing first shot. Operator scope: " +
                 "exactly 0. Unused on sidearms, which never aim.")]
        public float AdsBaseSpread;
        /// <summary>Pre-2026-12-16 walk anchor. Kept serialized so an
        /// old asset still loads and the change can be rolled back;
        /// nothing reads it. Walk error now falls out of the speed
        /// ratio (r 0.60, coefficient 0.4667).</summary>
        [HideInInspector] public float WalkMovementSpread;
        [Tooltip("Grounded movement error at coefficient 1 (r = 1). " +
                 "The error at any grounded speed is this times " +
                 "clamp01((r - 0.25) / 0.75). Estimate, needs calibration.")]
        public float RunMovementSpread;
        /// <summary>Pre-2026-12-16 crouch anchor, kept serialized and
        /// unread like the walk anchor. Crouch error now falls out of
        /// the speed ratio (r 0.50, coefficient 1/3) and the posture
        /// factor below.</summary>
        [HideInInspector] public float CrouchMovementSpread;
        [Tooltip("Flat airborne error, independent of the speed ratio, " +
                 "jumping in place included. Estimate, needs calibration.")]
        public float AirborneSpread;
        /// <summary>The old extra movement-error decay, removed
        /// 2026-12-16: accuracy follows the motor's actual speed on
        /// the same tick, with no hidden timer after the stop. Kept
        /// serialized and unread so old assets load.</summary>
        [HideInInspector] public float MovementRecoveryTime;
        [Tooltip("Radial exponent of the cone draw while accurate " +
                 "(grounded, r <= 0.25): radius = R * u^exponent. 1 is " +
                 "centre-biased (mean radius R/2, half the shots inside " +
                 "R/2); 0.5 would be area-uniform. Moving and airborne " +
                 "shots are always area-uniform, radius = R * sqrt(u). " +
                 "0 or less reads as 1.")]
        public float StationarySpreadRadialExponent;
        [Tooltip("Spray error by shots already fired in the burst: element " +
                 "0 is the first shot. Past the array the last element " +
                 "holds. Estimate, needs calibration.")]
        public float[] SprayErrorByShot = new float[0];
        [Tooltip("Cap on the spray error, whatever the array says.")]
        public float maxSprayError;
        [Tooltip("Standing posture factor on the whole sum.")]
        public float StandingSpreadMultiplier;
        [Tooltip("Crouching posture factor on the whole sum. Estimate, " +
                 "needs calibration.")]
        public float CrouchSpreadMultiplier;

        [Header("Aim (ADS / scope)")]
        [Tooltip("Magnification. 1.25 rifles, 2.5 Operator scope. " +
                 "Unused on sidearms, which never aim.")]
        public float AdsZoom;
        [Tooltip("Seconds for the aim amount (spread/move benefit) to fully apply.")]
        public float AdsTime;
        [Tooltip("ADS scale on the movement and spray errors (the base " +
                 "has its own ADS value). 1 on the Operator, so a moving " +
                 "scoped shot stays properly inaccurate. Estimate, needs " +
                 "calibration.")]
        public float AdsSpreadMultiplier;
        [Tooltip("Fire-rate factor while aiming (rifles about 0.90). " +
                 "Estimate, needs calibration.")]
        public float AdsFireRateMultiplier;
        [Tooltip("Off removes the ADS fire-rate penalty entirely.")]
        public bool AdsFireRateEnabled;
        [Tooltip("Move-speed override while aiming: rifles 0.74, the " +
                 "Operator 0.76 (its own, never the rifles'). Unused on " +
                 "sidearms, which never aim.")]
        public float AdsMoveSpeedMultiplier;
        [Tooltip("Off removes the ADS move-speed penalty entirely.")]
        public bool AdsMoveSlowEnabled;
        [Tooltip("Mouse sensitivity while aiming, roughly 1 / zoom.")]
        public float AdsSensitivityMultiplier;
        [Tooltip("ADS scale on each recoil step fired while aiming. " +
                 "Estimate, needs calibration.")]
        public float AdsRecoilMultiplier;

        [Header("Presentation")]
        public float ShotVolume;
        public float ShotPitch;
        [Tooltip("Viewmodel kick strength per shot (1 = rifle).")]
        public float ViewmodelKick;

        [Header("Recoil")]
        /// <summary>Which recoil tuning this asset carries (4: the stage-3
        /// pattern as per-shot steps, 2026-12-15). Kept on the asset as a
        /// record of what its pattern is; nothing migrates or re-applies
        /// tuning, because the asset itself is the tuning.</summary>
        [HideInInspector] public int RecoilTuningVersion;
        [Tooltip("Deterministic kick per shot, degrees: pitchKick up " +
                 "positive, yawKick right positive. Read fresh on every " +
                 "shot, so a Play-mode Inspector edit lands on the next " +
                 "one. Past the array the last step repeats, and a burst " +
                 "can never outgrow the magazine, so the tail cannot " +
                 "climb without limit. Empty for the knife.")]
        public RecoilStep[] RecoilSteps = new RecoilStep[0];
        [Tooltip("Mirror the whole pattern left-right.")]
        public bool FlipRecoilYaw;
        [Tooltip("Exponential rate (1/s) at which the view chases the " +
                 "pattern while firing; the stage-3 20. Estimate, needs " +
                 "calibration.")]
        public float RecoilKickRate;
        [Tooltip("Degrees per second the view travels back once " +
                 "recoveryTime has passed. Estimate, needs calibration.")]
        public float recoilRecoverySpeed;
        [Tooltip("How much of the offset recovery gives back, 0-1. " +
                 "1 returns to the origin.")]
        public float recoverToOrigin;
        [Tooltip("Vertical recoil scale at a full grounded run (r = 1): " +
                 "1.8 on the Vandal and Phantom, 1 on everything else. " +
                 "Pitch only - never the yaw step, never the spread " +
                 "radius. Eased in from this weapon's walk ratio, so " +
                 "quiet-walking and standing kick exactly as before and " +
                 "there is no cliff; airborne shots keep 1. 0 reads as 1.")]
        public float RunningVerticalRecoilMultiplier;
        [Tooltip("Shots at the start of a burst whose recoil step is " +
                 "exactly the asset pattern. Later shots add the small " +
                 "seeded offsets below. The pattern itself is unchanged.")]
        public int DeterministicRecoilShots;
        [Tooltip("Largest seeded pitch offset, degrees, added to one " +
                 "recoil step past DeterministicRecoilShots (uniform, " +
                 "plus or minus). 0 keeps the whole pattern exact.")]
        public float RecoilRandomPitchDegrees;
        [Tooltip("Largest seeded yaw offset, degrees, added to one " +
                 "recoil step past DeterministicRecoilShots (uniform, " +
                 "plus or minus). 0 keeps the whole pattern exact.")]
        public float RecoilRandomYawDegrees;

        [Header("Penetration (wallbang)")]
        [Tooltip("Wallbang strength: Classic (StartingPistol) Low, " +
                 "Ghost/Vandal/Phantom Medium, Sheriff/Operator High, " +
                 "knife None (never participates). Ceilings per " +
                 "material class live in PenetrationConfig.")]
        public PenetrationTier PenetrationTier;
        [Tooltip("Provenance of the tier assignment. Verified = the " +
                 "wallbang specification's stated table.")]
        public TuningConfidence PenetrationTierConfidence;
        [Tooltip("Extra damage factor per penetrated layer, on top " +
                 "of the retention curve. 1 on every shipped asset. " +
                 "Estimated.")]
        public float PenetrationDamageMultiplier = 1f;
        [Tooltip("Provenance of PenetrationDamageMultiplier.")]
        public TuningConfidence PenetrationDamageConfidence =
            TuningConfidence.Estimated;

        [Header("Patch v2 mechanisms (all inert when off)")]
        [Tooltip("Provenance of damage/price-class numbers (price itself " +
                 "lives in BuyCatalog). Verified = public reference table " +
                 "checked 2026-12-17; Estimated = project starting value.")]
        public TuningConfidence CoreStatsConfidence;
        [Tooltip("Provenance of the mechanism numbers below (spool, " +
                 "burst, scope, per-shell reload). Mostly Estimated: " +
                 "public tables name the mechanism, rarely its timing.")]
        public TuningConfidence MechanismConfidence;
        [Tooltip("Bot buy/positioning tendency tags (data, not code).")]
        public BotWeaponRole BotRoles;

        [Header("Spool (Ares/Odin class)")]
        [Tooltip("Fire rate ramps while the trigger is held. FireRate " +
                 "above is the starting rate; the firing path must ask " +
                 "WeaponMechanisms.SpoolRateAt instead of FireInterval.")]
        public bool HasSpool;
        public float SpoolStartFireRate;
        public float SpoolMaxFireRate;
        [Tooltip("Seconds of continuous fire to reach max rate. Estimated.")]
        public float SpoolTimeSeconds;
        [Tooltip("Spread multiplier at spool start / at full spool. " +
                 "Below 1 at full spool is the Ares tightening. Estimated.")]
        public float SpoolSpreadStartMultiplier = 1f;
        public float SpoolSpreadEndMultiplier = 1f;
        [Tooltip("Odin class: aiming starts already at max spool rate.")]
        public bool AdsStartsAtMaxSpool;

        [Header("ADS burst (Stinger class)")]
        [Tooltip("Aiming switches to fixed bursts; hip stays automatic.")]
        public bool AdsBurstEnabled;
        public int AdsBurstShots;
        [Tooltip("Seconds between shots inside one burst. Estimated.")]
        public float AdsBurstShotInterval;
        [Tooltip("Seconds after the last burst shot before the next " +
                 "burst may start. Estimated.")]
        public float AdsBurstCooldown;

        [Header("Scope (Marshal/Outlaw class)")]
        [Tooltip("Scoped and standing still: spread is exactly " +
                 "AdsBaseSpread (0 on the shipped scoped assets). " +
                 "Scoped and moving: this flat cone instead, so a " +
                 "moving scope shot is a gamble, never a laser. Estimated.")]
        public float ScopeMovingSpreadDegrees;

        [Header("Per-shell reload (Marshal/Outlaw class)")]
        [Tooltip("Reload loads one shell/barrel at a time and can be " +
                 "interrupted to fire what is loaded. ReloadTime stays " +
                 "the full empty-to-full time for HUD/planning.")]
        public bool ReloadPerShell;
        [Tooltip("Seconds per shell/barrel. Estimated from ReloadTime.")]
        public float ReloadPerShellTime;
        [Tooltip("Shells loaded per cycle before the weapon may fire " +
                 "again (1 = one barrel at a time on the Outlaw).")]
        public int ReloadShellsPerCycle = 1;

        /// <summary>This weapon's movement profile for the shared
        /// motor, player and bots alike: the baseline run speed r hangs
        /// off, the asset's own absolute walk / crouch overrides (the
        /// shipped 0.60 / 0.50 of run; 0 would hand the stance back to
        /// MovementConfig's multipliers), and the ADS slow with its
        /// switch and the current aim amount. A sidearm's aim amount is
        /// always 0, so its ADS fields can never act.</summary>
        public WeaponMovementProfile MovementProfile(float aimAmount)
        {
            return new WeaponMovementProfile
            {
                RunSpeed = RunSpeed,
                WalkSpeedOverride = WalkSpeed > 0f ? WalkSpeed : 0f,
                CrouchSpeedOverride = CrouchSpeed > 0f ? CrouchSpeed : 0f,
                AdsSpeedMultiplier = AdsMoveSpeedMultiplier,
                AdsSlowEnabled = AdsMoveSlowEnabled,
                AimAmount = Mathf.Clamp01(aimAmount)
            };
        }

        public float FireInterval
        {
            get { return 1f / Mathf.Max(0.01f, FireRate); }
        }

        public bool IsMelee { get { return FireMode == WeaponFireMode.Melee; } }

        /// <summary>The one aim eligibility rule, shared by the player,
        /// the bots and the viewmodel viewer: a sidearm never aims down
        /// sights and neither does a melee weapon, whatever AimMode an
        /// asset is edited to, and a weapon whose AimMode is None does
        /// not aim either. The sidearm assets also carry AimMode None;
        /// this category check is the belt to that braces, so no zoom,
        /// ADS spread, move-speed, fire-rate or recoil factor and no
        /// ADS viewmodel pose is reachable with a sidearm out - the
        /// aim amount simply stays at zero. Right-click on the knife
        /// is its heavy attack and never comes through here.</summary>
        public static bool CanAimDownSights(WeaponData weapon)
        {
            return weapon != null &&
                   weapon.Category != WeaponCategory.Sidearm &&
                   weapon.Category != WeaponCategory.Melee &&
                   !weapon.IsMelee &&
                   weapon.AimMode != WeaponAimMode.None;
        }

        /// <summary>The kick for the shot with this burst index (0 =
        /// first), yaw flip applied. Past the array the last step's trend
        /// repeats; the burst is bounded by the magazine in RecoilModel,
        /// so the tail is finite. Read from the asset on every call.</summary>
        public RecoilStep GetRecoilStep(int shotsInBurst)
        {
            if (RecoilSteps == null || RecoilSteps.Length == 0)
                return new RecoilStep(0f, 0f);
            RecoilStep step = RecoilSteps[Mathf.Clamp(shotsInBurst, 0,
                RecoilSteps.Length - 1)];
            if (FlipRecoilYaw)
                step.yawKick = -step.yawKick;
            return step;
        }

        /// <summary>Cumulative offset (x right, y up, degrees) after the
        /// shot with this burst index, one aim state, no recovery: the
        /// stage-3 pattern point, for validation, tests and the
        /// calibration readout. Not on the firing path.</summary>
        public Vector2 CumulativeRecoilAfterShot(int shotsInBurst)
        {
            Vector2 total = Vector2.zero;
            if (RecoilSteps == null)
                return total;
            for (int i = 0; i <= shotsInBurst && RecoilSteps.Length > 0; i++)
            {
                RecoilStep step = GetRecoilStep(i);
                total.x += step.yawKick;
                total.y += step.pitchKick;
            }
            return total;
        }
    }
}
