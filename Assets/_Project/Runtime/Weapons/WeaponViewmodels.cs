using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The claw knife's animation, rebuilt 2026-12-15 (20:57 round)
    /// from a frame-by-frame audit of the user's reference video,
    /// not from memory. What that video actually shows, with the
    /// timestamps recorded in the project notes: the equip is only
    /// PARTLY shown - a fast raise to high right with the blade
    /// hanging down-left, a short tilted hold, then a wrist flick
    /// into a spin about the index finger, at which point an inspect
    /// takes over, so a clean equip settle to idle is never seen;
    /// three fast horizontal swings are shown (right-to-left with
    /// the arm extended across the frame and a held end, a reverse,
    /// then a wider arc that leaves the frame for about 0.9 s before
    /// returning low - whether that third input was the heavy cannot
    /// be proved from frames alone); the rest is inspect, idle and
    /// an ability. The previous version got this wrong in ways its
    /// own screenshots showed: the display pose dropped the blade
    /// tip off the bottom of the screen, the fist stayed a static
    /// closed ball while the knife turned round it, and the heavy
    /// was an invented thrust. So: the draw and hold follow the
    /// shown raise, the flip and catch are the shown spin with the
    /// unshown settle inferred and labelled as such, the light
    /// swings are the shown horizontal arcs, and the heavy is a
    /// wide arc with a long low recovery - an inference from the
    /// third swing, not a claim about the input. Poses, timings and
    /// every number are this project's; no animation, sound or asset
    /// from anywhere else is copied or traced.
    ///
    /// Three things move now, not one. The knife root (the ring
    /// centre) carries Position/Euler; the hand has its own desired
    /// orientation (HandEuler - equal to the knife while gripping,
    /// independent through the equip flip, so wrist and forearm
    /// travel with the action instead of posing for it); and the
    /// finger group, thumb and forearm are separate parts pivoting
    /// at the knuckles and thumb base (FingerOpen); the arm is
    /// solved separately, below.
    /// 2026-12-15 hand rework: the previous sleeve was a long bent
    /// tube baked in knife space, so a slash carried the whole tube
    /// across the frame as a thin snake while the wrist was pushed
    /// from 0.40 m to 0.59 m deep and the hand shrank. The arm is
    /// now two fixed-length segments solved in camera space from an
    /// off-screen shoulder (analytic two-bone IK, elbow pole low and
    /// right), and the keys keep wrist depth near idle: rotation and
    /// elbow bend express the arc, not a 30 cm root push. Segment
    /// meshes are never scaled to reach; if a pose ever asks past
    /// the arm, the shoulder leans the shortfall, as a torso does. Euler angles are
    /// interpolated as numbers, which is the whole point of the
    /// equip: pitch runs through the flip to 360, the idle pose.
    /// v25/v26 (independent screenshot review of v24, then v25 capture): fixed bones were
    /// not enough - the slash still translated the root 18-20 cm, so
    /// the fist shrank at the far left and the thin sleeve lay across
    /// half the frame near-straight, and the flip swung the blade at
    /// the eye. Translation is now roughly halved (light end 11 cm,
    /// wrist depth within about 1 cm of idle, projected), the arc is
    /// carried by a much larger wrist turn that shows the blade's
    /// flat, the elbow pole is raised so the bend sits in frame or on
    /// the lower edge, the sleeve is a real arm's thickness, the
    /// heavy recovery never drops the hand out of reading, and the
    /// flip's yaw/roll keep the blade turning in the screen plane
    /// round a near-stable hand instead of swelling toward the eye.
    /// Visual only: the swing's sphere cast happens on the 128 Hz
    /// tick the button is read, and none of this can delay it.
    /// </summary>
    public static class KnifeAnimationLogic
    {
        public const float EquipSeconds = 1f;
        public const float LightSeconds = 0.38f;  // inside the 0.4 s interval
        public const float HeavySeconds = 0.90f;  // inside the 1 s interval
        // The beats the sounds are synthesised against (KnifeSynth).
        public const float EquipDrawSeconds = 0.15f;
        public const float EquipTurnStartSeconds = 0.38f;
        public const float EquipSnapSeconds = 0.68f;
        public const float LightSlashStartSeconds = 0.07f;
        public const float LightSlashEndSeconds = 0.16f;
        public const float HeavySlashStartSeconds = 0.16f;
        public const float HeavySlashEndSeconds = 0.30f;

        // The movable hand groups' pivots, in knife-root space. The
        // editor builder bakes each group's mesh relative to its
        // pivot and parks the transform on it, so these are the one
        // statement of where the knuckles, thumb base and wrist are.
        public static readonly Vector3 FingerPivot =
            new Vector3(0.020f, 0.018f, 0.055f);
        public static readonly Vector3 ThumbPivot =
            new Vector3(0.028f, -0.042f, 0.076f);
        public static readonly Vector3 WristPivot =
            new Vector3(0.042f, -0.052f, 0.082f);

        // The arm, in camera metres. Real segment lengths and an
        // off-screen shoulder low to the right; the elbow pole keeps
        // the elbow below the frame at idle and through the arcs, so
        // what the player sees is a tapered forearm leaving the
        // bottom edge, never a bent tube lying in the picture.
        public const float ForearmLength = 0.29f;
        public const float UpperArmLength = 0.31f;
        public static readonly Vector3 ShoulderAnchor =
            new Vector3(0.30f, -0.23f, 0.16f);
        private static readonly Vector3 ElbowPole =
            new Vector3(0.9f, -0.38f, 0f);

        /// <summary>Analytic two-bone IK in camera space: elbow and
        /// (possibly leaned) shoulder for a wrist. Both segment
        /// lengths are exact by construction. Past full reach the
        /// shoulder moves toward the wrist by the shortfall only -
        /// a torso lean, never a stretched sleeve.</summary>
        public static void SolveArm(Vector3 wrist, out Vector3 elbow,
            out Vector3 shoulder)
        {
            shoulder = ShoulderAnchor;
            Vector3 toWrist = wrist - shoulder;
            float distance = toWrist.magnitude;
            float reach = ForearmLength + UpperArmLength - 0.01f;
            if (distance > reach && distance > 0.0001f)
            {
                shoulder += toWrist * ((distance - reach) / distance);
                toWrist = wrist - shoulder;
                distance = toWrist.magnitude;
            }
            distance = Mathf.Clamp(distance, 0.08f, reach);
            Vector3 axis = toWrist.sqrMagnitude > 0.000001f
                ? toWrist.normalized : Vector3.forward;
            float along = (UpperArmLength * UpperArmLength -
                ForearmLength * ForearmLength + distance * distance) /
                (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f,
                UpperArmLength * UpperArmLength - along * along));
            Vector3 pole = ElbowPole - axis * Vector3.Dot(ElbowPole, axis);
            pole = pole.sqrMagnitude > 0.000001f
                ? pole.normalized : Vector3.down;
            elbow = shoulder + axis * along + pole * height;
        }

        public struct Pose
        {
            public Vector3 Position;
            public Vector3 Euler;
            /// <summary>The hand's own desired orientation, as an
            /// offset from idle in the same space as Euler. Equal to
            /// Euler while the fist grips the handle.</summary>
            public Vector3 HandEuler;
            /// <summary>0 closed on the handle, 1 open round the ring.</summary>
            public float FingerOpen;
        }

        private struct Key
        {
            public float Time;
            public Vector3 Position;
            public Vector3 Euler;
            /// <summary>Ease of the segment arriving here: 0 smooth,
            /// 1 fast out of the last key, 2 fast into this one,
            /// 3 cubic in-out (the slash and the flip).</summary>
            public int Ease;
            public float Fingers;

            public Key(float time, float x, float y, float z,
                float pitch, float yaw, float roll, int ease,
                float fingers = 0f)
            {
                Time = time;
                Position = new Vector3(x, y, z);
                Euler = new Vector3(pitch, yaw, roll);
                Ease = ease;
                Fingers = fingers;
            }
        }

        // The shown draw: snatched from low right to high right in
        // 0.15 s with the blade hanging down-left of the fist (ring
        // about 75% across / 33% down projected, tip 64% / 58% -
        // the old keys put the tip at 101% down, off the screen),
        // a short tilted hold, a dip, then the flip about the ring
        // in three keys pushed away from the eye so the blade stays
        // readable instead of swelling past the near plane, caught
        // at 0.68 with the fingers closing on it, a little overshoot
        // and settle. The catch-to-idle end is inferred: the video's
        // flip is taken over by an inspect and never shows it.
        private static readonly Key[] EquipKeys =
        {
            new Key(0f,    0.09f,  -0.20f, 0f,     40f, -70f,  0f, 0),
            new Key(0.15f, 0.055f,  0.155f, -0.01f, 40f, -80f,  0f, 1),
            new Key(0.28f, 0.05f,   0.165f, 0f,     48f, -86f, 10f, 0),
            new Key(0.38f, 0.04f,   0.13f,  0.01f,  36f, -76f, -6f, 2, 0.35f),
            new Key(0.46f, 0.032f,  0.14f,  0.045f, 92f, -68f, 14f, 3, 1f),
            new Key(0.53f, 0.028f,  0.115f, 0.05f,  200f, 42f, 24f, 3, 1f),
            new Key(0.60f, 0.014f,  0.015f, 0.035f, 298f, -35f, 22f, 3, 0.40f),
            new Key(0.68f, -0.005f, 0.025f, 0.008f, 352f,  -4f,  4f, 1, 0f),
            new Key(0.78f, 0.006f,  0.008f, 0.005f, 364f,   3f, -3f, 1),
            new Key(0.88f, 0f,      0.003f, 0.002f, 359f,  -1f,  1f, 0),
            new Key(1f,    0f,      0f,     0f,     360f,   0f,  0f, 0)
        };

        // The hand through that: gripping (and therefore identical
        // to the knife) for the raise, hold and dip, then its own
        // turn back toward idle while the knife goes round the index
        // finger - wrist dropping and rotating, forearm following,
        // fingers open (the keys above) - and aligned with the knife
        // again on the catch, so the handle lands in the fist. The
        // index finger through the ring is part of the palm group,
        // so the pivot the flip turns on is visibly held.
        private static readonly Key[] EquipHandKeys =
        {
            new Key(0f,    0f, 0f, 0f,  40f, -70f,  0f, 0),
            new Key(0.15f, 0f, 0f, 0f,  40f, -80f,  0f, 1),
            new Key(0.28f, 0f, 0f, 0f,  48f, -86f, 10f, 0),
            new Key(0.38f, 0f, 0f, 0f,  36f, -76f, -6f, 2),
            new Key(0.46f, 0f, 0f, 0f,  10f, -35f, -8f, 0),
            new Key(0.53f, 0f, 0f, 0f,   2f, -16f, -6f, 0),
            new Key(0.60f, 0f, 0f, 0f,  -4f,  -8f,  0f, 0),
            new Key(0.68f, 0f, 0f, 0f,  -8f,  -4f,  4f, 1),
            new Key(0.78f, 0f, 0f, 0f,   4f,   3f, -3f, 1),
            new Key(0.88f, 0f, 0f, 0f,  -1f,  -1f,  1f, 0),
            new Key(1f,    0f, 0f, 0f,   0f,   0f,  0f, 0)
        };

        // Right to left, as shown: pulled right and down out of the
        // frame, 90 ms of near-horizontal sweep, the fist ending far
        // left (ring about 22% / 67%, tip 10% / 53%) with the forearm
        // bent at the wrist so the arm lies extended across the
        // lower frame and leaves at the bottom right, a held end
        // drifting a few degrees, then a low return under the
        // crosshair with a little inertia. No trail mesh: the world
        // burst draws the arc where a target dies, and the video's
        // coloured arc is the reference's own effect, not copied.
        private static readonly Key[] LightKeysA =
        {
            new Key(0f,     0f,      0f,      0f,      0f,     0f,   0f, 0),
            new Key(0.05f,  0.03f,  -0.018f, -0.008f, 12f,    24f,  10f, 1),
            new Key(0.07f,  0.042f, -0.02f,  -0.01f,  15f,    32f,  15f, 0),
            new Key(0.16f, -0.105f,  0.052f, -0.05f, -24f,   -96f, -18f, 3),
            new Key(0.22f, -0.115f,  0.036f, -0.045f, -18f, -102f, -24f, 1),
            new Key(0.30f, -0.06f,  -0.028f, -0.02f,   6f,   -55f, -12f, 0),
            new Key(0.345f, 0.008f, -0.008f,  0f,      4f,     6f,   3f, 0),
            new Key(0.38f,  0f,      0f,      0f,      0f,     0f,   0f, 0)
        };

        // Left to right and lower, not the first swing mirrored: it
        // sinks away left with the blade already turned, crosses
        // under the first arc's line and finishes centre-right with
        // the claw standing up at the right edge, the way the shown
        // reverse ends, so held light attacks alternate like swings.
        private static readonly Key[] LightKeysB =
        {
            new Key(0f,     0f,      0f,      0f,      0f,    0f,   0f, 0),
            new Key(0.05f, -0.07f,  -0.025f, -0.03f,  -6f,   -70f, -16f, 1),
            new Key(0.07f, -0.10f,  -0.02f,  -0.04f, -10f,   -90f, -20f, 0),
            new Key(0.16f,  0.015f,  0.015f,  0.025f, -6f,    28f,  20f, 3),
            new Key(0.22f,  0.014f,  0.004f,  0.025f, -2f,    30f,  22f, 1),
            new Key(0.30f,  0.012f, -0.032f,  0f,     10f,    14f,   8f, 0),
            new Key(0.345f, -0.008f, -0.01f,  0f,      3f,    -5f,  -3f, 0),
            new Key(0.38f,  0f,      0f,      0f,      0f,     0f,   0f, 0)
        };

        // The heavy is a wide arc, not the thrust the previous
        // version invented. A longer windup to the right, up through
        // the centre (ring about 50% / 52% at 0.23) and down to the
        // far left, out of the bottom of the frame, a beat below it,
        // and a low re-entry with a settle - the shape of the
        // video's third swing and its long recovery, inside the 1 s
        // lockout. The cast is on the tick either way; the long
        // absence is presentation, and the knife is back in hand
        // before the next swing can be read.
        private static readonly Key[] HeavyKeys =
        {
            new Key(0f,    0f,      0f,      0f,      0f,     0f,   0f, 0),
            new Key(0.10f, 0.04f,  -0.006f, -0.008f, 16f,     30f,  14f, 1),
            new Key(0.16f, 0.052f, -0.008f, -0.012f, 20f,     40f,  20f, 0),
            new Key(0.23f, -0.05f,  0.07f,  -0.04f, -28f,    -62f, -20f, 3),
            new Key(0.30f, -0.125f, 0.045f, -0.05f, -16f,   -106f, -28f, 3),
            new Key(0.42f, -0.09f,  0.018f, -0.04f,  -2f,    -88f, -20f, 1),
            new Key(0.58f, -0.04f, -0.008f, -0.02f,   8f,    -45f, -10f, 0),
            new Key(0.72f, 0.01f,  -0.02f,   0f,     10f,      4f,   4f, 0),
            new Key(0.82f, 0.006f, -0.008f,  0f,      5f,      3f,   2f, 1),
            new Key(0.90f, 0f,      0f,      0f,      0f,      0f,   0f, 0)
        };

        public static Pose EquipAt(float seconds)
        {
            Pose pose = Sample(EquipKeys, seconds);
            pose.HandEuler = Sample(EquipHandKeys, seconds).Euler;
            return pose;
        }

        public static Pose LightAt(float seconds, bool second)
        {
            return Sample(second ? LightKeysB : LightKeysA, seconds);
        }

        public static Pose HeavyAt(float seconds)
        {
            return Sample(HeavyKeys, seconds);
        }

        public static Pose Idle
        {
            get { return new Pose(); }
        }

        /// <summary>The hand parts' local rotation for a pose: the
        /// knife's own turn undone about the ring, then the hand's
        /// desired orientation. Identity whenever the fist grips the
        /// handle, so swings need no special case. The rig's sway is
        /// a degree or two on top of the root and is deliberately not
        /// undone - a hand that sways with the look is the point.</summary>
        public static Quaternion HandLocalRotation(Pose pose)
        {
            return Quaternion.Inverse(Quaternion.Euler(pose.Euler)) *
                   Quaternion.Euler(pose.HandEuler);
        }

        /// <summary>Park the movable groups for a pose: fingers
        /// opening about the knuckle line (local Z, the handle's own
        /// axis, so the pads lift off the handle toward the eye),
        /// the thumb easing the other way, and the forearm bent at
        /// the wrist. One statement, called by the rig every frame
        /// and by the editor capture, so a screenshot can never show
        /// a hand the game would not. Null parts are simply absent.</summary>
        public static void ApplyHandGroups(Transform fingers, Transform thumb,
            Transform[] arm, Pose pose)
        {
            Quaternion hand = HandLocalRotation(pose);
            float open = Mathf.Clamp01(pose.FingerOpen);
            if (fingers != null)
            {
                fingers.localPosition = hand * FingerPivot;
                fingers.localRotation = hand *
                    Quaternion.Euler(0f, 0f, 38f * open);
            }
            if (thumb != null)
            {
                thumb.localPosition = hand * ThumbPivot;
                thumb.localRotation = hand *
                    Quaternion.Euler(0f, 0f, -24f * open);
            }
            if (arm != null && arm.Length > 0 && fingers != null &&
                fingers.parent != null && fingers.parent.parent != null)
            {
                // Camera-space two-bone arm. arm[0] is the forearm
                // (mesh along +Z, wrist to elbow, ForearmLength),
                // arm[1] the upper arm (elbow to shoulder). The parts
                // stay children of the knife root for activation and
                // layer, counter-scaled once against the root's uniform
                // scale so mesh metres are camera metres, then placed
                // in world space from the solved joints. No segment is
                // ever stretched or shrunk to reach a pose.
                Transform root = fingers.parent;
                Transform camera = root.parent;
                Vector3 wrist = camera.InverseTransformPoint(
                    root.TransformPoint(hand * WristPivot));
                Vector3 elbow;
                Vector3 shoulder;
                SolveArm(wrist, out elbow, out shoulder);
                float counter = root.localScale.x > 0.0001f
                    ? 1f / root.localScale.x : 1f;
                PlaceSegment(arm[0], camera, wrist, elbow, counter);
                if (arm.Length > 1)
                    PlaceSegment(arm[1], camera, elbow, shoulder, counter);
            }
        }

        private static void PlaceSegment(Transform segment, Transform camera,
            Vector3 from, Vector3 to, float counterScale)
        {
            if (segment == null)
                return;
            segment.localScale = Vector3.one * counterScale;
            Vector3 direction = to - from;
            if (direction.sqrMagnitude < 0.000001f)
                direction = Vector3.down;
            segment.position = camera.TransformPoint(from);
            segment.rotation = camera.rotation *
                Quaternion.LookRotation(direction.normalized, Vector3.forward);
        }

        /// <summary>One pose, no allocation: the keys are static and
        /// the search is eleven long. Outside the ends it holds the
        /// end pose, so a timer that overruns a frame can never fling
        /// the knife.</summary>
        private static Pose Sample(Key[] keys, float seconds)
        {
            if (float.IsNaN(seconds) || seconds <= keys[0].Time)
                return Of(keys[0]);
            for (int i = 1; i < keys.Length; i++)
            {
                if (seconds > keys[i].Time && i < keys.Length - 1)
                    continue;
                Key a = keys[i - 1];
                Key b = keys[i];
                float u = Mathf.Clamp01((seconds - a.Time) /
                    Mathf.Max(0.0001f, b.Time - a.Time));
                u = Ease(u, b.Ease);
                Vector3 euler = Vector3.LerpUnclamped(a.Euler, b.Euler, u);
                return new Pose
                {
                    Position = Vector3.LerpUnclamped(a.Position, b.Position, u),
                    Euler = euler,
                    HandEuler = euler,
                    FingerOpen = Mathf.LerpUnclamped(a.Fingers, b.Fingers, u) 
                };
            }
            return Of(keys[keys.Length - 1]);
        }

        private static Pose Of(Key key)
        {
            return new Pose
            {
                Position = key.Position,
                Euler = key.Euler,
                HandEuler = key.Euler,
                FingerOpen = key.Fingers
            };
        }

        private static float Ease(float u, int ease)
        {
            switch (ease)
            {
                case 1: return 1f - (1f - u) * (1f - u) * (1f - u);
                case 2: return u * u * u;
                case 3:
                    return u < 0.5f ? 4f * u * u * u
                        : 1f - Mathf.Pow(-2f * u + 2f, 3f) * 0.5f;
                default: return u * u * (3f - 2f * u);
            }
        }
    }

    /// <summary>The bolt rifle's reload, phased (2026-12-15 22:35).
    /// The generic reload is one sine that sinks every magazine
    /// 145 mm, which on a five-round stub magazine was most of the
    /// complaint: the magazine looked twice its length because the
    /// animation pulled it a rifle magazine's travel. This presents
    /// the gun canted so the well can be read, takes
    /// the short magazine 70 mm out, swaps it out of sight, seats
    /// the fresh one, works the bolt, and settles - all as absolute
    /// offsets of normalised progress, so the 3.7 s WeaponData time
    /// is the only clock and a cancel or switch restores zero by
    /// construction. The capture photographs this same function.
    /// Hands stay baked to grip and forend, as on every gun here;
    /// the swap happens in the hidden interval rather than a
    /// magazine floating beside a hand that never left the forend.
    /// </summary>
    public static class OperatorReloadLogic
    {
        public const float MagazineTravel = 0.070f;
        public const float SwapStart = 0.36f;
        public const float SwapEnd = 0.54f;

        public struct Pose
        {
            public Vector3 Position;
            public Vector3 Euler;
            public Vector3 Magazine;
            public bool MagazineVisible;
            /// <summary>0 closed, 1 fully back.</summary>
            public float Bolt;
        }

        public static Pose At(float progress)
        {
            float p = float.IsNaN(progress) ? 0f : Mathf.Clamp01(progress);
            float present = Ramp(p, 0f, 0.14f) * (1f - Ramp(p, 0.88f, 1f));
            float outOfWell;
            bool visible = p < SwapStart || p >= SwapEnd;
            if (p < SwapStart)
                outOfWell = Ramp(p, 0.16f, 0.30f);
            else if (p < SwapEnd)
                outOfWell = 1f;
            else
                outOfWell = 1f - Ramp(p, SwapEnd, 0.70f);
            return new Pose
            {
                Position = new Vector3(-0.035f, 0.055f, 0.110f) * present,
                // Pushed away, muzzle swung left and the well rolled
                // a little toward the eye. Real captures rejected both
                // earlier cuts: muzzle-up hid the magazine under the
                // receiver, muzzle-down parked the buttpad on the lens.
                Euler = new Vector3(4f, -16f, 12f) * present,
                Magazine = new Vector3(0f, -MagazineTravel * outOfWell,
                    0.010f * outOfWell),
                MagazineVisible = visible,
                Bolt = Ramp(p, 0.74f, 0.82f) * (1f - Ramp(p, 0.84f, 0.92f))
            };
        }

        private static float Ramp(float p, float from, float to)
        {
            float t = Mathf.Clamp01((p - from) / Mathf.Max(to - from, 0.0001f));
            return t * t * (3f - 2f * t);
        }
    }

    /// <summary>
    /// Presentation for the six viewmodels on the Viewmodel layer under a
    /// URP overlay camera (own fixed FOV, depth cleared, so a gun can
    /// never clip into a wall). Rebuilt 2026-12-16 for imported models:
    /// sockets and moving parts are found by name anywhere under a root
    /// and moved from their own imported pivots, so a Blender FBX
    /// (grip origin, +Z muzzle, empties for the sockets, separate slide /
    /// cylinder / bolt / hammer / magazine) and the old procedural roots
    /// take the same curves. Nothing here assumes a part exists.
    ///
    /// Truth and timing. The 128 Hz weapon state is the only source:
    /// this rig is handed timers and durations and never refills,
    /// unlocks or re-derives a combat length. A duration handed in is
    /// used verbatim - 3.7 s is 473.6 ticks, so if the combat layer
    /// rounds it, the rounded seconds it passes are what the reload
    /// shows. Holster is never sequenced before Equip in combat (a
    /// switch costs exactly the incoming weapon's EquipTime, as it
    /// always has); the holster clip exists for the Viewer. Inspect is
    /// dropped the moment a shot, switch, reload or swing starts.
    ///
    /// Arms. The official Animation Rigging package (1.2.1) owns the IK;
    /// this rig only writes, in Update - before the Animator and its
    /// RigBuilder graph evaluate, never LateUpdate - the
    /// TwoBoneIKConstraint target Transforms (RightHandTarget on Grip,
    /// LeftHandTarget between Foregrip and MagazineSocket) and exposes
    /// the weights for GloveArmRig to put on the constraints. Whether
    /// that lands the same frame is a Unity measurement still owed.
    /// Switching weapons never rebuilds the rig graph. Finger pose rides
    /// in CurrentPose (FingerOpen) for the arm rig to apply with the
    /// per-weapon poses; no Animator controller here writes fingers, so
    /// nothing overwrites them, and the viewmodel Animator is expected
    /// Always Animate or bounds culling would stop the IK.
    ///
    /// ADS authority is the configured AdsPosition and the low gun body
    /// the HUD reticle was accepted against. ADSPoint is a reference
    /// socket only; nothing aligns it to the crosshair and no rifle is
    /// lifted back into it. AimBlend is the same blend the HUD reads.
    ///
    /// Emission goes through MaterialPropertyBlocks on the few named
    /// emission renderers only (the mask - second material or vertex
    /// alpha - is the shader's contract). That takes those renderers
    /// out of the SRP Batcher; a handful of viewmodel parts is the
    /// accepted price, and nobody claims both. Hot path: cached arrays,
    /// cached shader IDs, no lookup, no string, no allocation by design.
    /// </summary>
    public sealed class WeaponViewmodels : MonoBehaviour
    {
        [SerializeField] private InputSampler _input;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private Transform[] _roots;
        [SerializeField] private Transform[] _muzzles;
        [SerializeField] private Vector3[] _adsPositions;
        [SerializeField] private GameSettings _settings;
        [SerializeField] private WeaponData[] _weapons;

        /// <summary>The old procedural hand parts, by the builder's names.
        /// Kept for the editor capture and as a regression path; imported
        /// glove arms are skinned and simply have none of these.</summary>
        public static readonly string[] HandPartNames =
        {
            "RightHandGloveBody", "RightHandGlove",
            "LeftHandGloveBody", "LeftHandGlove", "Sleeves",
            "KnifeFingers", "KnifeThumb", "KnifeUpperArm"
        };

        /// <summary>The socket contract, exact names, fixed order. The
        /// knife carries the last three and may keep Muzzle/Grip as
        /// compatibility sockets (blade tip / handle) so tracers and the
        /// right-hand target need no special case.</summary>
        public static readonly string[] SocketNames =
        {
            "Muzzle", "EjectionPort", "MagazineSocket", "Grip",
            "Foregrip", "ADSPoint", "Blade_Tip", "Ring", "Handle"
        };
        public const int SocketMuzzle = 0;
        public const int SocketEjectionPort = 1;
        public const int SocketMagazine = 2;
        public const int SocketGrip = 3;
        public const int SocketForegrip = 4;
        public const int SocketAdsPoint = 5;
        public const int SocketBladeTip = 6;
        public const int SocketRing = 7;
        public const int SocketHandle = 8;

        private static readonly string[] SlidePartNames =
        {
            "Slide", "SlideTopRib", "SlideInlays", "SlideSerrations",
            "RearSight", "FrontSight", "SightDots"
        };
        private static readonly string[] CarrierPartNames = { "BoltCarrier", "Carrier" };
        private static readonly string[] MagazinePartNames =
        {
            "Magazine", "MagazineCrystal", "MagazineRibs",
            "MagazineFrame", "MagazineBaseplate"
        };
        private static readonly string[] BoltPartNames =
            { "Bolt", "BoltBody", "BoltHandle", "BoltKnob", "BoltCarrier" };
        // The halo swings out with the cylinder (position from this set,
        // spin from the halo set, applied after it in ApplyPose).
        private static readonly string[] CylinderPartNames =
            { "Cylinder", "CylinderFlutes", "CylinderChambers", "CylinderHalo" };
        private static readonly string[] HammerPartNames = { "Hammer" };
        private static readonly string[] WingLeftNames = { "Wing_L", "ThemeWing_L" };
        private static readonly string[] WingRightNames = { "Wing_R", "ThemeWing_R" };
        private static readonly string[] FinNames = { "SuppressorFin", "ThemeFin", "Fin" };
        private static readonly string[] HaloNames =
            { "Halo", "ThemeHalo", "CylinderHalo", "OrbitRing" };

        private static readonly int EmissionColorId =
            Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionIntensityId =
            Shader.PropertyToID("_ViewmodelEmissionIntensity");

        // Original theme colours, replaced wholesale when ViewmodelConfig
        // is handed over. Presentation only.
        [SerializeField] private Color[] _themeColours =
        {
            new Color(1f, 0.78f, 0.28f),   // Vandal gold
            new Color(1f, 0.62f, 0.82f),   // Phantom pink
            new Color(0.25f, 0.85f, 1f),   // Operator cyan
            new Color(0.72f, 0.52f, 1f),   // Ghost violet
            new Color(1f, 0.85f, 0.20f),   // Sheriff yellow
            new Color(0.65f, 0.40f, 1f)    // knife violet
        };
        [SerializeField] private float[] _emissionIntensity = { 1f, 1f, 1f, 1f, 1f, 1f };
        // Serialised presentation: the editor builder hands these over
        // once, and a scene save must not silently revert them to code
        // defaults (the first integration pass caught exactly that).
        [SerializeField] private ViewmodelMotionTuning _tuning =
            ViewmodelMotionTuning.Default;
        [SerializeField] private ViewmodelEffectLimits _effectLimits =
            ViewmodelEffectLimits.Default;
        [SerializeField] private Color _gloveBaseColour = Color.white;

        /// <summary>Named parts with their imported rest transforms, so an
        /// offset is from the part's own pivot, never an assumed origin.</summary>
        private sealed class PartSet
        {
            public Transform[] Parts = new Transform[0];
            public Vector3[] Positions = new Vector3[0];
            public Quaternion[] Rotations = new Quaternion[0];

            public void Set(Vector3 offset)
            {
                for (int i = 0; i < Parts.Length; i++)
                    Parts[i].localPosition = Positions[i] + offset;
            }

            public void SetEuler(Vector3 euler)
            {
                // Euler is authored in weapon (parent) space: +Z is the
                // barrel. Imported FBX part rest rotations carry Unity's
                // 270-degree X axis conversion (measured 2026-12-16), so
                // Rotations * turn would spin a cylinder about parent Y.
                Quaternion turn = Quaternion.Euler(euler);
                for (int i = 0; i < Parts.Length; i++)
                    Parts[i].localRotation = turn * Rotations[i];
            }

            public void SetActive(bool active)
            {
                for (int i = 0; i < Parts.Length; i++)
                    if (Parts[i].gameObject.activeSelf != active)
                        Parts[i].gameObject.SetActive(active);
            }

            public void Reset()
            {
                for (int i = 0; i < Parts.Length; i++)
                {
                    Parts[i].localPosition = Positions[i];
                    Parts[i].localRotation = Rotations[i];
                }
                SetActive(true);
            }
        }

        private sealed class Painted
        {
            public Renderer Renderer;
            public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        }

        private Vector3[] _basePositions;
        private Quaternion[] _baseRotations;
        private Transform[][] _sockets;
        private PartSet[] _cycle, _magazine, _bolt, _cylinder, _hammer;
        private PartSet[] _wingLeft, _wingRight, _fin, _halo;
        private Transform[][] _handParts;
        private Transform[] _knifeFingers, _knifeThumb;
        private Transform[][] _knifeArmParts;
        private Painted[][] _emissionRenderers;
        private Painted[][] _gloveRenderers;
        private Painted[] _armRenderers = new Painted[0];
        private float[] _cycleTravel;
        private bool[] _boltRifle;
        private Transform _rightTarget, _leftTarget;
        private Transform _armsRoot;
        private Transform[] _markers;
        private bool _socketsVisible;
        private ViewmodelEffects _effects;
        private readonly ViewmodelMotionState _motion = new ViewmodelMotionState();

        private int _active = -1;
        private float _aimBlend;
        private bool _aiming;
        private bool _hiddenForScope;
        private bool _activeIsKnife;

        private float _equipRemaining, _equipDuration;
        private float _holsterRemaining, _holsterDuration;
        private float _reloadRemaining, _reloadDuration;
        private bool _reloadEmpty, _magazineDropped;
        private float _boltRemaining, _boltDuration;
        private bool _boltCasingOut;
        private float _swingRemaining, _swingDuration;
        private bool _swingHeavy, _swingSecond, _nextSwingSecond;
        private float _inspectRemaining, _inspectDuration;
        private float _fireRemaining, _fireDuration;
        private bool _viewerActive, _viewerRun, _viewerAds;
        private int _viewerSaved = -1;
        private bool _hasCombatSnapshot;
        private int _snapshotActionSequence = -1;
        private int _snapshotFireSequence = -1;
        private int _snapshotFireWeapon = -1;

        // External drive (first-person spectate): a cloned rig whose
        // state is fed frame by frame from the spectated team-mate.
        // Human input, motor, combat snapshot and aim presentation
        // never reach it; its timers still count down in StepExternal,
        // which the driver calls synchronously from LateUpdate so the
        // pose shown is this frame's state, not last frame's.
        private bool _externalDrive;
        private float _externalAimBlend;
        private float _externalSpeed;
        private bool _externalCrouching;
        private Vector2 _externalLookDelta;

        /// <summary>The pose shown this frame, for the arm rig (finger
        /// pose, IK weights) and the capture report.</summary>
        public ViewmodelPose CurrentPose { get; private set; }
        /// <summary>World rotation the right hand should hold when a
        /// clip parts it from the weapon (knife flip / inspect):
        /// hip rotation plus HandEuler, never the blade's spin.</summary>
        public Quaternion ActiveHandRotation { get; private set; }
        public float RightIkWeight { get { return CurrentPose.RightIkWeight; } }
        public float LeftIkWeight { get { return CurrentPose.LeftIkWeight; } }
        public int ActiveIndex { get { return _active; } }
        public Transform ActiveRoot
        {
            get { return _active >= 0 && _roots != null ? _roots[_active] : null; }
        }
        public bool IsInspecting { get { return _inspectRemaining > 0f; } }
        public bool ViewerActive { get { return _viewerActive; } }
        public ViewmodelEffects Effects { get { EnsureInitialized(); return _effects; } }
        public ViewmodelMotionTuning Tuning { get { return _tuning; } }

        public Transform Socket(int weapon, int socket)
        {
            EnsureInitialized();
            if (weapon < 0 || weapon >= _sockets.Length ||
                socket < 0 || socket >= SocketNames.Length)
                return null;
            return _sockets[weapon][socket];
        }

        public Transform CurrentSocket(int socket)
        {
            return _active >= 0 ? Socket(_active, socket) : null;
        }

        /// <summary>The Muzzle socket when the import has one, else the
        /// muzzle the old builder wired. EffectsPool's tracer starts
        /// here; the shot itself never does.</summary>
        public Transform CurrentMuzzle
        {
            get
            {
                if (_active < 0)
                    return transform;
                Transform socket = _sockets != null
                    ? _sockets[_active][SocketMuzzle] : null;
                if (socket != null)
                    return socket;
                return _muzzles != null && _active < _muzzles.Length &&
                    _muzzles[_active] != null ? _muzzles[_active] : transform;
            }
        }

        public bool TryGetTracerStart(out Vector3 world)
        {
            Transform muzzle = CurrentMuzzle;
            world = muzzle.position;
            return _active >= 0;
        }

        /// <summary>How far the gun itself has travelled into ADS, 0 to 1 -
        /// the rig's own blend, read by the HUD so the reticle fades on
        /// the gun's travel rather than a second timer. Zeroed by equip.</summary>
        public float AimBlend { get { return _aimBlend; } }

        private WeaponData Data
        {
            get
            {
                return _weapons != null && _active >= 0 &&
                    _active < _weapons.Length ? _weapons[_active] : null;
            }
        }

        public void Configure(InputSampler input, PlayerMotor motor, Transform[] roots,
            Transform[] muzzles, Vector3[] adsPositions)
        {
            _input = input;
            _motor = motor;
            _roots = roots;
            _muzzles = muzzles;
            _adsPositions = adsPositions;
        }

        /// <summary>What the rework adds, all optional and all replaceable
        /// by ViewmodelConfig values: settings, the six WeaponData assets
        /// in catalogue order, motion tuning, effect caps.</summary>
        public void ConfigurePresentation(GameSettings settings, WeaponData[] weapons,
            ViewmodelMotionTuning tuning, ViewmodelEffectLimits limits,
            Color gloveBaseColour)
        {
            if (_settings != null)
                _settings.ViewmodelPresentationChanged -= ApplySettings;
            _settings = settings;
            if (weapons != null)
                _weapons = weapons;
            if (tuning.SwayStiffness > 0f)
                _tuning = tuning;
            _effectLimits = limits;
            _gloveBaseColour = gloveBaseColour;
            // Editor time only stores the serialised values: building the
            // effect pools here would bake a duplicate pool into the scene
            // and the runtime would build its own beside it.
            if (!Application.isPlaying)
                return;
            EnsureInitialized();
            if (_effects != null)
                _effects.Configure(_effectLimits);
            if (_settings != null)
                _settings.ViewmodelPresentationChanged += ApplySettings;
            ApplySettings();
        }

        public void SetThemeColours(Color[] emission, float[] intensity)
        {
            if (emission != null && emission.Length > 0)
                _themeColours = emission;
            if (intensity != null && intensity.Length > 0)
                _emissionIntensity = intensity;
        }

        private void ApplySettings()
        {
            if (_effects != null && _settings != null)
                _effects.SetEnabled(true, _settings.ViewmodelThemeEffectsEnabled);
        }

        private bool ThemeOn
        {
            get { return _settings == null || _settings.ViewmodelThemeEffectsEnabled; }
        }

        private bool EmissionOn
        {
            get { return _settings == null || _settings.ViewmodelEmissionEnabled; }
        }

        private void Awake()
        {
            EnsureInitialized();
            if (_settings != null)
            {
                _settings.ViewmodelPresentationChanged += ApplySettings;
                ApplySettings();
            }
        }

        private void OnDestroy()
        {
            if (_settings != null)
                _settings.ViewmodelPresentationChanged -= ApplySettings;
        }

        private void EnsureInitialized()
        {
            if (_basePositions != null || _roots == null)
                return;
            AppendPatchV2FallbackRoots();
            int n = _roots.Length;
            _basePositions = new Vector3[n];
            _baseRotations = new Quaternion[n];
            _sockets = new Transform[n][];
            _cycle = new PartSet[n]; _magazine = new PartSet[n];
            _bolt = new PartSet[n]; _cylinder = new PartSet[n];
            _hammer = new PartSet[n]; _wingLeft = new PartSet[n];
            _wingRight = new PartSet[n]; _fin = new PartSet[n];
            _halo = new PartSet[n];
            _handParts = new Transform[n][];
            _knifeFingers = new Transform[n];
            _knifeThumb = new Transform[n];
            _knifeArmParts = new Transform[n][];
            _emissionRenderers = new Painted[n][];
            _gloveRenderers = new Painted[n][];
            _cycleTravel = new float[n];
            _boltRifle = new bool[n];
            for (int i = 0; i < n; i++)
            {
                _basePositions[i] = _roots[i].localPosition;
                _baseRotations[i] = _roots[i].localRotation;
                _sockets[i] = new Transform[SocketNames.Length];
                for (int s = 0; s < SocketNames.Length; s++)
                    _sockets[i][s] = FindDeep(_roots[i], SocketNames[s]);
                bool slide = FindDeep(_roots[i], "Slide") != null;
                _cycle[i] = Parts(_roots[i], slide ? SlidePartNames : CarrierPartNames);
                _cycleTravel[i] = slide ? 0.040f : 0.024f;
                bool magazine = FindDeep(_roots[i], "Magazine") != null ||
                                FindDeep(_roots[i], "MagazineCrystal") != null ||
                                FindDeep(_roots[i], "MagazineBaseplate") != null;
                _magazine[i] = magazine ? Parts(_roots[i], MagazinePartNames)
                    : new PartSet();
                _bolt[i] = Parts(_roots[i], BoltPartNames);
                _boltRifle[i] = FindDeep(_roots[i], "BoltHandle") != null ||
                                FindDeep(_roots[i], "Bolt") != null;
                _cylinder[i] = Parts(_roots[i], CylinderPartNames);
                _hammer[i] = Parts(_roots[i], HammerPartNames);
                _wingLeft[i] = Parts(_roots[i], WingLeftNames);
                _wingRight[i] = Parts(_roots[i], WingRightNames);
                _fin[i] = Parts(_roots[i], FinNames);
                _halo[i] = Parts(_roots[i], HaloNames);
                _handParts[i] = FindParts(_roots[i], HandPartNames);
                _knifeFingers[i] = _roots[i].Find("KnifeFingers");
                _knifeThumb[i] = _roots[i].Find("KnifeThumb");
                _knifeArmParts[i] = _knifeFingers[i] != null
                    ? FindParts(_roots[i], new[] { "Sleeves", "KnifeUpperArm" })
                    : new Transform[0];
                _emissionRenderers[i] = PaintedParts(_roots[i], true);
                _gloveRenderers[i] = PaintedParts(_roots[i], false);
                // Loud contract check (Codex P1): a missing movable or
                // socket name must never cache as a silently still set.
                string[] absent = i < 6
                    ? OriginalWeaponModels.MissingParts(_roots[i], i)
                    : new string[0];
                if (absent.Length > 0)
                    Debug.LogError("[Viewmodels] " + _roots[i].name +
                        " missing contract names: " +
                        string.Join(", ", absent));
                _roots[i].gameObject.SetActive(false);
            }
            // IK targets live with the arms, not a weapon: searched once
            // from this rig's own hierarchy, absent until the arm rig
            // builds them, and never looked up again in a frame.
            _rightTarget = FindDeep(transform, "RightHandTarget");
            _leftTarget = FindDeep(transform, "LeftHandTarget");
            // The shared glove arms are a sibling root, not a weapon root:
            // the Viewer's glove colour has to find them here or it paints
            // nothing at all.
            Transform arms = FindDeep(transform, "GloveArmsRoot");
            _armsRoot = arms;
            if (arms != null)
            {
                Renderer[] renderers =
                    arms.GetComponentsInChildren<Renderer>(true);
                _armRenderers = new Painted[renderers.Length];
                for (int i = 0; i < renderers.Length; i++)
                    _armRenderers[i] = new Painted { Renderer = renderers[i] };
            }
            Transform existingFx = transform.Find("ViewmodelEffects");
            GameObject fx = existingFx != null ? existingFx.gameObject
                : new GameObject("ViewmodelEffects");
            fx.layer = GameLayers.Viewmodel;
            if (existingFx == null)
                fx.transform.SetParent(transform, false);
            _effects = fx.GetComponent<ViewmodelEffects>()
                ?? fx.AddComponent<ViewmodelEffects>();
            _effects.Configure(_effectLimits);
            CurrentPose = ViewmodelPose.Rest;
        }

        /// <summary>Show one weapon and play its equip. Every timer from
        /// the previous weapon is dropped and its parts restored, so a
        /// switch mid-reload, mid-swing or mid-inspect can never resume
        /// half an action - and can never refill anything, because no
        /// timer here ever held ammunition.</summary>
        /// <summary>Stage 3: hide only the active gun, keep the shared
        /// glove arms, while the device viewmodel is in hand.</summary>
        public void SetGunVisible(bool visible)
        {
            EnsureInitialized();
            if (_active >= 0 && _roots != null && _active < _roots.Length &&
                _roots[_active] != null)
                _roots[_active].gameObject.SetActive(visible && !_hiddenForScope);
            if (_armsRoot != null) _armsRoot.gameObject.SetActive(!_hiddenForScope);
        }
        public Transform ArmsRoot { get { EnsureInitialized(); return _armsRoot; } }

        /// <summary>External drive on/off. While on, Update does
        /// nothing and StepExternal is the only way the pose moves;
        /// SyncCombatSnapshot and SetAimPresentation are refused, so
        /// the human controller can never write into a spectate rig
        /// even if a reference leaks.</summary>
        public void SetExternalDrive(bool external)
        {
            _externalDrive = external;
            if (external)
            {
                _hasCombatSnapshot = false;
                _viewerActive = false;
                _aiming = false;
                _aimBlend = 0f;
                _externalAimBlend = 0f;
                _externalSpeed = 0f;
                _externalCrouching = false;
                _externalLookDelta = Vector2.zero;
            }
        }

        public bool ExternalDrive { get { return _externalDrive; } }

        /// <summary>One frame of externally owned state: ADS travel
        /// (the spectated bot's own AimAmount, applied directly - the
        /// bot already eased it on AdsTime), ground speed and crouch
        /// for bob, and look travel in mouse counts for sway.</summary>
        public void SetExternalState(float aimBlend, float speed,
            bool crouching, Vector2 lookDeltaCounts)
        {
            _externalAimBlend = Mathf.Clamp01(aimBlend);
            _externalSpeed = Mathf.Max(0f, speed);
            _externalCrouching = crouching;
            _externalLookDelta = lookDeltaCounts;
        }

        /// <summary>Advance and apply one externally driven frame.
        /// The driver calls this from LateUpdate after placing the
        /// spectate camera, so weapon, hands and camera agree within
        /// the frame they are rendered.</summary>
        public void StepExternal(float dt)
        {
            if (!_externalDrive || _active < 0 || dt <= 0f)
                return;
            StepFrame(dt);
        }

        /// <summary>
        /// Clone this rig for first-person spectate: the same original
        /// weapon roots with their baked glove hands, under the same
        /// overlay camera and lights (no second camera - URP stacks
        /// name specific camera instances, and a cloned overlay camera
        /// would render nothing or double-draw). The clone is
        /// externally driven and starts hidden; the human rig's state
        /// is read, never written.
        ///
        /// Rest transforms are copied from this rig's caches, not
        /// recaptured from the clone: the human gun may be mid-ADS or
        /// mid-reload when the clone is built, and a clone that took
        /// that pose as its hip rest would sit wrong for the whole
        /// match. Part sets are rebuilt by name on the clone (same
        /// hierarchy, same order) and then handed this rig's rest
        /// positions/rotations.
        /// </summary>
        public WeaponViewmodels CloneForSpectate()
        {
            EnsureInitialized();
            Transform root = transform.Find("ViewmodelRoot");
            if (root == null || _roots == null || _basePositions == null)
                return null;
            GameObject host = new GameObject("Spectate Viewmodel");
            host.transform.SetParent(transform, false);
            host.layer = root.gameObject.layer;
            GameObject cloneRoot = Instantiate(root.gameObject,
                host.transform, false);
            cloneRoot.name = "ViewmodelRoot";
            // The human root's active state is not the clone's: if it
            // was hidden when cloned, the spectate hands would never
            // appear. Weapon roots start inactive (CopyRestStateFrom)
            // and SetActiveWeapon raises the right one.
            cloneRoot.SetActive(true);
            Transform[] roots = new Transform[_roots.Length];
            Transform[] muzzles = new Transform[_roots.Length];
            for (int i = 0; i < _roots.Length; i++)
            {
                roots[i] = ResolvePath(cloneRoot.transform,
                    RelativePath(root, _roots[i]));
                muzzles[i] = _muzzles != null && i < _muzzles.Length &&
                             _muzzles[i] != null
                    ? ResolvePath(cloneRoot.transform,
                        RelativePath(root, _muzzles[i]))
                    : null;
                if (roots[i] == null)
                {
                    Destroy(host);
                    return null;
                }
            }
            WeaponViewmodels rig = host.AddComponent<WeaponViewmodels>();
            rig.Configure(null, null, roots, muzzles, _adsPositions);
            rig.ConfigurePresentation(_settings, _weapons, _tuning,
                _effectLimits, _gloveBaseColour);
            rig.SetThemeColours(_themeColours, _emissionIntensity);
            rig.CopyRestStateFrom(this);
            rig.SetExternalDrive(true);
            host.SetActive(false);
            return rig;
        }

        private void CopyRestStateFrom(WeaponViewmodels source)
        {
            EnsureInitialized();
            if (_basePositions == null || source._basePositions == null)
                return;
            int n = Mathf.Min(_basePositions.Length,
                source._basePositions.Length);
            for (int i = 0; i < n; i++)
            {
                _basePositions[i] = source._basePositions[i];
                _baseRotations[i] = source._baseRotations[i];
                CopyPartRest(_cycle[i], source._cycle[i]);
                CopyPartRest(_magazine[i], source._magazine[i]);
                CopyPartRest(_bolt[i], source._bolt[i]);
                CopyPartRest(_cylinder[i], source._cylinder[i]);
                CopyPartRest(_hammer[i], source._hammer[i]);
                CopyPartRest(_wingLeft[i], source._wingLeft[i]);
                CopyPartRest(_wingRight[i], source._wingRight[i]);
                CopyPartRest(_fin[i], source._fin[i]);
                CopyPartRest(_halo[i], source._halo[i]);
                _cycleTravel[i] = source._cycleTravel[i];
                _boltRifle[i] = source._boltRifle[i];
                ResetParts(i);
                _roots[i].localPosition = _basePositions[i];
                _roots[i].localRotation = _baseRotations[i];
                _roots[i].gameObject.SetActive(false);
            }
            _active = -1;
            _hiddenForScope = false;
            CurrentPose = ViewmodelPose.Rest;
        }

        private static void CopyPartRest(PartSet target, PartSet source)
        {
            if (target == null || source == null) return;
            int n = Mathf.Min(target.Positions.Length,
                source.Positions.Length);
            for (int i = 0; i < n; i++)
            {
                target.Positions[i] = source.Positions[i];
                target.Rotations[i] = source.Rotations[i];
            }
        }

        /// <summary>Parent a procedural fallback root must hang
        /// from: the posed root's own parent (ViewmodelRoot), so
        /// CloneForSpectate's relative-path resolution finds it.
        /// Public as the regression-test seam for the b18 spectate
        /// hands/gun disappearance.</summary>
        public static Transform FallbackRootParent(Transform pose,
            Transform rig)
        {
            return pose != null && pose.parent != null
                ? pose.parent : rig;
        }

        /// <summary>Names from ancestor down to target, or null when
        /// target is not under ancestor (the exact failure that
        /// killed the b18 spectate clone). Public for tests.</summary>
        public static string[] RelativePath(Transform ancestor,
            Transform target)
        {
            if (ancestor == null || target == null) return null;
            List<string> names = new List<string>();
            Transform at = target;
            while (at != null && at != ancestor)
            {
                names.Add(at.name);
                at = at.parent;
            }
            if (at == null) return null;
            names.Reverse();
            return names.ToArray();
        }

        /// <summary>Walk a RelativePath back down a cloned
        /// hierarchy. Public for tests.</summary>
        public static Transform ResolvePath(Transform root, string[] path)
        {
            if (root == null || path == null) return null;
            Transform at = root;
            for (int i = 0; i < path.Length; i++)
            {
                at = at.Find(path[i]);
                if (at == null) return null;
            }
            return at;
        }

        public void SetActiveWeapon(int index, float equipTime, bool isKnife = false)
        {
            EnsureInitialized();
            if (_active >= 0)
            {
                ResetParts(_active);
                _roots[_active].gameObject.SetActive(false);
            }
            _active = index;
            ResetParts(_active);
            _hiddenForScope = false;
            if (_armsRoot != null)
                _armsRoot.gameObject.SetActive(true);
            _aiming = false;
            _aimBlend = 0f;
            _reloadRemaining = 0f;
            _boltRemaining = 0f;
            _swingRemaining = 0f;
            _inspectRemaining = 0f;
            _fireRemaining = 0f;
            _holsterRemaining = 0f;
            _viewerRun = false;
            _viewerAds = false;
            _motion.Reset();
            _activeIsKnife = isKnife;
            _swingSecond = false;
            _nextSwingSecond = false;
            _equipDuration = Mathf.Max(0.01f, equipTime);
            _equipRemaining = _equipDuration;
            _roots[_active].gameObject.SetActive(true);
        }

        /// <summary>One shot, presentation only: inspect dropped, recoil
        /// spring struck, additive Fire restarted (never stacked), flash
        /// and brass from the sockets. The revolver ejects nothing and
        /// the Operator's case leaves with the bolt, below.</summary>
        public void Kick(float strength)
        {
            _inspectRemaining = 0f;
            _motion.AddRecoil(strength);
            WeaponData data = Data;
            _fireDuration = data != null
                ? ViewmodelAnimationLogic.Duration(ViewmodelAnimationKind.Fire, data, _tuning)
                : 0.14f;
            _fireRemaining = _fireDuration;
            if (_active < 0 || _effects == null)
                return;
            bool suppressed = _active == ViewmodelAnimationLogic.Phantom ||
                              _active == ViewmodelAnimationLogic.Ghost;
            _effects.SpawnMuzzleFlash(CurrentMuzzle, ThemeColour(_active),
                strength, suppressed);
            if (_active != ViewmodelAnimationLogic.Sheriff &&
                _active != ViewmodelAnimationLogic.Operator)
                _effects.SpawnCasing(CurrentSocket(SocketEjectionPort));
            if (ThemeOn && _active == ViewmodelAnimationLogic.Ghost)
                _effects.SpawnThemeParticles(CurrentMuzzle, ThemeColour(_active), 3);
        }

        public void StartReload(float duration)
        {
            StartReload(duration, false);
        }

        /// <summary>Duration verbatim from the combat layer, tick rounding
        /// included. Empty changes the phases, never the seconds.</summary>
        public void StartReload(float duration, bool empty)
        {
            _inspectRemaining = 0f;
            _reloadEmpty = empty;
            _magazineDropped = false;
            _reloadDuration = Mathf.Max(0.01f, duration);
            _reloadRemaining = _reloadDuration;
        }

        public void CancelReload()
        {
            _reloadRemaining = 0f;
            if (_active >= 0 && _magazine != null)
                _magazine[_active].Reset();
        }

        /// <summary>The bolt across the shot interval when the asset is
        /// known (BoltTime remains the combat lockout); the caller's
        /// seconds otherwise.</summary>
        public void StartBolt(float duration)
        {
            WeaponData data = Data;
            _boltDuration = Mathf.Max(0.01f, data != null && data.BoltTime > 0f
                ? data.FireInterval : duration);
            _boltRemaining = _boltDuration;
            _boltCasingOut = false;
        }

        public bool SwingKnife(bool heavy)
        {
            _inspectRemaining = 0f;
            _swingHeavy = heavy;
            _swingSecond = !heavy && _nextSwingSecond;
            if (!heavy)
                _nextSwingSecond = !_nextSwingSecond;
            WeaponData data = Data;
            _swingDuration = data != null
                ? ViewmodelAnimationLogic.Duration(heavy
                    ? ViewmodelAnimationKind.KnifeHeavy
                    : ViewmodelAnimationKind.KnifeLight, data, _tuning)
                : heavy ? 0.8f : 0.4f;
            _swingRemaining = _swingDuration;
            if (_effects != null && _active >= 0)
            {
                Transform tip = CurrentSocket(SocketBladeTip);
                Vector3 centre = tip != null
                    ? transform.InverseTransformPoint(tip.position)
                    : _roots[_active].localPosition + new Vector3(-0.05f, 0.03f, 0f);
                _effects.SpawnKnifeTrail(centre, _swingSecond ? 160f : -20f,
                    heavy, ThemeColour(_active));
            }
            return _swingSecond;
        }

        /// <summary>Inspect, if nothing combat-shaped is in flight. The
        /// state layer decides whether the key means anything; this only
        /// refuses to paper over a reload or a swing, and any shot,
        /// switch, reload or swing drops it the same frame.</summary>
        public bool StartInspect()
        {
            if (_active < 0)
                return false;
            // Combat state already accepted it (or the Viewer asked):
            // presentation timers never veto that decision.
            _equipRemaining = 0f;
            _reloadRemaining = 0f;
            _swingRemaining = 0f;
            _boltRemaining = 0f;
            WeaponData data = Data;
            _inspectDuration = data != null
                ? ViewmodelAnimationLogic.Duration(ViewmodelAnimationKind.Inspect, data, _tuning)
                : _activeIsKnife ? _tuning.KnifeInspectSeconds : _tuning.InspectSeconds;
            _inspectRemaining = _inspectDuration;
            if (ThemeOn && _effects != null)
                _effects.SpawnThemeParticles(CurrentMuzzle, ThemeColour(_active), 6);
            return true;
        }

        /// <summary>128 Hz combat truth, handed over at the end of every
        /// controller tick. Outside the Viewer these values replace the
        /// presentation countdowns, so a slow render frame can show a
        /// pose late but cannot finish or prolong an action. Effects are
        /// still spawned by the explicit shot/reload calls.</summary>
        public void SyncCombatSnapshot(WeaponActionSnapshot snapshot)
        {
            if (_externalDrive || _viewerActive ||
                snapshot.WeaponIndex != _active)
                return;
            _hasCombatSnapshot = true;
            if (snapshot.ActionSequence != _snapshotActionSequence)
            {
                _snapshotActionSequence = snapshot.ActionSequence;
                if (snapshot.Action == WeaponActionKind.Reloading)
                    _magazineDropped = false;
            }
            if (snapshot.FireSequence != _snapshotFireSequence)
            {
                _snapshotFireSequence = snapshot.FireSequence;
                _snapshotFireWeapon = snapshot.WeaponIndex;
                _boltCasingOut = false;
            }
            _holsterRemaining = 0f;
            _equipRemaining = 0f;
            _reloadRemaining = 0f;
            _inspectRemaining = 0f;
            if (snapshot.Action == WeaponActionKind.Equipping)
            {
                _equipDuration = Mathf.Max(0.01f, snapshot.ActionDuration);
                _equipRemaining = snapshot.ActionRemaining;
            }
            else if (snapshot.Action == WeaponActionKind.Reloading)
            {
                _reloadDuration = Mathf.Max(0.01f, snapshot.ActionDuration);
                _reloadRemaining = snapshot.ActionRemaining;
                _reloadEmpty = snapshot.ReloadEmpty;
            }
            else if (snapshot.Action == WeaponActionKind.Inspecting)
            {
                _inspectDuration = Mathf.Max(0.01f, snapshot.ActionDuration);
                _inspectRemaining = snapshot.ActionRemaining;
            }
            WeaponData data = Data;
            _boltRemaining = 0f;
            if (data != null && data.BoltTime > 0f && snapshot.NextShotIn > 0f)
            {
                _boltDuration = Mathf.Max(0.01f, data.FireInterval);
                _boltRemaining = Mathf.Min(_boltDuration, snapshot.NextShotIn);
            }
            _fireRemaining = 0f;
            _swingRemaining = 0f;
            if (_snapshotFireWeapon == _active && data != null)
            {
                if (data.IsMelee)
                {
                    _swingHeavy = snapshot.LastAttackHeavy;
                    _swingDuration = ViewmodelAnimationLogic.Duration(
                        _swingHeavy ? ViewmodelAnimationKind.KnifeHeavy
                            : ViewmodelAnimationKind.KnifeLight, data, _tuning);
                    _swingRemaining = Mathf.Max(0f,
                        _swingDuration - snapshot.SecondsSinceFire);
                }
                else
                {
                    _fireDuration = ViewmodelAnimationLogic.Duration(
                        ViewmodelAnimationKind.Fire, data, _tuning);
                    _fireRemaining = Mathf.Max(0f,
                        _fireDuration - snapshot.SecondsSinceFire);
                }
            }
        }

        public void CancelInspect()
        {
            _inspectRemaining = 0f;
        }

        /// <summary>Every tick from the controller: ordinary ADS moves the
        /// gun to its configured position, the Operator scope hides it
        /// behind the overlay.</summary>
        public void SetAimPresentation(bool aiming, bool scoped)
        {
            if (_externalDrive || _viewerActive)
                return;
            _aiming = aiming && !scoped;
            if (aiming)
                _inspectRemaining = 0f;
            if (scoped == _hiddenForScope || _active < 0)
                return;
            _hiddenForScope = scoped;
            _roots[_active].gameObject.SetActive(!scoped);
            // The shared arms are a sibling, not a weapon child: a scope
            // that hid only the rifle left two sleeves in the lens.
            if (_armsRoot != null)
                _armsRoot.gameObject.SetActive(!scoped);
        }

        // ---- Viewer, isolated from combat ------------------------------
        // Opened only from the menu, on unscaled time, with combat aim
        // calls refused and every timer its own. Closing restores the
        // weapon that was out, already in hand. No state, ammunition or
        // score is reachable from here.

        public void BeginViewer()
        {
            EnsureInitialized();
            if (_viewerActive)
                return;
            _viewerActive = true;
            _viewerSaved = _active;
            if (_effects != null)
            {
                _effects.UseUnscaledTime = true;
                _effects.ClearAll();
            }
        }

        public void EndViewer()
        {
            if (!_viewerActive)
                return;
            _viewerActive = false;
            _viewerRun = false;
            _viewerAds = false;
            SetSocketsVisible(false);
            if (_effects != null)
            {
                _effects.UseUnscaledTime = false;
                _effects.ClearAll();
            }
            if (_viewerSaved >= 0)
                SetActiveWeapon(_viewerSaved, 0.01f,
                    _weapons != null && _viewerSaved < _weapons.Length &&
                    _weapons[_viewerSaved] != null && _weapons[_viewerSaved].IsMelee);
            _equipRemaining = 0f;
            _viewerSaved = -1;
        }

        public void ShowForViewer(int index)
        {
            if (!_viewerActive || _roots == null || index < 0 || index >= _roots.Length)
                return;
            bool knife = _weapons != null && index < _weapons.Length &&
                _weapons[index] != null ? _weapons[index].IsMelee
                : index == ViewmodelAnimationLogic.Knife;
            SetActiveWeapon(index, 0.01f, knife);
            _equipRemaining = 0f;
        }

        public void PlayViewerAnimation(ViewmodelAnimationKind kind)
        {
            if (!_viewerActive || _active < 0)
                return;
            WeaponData data = Data;
            _viewerRun = kind == ViewmodelAnimationKind.Run;
            // Has() already keeps the ADS button off a sidearm; a direct
            // call (the capture tools) is a no-op for one too.
            _viewerAds = kind == ViewmodelAnimationKind.Ads &&
                ViewmodelAnimationLogic.Has(_active, kind, data);
            _inspectRemaining = 0f;
            _holsterRemaining = 0f;
            switch (kind)
            {
                case ViewmodelAnimationKind.Equip:
                    _equipDuration = data != null ? data.EquipTime : 1f;
                    _equipRemaining = _equipDuration;
                    break;
                case ViewmodelAnimationKind.Holster:
                    _holsterDuration = data != null
                        ? ViewmodelAnimationLogic.Duration(kind, data, _tuning) : 0.3f;
                    _holsterRemaining = _holsterDuration;
                    break;
                case ViewmodelAnimationKind.Fire:
                    Kick(data != null ? data.ViewmodelKick : 1f);
                    break;
                case ViewmodelAnimationKind.Reload:
                    StartReload(data != null ? data.ReloadTime : 2f, false);
                    break;
                case ViewmodelAnimationKind.ReloadEmpty:
                    StartReload(data != null ? data.ReloadTime : 2f, true);
                    break;
                case ViewmodelAnimationKind.Bolt:
                    StartBolt(data != null ? data.BoltTime : 1.2f);
                    break;
                case ViewmodelAnimationKind.Inspect:
                    _equipRemaining = 0f;
                    StartInspect();
                    break;
                case ViewmodelAnimationKind.KnifeLight:
                    SwingKnife(false);
                    break;
                case ViewmodelAnimationKind.KnifeHeavy:
                    SwingKnife(true);
                    break;
            }
        }

        public void SetGloveColour(Color colour)
        {
            EnsureInitialized();
            // Vertex colour already carries the configured glove colour
            // and the shader multiplies _BaseColor into it, so the block
            // carries the ratio, not the absolute colour (which would
            // square the darkness). Cuff and trim tint along, in proportion.
            Color ratio = new Color(
                Ratio(colour.r, _gloveBaseColour.r),
                Ratio(colour.g, _gloveBaseColour.g),
                Ratio(colour.b, _gloveBaseColour.b), 1f);
            for (int i = 0; i < _armRenderers.Length; i++)
            {
                _armRenderers[i].Block.SetColor(BaseColorId, ratio);
                _armRenderers[i].Renderer.SetPropertyBlock(_armRenderers[i].Block);
            }
            for (int i = 0; i < _gloveRenderers.Length; i++)
                for (int j = 0; j < _gloveRenderers[i].Length; j++)
                {
                    Painted p = _gloveRenderers[i][j];
                    p.Block.SetColor(BaseColorId, ratio);
                    p.Renderer.SetPropertyBlock(p.Block);
                }
        }

        private static float Ratio(float wanted, float basis)
        {
            return basis > 0.001f ? Mathf.Clamp(wanted / basis, 0f, 8f) : 1f;
        }

        public void SetSocketsVisible(bool visible)
        {
            _socketsVisible = visible;
            if (visible && _markers == null)
            {
                _markers = new Transform[SocketNames.Length];
                for (int i = 0; i < _markers.Length; i++)
                {
                    GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    go.name = "SocketMarker_" + SocketNames[i];
                    go.layer = GameLayers.Viewmodel;
                    Destroy(go.GetComponent<Collider>());
                    go.transform.SetParent(transform, false);
                    go.transform.localScale = Vector3.one * 0.022f;
                    Renderer markerRenderer = go.GetComponent<Renderer>();
                    if (markerRenderer != null)
                        markerRenderer.material.color =
                            Color.HSVToRGB(i / (float)_markers.Length, 0.85f, 1f);
                    _markers[i] = go.transform;
                }
            }
            if (_markers != null)
                for (int i = 0; i < _markers.Length; i++)
                    _markers[i].gameObject.SetActive(false);
        }

        /// <summary>Patch-v2 weapons have no FBX yet. When the scene
        /// wired fewer roots than weapons (the shipped scene has
        /// seven), append an original procedural box model per missing
        /// patch-v2 weapon at its match index (7-12), posed like the
        /// rifle root, with the full socket contract. Existing roots
        /// are never touched, so the seven shipped presentations keep
        /// their indices and look.</summary>
        private void AppendPatchV2FallbackRoots()
        {
            if (_weapons == null || _roots.Length >= _weapons.Length)
                return;
            Transform[] roots = new Transform[_weapons.Length];
            System.Array.Copy(_roots, roots, _roots.Length);
            Transform pose = _roots.Length > 0 ? _roots[0] : transform;
            for (int i = _roots.Length; i < _weapons.Length; i++)
            {
                WeaponData weapon = _weapons[i];
                if (weapon == null || !WeaponIds.IsPatchV2(weapon.WeaponId))
                {
                    roots[i] = pose;
                    continue;
                }
                GameObject model = ProceduralWeaponFallback.Build(
                    weapon.WeaponId, GameLayers.Viewmodel);
                // b19 root-cause fix: the fallback root must live
                // under the SAME parent as the posed root
                // (ViewmodelRoot), not under the rig transform.
                // CloneForSpectate clones ViewmodelRoot and resolves
                // every root by relative path; a root outside it
                // resolved to null and the whole spectate clone was
                // destroyed - dead players saw no hands, no gun.
                model.transform.SetParent(
                    FallbackRootParent(pose, transform), false);
                model.transform.localPosition = pose.localPosition;
                model.transform.localRotation = pose.localRotation;
                roots[i] = model.transform;
            }
            _roots = roots;
        }

        private Color ThemeColour(int index)
        {
            if (index >= 0 && index < _themeColours.Length)
                return _themeColours[index];
            // Patch-v2 fallback theme colours (indices 7-12) until
            // ViewmodelConfig grows rows for them.
            if (_weapons != null && index >= 0 && index < _weapons.Length &&
                _weapons[index] != null)
                return ProceduralWeaponFallback.ThemeColour(
                    _weapons[index].WeaponId);
            return Color.white;
        }

        private void Update()
        {
            // An externally driven rig is stepped synchronously by
            // its driver in LateUpdate (StepExternal); running here
            // too would apply last frame's spectate state and then
            // double-advance the timers.
            if (_externalDrive)
                return;
            if (_active < 0 || (GameState.IsPaused && !_viewerActive))
                return;
            StepFrame(_viewerActive
                ? Time.unscaledDeltaTime : Time.deltaTime);
        }

        private void StepFrame(float dt)
        {
            if (_externalDrive || _viewerActive || !_hasCombatSnapshot)
            {
                _equipRemaining = Mathf.Max(0f, _equipRemaining - dt);
                _holsterRemaining = Mathf.Max(0f, _holsterRemaining - dt);
                _reloadRemaining = Mathf.Max(0f, _reloadRemaining - dt);
                _boltRemaining = Mathf.Max(0f, _boltRemaining - dt);
                _swingRemaining = Mathf.Max(0f, _swingRemaining - dt);
                _inspectRemaining = Mathf.Max(0f, _inspectRemaining - dt);
                _fireRemaining = Mathf.Max(0f, _fireRemaining - dt);
            }

            WeaponData data = Data;
            if (_externalDrive)
            {
                // The bot already eased AimAmount on AdsTime in its
                // combat tick; easing again here would lag the gun
                // behind the shot it is supposed to be showing.
                _aimBlend = _externalAimBlend;
            }
            else
            {
                float adsSeconds = data != null && data.AdsTime > 0f ? data.AdsTime : 0.16f;
                bool aiming = _viewerActive ? _viewerAds : _aiming;
                _aimBlend = Mathf.MoveTowards(_aimBlend, aiming ? 1f : 0f,
                    dt / Mathf.Max(0.01f, adsSeconds));
            }

            ViewmodelPose pose = BaseClip(data);
            if (_fireRemaining > 0f && _reloadRemaining <= 0f &&
                _holsterRemaining <= 0f)
                pose = ViewmodelPose.Add(pose, ViewmodelAnimationLogic.Sample(
                    _active, ViewmodelAnimationKind.Fire,
                    _fireDuration - _fireRemaining, data, _tuning, false,
                    _fireDuration));

            ViewmodelMotionInput input = new ViewmodelMotionInput();
            if (_externalDrive)
            {
                // The spectated bot's own travel: ground speed and
                // crouch from its actor, look travel converted to
                // mouse counts by the driver. Grounded is assumed -
                // bot airborne state is not exposed, and a landing
                // dip invented here would be worse than none.
                input.MouseDelta = _externalLookDelta;
                input.HorizontalSpeed = _externalSpeed;
                input.RunSpeed = 5f;
                input.Grounded = true;
                input.Crouching = _externalCrouching;
            }
            else if (!_viewerActive && _input != null && _motor != null)
            {
                input.MouseDelta = _input.MouseDelta;
                input.HorizontalSpeed = _motor.HorizontalSpeed;
                input.RunSpeed = _motor.CurrentRunSpeed;
                input.Grounded = _motor.IsGrounded;
                input.Crouching = _motor.IsCrouching;
                input.QuietWalk = _input.WalkHeld;
            }
            else
            {
                input.Grounded = true;
                input.RunSpeed = 5f;
            }
            input.AimBlend = _aimBlend;
            input.IsKnife = _activeIsKnife;
            ViewmodelPose motion = _motion.Step(dt, input, _tuning);
            if (_viewerRun)
                motion = ViewmodelPose.Add(motion, ViewmodelAnimationLogic.Sample(
                    _active, ViewmodelAnimationKind.Run, _motion.Seconds, data, _tuning));
            // Breathing lives in the motion layer; the Idle clip's own
            // breath would double it, so only its theme is taken there.
            pose = ViewmodelPose.Add(pose, motion);
            if (!ThemeOn)
                pose.Theme = new ViewmodelThemePose();
            CurrentPose = pose;

            SpawnTimedEffects();
            ApplyPose(pose);
        }

        private ViewmodelPose BaseClip(WeaponData data)
        {
            if (_holsterRemaining > 0f)
                return Sample(ViewmodelAnimationKind.Holster,
                    _holsterDuration - _holsterRemaining, data);
            if (_swingRemaining > 0f)
                return ViewmodelAnimationLogic.Sample(_active,
                    _swingHeavy ? ViewmodelAnimationKind.KnifeHeavy
                        : ViewmodelAnimationKind.KnifeLight,
                    _swingDuration - _swingRemaining, data, _tuning,
                    _swingSecond, _swingDuration);
            if (_reloadRemaining > 0f)
                return Sample(_reloadEmpty ? ViewmodelAnimationKind.ReloadEmpty
                    : ViewmodelAnimationKind.Reload,
                    _reloadDuration - _reloadRemaining, data);
            if (_boltRemaining > 0f)
                return Sample(ViewmodelAnimationKind.Bolt,
                    _boltDuration - _boltRemaining, data);
            if (_inspectRemaining > 0f)
                return Sample(ViewmodelAnimationKind.Inspect,
                    _inspectDuration - _inspectRemaining, data);
            if (_equipRemaining > 0f && _equipDuration > 0.05f)
                return Sample(ViewmodelAnimationKind.Equip,
                    _equipDuration - _equipRemaining, data);
            ViewmodelPose idle = Sample(ViewmodelAnimationKind.Idle,
                _motion.Seconds, data);
            idle.Position = Vector3.zero; // breath is the motion layer's
            idle.Euler = Vector3.zero;
            return idle;
        }

        private ViewmodelPose Sample(ViewmodelAnimationKind kind, float elapsed,
            WeaponData data)
        {
            // A clip handed a combat duration is sampled against that
            // duration, not the asset's: scale elapsed into the logic's
            // own length so tick rounding survives.
            float handed = kind == ViewmodelAnimationKind.Reload ||
                kind == ViewmodelAnimationKind.ReloadEmpty ? _reloadDuration
                : kind == ViewmodelAnimationKind.Equip ? _equipDuration
                : kind == ViewmodelAnimationKind.Bolt ? _boltDuration
                : kind == ViewmodelAnimationKind.Holster ? _holsterDuration
                : kind == ViewmodelAnimationKind.Inspect ? _inspectDuration : 0f;
            return ViewmodelAnimationLogic.Sample(_active, kind, elapsed,
                data, _tuning, false, handed);
        }

        private void SpawnTimedEffects()
        {
            if (_effects == null)
                return;
            if (_reloadRemaining > 0f && !_magazineDropped &&
                _reloadDuration > 0f &&
                1f - _reloadRemaining / _reloadDuration > 0.30f)
            {
                _magazineDropped = true;
                if (_active != ViewmodelAnimationLogic.Sheriff)
                    _effects.SpawnDroppedMagazine(CurrentSocket(SocketMagazine),
                        new Color(0.16f, 0.17f, 0.19f, 1f));
            }
            if (_boltRemaining > 0f && !_boltCasingOut && _boltDuration > 0f &&
                1f - _boltRemaining / _boltDuration > 0.30f)
            {
                _boltCasingOut = true;
                _effects.SpawnCasing(CurrentSocket(SocketEjectionPort));
            }
        }

        private void ApplyPose(ViewmodelPose pose)
        {
            float aim = ViewmodelAnimationLogic.Smooth(_aimBlend);
            Vector3 position = _adsPositions != null && _active < _adsPositions.Length
                ? Vector3.Lerp(_basePositions[_active], _adsPositions[_active], aim)
                : _basePositions[_active];
            Transform root = _roots[_active];
            root.localPosition = position + pose.Position;
            Quaternion rested = _activeIsKnife ? _baseRotations[_active]
                : Quaternion.Slerp(_baseRotations[_active], Quaternion.identity, aim);
            root.localRotation = Quaternion.Euler(0f, 0f, pose.SpinDegrees) *
                rested * Quaternion.Euler(pose.Euler);
            ActiveHandRotation = (root.parent != null
                    ? root.parent.rotation : Quaternion.identity) * rested *
                Quaternion.Euler(pose.HasHandEuler ? pose.HandEuler : pose.Euler);

            _cycle[_active].Set(new Vector3(0f, 0f,
                -pose.Cycle * _cycleTravel[_active]));
            float magTravel = MagazineTravelFor(_active);
            _magazine[_active].Set(new Vector3(0f,
                -magTravel * pose.MagazineOut, 0.028f * pose.MagazineOut));
            _magazine[_active].SetActive(pose.MagazineVisible);
            _bolt[_active].Set(new Vector3(0f, 0f, -0.082f * pose.Bolt));
            _cylinder[_active].Set(new Vector3(-0.030f * pose.CylinderOut, 0f, 0f));
            _cylinder[_active].SetEuler(new Vector3(0f, 0f, pose.CylinderDegrees));
            _hammer[_active].SetEuler(new Vector3(28f * pose.Hammer, 0f, 0f));
            _wingLeft[_active].SetEuler(new Vector3(0f, 0f, 42f * pose.Theme.Wing));
            _wingRight[_active].SetEuler(new Vector3(0f, 0f, -42f * pose.Theme.Wing));
            _fin[_active].SetEuler(new Vector3(pose.Theme.FinFlutter, 0f, 0f));
            _halo[_active].SetEuler(new Vector3(0f, 0f, pose.Theme.HaloDegrees));

            // Old procedural knife hand, where it still exists.
            if (_knifeFingers[_active] != null)
            {
                KnifeAnimationLogic.Pose knife = new KnifeAnimationLogic.Pose
                {
                    Euler = pose.Euler,
                    HandEuler = pose.HasHandEuler ? pose.HandEuler : pose.Euler,
                    FingerOpen = pose.FingerOpen
                };
                Transform[] hands = _handParts[_active];
                Quaternion hand = KnifeAnimationLogic.HandLocalRotation(knife);
                for (int i = 0; i < hands.Length; i++)
                    hands[i].localRotation = hand;
                KnifeAnimationLogic.ApplyHandGroups(_knifeFingers[_active],
                    _knifeThumb[_active], _knifeArmParts[_active], knife);
            }

            ApplyIkTargets(pose);
            ApplyEmission(pose);
            if (_socketsVisible && _markers != null)
                for (int i = 0; i < _markers.Length; i++)
                {
                    Transform socket = _sockets[_active][i];
                    _markers[i].gameObject.SetActive(socket != null);
                    if (socket != null)
                        _markers[i].position = socket.position;
                }
        }

        /// <summary>Target Transforms only, in Update. The constraints,
        /// hints and weights are GloveArmRig's; weights ride in
        /// CurrentPose.</summary>
        /// <summary>How far a magazine is pulled before the hidden swap.
        /// 145 mm (r7) sent a rifle magazine and the hand on it under
        /// the bottom of the screen; the pull only has to clear the
        /// well and read, the swap itself is out of sight.</summary>
        private float MagazineTravelFor(int index)
        {
            if (_boltRifle[index])
                return OperatorReloadLogic.MagazineTravel;
            return index == ViewmodelAnimationLogic.Ghost ? 0.080f : 0.095f;
        }

        private void ApplyIkTargets(ViewmodelPose pose)
        {
            if (_rightTarget != null)
            {
                Transform grip = CurrentSocket(SocketGrip) ??
                    CurrentSocket(SocketHandle);
                if (grip != null)
                {
                    _rightTarget.position = grip.position;
                    _rightTarget.rotation = grip.rotation;
                }
            }
            if (_leftTarget != null)
            {
                Transform fore = CurrentSocket(SocketForegrip);
                Transform magazine = CurrentSocket(SocketMagazine);
                if (fore != null && magazine != null)
                {
                    float t = Mathf.Clamp01(pose.LeftHandToMagazine);
                    // On the magazine body, travelling with it, not on
                    // the socket at the top of the well: the hand pulls
                    // the old one down and seats the fresh one.
                    Vector3 onMagazine = magazine.position +
                        _roots[_active].TransformDirection(new Vector3(-0.020f,
                            -0.040f - MagazineTravelFor(_active) *
                                pose.MagazineOut * 0.85f,
                            -0.038f + 0.020f * pose.MagazineOut));
                    _leftTarget.position = Vector3.Lerp(fore.position,
                        onMagazine, t);
                    _leftTarget.rotation = Quaternion.Slerp(fore.rotation,
                        magazine.rotation, t);
                }
                else if (fore != null)
                {
                    _leftTarget.position = fore.position;
                    _leftTarget.rotation = fore.rotation;
                }
            }
        }

        private void ApplyEmission(ViewmodelPose pose)
        {
            Painted[] painted = _emissionRenderers[_active];
            if (painted.Length == 0)
                return;
            float configured = _active < _emissionIntensity.Length
                ? _emissionIntensity[_active] : 1f;
            float intensity = EmissionOn
                ? configured * (1f + pose.Theme.EmissionBoost +
                    pose.Theme.GlowPulse * 0.6f + pose.Theme.BoltFlash * 0.5f) *
                    (_active == ViewmodelAnimationLogic.Operator
                        ? Mathf.Max(0.15f, pose.Theme.CircuitLit) : 1f)
                : 0f;
            Color colour = ThemeColour(_active) * intensity;
            for (int i = 0; i < painted.Length; i++)
            {
                painted[i].Block.SetColor(EmissionColorId, colour);
                painted[i].Block.SetFloat(EmissionIntensityId, intensity);
                painted[i].Renderer.SetPropertyBlock(painted[i].Block);
            }
        }

        private void ResetParts(int index)
        {
            _cycle[index].Reset();
            _magazine[index].Reset();
            _bolt[index].Reset();
            _cylinder[index].Reset();
            _hammer[index].Reset();
            _wingLeft[index].Reset();
            _wingRight[index].Reset();
            _fin[index].Reset();
            _halo[index].Reset();
            Transform[] hands = _handParts[index];
            for (int i = 0; i < hands.Length; i++)
                hands[i].localRotation = Quaternion.identity;
            if (_knifeFingers[index] != null)
                KnifeAnimationLogic.ApplyHandGroups(_knifeFingers[index],
                    _knifeThumb[index], _knifeArmParts[index],
                    KnifeAnimationLogic.Idle);
        }

        private static PartSet Parts(Transform root, string[] names)
        {
            List<Transform> found = new List<Transform>();
            for (int i = 0; i < names.Length; i++)
            {
                Transform part = FindDeep(root, names[i]);
                if (part != null && !found.Contains(part))
                    found.Add(part);
            }
            PartSet set = new PartSet { Parts = found.ToArray() };
            set.Positions = new Vector3[set.Parts.Length];
            set.Rotations = new Quaternion[set.Parts.Length];
            for (int i = 0; i < set.Parts.Length; i++)
            {
                set.Positions[i] = set.Parts[i].localPosition;
                set.Rotations[i] = set.Parts[i].localRotation;
            }
            return set;
        }

        private static Transform[] FindParts(Transform root, string[] names)
        {
            List<Transform> found = new List<Transform>();
            for (int i = 0; i < names.Length; i++)
            {
                Transform part = root.Find(names[i]);
                if (part != null)
                    found.Add(part);
            }
            return found.ToArray();
        }

        /// <summary>Depth-first by exact name, once at startup. Imported
        /// hierarchies nest; a frame never calls this.</summary>
        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null)
                return null;
            if (root.name == name)
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static Painted[] PaintedParts(Transform root, bool emission)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            List<Painted> found = new List<Painted>();
            for (int i = 0; i < renderers.Length; i++)
            {
                string name = renderers[i].gameObject.name;
                bool match = emission
                    ? name.Contains("Emission") || name.Contains("Glow") ||
                      name.Contains("Circuit") || name.Contains("Halo") ||
                      name.Contains("Orbit") ||
                      name.Contains("Neon")
                    : name.Contains("Glove");
                if (match)
                    found.Add(new Painted { Renderer = renderers[i] });
            }
            return found.ToArray();
        }
    }
    /// <summary>
    /// Original procedural low models for the patch-v2 weapons, which
    /// have no FBX: receiver / barrel / magazine / sight boxes sized
    /// and coloured per class (compact SMG, drum-fed heavy, scoped
    /// rifle), plus the full socket contract (Muzzle, EjectionPort,
    /// MagazineSocket, Grip, Foregrip, ADSPoint) so tracers, casings,
    /// reload part animation and hand IK find their names. Shared by
    /// the first-person rig and the third-person bot mount; the world
    /// drop clone uses the same geometry. This is a stand-in with
    /// honest silhouettes, not a claim of finished art - replace per
    /// weapon when Blender models exist, indices unchanged.
    /// </summary>
    public static class ProceduralWeaponFallback
    {
        private struct Spec
        {
            public float ReceiverLength, ReceiverHeight, BarrelLength;
            public float MagazineLength, SightHeight;
            public bool Drum, Scope, Suppressor, TwinBarrel;
            public Color Body, Accent;
        }

        private static Spec SpecFor(string weaponId)
        {
            switch (weaponId)
            {
                case WeaponIds.Stinger:
                    return new Spec { ReceiverLength = 0.34f, ReceiverHeight = 0.075f,
                        BarrelLength = 0.16f, MagazineLength = 0.17f, SightHeight = 0.035f,
                        Body = new Color(0.23f, 0.26f, 0.24f), Accent = new Color(0.85f, 0.45f, 0.2f) };
                case WeaponIds.Spectre:
                    return new Spec { ReceiverLength = 0.38f, ReceiverHeight = 0.08f,
                        BarrelLength = 0.2f, MagazineLength = 0.19f, SightHeight = 0.04f,
                        Suppressor = true,
                        Body = new Color(0.16f, 0.18f, 0.22f), Accent = new Color(0.35f, 0.75f, 0.8f) };
                case WeaponIds.Ares:
                    return new Spec { ReceiverLength = 0.46f, ReceiverHeight = 0.11f,
                        BarrelLength = 0.26f, MagazineLength = 0.14f, SightHeight = 0.045f,
                        Drum = true,
                        Body = new Color(0.28f, 0.25f, 0.2f), Accent = new Color(0.9f, 0.65f, 0.25f) };
                case WeaponIds.Odin:
                    return new Spec { ReceiverLength = 0.52f, ReceiverHeight = 0.12f,
                        BarrelLength = 0.3f, MagazineLength = 0.16f, SightHeight = 0.05f,
                        Drum = true,
                        Body = new Color(0.2f, 0.22f, 0.28f), Accent = new Color(0.55f, 0.4f, 0.95f) };
                case WeaponIds.Marshal:
                    return new Spec { ReceiverLength = 0.44f, ReceiverHeight = 0.07f,
                        BarrelLength = 0.34f, MagazineLength = 0.09f, SightHeight = 0.07f,
                        Scope = true,
                        Body = new Color(0.3f, 0.27f, 0.22f), Accent = new Color(0.4f, 0.85f, 0.55f) };
                case WeaponIds.Outlaw:
                    return new Spec { ReceiverLength = 0.46f, ReceiverHeight = 0.085f,
                        BarrelLength = 0.32f, MagazineLength = 0.07f, SightHeight = 0.07f,
                        Scope = true, TwinBarrel = true,
                        Body = new Color(0.25f, 0.2f, 0.24f), Accent = new Color(0.95f, 0.4f, 0.45f) };
                default:
                    return new Spec { ReceiverLength = 0.4f, ReceiverHeight = 0.09f,
                        BarrelLength = 0.24f, MagazineLength = 0.16f, SightHeight = 0.04f,
                        Body = new Color(0.25f, 0.27f, 0.3f), Accent = Color.white };
            }
        }

        public static Color ThemeColour(string weaponId)
        {
            return SpecFor(weaponId).Accent;
        }

        /// <summary>Build one model with its origin at the grip, +Z
        /// down the barrel (the rig's convention). Caller parents,
        /// poses and layers it; colliders are removed so a viewmodel
        /// or bot gun never grows a hitbox.</summary>
        public static GameObject Build(string weaponId, int layer)
        {
            Spec spec = SpecFor(weaponId);
            GameObject root = new GameObject(weaponId + "_Procedural");
            root.layer = layer;
            float half = spec.ReceiverLength * 0.5f;
            Box(root, layer, "Receiver", new Vector3(0f, 0.02f, half - 0.06f),
                new Vector3(0.045f, spec.ReceiverHeight, spec.ReceiverLength),
                spec.Body);
            Box(root, layer, "Handguard", new Vector3(0f, 0.015f,
                    half + spec.BarrelLength * 0.35f),
                new Vector3(0.04f, spec.ReceiverHeight * 0.8f,
                    spec.BarrelLength * 0.7f), spec.Body);
            float muzzleZ = half + spec.BarrelLength;
            if (spec.TwinBarrel)
            {
                Box(root, layer, "Barrel_L", new Vector3(-0.016f, 0.03f,
                        half + spec.BarrelLength * 0.5f),
                    new Vector3(0.02f, 0.02f, spec.BarrelLength), spec.Accent);
                Box(root, layer, "Barrel_R", new Vector3(0.016f, 0.03f,
                        half + spec.BarrelLength * 0.5f),
                    new Vector3(0.02f, 0.02f, spec.BarrelLength), spec.Accent);
            }
            else
            {
                Box(root, layer, "Barrel", new Vector3(0f, 0.03f,
                        half + spec.BarrelLength * 0.5f),
                    new Vector3(0.022f, 0.022f, spec.BarrelLength),
                    spec.Accent);
            }
            if (spec.Suppressor)
                Box(root, layer, "Suppressor", new Vector3(0f, 0.03f,
                        muzzleZ - 0.03f),
                    new Vector3(0.04f, 0.04f, 0.12f), spec.Body);
            if (spec.Drum)
                Box(root, layer, "Magazine", new Vector3(0f,
                        -spec.MagazineLength * 0.5f, half - 0.1f),
                    new Vector3(0.09f, spec.MagazineLength, 0.11f),
                    spec.Accent);
            else
                Box(root, layer, "Magazine", new Vector3(0f,
                        -spec.MagazineLength * 0.5f, half - 0.12f),
                    new Vector3(0.035f, spec.MagazineLength, 0.055f),
                    spec.Accent);
            Box(root, layer, "GripBody", new Vector3(0f, -0.07f, -0.02f),
                new Vector3(0.035f, 0.11f, 0.045f), spec.Body);
            Box(root, layer, "Stock", new Vector3(0f, 0.01f, -0.13f),
                new Vector3(0.04f, 0.09f, 0.16f), spec.Body);
            if (spec.Scope)
            {
                Box(root, layer, "Scope", new Vector3(0f,
                        0.02f + spec.ReceiverHeight * 0.5f + spec.SightHeight,
                        half - 0.08f),
                    new Vector3(0.035f, 0.035f, 0.2f), spec.Accent);
            }
            else
            {
                Box(root, layer, "RearSight", new Vector3(0f,
                        0.02f + spec.ReceiverHeight * 0.5f + spec.SightHeight * 0.5f,
                        0.02f),
                    new Vector3(0.03f, spec.SightHeight, 0.03f), spec.Accent);
                Box(root, layer, "FrontSight", new Vector3(0f,
                        0.02f + spec.ReceiverHeight * 0.5f + spec.SightHeight * 0.5f,
                        half + spec.BarrelLength * 0.6f),
                    new Vector3(0.02f, spec.SightHeight, 0.02f), spec.Accent);
            }
            Socket(root, "Muzzle", new Vector3(0f, 0.03f, muzzleZ));
            Socket(root, "EjectionPort", new Vector3(0.03f, 0.045f, half - 0.12f));
            Socket(root, "MagazineSocket",
                new Vector3(0f, -spec.MagazineLength, half - 0.12f));
            Socket(root, "Grip", new Vector3(0f, -0.05f, -0.02f));
            Socket(root, "Foregrip",
                new Vector3(0f, -0.04f, half + spec.BarrelLength * 0.3f));
            Socket(root, "ADSPoint", new Vector3(0f,
                0.02f + spec.ReceiverHeight * 0.5f + spec.SightHeight,
                half - 0.08f));
            return root;
        }

        private static void Box(GameObject root, int layer, string name,
            Vector3 position, Vector3 size, Color colour)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.layer = layer;
            part.transform.SetParent(root.transform, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            Collider collider = part.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);
            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
            {
                // Own material instance per part colour; six weapons x
                // a handful of parts, built once, never per frame.
                Material material = new Material(
                    Shader.Find("Universal Render Pipeline/Lit") ??
                    Shader.Find("Standard"));
                material.color = colour;
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private static void Socket(GameObject root, string name,
            Vector3 position)
        {
            // Exact contract name; part boxes use distinct names
            // (GripBody, Magazine) so FindDeep never matches a part
            // where a socket was asked for.
            GameObject socket = new GameObject(name);
            socket.transform.SetParent(root.transform, false);
            socket.transform.localPosition = position;
        }
    }

}
