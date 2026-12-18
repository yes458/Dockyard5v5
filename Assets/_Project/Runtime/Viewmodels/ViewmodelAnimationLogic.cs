using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>Every presentation clip a viewmodel can show. These are
    /// code curves, not Animator states: the 128 Hz weapon state is the
    /// only truth, a clip only consumes a timer somebody else started,
    /// and nothing here refills a magazine, unlocks a trigger or edits a
    /// WeaponData number. There are deliberately no AnimationEvents.</summary>
    public enum ViewmodelAnimationKind
    {
        Idle,
        Equip,
        Holster,
        Fire,          // additive, restarted (never stacked) per shot
        Reload,
        ReloadEmpty,
        Inspect,
        Ads,
        Bolt,          // Operator only, spans the whole shot interval
        KnifeLight,
        KnifeHeavy,
        Run
    }

    /// <summary>
    /// One sampled presentation pose, all offsets from the weapon's rest
    /// pose in the WeaponAnchor, so an imported Blender model (origin at
    /// the grip, +Z to the muzzle) and the old procedural roots take the
    /// same curves. Moving-part fields are 0..1 travels or degrees the
    /// rig applies to whatever named parts the import actually has; a
    /// part that is absent is simply not moved.
    ///
    /// The IK fields are the whole contract with the arms, and they are
    /// written for the official Animation Rigging package, not a hand
    /// rolled solver: the rig moves the TwoBoneIKConstraint target
    /// Transforms (RightHandTarget / LeftHandTarget) between the Grip,
    /// Foregrip and MagazineSocket sockets by these blends and hands the
    /// weights to the constraints. This file references no Rigging type,
    /// so the pure curves stay EditMode-testable and the constraint
    /// wiring lives in one place (GloveArmRig).
    /// </summary>
    public struct ViewmodelPose
    {
        public Vector3 Position;
        public Vector3 Euler;
        /// <summary>0 seated, 1 fully out of the well.</summary>
        public float MagazineOut;
        public bool MagazineVisible;
        /// <summary>0 closed, 1 bolt fully back.</summary>
        public float Bolt;
        /// <summary>0 in battery, 1 slide/carrier fully back.</summary>
        public float Cycle;
        /// <summary>Revolver cylinder spin, degrees, cumulative in a clip.</summary>
        public float CylinderDegrees;
        /// <summary>0 cylinder closed, 1 swung out for the reload.</summary>
        public float CylinderOut;
        /// <summary>0 hammer down, 1 cocked.</summary>
        public float Hammer;
        /// <summary>Left IK target: 0 on Foregrip, 1 on MagazineSocket.</summary>
        public float LeftHandToMagazine;
        /// <summary>TwoBoneIKConstraint weights the rig should apply.</summary>
        public float RightIkWeight;
        public float LeftIkWeight;
        /// <summary>0 fingers closed on the grip, 1 open (knife ring).</summary>
        public float FingerOpen;
        /// <summary>Knife only: the hand's own orientation when it parts
        /// company with the blade. Equal to Euler while gripping.</summary>
        public Vector3 HandEuler;
        public bool HasHandEuler;
        /// <summary>Knife inspect only: whole turns in the screen
        /// plane about the ring, applied before the hip rotation.
        /// Spinning about the knife's local X foreshortened the blade
        /// into the hand for most of the clip (r7/r1 captures).</summary>
        public float SpinDegrees;
        public ViewmodelThemePose Theme;

        public static ViewmodelPose Rest
        {
            get
            {
                return new ViewmodelPose
                {
                    MagazineVisible = true,
                    RightIkWeight = 1f,
                    LeftIkWeight = 1f
                };
            }
        }

        /// <summary>Additive layering (Fire over Idle/Reload tail, motion
        /// over everything). Travels take the larger, never the sum, so a
        /// held trigger cannot walk a slide out of its rails.</summary>
        public static ViewmodelPose Add(ViewmodelPose a, ViewmodelPose b)
        {
            a.Position += b.Position;
            a.Euler += b.Euler;
            a.MagazineOut = Mathf.Max(a.MagazineOut, b.MagazineOut);
            a.MagazineVisible = a.MagazineVisible && b.MagazineVisible;
            a.Bolt = Mathf.Max(a.Bolt, b.Bolt);
            a.Cycle = Mathf.Max(a.Cycle, b.Cycle);
            a.CylinderDegrees += b.CylinderDegrees;
            a.CylinderOut = Mathf.Max(a.CylinderOut, b.CylinderOut);
            a.Hammer = Mathf.Max(a.Hammer, b.Hammer);
            a.LeftHandToMagazine = Mathf.Max(a.LeftHandToMagazine,
                b.LeftHandToMagazine);
            a.RightIkWeight = Mathf.Min(a.RightIkWeight, b.RightIkWeight);
            a.LeftIkWeight = Mathf.Min(a.LeftIkWeight, b.LeftIkWeight);
            a.FingerOpen = Mathf.Max(a.FingerOpen, b.FingerOpen);
            a.Theme = ViewmodelThemePose.Add(a.Theme, b.Theme);
            return a;
        }
    }

    /// <summary>The original theme performance, as numbers. One struct for
    /// six weapons: a field a weapon does not use stays zero, the rig
    /// applies what the import has parts for, and the settings switch
    /// zeroes the lot without touching a single timing.</summary>
    public struct ViewmodelThemePose
    {
        /// <summary>Vandal light sweep across the gold, 0..1.</summary>
        public float Sweep;
        /// <summary>Phantom wings, 0 folded, 1 spread.</summary>
        public float Wing;
        /// <summary>Phantom suppressor fin flutter, degrees.</summary>
        public float FinFlutter;
        /// <summary>Sheriff halo / Phantom soft-light ring, degrees.</summary>
        public float HaloDegrees;
        /// <summary>Ghost star sparkle, 0..1.</summary>
        public float Sparkle;
        /// <summary>Fire glow halo (Ghost violet, others their colour).</summary>
        public float GlowPulse;
        /// <summary>Operator circuits lighting in sequence, 0..1, and the
        /// running flow phase once lit.</summary>
        public float CircuitLit;
        public float CircuitFlow;
        /// <summary>Operator bolt-slot flash, 0..1.</summary>
        public float BoltFlash;
        /// <summary>Extra emission the clip asks for, on top of the
        /// configured intensity. 0 at rest.</summary>
        public float EmissionBoost;

        public static ViewmodelThemePose Add(ViewmodelThemePose a,
            ViewmodelThemePose b)
        {
            a.Sweep = Mathf.Max(a.Sweep, b.Sweep);
            a.Wing = Mathf.Max(a.Wing, b.Wing);
            a.FinFlutter += b.FinFlutter;
            a.HaloDegrees += b.HaloDegrees;
            a.Sparkle = Mathf.Max(a.Sparkle, b.Sparkle);
            a.GlowPulse = Mathf.Max(a.GlowPulse, b.GlowPulse);
            a.CircuitLit = Mathf.Max(a.CircuitLit, b.CircuitLit);
            a.CircuitFlow = Mathf.Max(a.CircuitFlow, b.CircuitFlow);
            a.BoltFlash = Mathf.Max(a.BoltFlash, b.BoltFlash);
            a.EmissionBoost = Mathf.Max(a.EmissionBoost, b.EmissionBoost);
            return a;
        }
    }

    /// <summary>
    /// Tunables for the procedural layer. Serialisable so ViewmodelConfig
    /// can embed one in the Inspector verbatim; Default is what the rig
    /// runs until a config is handed over. Every amplitude is metres or
    /// degrees in viewmodel space and none of it can reach the shot,
    /// which is traced through the main camera and the old recoil model.
    /// </summary>
    [Serializable]
    public struct ViewmodelMotionTuning
    {
        public float BreathingMetres;
        public float BreathingHz;
        public float SwayPerMouseCount;
        public float SwayMaxMetres;
        public float SwayStiffness;
        public float SwayDamping;
        public float SwayRollDegrees;
        public float BobRunMetres;
        public float BobWalkMetres;
        public float BobCrouchMetres;
        /// <summary>Quiet walk keeps this fraction of the walk bob. Near
        /// zero on purpose: sneaking must read as still.</summary>
        public float BobQuietFraction;
        public float BobStridesPerMetre;
        public float RecoilBackMetres;
        public float RecoilPitchDegrees;
        public float RecoilStiffness;
        public float RecoilDamping;
        public float LandDipMetres;
        public float JumpLiftMetres;
        public float LandStiffness;
        public float LandDamping;
        /// <summary>What survives at full ADS, per layer.</summary>
        public float AdsSwayFraction;
        public float AdsBobFraction;
        public float AdsBreathingFraction;
        public float RunCantDegrees;
        public float KnifeRunTiltDegrees;
        public float InspectSeconds;
        public float KnifeInspectSeconds;
        public int KnifeInspectTurns;

        public static ViewmodelMotionTuning Default
        {
            get
            {
                return new ViewmodelMotionTuning
                {
                    BreathingMetres = 0.0016f,
                    BreathingHz = 0.22f,
                    SwayPerMouseCount = 0.00035f,
                    SwayMaxMetres = 0.030f,
                    SwayStiffness = 90f,
                    SwayDamping = 14f,
                    SwayRollDegrees = 60f,
                    BobRunMetres = 0.0075f,
                    BobWalkMetres = 0.0040f,
                    BobCrouchMetres = 0.0025f,
                    BobQuietFraction = 0.05f,
                    BobStridesPerMetre = 0.55f,
                    RecoilBackMetres = 0.045f,
                    RecoilPitchDegrees = 2.4f,
                    RecoilStiffness = 220f,
                    RecoilDamping = 18f,
                    LandDipMetres = 0.030f,
                    JumpLiftMetres = 0.014f,
                    LandStiffness = 120f,
                    LandDamping = 13f,
                    AdsSwayFraction = 0.22f,
                    AdsBobFraction = 0.15f,
                    AdsBreathingFraction = 0.35f,
                    RunCantDegrees = 7f,
                    KnifeRunTiltDegrees = 16f,
                    InspectSeconds = 2.4f,
                    KnifeInspectSeconds = 2.2f,
                    KnifeInspectTurns = 3
                };
            }
        }
    }

    /// <summary>One frame of the world, as the procedural layer may see it.
    /// Read-only facts from the motor and input; nothing flows back.</summary>
    public struct ViewmodelMotionInput
    {
        public Vector2 MouseDelta;
        public float HorizontalSpeed;
        public float RunSpeed;
        public bool Grounded;
        public bool Crouching;
        /// <summary>The quiet-walk key. Distinct from merely being slow.</summary>
        public bool QuietWalk;
        public float AimBlend;
        public bool IsKnife;
    }

    /// <summary>
    /// The clips. Durations first, because they are the contract:
    ///
    /// Combat-locked clips return the WeaponData number itself, so the
    /// error is zero, not merely under the 0.05 s the specification
    /// allows - Equip and Reload/ReloadEmpty from EquipTime/ReloadTime
    /// (the asset has one reload time, so the empty reload spends the
    /// same seconds differently rather than inventing a second number),
    /// Ads from AdsTime, the Operator bolt from FireInterval (the bolt
    /// is worked across the whole 1/0.6 s between shots and is closed
    /// before the next one can be read; BoltTime stays the combat
    /// lockout it always was), the knife light from FireInterval.
    ///
    /// Two honest conflicts, resolved toward the combat data as the plan
    /// orders. The knife equip was specified at 0.5-0.75 s but Knife.asset
    /// EquipTime is 1.0 s and that second is when the knife may swing, so
    /// the draw fills 1.0 s; retune the asset and the curve follows. The
    /// heavy is specified at about 0.8 s inside a 1.0 s
    /// HeavyAttackInterval, which is a cap, not a conflict: the arc is
    /// 0.8 s, clamped to the interval whatever the asset says.
    ///
    /// Fire is additive and short: the interval, clamped to 0.08-0.25 s,
    /// restarted by every shot. A spray therefore shows one kick being
    /// re-struck, never a stack. Inspect, Holster, Idle and Run lock
    /// nothing and are presentation-only lengths.
    /// </summary>
    public static class ViewmodelAnimationLogic
    {
        // The fixed catalogue order, restated once for the curves.
        public const int Vandal = 0;
        public const int Phantom = 1;
        public const int Operator = 2;
        public const int Ghost = 3;
        public const int Sheriff = 4;
        public const int Knife = 5;
        /// <summary>Appended in a match only; the six above never move.
        /// Its curves are the pistol ones where a pistol differs and the
        /// plain gun default everywhere else - no theme theatre.</summary>
        public const int StartingPistol = 6;

        public const float KnifeHeavyPresentationSeconds = 0.8f;
        public const float HolsterFractionOfEquip = 0.35f;
        public const float HolsterMaxSeconds = 0.35f;

        public static float Duration(ViewmodelAnimationKind kind,
            WeaponData data)
        {
            return Duration(kind, data, ViewmodelMotionTuning.Default);
        }

        public static float Duration(ViewmodelAnimationKind kind,
            WeaponData data, ViewmodelMotionTuning tuning)
        {
            if (data == null)
                return 0f;
            switch (kind)
            {
                case ViewmodelAnimationKind.Equip:
                    return Mathf.Max(0.01f, data.EquipTime);
                case ViewmodelAnimationKind.Holster:
                    return Mathf.Clamp(data.EquipTime * HolsterFractionOfEquip,
                        0.08f, HolsterMaxSeconds);
                case ViewmodelAnimationKind.Reload:
                case ViewmodelAnimationKind.ReloadEmpty:
                    return Mathf.Max(0.01f, data.ReloadTime);
                case ViewmodelAnimationKind.Ads:
                    return Mathf.Max(0.01f, data.AdsTime);
                case ViewmodelAnimationKind.Bolt:
                    return data.BoltTime > 0f ? data.FireInterval : 0f;
                case ViewmodelAnimationKind.Fire:
                    return Mathf.Clamp(data.FireInterval, 0.08f, 0.25f);
                case ViewmodelAnimationKind.KnifeLight:
                    return data.FireInterval;
                case ViewmodelAnimationKind.KnifeHeavy:
                    return Mathf.Min(KnifeHeavyPresentationSeconds,
                        Mathf.Max(0.01f, data.HeavyAttackInterval));
                case ViewmodelAnimationKind.Inspect:
                    return data.IsMelee ? tuning.KnifeInspectSeconds
                        : tuning.InspectSeconds;
                default:
                    return 0f; // Idle and Run run until something else does
            }
        }

        /// <summary>Which clips a weapon actually has, for the Viewer and
        /// the capture matrix: no reload on a knife, no bolt but the
        /// Operator's, and no ADS on the knife or a sidearm - the same
        /// CanAimDownSights rule combat uses, with the catalogue index
        /// covering a viewer whose assets are not wired.</summary>
        public static bool Has(int weapon, ViewmodelAnimationKind kind,
            WeaponData data)
        {
            bool knife = weapon == Knife || (data != null && data.IsMelee);
            switch (kind)
            {
                case ViewmodelAnimationKind.Reload:
                case ViewmodelAnimationKind.ReloadEmpty:
                case ViewmodelAnimationKind.Fire:
                    return !knife;
                case ViewmodelAnimationKind.Ads:
                    return !knife && weapon != Ghost && weapon != Sheriff &&
                           (data == null || WeaponData.CanAimDownSights(data));
                case ViewmodelAnimationKind.Bolt:
                    return data != null && data.BoltTime > 0f;
                case ViewmodelAnimationKind.KnifeLight:
                case ViewmodelAnimationKind.KnifeHeavy:
                    return knife;
                default:
                    return true;
            }
        }

        /// <summary>One clip at one moment. Elapsed outside the clip holds
        /// the end pose (Idle/Run take absolute seconds). No allocation:
        /// plain arithmetic on structs, safe every frame.</summary>
        public static ViewmodelPose Sample(int weapon,
            ViewmodelAnimationKind kind, float elapsed, WeaponData data,
            bool secondSwing = false)
        {
            return Sample(weapon, kind, elapsed, data,
                ViewmodelMotionTuning.Default, secondSwing);
        }

        public static ViewmodelPose Sample(int weapon,
            ViewmodelAnimationKind kind, float elapsed, WeaponData data,
            ViewmodelMotionTuning tuning, bool secondSwing = false,
            float durationOverride = 0f)
        {
            if (float.IsNaN(elapsed) || elapsed < 0f)
                elapsed = 0f;
            // The combat layer's handed seconds win when given (tick
            // rounding included); the asset is the fallback.
            float duration = durationOverride > 0f ? durationOverride
                : Duration(kind, data, tuning);
            float p = duration > 0f ? Mathf.Clamp01(elapsed / duration) : 0f;
            switch (kind)
            {
                case ViewmodelAnimationKind.Idle:
                    return IdleAt(weapon, elapsed, tuning);
                case ViewmodelAnimationKind.Run:
                    return RunAt(weapon, elapsed, tuning);
                case ViewmodelAnimationKind.Equip:
                    return weapon == Knife
                        ? KnifePose(KnifeAnimationLogic.EquipAt(
                            p * KnifeAnimationLogic.EquipSeconds))
                        : GunEquip(weapon, p);
                case ViewmodelAnimationKind.Holster:
                    return Holster(weapon, p);
                case ViewmodelAnimationKind.Fire:
                    return Fire(weapon, p, data);
                case ViewmodelAnimationKind.Reload:
                    return Reload(weapon, p, false);
                case ViewmodelAnimationKind.ReloadEmpty:
                    return Reload(weapon, p, true);
                case ViewmodelAnimationKind.Inspect:
                    return weapon == Knife
                        ? KnifeInspect(p, tuning)
                        : GunInspect(weapon, p);
                case ViewmodelAnimationKind.Bolt:
                    return BoltCycle(p);
                case ViewmodelAnimationKind.KnifeLight:
                    // The shown arcs were keyed inside 0.38 s; stretched
                    // to the 0.4 s interval the data owns, shape intact.
                    return KnifePose(KnifeAnimationLogic.LightAt(
                        p * KnifeAnimationLogic.LightSeconds, secondSwing));
                case ViewmodelAnimationKind.KnifeHeavy:
                    return KnifePose(KnifeAnimationLogic.HeavyAt(
                        p * KnifeAnimationLogic.HeavySeconds));
                case ViewmodelAnimationKind.Ads:
                    // The travel itself is the rig's AimBlend slerp to the
                    // configured ADS position - the same blend the HUD
                    // reticle reads, so there is no second timer to drift.
                    // The clip only settles the theme as it arrives.
                    ViewmodelPose ads = ViewmodelPose.Rest;
                    ads.Theme.Wing = weapon == Phantom
                        ? 0.25f * (1f - p) : 0f;
                    ads.Theme.CircuitLit = weapon == Operator ? 1f : 0f;
                    return ads;
                default:
                    return ViewmodelPose.Rest;
            }
        }

        private static ViewmodelPose IdleAt(int weapon, float seconds,
            ViewmodelMotionTuning tuning)
        {
            ViewmodelPose pose = ViewmodelPose.Rest;
            float breath = Mathf.Sin(seconds * tuning.BreathingHz *
                2f * Mathf.PI);
            pose.Position = new Vector3(0f,
                breath * tuning.BreathingMetres,
                breath * tuning.BreathingMetres * 0.4f);
            pose.Euler = new Vector3(breath * 0.35f, 0f,
                Mathf.Sin(seconds * tuning.BreathingHz * Mathf.PI) * 0.2f);
            // The themes idle quietly: a halo turning too slowly to
            // demand attention, circuits lit and flowing, nothing else.
            if (weapon == Sheriff)
                pose.Theme.HaloDegrees = seconds * 24f;
            else if (weapon == Phantom)
                pose.Theme.HaloDegrees = seconds * 12f;
            else if (weapon == Operator)
            {
                pose.Theme.CircuitLit = 1f;
                pose.Theme.CircuitFlow = Mathf.Repeat(seconds * 0.35f, 1f);
            }
            else if (weapon == Ghost)
                pose.Theme.Sparkle =
                    Mathf.Pow(Mathf.Max(0f, Mathf.Sin(seconds * 1.7f)), 8f) * 0.5f;
            if (weapon == Knife)
                pose.LeftIkWeight = 0f; // reverse grip, one hand, as shown
            return pose;
        }

        private static ViewmodelPose RunAt(int weapon, float seconds,
            ViewmodelMotionTuning tuning)
        {
            ViewmodelPose pose = IdleAt(weapon, seconds, tuning);
            if (weapon == Knife)
            {
                // Tipped back and low, blade out of the crosshair's way.
                pose.Position += new Vector3(0.020f, -0.030f, -0.010f);
                pose.Euler += new Vector3(tuning.KnifeRunTiltDegrees,
                    -10f, 12f);
            }
            else
            {
                pose.Position += new Vector3(0.012f, -0.018f, 0f);
                pose.Euler += new Vector3(4f, -6f, tuning.RunCantDegrees);
            }
            return pose;
        }

        private static ViewmodelPose GunEquip(int weapon, float p)
        {
            ViewmodelPose pose = ViewmodelPose.Rest;
            float rest = 1f - Smooth(p);
            pose.Position = new Vector3(0.05f * rest, -0.20f * rest,
                -0.04f * rest);
            pose.Euler = new Vector3(28f * rest, -10f * rest, 6f * rest);
            // A small overshoot past rest, then home: the gun arrives in
            // a hand, it does not dock.
            float settle = Mathf.Sin(Ramp(p, 0.72f, 1f) * Mathf.PI);
            pose.Position.y += 0.006f * settle;
            pose.Euler.x -= 2.5f * settle;
            pose.LeftIkWeight = Ramp(p, 0.25f, 0.7f);
            switch (weapon)
            {
                case Vandal:
                    pose.Theme.Sweep = Ramp(p, 0.35f, 0.9f);
                    pose.Theme.EmissionBoost = 0.6f *
                        Mathf.Sin(Ramp(p, 0.35f, 0.95f) * Mathf.PI);
                    break;
                case Phantom:
                    pose.Theme.Wing = Mathf.Sin(Ramp(p, 0.2f, 1f) * Mathf.PI);
                    pose.Theme.HaloDegrees = 120f * Smooth(p);
                    break;
                case Operator:
                    // Circuits wake in sequence as it comes up.
                    pose.Theme.CircuitLit = Ramp(p, 0.15f, 0.85f);
                    pose.Theme.CircuitFlow = p;
                    break;
                case Ghost:
                    pose.Theme.Sparkle =
                        Mathf.Sin(Ramp(p, 0.3f, 1f) * Mathf.PI);
                    break;
                case Sheriff:
                    pose.Theme.HaloDegrees = 360f * Smooth(p);
                    pose.CylinderDegrees = 60f * Smooth(p);
                    break;
            }
            return pose;
        }

        private static ViewmodelPose Holster(int weapon, float p)
        {
            ViewmodelPose pose = ViewmodelPose.Rest;
            float t = p * p; // slow to leave the eye, fast once going
            pose.Position = new Vector3(0.05f * t, -0.24f * t, -0.05f * t);
            pose.Euler = new Vector3(34f * t, -12f * t,
                (weapon == Knife ? -30f : 8f) * t);
            pose.LeftIkWeight = weapon == Knife ? 0f : 1f - Ramp(p, 0f, 0.5f);
            if (weapon == Phantom)
                pose.Theme.Wing = 0f; // folded before it leaves
            if (weapon == Operator)
                pose.Theme.CircuitLit = 1f - p;
            return pose;
        }

        /// <summary>Additive fire: back and up in the first fifth, home by
        /// the end, the action cycling inside it. Strength is the asset's
        /// ViewmodelKick, so the Operator still hits the shoulder and the
        /// Ghost barely nods. The visual recoil spring in the motion layer
        /// carries the held-trigger climb; this is the one shot.</summary>
        private static ViewmodelPose Fire(int weapon, float p, WeaponData data)
        {
            ViewmodelPose pose = ViewmodelPose.Rest;
            float strength = data != null ? Mathf.Max(0f, data.ViewmodelKick) : 1f;
            float kick = p < 0.18f ? Smooth(p / 0.18f)
                : 1f - Smooth((p - 0.18f) / 0.82f);
            pose.Position = new Vector3(0f, 0.004f * kick * strength,
                -0.030f * kick * strength);
            pose.Euler = new Vector3(-2.0f * kick * strength, 0f,
                0.5f * kick * strength);
            pose.Theme.GlowPulse = 1f - Ramp(p, 0f, 0.45f);
            pose.Theme.EmissionBoost = 0.8f * pose.Theme.GlowPulse;
            switch (weapon)
            {
                case Sheriff:
                    // No slide: the cylinder indexes one chamber and the
                    // halo goes round with it, hammer falling first.
                    pose.CylinderDegrees = 60f * Ramp(p, 0.1f, 0.7f);
                    pose.Theme.HaloDegrees = pose.CylinderDegrees;
                    pose.Hammer = 1f - Ramp(p, 0f, 0.12f);
                    break;
                case Operator:
                    pose.Theme.CircuitLit = 1f;
                    pose.Theme.BoltFlash = pose.Theme.GlowPulse;
                    break;
                case Phantom:
                    pose.Cycle = CycleTravel(p);
                    pose.Theme.FinFlutter =
                        Mathf.Sin(p * Mathf.PI * 6f) * 7f * (1f - p);
                    pose.Theme.Wing = 0.18f * kick;
                    break;
                case Ghost:
                    pose.Cycle = CycleTravel(p);
                    pose.Theme.Sparkle = pose.Theme.GlowPulse * 0.7f;
                    break;
                default:
                    pose.Cycle = CycleTravel(p);
                    break;
            }
            return pose;
        }

        private static float CycleTravel(float p)
        {
            if (p < 0.25f)
                return Smooth(p / 0.25f);
            if (p < 0.45f)
                return 1f;
            return 1f - Smooth((p - 0.45f) / 0.55f);
        }

        /// <summary>The bolt across the whole shot interval: recoil beat,
        /// lift and pull, hold open while the case leaves, push home,
        /// closed and settled before the next shot can be read.</summary>
        public static ViewmodelPose BoltCycle(float p)
        {
            ViewmodelPose pose = ViewmodelPose.Rest;
            p = Mathf.Clamp01(p);
            float wave = Mathf.Sin(Ramp(p, 0.05f, 0.95f) * Mathf.PI);
            pose.Position = new Vector3(0.015f, -0.020f, -0.045f) * wave;
            pose.Euler = new Vector3(5f, 6f, 18f) * wave;
            pose.Bolt = BoltTravel(p);
            // The right hand works the bolt, so its grip constraint eases
            // off for the middle of the cycle; the left keeps the rifle.
            pose.RightIkWeight = 1f - 0.65f * wave;
            pose.Theme.CircuitLit = 1f;
            pose.Theme.CircuitFlow = p;
            pose.Theme.BoltFlash =
                Mathf.Sin(Ramp(p, 0.08f, 0.4f) * Mathf.PI) +
                Mathf.Sin(Ramp(p, 0.78f, 0.95f) * Mathf.PI) * 0.7f;
            return pose;
        }

        public static float BoltTravel(float p)
        {
            if (p < 0.07f)
                return 0f;
            if (p < 0.36f)
                return Smooth((p - 0.07f) / 0.29f);
            if (p < 0.60f)
                return 1f;
            if (p < 0.90f)
                return 1f - Smooth((p - 0.60f) / 0.30f);
            return 0f;
        }

        /// <summary>
        /// Reloads, phased rather than one sine: present the gun, left
        /// hand to the magazine, magazine out, hidden swap, fresh one
        /// seated, action worked if the gun was empty, settle. The
        /// Operator keeps its measured short-magazine pose
        /// (OperatorReloadLogic, 70 mm travel - the long magazine does
        /// not come back through the animation), the Sheriff swings its
        /// cylinder out instead of dropping a magazine it does not have,
        /// and an empty reload differs where it should: slide locked
        /// back through the swap and released at the end, bolt worked,
        /// cylinder spun home. Same WeaponData seconds either way.
        /// </summary>
        private static ViewmodelPose Reload(int weapon, float p, bool empty)
        {
            ViewmodelPose pose = ViewmodelPose.Rest;
            if (weapon == Operator)
            {
                OperatorReloadLogic.Pose op = OperatorReloadLogic.At(p);
                pose.Position = op.Position;
                pose.Euler = op.Euler;
                pose.MagazineOut = OperatorReloadLogic.MagazineTravel > 0f
                    ? -op.Magazine.y / OperatorReloadLogic.MagazineTravel : 0f;
                pose.MagazineVisible = op.MagazineVisible;
                pose.Bolt = empty ? Mathf.Max(op.Bolt,
                    Ramp(p, 0.06f, 0.16f) * (1f - Ramp(p, 0.84f, 0.92f)))
                    : op.Bolt;
                pose.LeftHandToMagazine = HandToMagazine(p);
                pose.Theme.CircuitLit = 0.35f + 0.65f * Ramp(p, 0.55f, 0.95f);
                pose.Theme.CircuitFlow = p;
                pose.Theme.BoltFlash = pose.Bolt;
                return pose;
            }
            if (weapon == Sheriff)
            {
                float present = Present(p);
                pose.Position = new Vector3(-0.030f, 0.035f, 0.070f) * present;
                pose.Euler = new Vector3(10f, -18f, 26f) * present;
                pose.CylinderOut = Ramp(p, 0.12f, 0.24f) *
                    (1f - Ramp(p, 0.74f, 0.84f));
                // Six chambers fed, then the show spin on the way home.
                pose.CylinderDegrees = 360f * Ramp(p, 0.28f, 0.70f) +
                    (empty ? 720f : 360f) * Ramp(p, 0.84f, 0.98f);
                pose.Theme.HaloDegrees = pose.CylinderDegrees;
                pose.Hammer = Ramp(p, 0.86f, 0.95f);
                pose.LeftHandToMagazine = HandToMagazine(p);
                pose.MagazineVisible = true; // there is no magazine
                return pose;
            }

            float wave = Present(p);
            bool pistol = weapon == Ghost || weapon == StartingPistol;
            // Presented up into view, not dropped: the first runtime
            // capture had the magazine and the hand feeding it below
            // the bottom of the screen for the whole reload.
            // Lifted and pushed away enough that the magazine well,
            // the magazine coming out and the hand feeding it are all
            // inside the frame (r7: +20 mm left the whole swap under
            // the bottom edge). The receiver top stays right of and
            // below the crosshair; nothing parks on it.
            // Right and away, not left: the r3 framing put the receiver
            // exactly on the crosshair for the whole hold (pixel-checked).
            pose.Position = new Vector3(0.028f, pistol ? 0.038f : 0.058f,
                pistol ? 0.095f : 0.145f) * wave;
            pose.Euler = new Vector3(pistol ? 8f : 7f, -20f,
                pistol ? 16f : 13f) * wave;
            // Out, gone for the swap, back: a magazine never floats
            // beside a hand that is not holding it.
            if (p < 0.38f)
                pose.MagazineOut = Ramp(p, 0.13f, 0.28f);
            else if (p < 0.50f)
                pose.MagazineOut = 1f;
            else
                pose.MagazineOut = 1f - Ramp(p, 0.50f, 0.70f);
            pose.MagazineVisible = p < 0.38f || p >= 0.50f;
            pose.LeftHandToMagazine = HandToMagazine(p);
            if (empty)
            {
                // Locked open from the start, released once fed.
                pose.Cycle = (1f - Ramp(p, 0.78f, 0.88f));
                pose.Euler.x -= 3f * Mathf.Sin(Ramp(p, 0.78f, 0.95f) * Mathf.PI);
            }
            else
                pose.Cycle = Mathf.Sin(Ramp(p, 0.80f, 0.95f) * Mathf.PI) * 0.6f;
            switch (weapon)
            {
                case Vandal:
                    pose.Theme.Sweep = Ramp(p, 0.7f, 1f);
                    break;
                case Phantom:
                    pose.Theme.Wing = 0.5f * wave;
                    pose.Theme.HaloDegrees = 180f * p;
                    break;
                case Ghost:
                    pose.Theme.Sparkle =
                        Mathf.Sin(Ramp(p, 0.6f, 1f) * Mathf.PI);
                    break;
            }
            return pose;
        }

        private static float Present(float p)
        {
            return Ramp(p, 0f, 0.14f) * (1f - Ramp(p, 0.88f, 1f));
        }

        private static float HandToMagazine(float p)
        {
            return Ramp(p, 0.06f, 0.20f) * (1f - Ramp(p, 0.74f, 0.90f));
        }

        /// <summary>Inspect: the theme's one piece of theatre, interruptible
        /// by construction because the rig drops the timer the moment a
        /// shot, switch or reload starts. Locks nothing in the state.</summary>
        private static ViewmodelPose GunInspect(int weapon, float p)
        {
            ViewmodelPose pose = ViewmodelPose.Rest;
            float hold = Ramp(p, 0f, 0.16f) * (1f - Ramp(p, 0.86f, 1f));
            pose.Position = new Vector3(-0.045f, 0.010f, 0.055f) * hold;
            pose.LeftIkWeight = 1f - hold; // fully parked, no claw
            switch (weapon)
            {
                case Vandal:
                    // Turned over like a trophy, light sweeping the gold.
                    pose.Euler = new Vector3(
                        -8f * hold,
                        -38f * hold + 24f * Mathf.Sin(p * Mathf.PI * 2f) * hold,
                        150f * Mathf.Sin(Ramp(p, 0.25f, 0.80f) * Mathf.PI));
                    pose.Theme.Sweep = Ramp(p, 0.2f, 0.85f);
                    pose.Theme.EmissionBoost = 0.7f * hold;
                    break;
                case Phantom:
                    pose.Euler = new Vector3(-6f, -34f, 14f) * hold;
                    pose.Euler.y += 18f * Mathf.Sin(p * Mathf.PI * 2f) * hold;
                    pose.Theme.Wing =
                        Mathf.Sin(Ramp(p, 0.12f, 0.92f) * Mathf.PI);
                    pose.Theme.FinFlutter =
                        Mathf.Sin(p * Mathf.PI * 10f) * 5f * pose.Theme.Wing;
                    pose.Theme.HaloDegrees = 360f * p;
                    break;
                case Sheriff:
                    pose.Euler = new Vector3(-4f, -30f, 20f) * hold;
                    // The fast spin, halo and cylinder together.
                    float spin = Ramp(p, 0.25f, 0.75f);
                    pose.CylinderDegrees = 1440f * Smooth(spin);
                    pose.Theme.HaloDegrees = pose.CylinderDegrees;
                    pose.Hammer = hold;
                    break;
                case Ghost:
                    // A light toss and catch, stars at the top of it.
                    float toss = Ramp(p, 0.28f, 0.68f);
                    pose.Position.y += Mathf.Sin(toss * Mathf.PI) * 0.075f;
                    pose.Euler = new Vector3(360f * toss - 6f * hold,
                        -26f * hold, 10f * hold);
                    pose.RightIkWeight =
                        1f - Mathf.Sin(toss * Mathf.PI);
                    pose.Theme.Sparkle = Mathf.Sin(toss * Mathf.PI);
                    pose.Theme.GlowPulse = pose.Theme.Sparkle * 0.6f;
                    break;
                case Operator:
                    pose.Euler = new Vector3(-5f, -32f, 16f) * hold;
                    pose.Theme.CircuitLit = Ramp(p, 0.1f, 0.6f);
                    pose.Theme.CircuitFlow = Mathf.Repeat(p * 2.5f, 1f);
                    pose.Bolt = Mathf.Sin(Ramp(p, 0.55f, 0.85f) * Mathf.PI);
                    pose.Theme.BoltFlash = pose.Bolt;
                    break;
                default:
                    pose.Euler = new Vector3(-6f, -32f, 14f) * hold;
                    break;
            }
            return pose;
        }

        /// <summary>Round the ring finger, two or three turns as tuned,
        /// fingers open through the spin and closed on the catch. The
        /// hand stays near-stable while the blade turns in the screen
        /// plane - the same lesson the equip flip learned.</summary>
        private static ViewmodelPose KnifeInspect(float p,
            ViewmodelMotionTuning tuning)
        {
            ViewmodelPose pose = ViewmodelPose.Rest;
            pose.LeftIkWeight = 0f;
            int turns = Mathf.Clamp(tuning.KnifeInspectTurns, 2, 3);
            float lift = Ramp(p, 0f, 0.14f) * (1f - Ramp(p, 0.88f, 1f));
            float spin = Ramp(p, 0.16f, 0.84f);
            spin = spin * spin * (3f - 2f * spin);
            pose.Position = new Vector3(-0.055f, 0.050f, 0.075f) * lift;
            pose.SpinDegrees = -360f * turns * spin;
            pose.Euler = new Vector3(-6f, 24f, 6f) * lift; // broadside to the eye (r3 -38 was edge-on)
            pose.HandEuler = new Vector3(-6f * lift, -14f * lift, 6f * lift);
            pose.HasHandEuler = true;
            pose.FingerOpen = Mathf.Sin(Ramp(p, 0.12f, 0.90f) * Mathf.PI);
            pose.Theme.GlowPulse = 0.5f * lift;
            return pose;
        }

        private static ViewmodelPose KnifePose(KnifeAnimationLogic.Pose knife)
        {
            ViewmodelPose pose = ViewmodelPose.Rest;
            pose.Position = knife.Position;
            pose.Euler = knife.Euler;
            pose.HandEuler = knife.HandEuler;
            pose.HasHandEuler = true;
            pose.FingerOpen = knife.FingerOpen;
            pose.LeftIkWeight = 0f;
            return pose;
        }

        public static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        public static float Ramp(float p, float from, float to)
        {
            return Smooth((p - from) / Mathf.Max(to - from, 0.0001f));
        }
    }

    /// <summary>
    /// The procedural layer as state: mouse sway on a real spring (the
    /// gun lags the look and catches up with a little overshoot, instead
    /// of the old exponential chase), distance-driven bob per stance with
    /// the quiet walk near still, a recoil spring struck per shot and
    /// capped so a spray climbs to a held push rather than through the
    /// shoulder, jump lift and a landing dip scaled by the fall, idle
    /// breathing, and the run cant. ADS attenuates sway, bob and breath
    /// on the rig's own AimBlend. Springs integrate in clamped substeps,
    /// so a hitched frame cannot fling the gun, and a frame allocates
    /// nothing. Presentation only: the shot never reads any of this.
    /// </summary>
    public sealed class ViewmodelMotionState
    {
        private Vector2 _sway;
        private Vector2 _swayVelocity;
        private float _recoil;
        private float _recoilVelocity;
        private float _vertical;
        private float _verticalVelocity;
        private float _bobPhase;
        private float _bobAmount;
        private float _runBlend;
        private float _seconds;
        private float _airSeconds;
        private bool _wasGrounded = true;

        public float Seconds { get { return _seconds; } }
        public float RunBlend { get { return _runBlend; } }
        public float Recoil { get { return _recoil; } }

        public void Reset()
        {
            _sway = Vector2.zero;
            _swayVelocity = Vector2.zero;
            _recoil = 0f;
            _recoilVelocity = 0f;
            _vertical = 0f;
            _verticalVelocity = 0f;
            _bobAmount = 0f;
            _runBlend = 0f;
            _airSeconds = 0f;
            _wasGrounded = true;
        }

        /// <summary>One shot into the recoil spring. Velocity is capped,
        /// so automatic fire re-strikes a bounded push - the additive
        /// Fire clip says the same thing in the small.</summary>
        public void AddRecoil(float strength)
        {
            _recoilVelocity = Mathf.Min(14f,
                _recoilVelocity + 7f * Mathf.Max(0f, strength));
        }

        public ViewmodelPose Step(float dt, ViewmodelMotionInput input,
            ViewmodelMotionTuning tuning)
        {
            if (float.IsNaN(dt) || dt <= 0f)
                dt = 0f;
            dt = Mathf.Min(dt, 0.1f);
            _seconds += dt;
            float aim = Mathf.Clamp01(input.AimBlend);

            // Jump and landing, from the motor's grounded fact alone.
            if (input.Grounded && !_wasGrounded)
                _verticalVelocity -= tuning.LandDipMetres *
                    Mathf.Clamp(_airSeconds * 2.2f, 0.35f, 1.6f) * 9f;
            else if (!input.Grounded && _wasGrounded)
                _verticalVelocity += tuning.JumpLiftMetres * 9f;
            _airSeconds = input.Grounded ? 0f : _airSeconds + dt;
            _wasGrounded = input.Grounded;

            Vector2 swayTarget = new Vector2(
                Mathf.Clamp(-input.MouseDelta.x * tuning.SwayPerMouseCount,
                    -tuning.SwayMaxMetres, tuning.SwayMaxMetres),
                Mathf.Clamp(input.MouseDelta.y * tuning.SwayPerMouseCount,
                    -tuning.SwayMaxMetres * 0.8f, tuning.SwayMaxMetres * 0.8f));
            // Substepped springs: stable at any frame rate the game shows.
            int steps = dt > 0f ? Mathf.Clamp(Mathf.CeilToInt(dt / 0.008f), 1, 16) : 0;
            float h = steps > 0 ? dt / steps : 0f;
            for (int i = 0; i < steps; i++)
            {
                _swayVelocity += ((swayTarget - _sway) * tuning.SwayStiffness -
                    _swayVelocity * tuning.SwayDamping) * h;
                _sway += _swayVelocity * h;
                _recoilVelocity += (-_recoil * tuning.RecoilStiffness -
                    _recoilVelocity * tuning.RecoilDamping) * h;
                _recoil = Mathf.Clamp(_recoil + _recoilVelocity * h, -0.25f, 1.6f);
                _verticalVelocity += (-_vertical * tuning.LandStiffness -
                    _verticalVelocity * tuning.LandDamping) * h;
                _vertical += _verticalVelocity * h;
            }

            // Bob by ground covered, per stance. Speed decides run against
            // walk only when no stance key says otherwise.
            float runSpeed = Mathf.Max(0.1f, input.RunSpeed);
            float speedFraction = Mathf.Clamp01(input.HorizontalSpeed / runSpeed);
            bool moving = input.Grounded && input.HorizontalSpeed > 0.25f;
            float bobTarget = 0f;
            if (moving)
            {
                if (input.Crouching)
                    bobTarget = tuning.BobCrouchMetres;
                else if (input.QuietWalk)
                    bobTarget = tuning.BobWalkMetres * tuning.BobQuietFraction;
                else
                    bobTarget = Mathf.Lerp(tuning.BobWalkMetres,
                        tuning.BobRunMetres,
                        Mathf.Clamp01((speedFraction - 0.45f) / 0.45f));
                _bobPhase += input.HorizontalSpeed * dt *
                    tuning.BobStridesPerMetre * 2f * Mathf.PI;
            }
            _bobAmount = Mathf.Lerp(_bobAmount, bobTarget,
                1f - Mathf.Exp(-8f * dt));
            float runTarget = moving && !input.Crouching && !input.QuietWalk &&
                speedFraction > 0.72f ? 1f : 0f;
            _runBlend = Mathf.Lerp(_runBlend, runTarget * (1f - aim),
                1f - Mathf.Exp(-6f * dt));

            float swayScale = Mathf.Lerp(1f, tuning.AdsSwayFraction, aim);
            float bobScale = Mathf.Lerp(1f, tuning.AdsBobFraction, aim);
            float breathScale = Mathf.Lerp(1f, tuning.AdsBreathingFraction, aim);
            float breath = Mathf.Sin(_seconds * tuning.BreathingHz *
                2f * Mathf.PI) * tuning.BreathingMetres * breathScale;
            float bobY = Mathf.Sin(_bobPhase * 2f) * _bobAmount * bobScale;
            float bobX = Mathf.Sin(_bobPhase) * _bobAmount * 0.7f * bobScale;

            ViewmodelPose pose = ViewmodelPose.Rest;
            pose.Position = new Vector3(
                _sway.x * swayScale + bobX,
                _sway.y * swayScale + bobY + breath + _vertical -
                    0.018f * _runBlend,
                -_recoil * tuning.RecoilBackMetres + breath * 0.4f);
            pose.Euler = new Vector3(
                -_recoil * tuning.RecoilPitchDegrees +
                    (input.IsKnife ? tuning.KnifeRunTiltDegrees : 4f) * _runBlend,
                _sway.x * tuning.SwayRollDegrees * swayScale -
                    6f * _runBlend,
                -_sway.x * tuning.SwayRollDegrees * 0.45f * swayScale +
                    (input.IsKnife ? 12f : tuning.RunCantDegrees) * _runBlend);
            if (input.IsKnife)
                pose.LeftIkWeight = 0f;
            return pose;
        }
    }
}
