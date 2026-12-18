using System;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Setup-time checks on the generated weapons and the pure accuracy
    /// model. These are the relationships stage 2 is built on, so a failure
    /// throws and stops the build rather than shipping a trainer that
    /// quietly teaches the wrong thing. Success logs one line.
    /// </summary>
    internal static class Stage2Validation
    {
        public static void Validate(WeaponData[] weapons)
        {
            Check(weapons != null && weapons.Length == 6, "expected exactly six weapons");
            WeaponData vandal = Find(weapons, "Vandal");
            WeaponData phantom = Find(weapons, "Phantom");
            WeaponData sheriff = Find(weapons, "Sheriff");
            WeaponData ghost = Find(weapons, "Ghost");
            WeaponData op = Find(weapons, "Operator");
            WeaponData knife = Find(weapons, "Knife");

            // Cycling, magazines and categories.
            Check(vandal.Category == WeaponCategory.Primary &&
                  phantom.Category == WeaponCategory.Primary &&
                  op.Category == WeaponCategory.Primary, "three primaries");
            Check(ghost.Category == WeaponCategory.Sidearm &&
                  sheriff.Category == WeaponCategory.Sidearm, "two sidearms");
            Check(knife.IsMelee && knife.MagazineSize == 0, "knife has no magazine");
            Check(vandal.MagazineSize == 25 && phantom.MagazineSize == 30 &&
                  sheriff.MagazineSize == 6 && ghost.MagazineSize == 13 &&
                  op.MagazineSize == 5, "magazine sizes, Ghost 13");
            Check(Near(vandal.FireRate, 9.75f) && Near(phantom.FireRate, 11f) &&
                  Near(sheriff.FireRate, 4f) && Near(ghost.FireRate, 6.75f) &&
                  Near(op.FireRate, 0.6f) && Near(knife.FireRate, 2.5f), "fire rates");
            Check(Near(vandal.ReloadTime, 2.5f) && Near(phantom.ReloadTime, 2.25f) &&
                  Near(sheriff.ReloadTime, 2.25f) && Near(ghost.ReloadTime, 1.5f) &&
                  Near(op.ReloadTime, 3.7f) && knife.ReloadTime == 0f, "reload times");
            Check(Near(vandal.EquipTime, 1f) && Near(phantom.EquipTime, 1f) &&
                  Near(sheriff.EquipTime, 0.75f) && Near(ghost.EquipTime, 0.75f) &&
                  Near(op.EquipTime, 1.5f) && Near(knife.EquipTime, 1f), "equip times");
            Check(vandal.FireMode == WeaponFireMode.Automatic &&
                  phantom.FireMode == WeaponFireMode.Automatic &&
                  sheriff.FireMode == WeaponFireMode.SemiAutomatic &&
                  ghost.FireMode == WeaponFireMode.SemiAutomatic &&
                  op.FireMode == WeaponFireMode.BoltAction, "fire modes");
            Check(op.BoltTime > 0f && op.BoltTime < op.FireInterval,
                "Operator bolt finishes inside its fire interval");
            for (int i = 0; i < weapons.Length; i++)
            {
                Check(weapons[i].EquipTime > 0f, weapons[i].DisplayName + " equip time");
                Check(weapons[i].DamageRanges != null && weapons[i].DamageRanges.Length > 0,
                    weapons[i].DisplayName + " damage ranges");
                for (int r = 1; r < weapons[i].DamageRanges.Length; r++)
                    Check(weapons[i].DamageRanges[r].MaxDistance >
                          weapons[i].DamageRanges[r - 1].MaxDistance,
                        weapons[i].DisplayName + " damage steps ascend");
                Check(weapons[i].IsMelee || weapons[i].RecoilSteps.Length > 0,
                    weapons[i].DisplayName + " recoil pattern");
            }

            // Damage: the exact integer staircase in each asset (the
            // EditMode tests restate it case by case; setup refuses to
            // build on anything else). Boundaries belong to the nearer
            // step, past the last step the last step applies, and the
            // corrections hold: the Phantom is two steps since
            // 2026-12-16 and both headshots (156 / 140) clear 100 hp
            // unarmoured, Ghost head is 105 near and 88 far, Operator
            // legs 120.
            CheckTable(vandal, new[] { new DamageRange(999f, 160, 40, 34) });
            CheckTable(phantom, new[]
            {
                new DamageRange(20f, 156, 39, 33),
                new DamageRange(999f, 140, 35, 29)
            });
            CheckTable(op, new[] { new DamageRange(999f, 255, 150, 120) });
            CheckTable(ghost, new[]
            {
                new DamageRange(30f, 105, 30, 26),
                new DamageRange(999f, 88, 25, 21)
            });
            CheckTable(sheriff, new[]
            {
                new DamageRange(30f, 160, 55, 47),
                new DamageRange(999f, 145, 50, 43)
            });
            CheckTable(knife, new[] { new DamageRange(999f, 50, 50, 50) });
            Check(DamageCalculator.GetDamage(vandal, HitZone.Head, 5f) == 160 &&
                  DamageCalculator.GetDamage(vandal, HitZone.Head, 80f) == 160 &&
                  DamageCalculator.GetDamage(vandal, HitZone.Body, 80f) == 40 &&
                  DamageCalculator.GetDamage(vandal, HitZone.Legs, 80f) == 34,
                "Vandal has no falloff");
            Check(DamageCalculator.GetDamage(phantom, HitZone.Body, 20f) == 39 &&
                  DamageCalculator.GetDamage(phantom, HitZone.Body, 20.001f) == 35 &&
                  DamageCalculator.GetDamage(phantom, HitZone.Body, 15f) == 39 &&
                  DamageCalculator.GetDamage(phantom, HitZone.Body, 30f) == 35 &&
                  DamageCalculator.GetDamage(phantom, HitZone.Body, 80f) == 35,
                "Phantom 20 m boundary inclusive, no third step");
            Check(DamageCalculator.GetDamage(ghost, HitZone.Body, 30f) == 30 &&
                  DamageCalculator.GetDamage(ghost, HitZone.Body, 30.001f) == 25 &&
                  DamageCalculator.GetDamage(sheriff, HitZone.Body, 30f) == 55 &&
                  DamageCalculator.GetDamage(sheriff, HitZone.Body, 30.001f) == 50,
                "Ghost and Sheriff 30 m boundary inclusive");
            Check(DamageCalculator.GetDamage(phantom, HitZone.Head, 20f) == 156 &&
                  DamageCalculator.GetDamage(phantom, HitZone.Head, 40f) == 140 &&
                  DamageCalculator.GetDamage(ghost, HitZone.Head, 10f) == 105 &&
                  DamageCalculator.GetDamage(ghost, HitZone.Head, 40f) == 88,
                "corrected Phantom and Ghost headshots");
            Check(DamageCalculator.GetDamage(op, HitZone.Head, 80f) == 255 &&
                  DamageCalculator.GetDamage(op, HitZone.Body, 80f) == 150 &&
                  DamageCalculator.GetDamage(op, HitZone.Legs, 80f) == 120,
                "Operator 255 / 150 / 120, every zone one shot on 100 hp");
            Check(DamageCalculator.GetDamage(knife, HitZone.Body, 1f) == 50 &&
                  knife.HeavyDamage == 75, "knife 50 / 75");
            Check(knife.BackstabDamageMultiplier == 2f &&
                  knife.BackstabMinAngleDegrees == 120f &&
                  DamageCalculator.GetHitDamage(knife, HitZone.Body, 1f,
                      false, true) == 100 &&
                  DamageCalculator.GetHitDamage(knife, HitZone.Body, 1f,
                      true, true) == 150 &&
                  DamageCalculator.IsBackstab(knife, Vector3.forward,
                      Vector3.zero, new Vector3(0f, 0f, -1.2f)) &&
                  !DamageCalculator.IsBackstab(knife, Vector3.forward,
                      Vector3.zero, new Vector3(1.2f, 0f, 0f)) &&
                  !DamageCalculator.IsBackstab(vandal, Vector3.forward,
                      Vector3.zero, new Vector3(0f, 0f, -1.2f)),
                "knife backstab 100 / 150 at 120 degrees, guns never");
            // Armour: none by default, 25 / 50, 66 percent rounded half
            // up, thin armour spills to health and damage is conserved.
            int healthDamage;
            int armorDamage;
            DamageCalculator.SplitArmor(100, 100, out healthDamage, out armorDamage);
            Check(DamageCalculator.ArmorPoints(ArmorTier.None) == 0 &&
                  DamageCalculator.ArmorPoints(ArmorTier.Light) == 25 &&
                  DamageCalculator.ArmorPoints(ArmorTier.Heavy) == 50 &&
                  healthDamage == 34 && armorDamage == 66, "armour tiers and 66/34");
            DamageCalculator.SplitArmor(100, 25, out healthDamage, out armorDamage);
            Check(healthDamage == 75 && armorDamage == 25 &&
                  healthDamage + armorDamage == 100, "thin armour spills, conserved");
            // The Phantom headshot through armour, real split: 156 kills
            // through heavy (106 to health), 140 kills through light
            // (115) and leaves heavy standing on 10 hp (90, armour spent).
            DamageCalculator.SplitArmor(156, 50, out healthDamage, out armorDamage);
            Check(healthDamage == 106 && armorDamage == 50,
                "Phantom 156 through heavy armour");
            DamageCalculator.SplitArmor(140, 25, out healthDamage, out armorDamage);
            Check(healthDamage == 115 && armorDamage == 25,
                "Phantom 140 through light armour");
            DamageCalculator.SplitArmor(140, 50, out healthDamage, out armorDamage);
            Check(healthDamage == 90 && armorDamage == 50,
                "Phantom 140 through heavy leaves 10 hp");

            // Accuracy relationships, for every gun that aims down sights:
            // (base + movement + spray) * posture, movement interpolated
            // by speed, the standing first shot small but not zero.
            WeaponData[] guns = { vandal, phantom, ghost, sheriff };
            for (int i = 0; i < guns.Length; i++)
            {
                WeaponData w = guns[i];
                float standing = Spread(w, 0f, true, false, 0, 0f);
                float walking = Spread(w, w.WalkSpeed, true, false, 0, 0f);
                float moving = Spread(w, w.RunSpeed, true, false, 0, 0f);
                float airborne = Spread(w, w.RunSpeed, false, false, 0, 0f);
                float crouched = Spread(w, w.CrouchSpeed, true, true, 0, 0f);
                float sustained = Spread(w, 0f, true, false, 6, 0f);
                float aimed = Spread(w, w.RunSpeed, true, false, 0, 1f);
                Check(Near(standing, w.HipBaseSpread) && standing > 0f,
                    w.DisplayName + " standing first shot is its small base");
                Check(walking > standing && walking < moving,
                    w.DisplayName + " walking between standing and running");
                Check(airborne > moving, w.DisplayName + " airborne is worse than running");
                Check(crouched < moving, w.DisplayName + " crouching is tighter");
                Check(sustained > standing, w.DisplayName + " spray adds spread");
                Check(aimed < moving && aimed > 0f,
                    w.DisplayName + " ADS helps but does not make running exact");
                Check(w.AdsZoom > 1f && w.AdsSensitivityMultiplier < 1f &&
                      w.AdsMoveSpeedMultiplier < 1f, w.DisplayName + " ADS trade-offs");
                Check(w.WalkSpeed < w.RunSpeed && w.CrouchSpeed < w.WalkSpeed,
                    w.DisplayName + " carry speeds ordered");
            }
            // The specified rifle numbers, exact.
            Check(Near(vandal.HipBaseSpread, 0.25f) && Near(vandal.AdsBaseSpread, 0.157f) &&
                  Near(phantom.HipBaseSpread, 0.20f) && Near(phantom.AdsBaseSpread, 0.11f) &&
                  Near(vandal.maxSprayError, 1.0f) && Near(phantom.maxSprayError, 0.9f),
                "rifle bases and spray caps as specified");
            // One speed-ratio line: coefficient clamp01((r-0.25)/0.75)
            // over the fixed baseline run speed, the air independent.
            Check(Near(SpreadModel.MovementErrorCoefficient(0.25f), 0f) &&
                  Near(SpreadModel.MovementErrorCoefficient(0.61f), 0.48f) &&
                  Near(SpreadModel.MovementErrorCoefficient(1f), 1f) &&
                  Near(SpreadModel.TargetMovementError(vandal, vandal.WalkSpeed, true, false), 2.8f) &&
                  Near(SpreadModel.TargetMovementError(vandal, vandal.RunSpeed, true, false), 6f) &&
                  Near(SpreadModel.TargetMovementError(vandal, vandal.CrouchSpeed, true, true), 2f) &&
                  Near(SpreadModel.TargetMovementError(vandal, vandal.RunSpeed * 0.25f, true, false), 0f) &&
                  Near(SpreadModel.TargetMovementError(vandal, 0f, false, false), 7f) &&
                  Near(SpreadModel.TargetMovementError(vandal, vandal.RunSpeed, false, false), 7f),
                "speed-ratio movement error, marks 0.25 / 0.61 / 1, air flat");
            // No hidden recovery: the tick the speed reaches r 0.25 is
            // the tick the error is zero.
            MovementErrorState movement = new MovementErrorState();
            movement.Tick(vandal, vandal.RunSpeed, true, false, 1f / 128f);
            movement.Tick(vandal, vandal.RunSpeed * 0.25f, true, false, 1f / 128f);
            Check(movement.Current == 0f && Near(movement.SpeedRatio, 0.25f),
                "accuracy follows the speed, no decay timer");
            // The rifles' running vertical recoil: 1.8 at r 1, 1 at the
            // walk ratio and in the air, 1 on everything else; the
            // pattern opens deterministic and the cone draw is tuned.
            Check(Near(RecoilModel.RunningVerticalRecoilScale(vandal, 1f, true), 1.8f) &&
                  Near(RecoilModel.RunningVerticalRecoilScale(phantom, 1f, true), 1.8f) &&
                  Near(RecoilModel.RunningVerticalRecoilScale(vandal, 0.6f, true), 1f) &&
                  Near(RecoilModel.RunningVerticalRecoilScale(vandal, 1f, false), 1f) &&
                  Near(RecoilModel.RunningVerticalRecoilScale(op, 1f, true), 1f) &&
                  Near(RecoilModel.RunningVerticalRecoilScale(ghost, 1f, true), 1f) &&
                  vandal.DeterministicRecoilShots == 7 &&
                  phantom.DeterministicRecoilShots == 7 &&
                  Near(vandal.StationarySpreadRadialExponent, 1f),
                "running vertical recoil 1.8 rifles only, deterministic opening");
            Check(Near(SpreadModel.FireInterval(vandal, true),
                      vandal.FireInterval / 0.9f) &&
                  Near(SpreadModel.MoveSpeedMultiplier(vandal, 1f), 0.74f) &&
                  Near(SpreadModel.MoveSpeedMultiplier(phantom, 1f), 0.74f) &&
                  Near(SpreadModel.MoveSpeedMultiplier(op, 1f), 0.76f) &&
                  !WeaponData.CanAimDownSights(ghost) &&
                  !WeaponData.CanAimDownSights(sheriff),
                "ADS move 0.74 rifles, 0.76 Operator, sidearms never aim");

            // Operator: wild from the hip, scoped and stationary exact,
            // movement and jumping ruin it anyway.
            Check(Near(Spread(op, 0f, true, false, 0, 0f), 5f), "Operator hip spread 5");
            Check(Spread(op, 0f, true, false, 0, 1f) == 0f,
                "scoped Operator standing still is exactly zero");
            Check(Spread(op, op.RunSpeed, true, false, 0, 1f) > 1f,
                "moving scoped Operator is still inaccurate");
            Check(Spread(op, op.RunSpeed, true, false, 0, 0f) >
                  Spread(op, 0f, true, false, 0, 0f),
                "moving hip Operator is worse than standing");
            Check(Spread(op, 0f, false, false, 0, 1f) > 1f,
                "airborne scoped Operator is still inaccurate");
            Check(op.AdsZoom > vandal.AdsZoom && op.AdsSensitivityMultiplier < vandal.AdsSensitivityMultiplier,
                "scope magnifies more and slows the mouse more than rifle ADS");

            // Speeds: knife fastest, then pistols, rifles, Operator last.
            Check(knife.RunSpeed > ghost.RunSpeed && ghost.RunSpeed > vandal.RunSpeed &&
                  vandal.RunSpeed > op.RunSpeed, "run speed order");
            Check(Near(knife.RunSpeed, 6.75f) && Near(ghost.RunSpeed, 5.73f) &&
                  Near(sheriff.RunSpeed, 5.73f) && Near(vandal.RunSpeed, 5.4f) &&
                  Near(phantom.RunSpeed, 5.4f) && Near(op.RunSpeed, 5.13f), "run speeds");
            for (int i = 0; i < weapons.Length; i++)
                Check(Near(weapons[i].WalkSpeed, weapons[i].RunSpeed * 0.6f) &&
                      Near(weapons[i].CrouchSpeed, weapons[i].RunSpeed * 0.5f),
                    weapons[i].DisplayName + " walk 0.60 and crouch 0.50 overrides");
            Check(op.EquipTime > vandal.EquipTime, "Operator is the slowest draw");

            // Recoil: the stage-3 model, restored on the player's
            // 2026-12-15 correction. A fixed pattern kicks the view and
            // the sustained cone grows on top from the second shot; both
            // halves are asserted at their stage-3 magnitudes here, so a
            // future "improvement" cannot quietly shrink either one.
            // Tools/recoil_simulation.py prints the same numbers and
            // checks every stage-3 pattern point verbatim.
            Check(vandal.CumulativeRecoilAfterShot(10).y > vandal.CumulativeRecoilAfterShot(0).y &&
                  Mathf.Abs(vandal.CumulativeRecoilAfterShot(8).x) > 0.5f, "Vandal pattern climbs and drifts");
            Check(phantom.CumulativeRecoilAfterShot(10).y < vandal.CumulativeRecoilAfterShot(10).y,
                "Phantom climbs less than the Vandal");
            Check(Near(vandal.RecoilKickRate, 20f) && vandal.recoilRecoverySpeed > 0f &&
                  Near(vandal.recoverToOrigin, 1f),
                "stage-3 chase rate, linear recovery to the origin");
            // Pattern ends: the stage-3 last point, then the magazine
            // rounds stage 3 had no point for, a little further along the
            // same tail and no more.
            Check(vandal.RecoilSteps.Length == 25 && Near(vandal.CumulativeRecoilAfterShot(0).y, 0.75f) &&
                  Near(vandal.CumulativeRecoilAfterShot(19).x, 0.48f) && Near(vandal.CumulativeRecoilAfterShot(19).y, 7.56f) &&
                  Near(vandal.CumulativeRecoilAfterShot(24).y, 7.77f), "Vandal stage-3 pattern plus its tail");
            Check(phantom.RecoilSteps.Length == 30 && Near(phantom.CumulativeRecoilAfterShot(21).y, 6.49f) &&
                  Near(phantom.CumulativeRecoilAfterShot(29).y, 6.72f), "Phantom stage-3 pattern plus its tail");
            Check(ghost.MagazineSize == 13 && ghost.RecoilSteps.Length == 15 && Near(ghost.CumulativeRecoilAfterShot(9).y, 3.30f) &&
                  Near(ghost.CumulativeRecoilAfterShot(14).y, 3.60f), "Ghost 13 rounds, stage-3 15-point pattern kept");
            Check(sheriff.RecoilSteps.Length == 6 && Near(sheriff.CumulativeRecoilAfterShot(5).y, 6.60f) &&
                  op.RecoilSteps.Length == 1 && Near(op.CumulativeRecoilAfterShot(0).x, 0.15f) &&
                  Near(op.CumulativeRecoilAfterShot(0).y, 2.60f), "Sheriff and Operator stage-3 patterns");
            Check(Near(vandal.recoveryTime, 0.35f) && Near(phantom.recoveryTime, 0.35f) &&
                  Near(ghost.recoveryTime, 0.30f) && Near(sheriff.recoveryTime, 0.35f) &&
                  Near(op.recoveryTime, 0.50f), "stage-3 reset delays");
            WeaponData[] patterned = { vandal, phantom, ghost, sheriff, op };
            for (int i = 0; i < patterned.Length; i++)
                for (int n = 0; n < patterned[i].RecoilSteps.Length; n++)
                    Check(patterned[i].RecoilSteps[n].pitchKick >= 0f,
                        patterned[i].DisplayName + " climb never reverses");

            // The cone on top, standing and hip-fired: the base on shot
            // one, the old per-shot amounts as the spray array, the
            // specified caps (Vandal spray 1.0 where the old cone ran to
            // 1.10; the base beside it is the new model's).
            Check(Near(Spread(vandal, 0f, true, false, 1, 0f), 0.37f) &&
                  Near(Spread(vandal, 0f, true, false, 4, 0f), 0.73f) &&
                  Near(Spread(vandal, 0f, true, false, 9, 0f), 1.25f) &&
                  Near(Spread(vandal, 0f, true, false, 24, 0f), 1.25f),
                "Vandal spray cone, capped");
            Check(Near(Spread(phantom, 0f, true, false, 9, 0f), 1.01f) &&
                  Near(Spread(phantom, 0f, true, false, 29, 0f), 1.10f) &&
                  Near(Spread(ghost, 0f, true, false, 9, 0f), 0.90f) &&
                  Near(Spread(sheriff, 0f, true, false, 4, 0f), 1.10f),
                "Phantom, Ghost and Sheriff spray cones");

            // Simulated through the real RecoilModel at 128 Hz, offset
            // before each shot: where the crosshair actually is.
            RecoilModel model;
            Vector2[] vandalSpray = Spray(vandal, 25, 1f, out model);
            Vector2[] phantomSpray = Spray(phantom, 30, 1f, out model);
            Check(vandalSpray[0] == Vector2.zero && phantomSpray[0] == Vector2.zero,
                "first shot has exactly no recoil offset");
            Check(vandalSpray[4].y > 2.8f && vandalSpray[4].y < 3.3f &&
                  vandalSpray[9].x > 1.2f && vandalSpray[14].x < -1f &&
                  vandalSpray[24].y > 7.5f,
                "Vandal climbs hard, drifts right then left, stage-3 size");
            Check(phantomSpray[24].y < vandalSpray[24].y - 0.8f,
                "Phantom spray stays clearly lower");

            // Recovery, stage 3's shape: nothing returns during the reset
            // delay, the count (and the cone with it) resets at the delay,
            // then the offset travels back linearly - whoever compensated or
            // not, because the mouse never touches stored recoil.
            Spray(vandal, 3, 1f, out model);
            Ticks(model, 44); // 0.344 s: still inside the 0.35 s delay
            Check(model.ShotsInBurst == 3 && model.Offset.y > 2.2f,
                "no recovery and no reset inside the delay");
            Ticks(model, 1);
            Check(model.ShotsInBurst == 0, "burst count resets at the delay");
            Check(TickUntil(model, 0.05f) < 0.55f, "three-shot burst travels back at the asset speed");
            Ticks(model, 256);
            Check(model.Offset == Vector2.zero, "full recovery is exactly zero");
            Spray(op, 1, 1f, out model);
            Check(TickUntil(model, 0.05f) < op.BoltTime,
                "Operator view is back before the bolt finishes");

            // ADS as steps: held in one state it is the stage-3 absolute
            // point; aiming mid-spray scales that shot only, where stage 3
            // jumped to the whole pattern times 0.85, below the view.
            Spray(vandal, 10, vandal.AdsRecoilMultiplier, out model);
            Ticks(model, 38); // chase lands, reset delay not yet reached
            Check(Mathf.Abs(model.Offset.y - vandal.CumulativeRecoilAfterShot(9).y * 0.85f) < 0.05f,
                "all-ADS spray is the stage-3 scaled pattern");
            Spray(vandal, 10, 1f, out model);
            model.OnShot(vandal, vandal.AdsRecoilMultiplier);
            Ticks(model, 38);
            Check(model.Offset.y > vandal.CumulativeRecoilAfterShot(9).y &&
                  model.Offset.y > vandal.CumulativeRecoilAfterShot(10).y * 0.85f + 0.5f,
                "aiming mid-spray never snaps the offset down");

            // Refire while recovering: the leftover is a floor. The view
            // is never yanked to pattern point one, and the second
            // magazine ends at the pattern, not stacked on the leftover.
            Spray(vandal, 25, 1f, out model);
            Ticks(model, 58); // reset delay plus a tenth of a second
            Check(model.ShotsInBurst == 0 && model.Offset.y > 2f,
                "count reset while the view is still recovering");
            Vector2[] refired = Spray(vandal, 25, 1f, model);
            for (int i = 0; i < refired.Length; i++)
                Check(refired[i].y >= refired[0].y - 0.001f,
                    "refired burst never drops below the leftover");
            Ticks(model, 38);
            Check(model.Offset.y > 7.6f && model.Offset.y < 7.85f,
                "refired magazine ends at the pattern, not on top of it");

            Debug.Log("[Stage2] Validation passed: six weapons, damage falloff, " +
                      "accuracy relationships, scoped Operator exact, speeds, " +
                      "stage-3 recoil pattern/cone/recovery.");
        }

        /// <summary>Offset before each shot, full rate, 128 Hz, in
        /// WeaponController's order: tick recoil, then fire if due. The
        /// same loop Tools/recoil_simulation.py runs.</summary>
        private static Vector2[] Spray(WeaponData w, int shots, float scale,
            out RecoilModel model)
        {
            model = new RecoilModel();
            return Spray(w, shots, scale, model);
        }

        private static Vector2[] Spray(WeaponData w, int shots, float scale,
            RecoilModel model)
        {
            Vector2[] offsets = new Vector2[shots];
            float dt = 1f / 128f;
            float next = 0f;
            int tick = 0;
            int fired = 0;
            while (fired < shots)
            {
                model.Tick(dt);
                float time = tick * dt;
                tick++;
                if (time + 0.000001f >= next)
                {
                    offsets[fired] = model.Offset;
                    model.OnShot(w, scale);
                    fired++;
                    next += w.FireInterval;
                }
            }
            return offsets;
        }

        private static void Ticks(RecoilModel model, int count)
        {
            for (int i = 0; i < count; i++)
                model.Tick(1f / 128f);
        }

        private static float TickUntil(RecoilModel model, float degrees)
        {
            float dt = 1f / 128f;
            float time = 0f;
            while (time < 3f)
            {
                model.Tick(dt);
                time += dt;
                if (model.Offset.magnitude < degrees)
                    break;
            }
            return time;
        }

        private static float Spread(WeaponData w, float speed, bool grounded, bool crouching,
            int shots, float aimAmount)
        {
            return WeaponAccuracy.ComputeSpreadDegrees(w, speed, grounded, crouching,
                shots, aimAmount);
        }

        private static void CheckTable(WeaponData weapon, DamageRange[] expected)
        {
            Check(weapon.DamageRanges.Length == expected.Length,
                weapon.DisplayName + " damage step count");
            for (int i = 0; i < expected.Length; i++)
                Check(Near(weapon.DamageRanges[i].MaxDistance, expected[i].MaxDistance) &&
                      weapon.DamageRanges[i].Head == expected[i].Head &&
                      weapon.DamageRanges[i].Body == expected[i].Body &&
                      weapon.DamageRanges[i].Legs == expected[i].Legs,
                    weapon.DisplayName + " damage step " + i);
        }

        private static WeaponData Find(WeaponData[] weapons, string displayName)
        {
            for (int i = 0; i < weapons.Length; i++)
            {
                if (weapons[i] != null && weapons[i].DisplayName == displayName)
                    return weapons[i];
            }
            throw new InvalidOperationException("[Stage2] Validation failed: no weapon named " +
                displayName);
        }

        private static bool Near(float value, float expected)
        {
            return Mathf.Abs(value - expected) < 0.001f;
        }

        private static void Check(bool condition, string what)
        {
            if (!condition)
                throw new InvalidOperationException("[Stage2] Validation failed: " + what);
        }
    }
}
