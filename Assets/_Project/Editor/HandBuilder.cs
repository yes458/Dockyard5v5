using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// The hands on the viewmodels, rebuilt 2026-12-15 after the first
    /// pass read in real Unity screenshots as swollen black glove balls,
    /// bead-string fingers and fat sleeve tubes. The causes were in the
    /// numbers, not the idea: 89-90 mm palms 35 mm thick with ellipsoid
    /// mounds and a knuckle bridge stacked on them, 20-22 mm fingers
    /// swelled another 14% at every joint, glove sleeves ending in the
    /// sweep's rounded cap, 78-104 mm forearms, and a glove so dark the
    /// whole hand merged into the grip.
    ///
    /// This pass is a slender bare hand wearing a half-finger glove,
    /// not a glove with fingertips. The palm is one skin loft, 80 mm
    /// across, 98 mm long and 16.5-24 mm thick, with no mounds at all;
    /// the glove is a charcoal dorsal panel about 1 mm proud of the
    /// skin, a wrist cuff and finger sleeves 1.2 mm over the skin cut
    /// flat on the proximal phalanx, so skin borders the glove on every
    /// side and the partition reads at hip distance. A finger is still
    /// one continuous elliptical sweep through its three phalanges, but
    /// 13.8-16.8 mm through at the base, tapering by arc length to 70%
    /// at the pad, with a 3.5% waist at each joint and the radius
    /// clamped monotone - a joint can crease, it can never bead.
    /// Thumbs are thumb-length (the old support thumb ran about 150 mm
    /// and read as a meat stick), wrists are 42 mm and sleeves 50 mm at
    /// the cuff thickening to 72 mm only where they leave the frame.
    ///
    /// All geometry is baked in weapon-root space (+Z toward the muzzle,
    /// +Y up, +X the gun's right, metres), so hip, ADS, kick and equip
    /// carry the hands with the gun. Poses are built for the camera that
    /// exists: behind, above and at hip to the left of a gun, so grip
    /// fingers finish as skin on the left, the support hand cups the
    /// handguard with separated fingers up its left side, and the knife
    /// fist - whose idle cant turns local +X toward the eye - wraps its
    /// fingers over the top and down that near side instead of hiding
    /// them behind a palm. Contact is sized per weapon (grip half-width
    /// and front strap are passed in, handguard stations are the real
    /// ones) with about 2 mm of soft bite: no air gap, no finger
    /// swallowed by the part it holds. Nothing rises near a sight line:
    /// handguard fingertips stop at or below the handguard's top, at
    /// least 60 mm under every rifle's sight line and left of centre.
    ///
    /// Five parts for a gun; the knife adds movable finger and thumb
    /// groups (2026-12-15 20:57 round), its cuff and sleeve pivoting
    /// as the forearm. Centre lines are Catmull-Rom subdivided and
    /// sweeps run at 24+ segments throughout, and the knife fingers
    /// carry nail plates where the dorsal direction is known; gun
    /// fingertips stay creased tapers under glove and grip, where a
    /// guessed nail would be a small ball.
    /// </summary>
    internal static class HandBuilder
    {
        internal static readonly string[] RiflePartNames =
        {
            "RightHandGloveBody", "RightHandGlove", "LeftHandGloveBody",
            "LeftHandGlove", "Sleeves"
        };

        // Same five parts, built by AddPistolHands in the same order.
        internal static readonly string[] PistolPartNames = RiflePartNames;

        internal static readonly string[] KnifePartNames =
        {
            "RightHandGloveBody", "KnifeFingers", "KnifeThumb",
            "RightHandGlove", "Sleeves", "KnifeUpperArm"
        };

        /// <summary>
        /// Rifle hands. gripTop is the centre of the top of the pistol
        /// grip, gripTiltDeg its backward lean from vertical, trigger a
        /// point on the trigger blade, gripHalfWidth the grip's real
        /// half-width including side panels and gripFront its front
        /// strap in the grip frame (see GripFrame). foreCenter is where
        /// the support hand takes the handguard - its Z is the one that
        /// matters - with the handguard's half width and its real top
        /// and bottom heights at that station.
        /// </summary>
        internal static void AddRifleHands(Transform t, string weapon,
            WeaponModelKit.Palette p, Vector3 gripTop, float gripTiltDeg,
            Vector3 trigger, float gripHalfWidth, float gripFront,
            Vector3 foreCenter, float foreHalfWidth,
            float foreTopY, float foreBottomY)
        {
            WeaponMeshBuilder rightSkin = B();
            WeaponMeshBuilder rightGlove = B();
            WeaponMeshBuilder leftSkin = B();
            WeaponMeshBuilder leftGlove = B();
            WeaponMeshBuilder sleeves = B();

            RightGripHand(rightSkin, rightGlove, sleeves,
                new GripFrame(gripTop, gripTiltDeg), trigger,
                gripHalfWidth, gripFront, false);
            HandguardHand(leftSkin, leftGlove, sleeves, foreCenter,
                foreHalfWidth, foreTopY, foreBottomY);

            Part(t, weapon, "RightHandGloveBody", p.GloveBody, rightSkin);
            Part(t, weapon, "RightHandGlove", p.GloveBlack, rightGlove);
            Part(t, weapon, "LeftHandGloveBody", p.GloveBody, leftSkin);
            Part(t, weapon, "LeftHandGlove", p.GloveBlack, leftGlove);
            Part(t, weapon, "Sleeves", p.SleeveDark, sleeves);
        }

        /// <summary>
        /// Two hands on a pistol grip: the right hand as on a rifle, the
        /// left palm laid over its fingers on the left, support fingers
        /// wrapped over the front strap outside the right hand's, left
        /// thumb run forward along the frame. Anchors as AddRifleHands.
        /// </summary>
        internal static void AddPistolHands(Transform t, string weapon,
            WeaponModelKit.Palette p, Vector3 gripTop, float gripTiltDeg,
            Vector3 trigger, float gripHalfWidth, float gripFront)
        {
            WeaponMeshBuilder rightSkin = B();
            WeaponMeshBuilder rightGlove = B();
            WeaponMeshBuilder leftSkin = B();
            WeaponMeshBuilder leftGlove = B();
            WeaponMeshBuilder sleeves = B();

            GripFrame grip = new GripFrame(gripTop, gripTiltDeg);
            RightGripHand(rightSkin, rightGlove, sleeves, grip, trigger,
                gripHalfWidth, gripFront, true);
            SupportGripHand(leftSkin, leftGlove, sleeves, grip,
                gripHalfWidth, gripFront);

            Part(t, weapon, "RightHandGloveBody", p.GloveBody, rightSkin);
            Part(t, weapon, "RightHandGlove", p.GloveBlack, rightGlove);
            Part(t, weapon, "LeftHandGloveBody", p.GloveBody, leftSkin);
            Part(t, weapon, "LeftHandGlove", p.GloveBlack, leftGlove);
            Part(t, weapon, "Sleeves", p.SleeveDark, sleeves);
        }

        /// <summary>
        /// Claw-knife hand, rebuilt 2026-12-15 (20:57 round) after
        /// the user called the v13 hand crude and its own screenshots
        /// agreed: a fist core with four relief lobes and a fifth
        /// finger through the ring, a flat back, and a thick near-
        /// black sleeve tube. CC0 rigged arms were evaluated first
        /// and rejected on evidence (see the project notes): the one
        /// full-rig CC0 set is a crude unanimated FBX whose skinning
        /// could not be verified in the cloud, and the rest are PSX
        /// low-poly, worse than this. So the hand is rebuilt
        /// procedurally at real anatomy and density instead.
        ///
        /// Four fingers, not five: the index through the ring (part
        /// of the palm group, so the equip flip visibly turns on it)
        /// and middle, ring and little finger as separate three-
        /// phalanx tubes actually wrapped round the handle - centres
        /// on the handle's real surfaces (near x 0.0135, top y 0.011,
        /// underside -0.021) less a millimetre of squeeze, joint
        /// waists, pads tucked under, nail plates on the distal
        /// phalanges, and gaps between them where the gold grip bands
        /// show. A slimmer palm core behind them, the back of the
        /// hand with a knuckle row and metacarpal ridges, a thenar
        /// rise, and a thumb laid across the fingers. Centre lines
        /// are Catmull-Rom subdivided and sweeps run 24-28 segments,
        /// so a curl is a curve, not a polygon with shading.
        ///
        /// Three movable groups, each baked relative to its pivot
        /// (KnifeAnimationLogic's): KnifeFingers at the knuckle line,
        /// KnifeThumb at the thumb base, and the glove cuff plus
        /// sleeve as the forearm at the wrist. That is what lets the
        /// fingers open round the ring and close on the catch, and
        /// the arm extend across a slash instead of ending in a
        /// capped sleeve on screen. The sleeve is light grey-blue
        /// cloth with wrinkle modulation and a cuff step, not a black
        /// pipe; the glove is the wrist cuff and strap only, because
        /// a dorsal panel over this fist read as a wedge. Idle
        /// direction is the accepted v13 hold - fist back to camera,
        /// ring lower left, claw upper right, forearm in from the
        /// right - with the anatomy to carry it.
        /// </summary>
        internal static void AddKnifeHand(Transform t, string weapon,
            WeaponModelKit.Palette p)
        {
            WeaponMeshBuilder skin = B();
            WeaponMeshBuilder fingers = B();
            WeaponMeshBuilder thumb = B();
            WeaponMeshBuilder glove = B();
            WeaponMeshBuilder sleeves = B();
            Vector3 wrist = KnifeAnimationLogic.WristPivot;

            // Palm core behind the fingers: slimmer than v13's fist
            // ball (near surface about x 0.022 against 0.035), domed
            // at both ends, so the fingers read as fingers over a
            // palm and the ring and guard stay clear.
            SmoothSweep(skin, new[]
            {
                V(0.008f, -0.008f, 0.012f), V(0.008f, -0.007f, 0.024f),
                V(0.008f, -0.006f, 0.045f), V(0.008f, -0.007f, 0.068f),
                V(0.008f, -0.008f, 0.084f), V(0.008f, -0.009f, 0.092f)
            }, new[] { 0.008f, 0.0115f, 0.0128f, 0.0124f, 0.0108f, 0.0078f },
                1.55f, 28);

            // Back of the hand, wrist to knuckles.
            Vector3 forward = V(-0.020f, 0.045f, -0.026f).normalized;
            Vector3 euler = Quaternion.LookRotation(forward, Vector3.right)
                .eulerAngles;
            skin.Loft(new[]
            {
                new Vector4(0.004f, 0f, 0.042f, 0.020f),
                new Vector4(0.014f, 0.001f, 0.055f, 0.023f),
                new Vector4(0.034f, 0.001f, 0.063f, 0.024f),
                new Vector4(0.052f, 0f, 0.066f, 0.022f),
                new Vector4(0.064f, -0.001f, 0.064f, 0.019f),
                new Vector4(0.072f, -0.002f, 0.056f, 0.016f)
            }, 0.90f, wrist, euler);

            // 2026-12-15 22:35 detail pass, kept low on purpose: the
            // v14 knuckle ellipsoids and metacarpal tubes were
            // sausages on the back, and v26's bare loft was a flat
            // brown slab. What sits between those failures is relief
            // inside the silhouette - knuckle crowns under 2 mm
            // proud past the glove strap, and the skin texture doing
            // the creases - never a ridge standing on the hand.
            Vector3 backDir = (Vector3.right -
                forward * Vector3.Dot(Vector3.right, forward)).normalized;
            Vector3 sideDir = Vector3.Cross(backDir, forward).normalized;
            for (int i = 0; i < 4; i++)
            {
                float across = (i - 1.5f) * 0.0155f;
                float along = 0.066f - Mathf.Abs(i - 1.2f) * 0.0025f;
                skin.Ellipsoid(wrist + forward * along + backDir * 0.006f +
                        sideDir * across,
                    V(0.0062f, 0.0032f, 0.0075f), euler, 20, 12);
            }

            // Middle, ring and little finger round the handle.
            KnifeFinger(fingers, 0.040f, 0.0066f, 1f);
            KnifeFinger(fingers, 0.061f, 0.0064f, 0.96f);
            KnifeFinger(fingers, 0.080f, 0.0058f, 0.82f);

            // Index finger through the ring, low in the 28 mm bore
            // and on its X axis, proximal phalanx running back to its
            // knuckle so it is a finger, not a pin: joint waist before
            // the ring, resting in the bore, tip curled up beyond it
            // with a nail plate.
            SmoothSweep(skin, new[]
            {
                V(0.020f, 0.012f, 0.024f), V(0.020f, 0.002f, 0.016f),
                V(0.016f, -0.005f, 0.007f), V(0.005f, -0.009f, 0.001f),
                V(-0.006f, -0.008f, 0.002f), V(-0.013f, -0.003f, 0.008f),
                V(-0.014f, 0.003f, 0.014f)
            }, new[]
            {
                0.0056f, 0.0050f, 0.0044f, 0.0046f,
                0.0039f, 0.0037f, 0.0030f
            }, 0.88f, 24);

            // Thumb across the fingers' near side, pad over the
            // middle finger, nail on top of the distal phalanx.
            Vector3 thumbPivot = KnifeAnimationLogic.ThumbPivot;
            SmoothSweep(thumb, Rel(new[]
            {
                V(0.022f, -0.030f, 0.066f), V(0.028f, -0.032f, 0.066f),
                V(0.030f, -0.026f, 0.058f), V(0.030f, -0.017f, 0.047f),
                V(0.028f, -0.010f, 0.038f)
            }, thumbPivot), new[] { 0.0076f, 0.0074f, 0.0068f, 0.0063f, 0.0055f },
                0.86f, 24, false, true);
            // Flat nail lens, under a millimetre proud: the v26
            // lens stood far enough off the thumb to read as a small
            // sausage lying on the back of the hand.

            // No skin tube past wrist (tan oval v16-v23); strap+cuff cover.

            // Tactical glove back: a fabric panel about 1.5 mm proud
            // of the skin loft and a wrist strap, in the hand group.
            // A bare smooth palm at this size read as moulded plastic
            // however it was shaded; woven dark fabric with skin
            // fingers round it is what a first-person hand wears.
            // No thick dorsal plate (v18-v20's slab). Instead two
            // thin fabric panels about 1.2 mm proud of the skin loft,
            // two thirds of its width, split by a 3 mm skin gap, with
            // a knuckle strap and pale stitch dashes along both
            // seams - a half-finger glove the skin borders on every
            // side, which is what stops the back reading as one bare
            // moulded surface. Panel tops follow the loft's own back
            // surface (half thickness 10-12 mm), edges dive into it.
            glove.Loft(new[]
            {
                new Vector4(0.012f, 0.0100f, 0.038f, 0.0045f),
                new Vector4(0.024f, 0.0112f, 0.044f, 0.0045f),
                new Vector4(0.036f, 0.0112f, 0.046f, 0.0042f)
            }, 0.75f, wrist, euler);
            glove.Loft(new[]
            {
                new Vector4(0.040f, 0.0106f, 0.046f, 0.0042f),
                new Vector4(0.052f, 0.0098f, 0.045f, 0.0040f),
                new Vector4(0.060f, 0.0086f, 0.041f, 0.0038f)
            }, 0.75f, wrist, euler);
            for (int i = 0; i < 9; i++)
            {
                float along = 0.016f + i * 0.0052f;
                float top = Mathf.Lerp(0.0126f, 0.0102f, i / 8f);
                for (int j = -1; j <= 1; j += 2)
                    skin.Box(wrist + forward * along + backDir * top +
                            sideDir * (j * 0.0195f),
                        V(0.0014f, 0.0011f, 0.0032f), euler);
            }
            glove.Loft(new[]
            {
                new Vector4(-0.020f, 0f, 0.056f, 0.029f),
                new Vector4(-0.004f, 0f, 0.058f, 0.030f),
                new Vector4(0.024f, 0f, 0.054f, 0.026f)
            }, 0.82f, wrist, euler);

            // The IK arm segments, each baked along +Z in camera
            // metres at its exact bone length (KnifeAnimationLogic
            // places them; nothing scales them to reach). Forearm:
            // sleeve cuff step at the wrist, cloth thickening to a
            // real forearm and easing at the elbow, starting 30 mm
            // past the wrist so the joint is always covered. Upper
            // arm: elbow to shoulder, thicker throughout. Radii are
            // a sleeved arm's, not the 32 mm tube that read as a
            // snake in v14.
            WeaponMeshBuilder upperArm = B();
            // Folded cuff rim at the wrist, a slack dip, then cloth
            // breathing 1.5-2.5 mm at wrinkle stations to the elbow
            // creases - v26's four-station run was a plain pipe.
            // Bone length and end stations are unchanged.
            SmoothSweep(sleeves, new[]
            {
                V(0f, 0f, -0.018f), V(0f, 0f, -0.002f), V(0f, 0f, 0.012f),
                V(0f, 0f, 0.026f), V(0f, 0f, 0.042f), V(0f, 0f, 0.068f),
                V(0f, 0f, 0.098f), V(0f, 0f, 0.132f), V(0f, 0f, 0.168f),
                V(0f, 0f, 0.205f), V(0f, 0f, 0.240f), V(0f, 0f, 0.266f),
                V(0f, 0f, KnifeAnimationLogic.ForearmLength)
            }, new[]
            {
                0.027f, 0.032f, 0.0365f, 0.034f, 0.0325f, 0.036f,
                0.0385f, 0.037f, 0.0415f, 0.043f, 0.0405f, 0.038f,
                0.036f
            }, 0.88f, 24, true, false);
            SmoothSweep(upperArm, new[]
            {
                V(0f, 0f, -0.025f), V(0f, 0f, 0.02f), V(0f, 0f, 0.07f),
                V(0f, 0f, 0.12f), V(0f, 0f, 0.17f), V(0f, 0f, 0.23f),
                V(0f, 0f, KnifeAnimationLogic.UpperArmLength)
            }, new[]
            {
                0.038f, 0.042f, 0.0455f, 0.044f, 0.049f, 0.053f, 0.057f
            }, 0.88f, 24, false, false);

            Part(t, weapon, "RightHandGloveBody", p.GloveBody, skin);
            GameObject fingerPart =
                Part(t, weapon, "KnifeFingers", p.GloveBody, fingers);
            fingerPart.transform.localPosition =
                KnifeAnimationLogic.FingerPivot;
            GameObject thumbPart =
                Part(t, weapon, "KnifeThumb", p.GloveBody, thumb);
            thumbPart.transform.localPosition = thumbPivot;
            Part(t, weapon, "RightHandGlove", p.GloveBlack, glove);
            GameObject sleevePart =
                Part(t, weapon, "Sleeves", p.SleeveDark, sleeves);
            GameObject upperPart =
                Part(t, weapon, "KnifeUpperArm", p.SleeveDark, upperArm);
            // Park the IK arm for idle right away, so the built scene
            // is correct before the first runtime frame or capture.
            KnifeAnimationLogic.ApplyHandGroups(fingerPart.transform,
                thumbPart.transform,
                new[] { sleevePart.transform, upperPart.transform },
                KnifeAnimationLogic.Idle);
        }

        /// <summary>One gripping finger, baked relative to the
        /// knuckle pivot: knuckle, proximal phalanx over the handle's
        /// top, middle phalanx down its near face, distal tucked
        /// under with the pad against the underside and a nail plate
        /// on its outer side. Joint stations take a waist, the radius
        /// tapers to the pad, and reach shortens the little finger
        /// instead of scaling the whole tube.</summary>
        private static void KnifeFinger(WeaponMeshBuilder fingers,
            float z, float radius, float reach)
        {
            float under = -0.024f + (1f - reach) * 0.005f;
            float tipX = Mathf.Lerp(0.014f, -0.002f, reach);
            SmoothSweep(fingers, Rel(new[]
            {
                V(0.010f, 0.017f, z), V(0.018f, 0.016f, z),
                V(0.0205f, 0.008f, z), V(0.020f, -0.003f, z),
                V(0.018f, -0.013f, z), V(0.013f, under + 0.003f, z),
                V(tipX, under, z)
            }, KnifeAnimationLogic.FingerPivot), new[]
            {
                radius * 0.94f, radius, radius * 0.88f, radius * 0.84f,
                radius * 0.78f, radius * 0.74f, radius * 0.64f
            }, 0.86f, 24);
            // Full glove (2026-12-16): no nail plate; formerly a lens on the
            // distal phalanx's outer (under) side, same skin material
            // - it reads by its edge and highlight, and it is what the
            // equip flip shows when the fingers open.
        }

        // ---- The grip hands ---------------------------------------------------

        /// <summary>
        /// A pistol grip's own frame, so a hand is written once and lands
        /// on a rifle, a pistol or a revolver whatever the lean: x across
        /// the gun, s down the grip from its top, p out of its front
        /// strap. The kit's grips are lofts whose centreline also curves
        /// toward the backstrap as it descends - about a tenth of the
        /// drop - so At folds that curve in, and p is then measured from
        /// the grip's own centreline at each height: the front straps
        /// passed in (26-32 mm) are the lofts' real half-depths.
        /// </summary>
        private sealed class GripFrame
        {
            public readonly Vector3 Top;
            public readonly Vector3 Down;
            public readonly Vector3 Front;

            public GripFrame(Vector3 top, float tiltDeg)
            {
                Top = top;
                float tilt = tiltDeg * Mathf.Deg2Rad;
                Down = new Vector3(0f, -Mathf.Cos(tilt), -Mathf.Sin(tilt));
                Front = new Vector3(0f, -Mathf.Sin(tilt), Mathf.Cos(tilt));
            }

            public Vector3 At(float x, float s, float p)
            {
                return Top + Vector3.right * x + Down * s + Front * (p - 0.10f * s);
            }
        }

        private static void RightGripHand(WeaponMeshBuilder skin,
            WeaponMeshBuilder glove, WeaponMeshBuilder sleeves,
            GripFrame g, Vector3 trigger, float half, float front, bool pistol)
        {
            // Palm on the grip's right, heel against the backstrap: its
            // length runs out of the front strap, its width down the
            // grip. Inner skin a couple of millimetres inside the grip's
            // real side, outer back only 20 mm beyond it.
            Palm(skin, glove, g.At(half + 0.009f, 0.084f, -0.082f), g.Front,
                Vector3.right, 0.080f);

            // Middle, ring and little finger stacked down the grip,
            // 19-20 mm apart. The middle reaches furthest round the
            // left side, the little finger barely gets its pad there.
            GripFinger(skin, glove, g, 0.068f, 0.0078f, half, front, -0.014f);
            GripFinger(skin, glove, g, 0.088f, 0.0076f, half, front, -0.007f);
            GripFinger(skin, glove, g, 0.107f, 0.0069f, half, front, 0.003f);

            // Trigger finger, aimed at the caller's trigger rather than
            // a guessed one: along the right of the guard, then across
            // in front of the blade so the pad is on it and the tip shows
            // on the left. The reach is floored so a trigger anchored
            // close to the grip cannot fold the finger back on itself.
            Vector3 d = trigger - g.Top;
            float ts = Mathf.Clamp(Vector3.Dot(d, g.Down), -0.010f, 0.045f);
            float tp = Mathf.Max(Vector3.Dot(d, g.Front), 0.056f);
            Finger(skin, glove, new[]
            {
                g.At(half + 0.008f, 0.052f, -0.028f),
                g.At(half + 0.006f, 0.050f, -0.006f),
                g.At(half + 0.003f, 0.047f, 0.012f),
                g.At(0.022f, 0.041f, 0.028f),
                g.At(0.016f, Mathf.Lerp(0.041f, ts, 0.5f),
                    Mathf.Max(0.040f, tp - 0.026f)),
                g.At(0.009f, ts - 0.002f, tp - 0.008f),
                g.At(0.001f, ts + 0.002f, tp + 0.004f),
                g.At(-0.008f, ts + 0.009f, tp + 0.002f),
                g.At(-0.016f, ts + 0.016f, tp - 0.008f)
            }, 0.0074f, 2, 2, 4, 6);

            // Thumb over the back of the grip and onto its upper left,
            // a thumb's length and no more - the skin a hip view sees
            // above the fingers. On a pistol it stops lower and shorter,
            // because the support thumb runs past it.
            float thumbTip = pistol ? 0.010f : 0.016f;
            float thumbDrop = pistol ? 0.006f : 0f;
            Finger(skin, glove, new[]
            {
                g.At(half + 0.006f, 0.068f, -0.040f),
                g.At(half + 0.007f, 0.046f, -0.038f),
                g.At(0.019f, 0.026f, -0.033f),
                g.At(0.003f, 0.016f, -0.026f),
                g.At(-0.012f, 0.012f, -0.014f),
                g.At(-(half + 0.004f), 0.014f + thumbDrop, -0.002f),
                g.At(-(half + 0.005f), 0.020f + thumbDrop, thumbTip)
            }, 0.0084f, 1, 2, 4);

            Forearm(skin, sleeves, g.At(half + 0.010f, 0.088f, -0.100f),
                -g.Front * 0.85f + g.Down * 0.25f + Vector3.right * 0.25f,
                pistol ? V(0.180f, -0.220f, -0.195f)
                       : V(0.165f, -0.235f, -0.205f));
        }

        /// <summary>One right-hand finger round the grip: out of the
        /// palm, knuckle at the front-right corner, proximal phalanx
        /// across the front strap, then the last two phalanges down the
        /// left side. Centres are the grip's real half-width and front
        /// strap plus the radius less 2 mm of squeeze, per weapon, so a
        /// deep pistol grip and a slim revolver grip are both actually
        /// held. tipP is how far round the left the pad gets.</summary>
        private static void GripFinger(WeaponMeshBuilder skin,
            WeaponMeshBuilder glove, GripFrame g, float s, float radius,
            float half, float front, float tipP)
        {
            float right = half + 0.006f;
            // Screenshot v4 r1: 2 mm squeeze buried the left phalanges in the grip loft; sit on the surface.
            float left = -(half + radius + 0.001f);
            float strap = front + radius + 0.001f;
            Finger(skin, glove, new[]
            {
                g.At(right, s + 0.003f, -0.026f), g.At(right, s + 0.001f, -0.004f),
                g.At(half + 0.002f, s, 0.014f), g.At(0.016f, s - 0.001f, strap - 0.006f),
                g.At(-0.002f, s - 0.002f, strap), g.At(left + 0.008f, s - 0.003f, strap - 0.005f),
                g.At(left, s - 0.004f, 0.016f),
                g.At(left, s - 0.005f, (0.016f + tipP) * 0.5f),
                g.At(left + 0.002f, s - 0.006f, tipP)
            }, radius, 3, 2, 4, 6);
        }

        private static void SupportGripHand(WeaponMeshBuilder skin,
            WeaponMeshBuilder glove, WeaponMeshBuilder sleeves, GripFrame g,
            float half, float front)
        {
            // Left palm over the right hand's fingers, a little lower:
            // skin with a charcoal panel, thin enough that the right
            // fingertips still read at its front edge instead of being
            // swallowed by a black slab.
            Palm(skin, glove, g.At(-(half + 0.020f), 0.098f, -0.078f), g.Front,
                -Vector3.right, 0.080f);

            // Support fingers over the front strap, outside the right
            // hand's by that hand's own thickness, pads tucked toward
            // the right palm. Index highest, under the guard.
            SupportFinger(skin, glove, g, 0.072f, 0.0076f, half, front, 0.010f);
            SupportFinger(skin, glove, g, 0.092f, 0.0078f, half, front, 0.006f);
            SupportFinger(skin, glove, g, 0.111f, 0.0076f, half, front, 0.012f);
            SupportFinger(skin, glove, g, 0.129f, 0.0069f, half, front, 0.020f);

            // Thumb forward along the left of the frame, past the right
            // thumb and below the slide, at a thumb's real length.
            Finger(skin, glove, new[]
            {
                g.At(-(half + 0.018f), 0.078f, -0.032f),
                g.At(-(half + 0.017f), 0.055f, -0.012f),
                g.At(-(half + 0.014f), 0.036f, 0.012f),
                g.At(-(half + 0.010f), 0.022f, 0.034f),
                g.At(-(half + 0.007f), 0.014f, 0.054f),
                g.At(-(half + 0.004f), 0.010f, 0.070f)
            }, 0.0084f, 1, 2, 4);

            Forearm(skin, sleeves, g.At(-(half + 0.022f), 0.102f, -0.096f),
                -g.Front * 0.85f + g.Down * 0.25f - Vector3.right * 0.30f,
                V(-0.190f, -0.225f, -0.200f));
        }

        private static void SupportFinger(WeaponMeshBuilder skin,
            WeaponMeshBuilder glove, GripFrame g, float s, float radius,
            float half, float front, float tipP)
        {
            float left = -(half + 0.016f);
            float right = half + 0.014f;
            // Outside the right fingers: strap plus their 13 mm of
            // squeezed finger, plus this radius, less the same bite.
            float strap = front + 0.013f + radius - 0.002f;
            Finger(skin, glove, new[]
            {
                g.At(left, s + 0.003f, -0.024f), g.At(left, s + 0.001f, -0.002f),
                g.At(left + 0.004f, s, 0.016f), g.At(-0.028f, s - 0.001f, strap - 0.008f),
                g.At(-0.008f, s - 0.002f, strap), g.At(0.012f, s - 0.003f, strap),
                g.At(right - 0.006f, s - 0.004f, strap - 0.008f),
                g.At(right, s - 0.005f, (strap - 0.008f + tipP) * 0.5f),
                g.At(right, s - 0.006f, tipP)
            }, radius, 2, 2, 4, 6);
        }

        // ---- The handguard hand -----------------------------------------------

        private static void HandguardHand(WeaponMeshBuilder skin,
            WeaponMeshBuilder glove, WeaponMeshBuilder sleeves,
            Vector3 center, float halfWidth, float topY, float bottomY)
        {
            float cx = center.x;
            float cz = center.z;
            float hw = Mathf.Max(halfWidth, 0.024f);
            float height = Mathf.Max(topY - bottomY, 0.040f);

            // Palm below the handguard and to its left, rising to the
            // knuckles under it, glove panel to the left where the
            // camera is and skin all round it. Width runs along the
            // handguard, index forward.
            Vector3 wrist = V(cx - 0.026f, bottomY - 0.060f, cz - 0.010f);
            Vector3 forward = V(0.14f, 0.97f, 0.10f).normalized;
            Palm(skin, glove, wrist, forward, V(-0.98f, 0.14f, -0.06f), 0.080f);

            // Four separated fingers cupping up the left side, 20 mm
            // apart, reach a share of the handguard's real height: the
            // middle finger's pad just reaches the top edge, the little
            // finger stops well down the side. Nothing rises above the
            // handguard and all of it is left of the centreline, so ADS
            // keeps a clear sight line on every rifle.
            HandguardFinger(skin, glove, cx, cz + 0.030f, hw, bottomY, height,
                0.0076f, 0.82f, 0.004f);
            HandguardFinger(skin, glove, cx, cz + 0.010f, hw, bottomY, height,
                0.0078f, 0.88f, 0.008f);
            HandguardFinger(skin, glove, cx, cz - 0.010f, hw, bottomY, height,
                0.0076f, 0.84f, 0.006f);
            HandguardFinger(skin, glove, cx, cz - 0.030f, hw, bottomY, height,
                0.0069f, 0.70f, -0.002f);

            // Thumb ahead of the index finger, up and forward along the
            // left side at a thumb's length - the old one ran 130 mm to
            // the top of the handguard and read as a fifth long finger.
            // Its pad stops well below the top: at ADS it sits low and
            // left of the sights, never in them.
            Finger(skin, glove, new[]
            {
                V(cx - 0.016f, bottomY - 0.042f, cz + 0.026f),
                V(cx - 0.026f, bottomY - 0.022f, cz + 0.037f),
                V(cx - hw - 0.004f, bottomY - 0.004f, cz + 0.047f),
                V(cx - hw - 0.007f, bottomY + height * 0.24f, cz + 0.057f),
                V(cx - hw - 0.006f, bottomY + height * 0.46f, cz + 0.066f),
                V(cx - hw - 0.002f, bottomY + height * 0.62f, cz + 0.073f)
            }, 0.0084f, 1, 2, 4);

            Forearm(skin, sleeves, wrist - forward * 0.018f,
                V(-0.25f, -0.85f, -0.35f), V(-0.205f, -0.265f, -0.265f));
        }

        private static void HandguardFinger(WeaponMeshBuilder skin,
            WeaponMeshBuilder glove, float cx, float z, float hw,
            float bottomY, float height, float radius, float reach,
            float tipInset)
        {
            float h = height * reach;
            float left = cx - hw - radius + 0.002f;
            Finger(skin, glove, new[]
            {
                V(cx - 0.012f, bottomY - 0.030f, z - 0.003f),
                V(cx - 0.018f, bottomY - 0.015f, z - 0.001f),
                V(cx - 0.025f, bottomY - 0.004f, z),
                V(left + 0.003f, bottomY + h * 0.18f, z),
                V(left, bottomY + h * 0.44f, z),
                V(left + 0.002f, bottomY + h * 0.68f, z),
                V(left + 0.007f, bottomY + h * 0.86f, z),
                V(cx - hw + tipInset, bottomY + h * 0.99f, z)
            }, radius, 2, 2, 4, 6);
        }

        // ---- Shared anatomy ---------------------------------------------------

        /// <summary>
        /// A slender skin palm from its wrist, wearing a half-finger
        /// glove: forward is wrist to knuckles, back is the hand's back.
        /// One trapezoid skin loft - 72% of the width at the wrist, full
        /// at the knuckles, 24 mm thick at the heel thinning to 16.5 mm
        /// and curling a little toward the palm - and nothing stacked on
        /// it. The glove is a dorsal panel lens about 1 mm proud of the
        /// skin and two thirds of its width, ending short of the
        /// knuckles, plus a wrist cuff; skin shows at both sides, across
        /// the knuckles and between cuff and sleeve, which is the whole
        /// difference between a hand in a glove and a black ball.
        /// </summary>
        private static void Palm(WeaponMeshBuilder skin, WeaponMeshBuilder glove,
            Vector3 wrist, Vector3 forward, Vector3 back, float width)
        {
            Vector3 f = forward.normalized;
            Vector3 b = (back - f * Vector3.Dot(back, f)).normalized;
            Vector3 euler = Quaternion.LookRotation(f, b).eulerAngles;
            float w = width;

            // Stations are (along, centre toward the back, width,
            // thickness). Roundness 0.88 is a flat oval, not a slab and
            // not a tube.
            skin.Loft(new[]
            {
                new Vector4(0.000f, 0.000f, w * 0.72f, 0.023f),
                new Vector4(0.018f, 0.000f, w * 0.84f, 0.024f),
                new Vector4(0.045f, 0.001f, w * 0.96f, 0.022f),
                new Vector4(0.072f, 0.001f, w, 0.020f),
                new Vector4(0.090f, -0.001f, w * 0.96f, 0.0185f),
                new Vector4(0.098f, -0.002f, w * 0.86f, 0.0165f)
            }, 0.88f, wrist, euler);

            // Knuckle row, metacarpal ridges and a thenar rise, low
            // and embedded (2026-12-15 20:57 round: the plain loft
            // read as a paddle). Nothing stands more than a few
            // millimetres proud, so grips, handguards and sight lines
            // keep the clearances the loft was sized with.
            Vector3 side = Vector3.Cross(b, f).normalized;
            for (int i = 0; i < 4; i++)
            {
                float across = (i - 1.5f) * w * 0.24f;
                skin.Ellipsoid(wrist + f * (0.094f - Mathf.Abs(i - 1.2f) * 0.002f) +
                        b * 0.0035f + side * across,
                    V(0.0068f, 0.0034f, 0.0080f), euler, 24, 16);
            }
            skin.Ellipsoid(wrist + f * 0.034f - b * 0.002f + side * (w * 0.30f),
                V(0.013f, 0.008f, 0.027f), euler, 24, 16);
            skin.Ellipsoid(wrist + f * 0.030f - b * 0.003f - side * (w * 0.32f),
                V(0.010f, 0.007f, 0.022f), euler, 24, 16);

            // Dorsal glove panel: its centreline rides the skin's back
            // surface, so it stands about a millimetre proud and its
            // edges dive back into the hand instead of floating.
            glove.Loft(new[]
            {
                new Vector4(0.008f, 0.0105f, w * 0.58f, 0.005f),
                new Vector4(0.028f, 0.011f, w * 0.68f, 0.0055f),
                new Vector4(0.055f, 0.010f, w * 0.70f, 0.005f),
                new Vector4(0.076f, 0.0085f, w * 0.64f, 0.0045f),
                new Vector4(0.084f, 0.007f, w * 0.52f, 0.004f)
            }, 0.75f, wrist, euler);

            // Pale stitch dashes along both panel seams, half sunk
            // in the fabric: the seam is what a glove reads by at
            // hip distance, and the skin builder is the pale thread.
            for (int i = 0; i < 11; i++)
            {
                float along = 0.014f + i * 0.0064f;
                float top = Mathf.Lerp(0.0132f, 0.0096f, i / 10f);
                for (int j = -1; j <= 1; j += 2)
                    skin.Box(wrist + f * along + b * top +
                            side * (j * w * 0.30f),
                        V(0.0014f, 0.0011f, 0.0036f), euler);
            }

            // Knuckle strap across the panel's front edge, a step the
            // light can find, and a wrist strap over the cuff.
            glove.Loft(new[]
            {
                new Vector4(0.078f, 0.008f, w * 0.66f, 0.006f),
                new Vector4(0.086f, 0.007f, w * 0.62f, 0.006f),
                new Vector4(0.091f, 0.0055f, w * 0.54f, 0.005f)
            }, 0.72f, wrist, euler);

            // Wrist cuff, a few millimetres over the skin and no more.
            glove.Loft(new[]
            {
                new Vector4(-0.020f, 0f, w * 0.74f, 0.027f),
                new Vector4(-0.006f, 0f, w * 0.78f, 0.028f),
                new Vector4(0.006f, 0f, w * 0.76f, 0.026f)
            }, 0.82f, wrist, euler);
        }

        /// <summary>
        /// One finger or thumb along its centreline, base inside the palm
        /// to pad: one continuous elliptical sweep, never segments and
        /// never joint spheres. The radius tapers by arc length from
        /// 102% of the base to 70% at the pad, each joint station takes
        /// a 3.5% waist, and the run is clamped monotone so no station
        /// is ever fatter than the one behind it - three phalanges read
        /// as creases in a tapering finger, not as beads. The glove's
        /// sleeve is the same run as far as gloveEnd, 1.2 mm over the
        /// skin and cut flat there (the sweep's rounded cap was the bead
        /// at the end of every old sleeve); gloveEnd under 1 is a bare
        /// finger. Sections are wider than they are thick, as fingers
        /// are, and both sweeps are closed at both ends.
        /// </summary>
        private static void Finger(WeaponMeshBuilder skin,
            WeaponMeshBuilder glove, Vector3[] points, float radius,
            int gloveEnd, params int[] joints)
        {
            float[] arc = new float[points.Length];
            for (int i = 1; i < points.Length; i++)
                arc[i] = arc[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            float total = Mathf.Max(arc[points.Length - 1], 0.0001f);

            float[] radii = new float[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                float u = arc[i] / total;
                radii[i] = radius * Mathf.Lerp(1.0f, 0.64f, Mathf.Pow(u, 0.85f));
                foreach (int joint in joints)
                {
                    if (joint == i)
                        radii[i] *= 0.90f;
                }
                if (i > 0)
                    radii[i] = Mathf.Min(radii[i], radii[i - 1]);
            }
            // The sweep closes about 0.88 radii past the last point, so
            // the last ring stays near full and the cap is the pad.
            SmoothSweep(skin, points, radii, 0.86f, 24);

            if (gloveEnd < 1)
                return;
            int count = Mathf.Clamp(gloveEnd + 1, 2, points.Length);
            Vector3[] sleevePoints = new Vector3[count];
            float[] sleeveRadii = new float[count];
            for (int i = 0; i < count; i++)
            {
                sleevePoints[i] = points[i];
                // A rolled hem at the cut, 0.6 mm over the sleeve.
                sleeveRadii[i] = radii[i] + (i == count - 1 ? 0.0010f : 0.0007f);
            }
            glove.Sweep(sleevePoints, sleeveRadii, 0.88f, 24, false, false);
        }

        /// <summary>
        /// Wrist and sleeved forearm. The run leaves the glove cuff along
        /// firstDirection and bends to wrist + exit on a quadratic curve,
        /// ending low, out to its own side and behind the root, out of
        /// the frame at hip and ADS alike. A 42 mm wrist, a flat-cut
        /// 52 mm sleeve cuff a hand's breadth behind the glove, a slack
        /// dip, then a steady thickening to 72 mm where it leaves -
        /// an arm tapering to a wrist, not the 100 mm pipe of the first
        /// pass. Flattened sections, closed ends.
        /// </summary>
        private static void Forearm(WeaponMeshBuilder skin,
            WeaponMeshBuilder sleeves, Vector3 wrist,
            Vector3 firstDirection, Vector3 exit)
        {
            Vector3 control = wrist + firstDirection.normalized * 0.150f;
            Vector3 end = wrist + exit;

            skin.Sweep(new[]
            {
                Curve(wrist, control, end, 0f),
                Curve(wrist, control, end, 0.07f),
                Curve(wrist, control, end, 0.15f)
            }, new[] { 0.021f, 0.022f, 0.024f }, 0.78f, 24);

            // Cuff step, then cloth: radii breathing a millimetre or
            // so along the run (wrinkles), never a smooth pipe.
            // Folded cuff rim, slack dip, wrinkle undulation of
            // 1.5-2.5 mm along the cloth (2026-12-15 22:35).
            float[] stops =
            {
                0.10f, 0.13f, 0.17f, 0.22f, 0.29f, 0.37f, 0.46f,
                0.56f, 0.68f, 0.82f, 1f
            };
            float[] radii =
            {
                0.0285f, 0.0315f, 0.0255f, 0.0275f, 0.0250f, 0.0290f,
                0.0270f, 0.0310f, 0.0300f, 0.0350f, 0.0380f
            };
            Vector3[] points = new Vector3[stops.Length];
            for (int i = 0; i < stops.Length; i++)
                points[i] = Curve(wrist, control, end, stops[i]);
            SmoothSweep(sleeves, points, radii, 0.80f, 24, false, false);
        }

        private static Vector3 Curve(Vector3 a, Vector3 control, Vector3 b, float u)
        {
            float v = 1f - u;
            return a * (v * v) + control * (2f * v * u) + b * (u * u);
        }

        // ---- Helpers ----------------------------------------------------------

        private static Vector3 V(float x, float y, float z)
        {
            return new Vector3(x, y, z);
        }

        private static WeaponMeshBuilder B()
        {
            return new WeaponMeshBuilder();
        }

        private static GameObject Part(Transform parent, string weapon,
            string name, Material material, WeaponMeshBuilder builder)
        {
            return WeaponModelKit.CreatePart(parent, weapon + "_" + name,
                name, material, builder);
        }

        /// <summary>Points baked relative to a movable group's
        /// pivot, so the transform can sit on the pivot and turn
        /// there.</summary>
        private static Vector3[] Rel(Vector3[] points, Vector3 pivot)
        {
            Vector3[] relative = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
                relative[i] = points[i] - pivot;
            return relative;
        }

        /// <summary>A sweep whose centre line is Catmull-Rom
        /// subdivided three to a run first (radii lerped with it, so
        /// a joint waist stays at its joint): the kit's sweep bisects
        /// joint tangents but the runs between stations are straight,
        /// and at viewmodel distance a curled finger showed its
        /// stations. Endpoints are duplicated, so the curve still
        /// starts and ends exactly where it was written.</summary>
        private static void SmoothSweep(WeaponMeshBuilder builder,
            Vector3[] points, float[] radii, float flatten, int segments)
        {
            SmoothSweep(builder, points, radii, flatten, segments, true, true);
        }

        private static void SmoothSweep(WeaponMeshBuilder builder,
            Vector3[] points, float[] radii, float flatten, int segments,
            bool roundStart, bool roundEnd)
        {
            if (points.Length < 3)
            {
                builder.Sweep(points, radii, flatten, segments,
                    roundStart, roundEnd);
                return;
            }
            const int per = 3;
            int count = (points.Length - 1) * per + 1;
            Vector3[] smooth = new Vector3[count];
            float[] smoothRadii = new float[count];
            for (int i = 0; i < points.Length - 1; i++)
            {
                Vector3 p0 = points[Mathf.Max(0, i - 1)];
                Vector3 p1 = points[i];
                Vector3 p2 = points[i + 1];
                Vector3 p3 = points[Mathf.Min(points.Length - 1, i + 2)];
                for (int j = 0; j < per; j++)
                {
                    float u = j / (float)per;
                    float u2 = u * u;
                    float u3 = u2 * u;
                    smooth[i * per + j] = 0.5f * (2f * p1 +
                        (-p0 + p2) * u +
                        (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 +
                        (-p0 + 3f * p1 - 3f * p2 + p3) * u3);
                    smoothRadii[i * per + j] =
                        Mathf.Lerp(radii[i], radii[i + 1], u);
                }
            }
            smooth[count - 1] = points[points.Length - 1];
            smoothRadii[count - 1] = radii[radii.Length - 1];
            builder.Sweep(smooth, smoothRadii, flatten, segments,
                roundStart, roundEnd);
        }
    }
}
