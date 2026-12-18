using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>One named socket. The FBX empty is the modelling reference;
    /// this entry is the runtime authority, seeded once and never overwritten
    /// by a rebuild, so Inspector tuning survives (Codex hard list).</summary>
    [Serializable]
    public struct ViewmodelSocketData
    {
        public string Name;
        public Vector3 Position;
        public Vector3 Euler;
    }

    /// <summary>Finger pose as offsets from the modelled rest pose.
    /// JointEulers is 15 entries: Thumb, Index, Middle, Ring, Little, each
    /// 1..3, matching GloveArmRig.FingerBoneNames. The Blender rest pose is
    /// already curled round a grip / handguard, so these are the per-weapon
    /// difference, and FingerOpen from the animation pose scales them open.
    /// No Animator controller writes fingers, so nothing overwrites this.</summary>
    [Serializable]
    public struct FingerPoseData
    {
        public Vector3 WristEuler;
        public Vector3[] JointEulers;
        [Range(0f, 1.5f)] public float Curl;
    }

    [Serializable]
    public sealed class WeaponPresentationData
    {
        public string Id = "";
        [Header("Placement (grip origin, +Z muzzle, metres)")]
        public Vector3 HipPosition;
        public Vector3 HipEuler;
        /// <summary>The ADS authority. ADSPoint is a reference socket only;
        /// nothing aligns it to the crosshair and no rifle is lifted back
        /// under the HUD reticle it was accepted below.</summary>
        public Vector3 AdsPosition;
        [Header("Original theme colours (vertex-colour slots)")]
        public Color Primary = Color.gray;
        public Color Secondary = Color.gray;
        public Color Accent = Color.gray;
        public Color Dark = Color.black;
        public Color Light = Color.white;
        public Color Emission = Color.white;
        [Range(0f, 4f)] public float EmissionIntensity = 1.4f;
        [Header("Hands")]
        public FingerPoseData RightPose;
        public FingerPoseData LeftPose;
        /// <summary>Wrist relative to the Grip / Foregrip socket. The
        /// animation rig writes targets on the sockets; GloveArmRig adds
        /// these in Update, before the Animator evaluates.</summary>
        public Vector3 RightWristOffset;
        public Vector3 LeftWristOffset;
        public ViewmodelSocketData[] Sockets = new ViewmodelSocketData[0];

        public bool TryGetSocket(string name, out ViewmodelSocketData socket)
        {
            for (int i = 0; Sockets != null && i < Sockets.Length; i++)
                if (Sockets[i].Name == name)
                {
                    socket = Sockets[i];
                    return true;
                }
            socket = new ViewmodelSocketData { Name = name };
            return false;
        }

        public Color[] Palette(Color glove, Color cuff)
        {
            return new[]
            {
                Primary, Secondary, Accent, Dark, Light, Emission, glove, cuff
            };
        }
    }

    /// <summary>
    /// Presentation tuning for the Blender viewmodels, in catalogue order
    /// 0 Vandal, 1 Phantom, 2 Operator, 3 Ghost, 4 Sheriff, 5 Knife.
    /// Defaults are generated from Tools/blender/viewmodel_model_data.py, the
    /// same data the bpy script exports, and the software preview
    /// static-checks palette and ADS values against it. Combat numbers are
    /// not here and never will be: WeaponData is the only copy of those.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Viewmodel Config",
        fileName = "ViewmodelConfig")]
    public sealed class ViewmodelConfig : ScriptableObject
    {
        public static readonly string[] WeaponIds =
            { "Vandal", "Phantom", "Operator", "Ghost", "Sheriff", "Knife" };
        public static readonly string[] SocketNames =
        {
            "Muzzle", "EjectionPort", "MagazineSocket", "Grip", "Foregrip",
            "ADSPoint"
        };
        public static readonly string[] KnifeSocketNames =
            { "Blade_Tip", "Ring", "Handle" };

        public WeaponPresentationData[] Weapons = CreateDefaults();
        [Header("Glove arms (no skin)")]
        public Color GloveColor = Hex(0x2E3440);
        public Color CuffColor = Hex(0x51606E);
        public Vector3 RightElbowHint = new Vector3(0.45f, -0.60f, -0.15f);
        public Vector3 LeftElbowHint = new Vector3(-0.45f, -0.60f, 0.10f);
        [Header("Procedural motion and effects")]
        public ViewmodelMotionTuning Motion = ViewmodelMotionTuning.Default;
        public ViewmodelEffectLimits Effects = ViewmodelEffectLimits.Default;

        /// <summary>Repair order; placement/sockets are the geometry contract and
        /// always re-seeded (2026-12-16), colours/poses/motion kept. No PlayerPrefs.</summary>
        public void EnsureDefaults()
        {
            WeaponPresentationData[] defaults = CreateDefaults();
            if (Weapons == null || Weapons.Length != WeaponIds.Length)
            {
                List<WeaponPresentationData> kept =
                    new List<WeaponPresentationData>();
                if (Weapons != null)
                    kept.AddRange(Weapons);
                Weapons = new WeaponPresentationData[WeaponIds.Length];
                for (int i = 0; i < Weapons.Length; i++)
                {
                    Weapons[i] = kept.Find(w => w != null && w.Id == WeaponIds[i])
                        ?? defaults[i];
                }
            }
            for (int i = 0; i < Weapons.Length; i++)
            {
                if (Weapons[i] == null)
                    Weapons[i] = defaults[i];
                Weapons[i].Id = WeaponIds[i];
                List<ViewmodelSocketData> sockets =
                    new List<ViewmodelSocketData>(
                        Weapons[i].Sockets ?? new ViewmodelSocketData[0]);
                for (int s = 0; s < defaults[i].Sockets.Length; s++)
                {
                    ViewmodelSocketData existing;
                    if (!Weapons[i].TryGetSocket(defaults[i].Sockets[s].Name,
                            out existing))
                        sockets.Add(defaults[i].Sockets[s]);
                }
                Weapons[i].Sockets = sockets.ToArray();
                // 2026-12-16 visual rework: placement and sockets are the
                // procedural models' geometry contract, not tuning - the
                // serialized asset still carried the rejected FBX
                // placement, so they are always re-seeded. Colours, poses,
                // motion and effects stay as edited.
                Weapons[i].HipPosition = defaults[i].HipPosition;
                Weapons[i].HipEuler = defaults[i].HipEuler;
                Weapons[i].AdsPosition = defaults[i].AdsPosition;
                Weapons[i].Sockets = defaults[i].Sockets;
            }
            if (Motion.SwayStiffness <= 0f)
                Motion = ViewmodelMotionTuning.Default;
            if (Effects.DurationScale <= 0f)
                Effects = ViewmodelEffectLimits.Default;
        }

        public Color[] EmissionColours()
        {
            Color[] colours = new Color[Weapons.Length];
            for (int i = 0; i < Weapons.Length; i++)
                colours[i] = Weapons[i].Emission;
            return colours;
        }

        public float[] EmissionIntensities()
        {
            float[] values = new float[Weapons.Length];
            for (int i = 0; i < Weapons.Length; i++)
                values[i] = Weapons[i].EmissionIntensity;
            return values;
        }

        public static Color Hex(int rgb)
        {
            // Authored as sRGB hex in the model data; the project is linear.
            return new Color(((rgb >> 16) & 255) / 255f,
                ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f).linear;
        }

        private static ViewmodelSocketData Socket(string name, Vector3 position,
            Vector3 euler)
        {
            return new ViewmodelSocketData
                { Name = name, Position = position, Euler = euler };
        }

        private static FingerPoseData Pose(float curl, float indexOpen,
            Vector3 wrist)
        {
            // The modelled rest pose is already curled round grip and
            // handguard. Measured 2026-12-16 in Unity: per-joint X
            // offsets splayed the fingers into a claw (bone flex axes
            // are the exporter's, not X), so joints stay at rest and
            // only FingerOpen moves them, briefly, during knife work.
            return new FingerPoseData
                { WristEuler = wrist, JointEulers = new Vector3[15], Curl = curl };
        }

        private static FingerPoseData GripPose(float curl, bool triggerFinger)
        {
            return Pose(curl, triggerFinger ? 0.35f : 0f, Vector3.zero);
        }

        private static FingerPoseData ForegripPose(float curl)
        {
            return Pose(curl, 0f, Vector3.zero);
        }

        private static FingerPoseData SupportPose()
        {
            // Cupped under a pistol grip rather than round a handguard.
            return Pose(1f, 0f, Vector3.zero); // handguard curl under the grip
        }

        private static FingerPoseData KnifePose()
        {
            // Reverse grip, index through the ring; FingerOpen opens it.
            // The modelled hand curls round a near-vertical pistol grip
            // (fingers stacked down -Y); the knife handle runs +Z from
            // the ring, so the wrist turns -90 degrees about X to lay
            // that same curl along the handle, index at the ring and
            // little finger at the blade end (r7 had it unturned: flat
            // hand back to the eye, thumb and index splayed up).
            FingerPoseData pose = Pose(1f, 0f, new Vector3(-90f, 0f, 0f));
            // The trigger finger curls onto the handle instead of
            // pointing down a barrel that is not there.
            // Measured r1: the pistol-grip curl radius left the fingers
            // arched clear of the slimmer handle and the thumb out past
            // the ring. Every joint closes further (local -X is the
            // curl direction, confirmed by the r1 bone probes).
            float[][] curl =
            {
                new[] { -25f, -35f, -25f },   // thumb onto the handle
                new[] { -55f, -75f, -50f },   // index, through the ring
                new[] { -22f, -34f, -24f },
                new[] { -22f, -34f, -24f },
                new[] { -18f, -28f, -20f }
            };
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < 3; j++)
                    pose.JointEulers[f * 3 + j] =
                        new Vector3(curl[f][j], 0f, 0f);
            return pose;
        }

        public static WeaponPresentationData[] CreateDefaults()
        {
            return new[]
            {
                new WeaponPresentationData
                {
                    Id = "Vandal",
                    HipPosition = new Vector3(0.172f, -0.110f, 0.660f), HipEuler = new Vector3(-2.000f, -9.000f, 2.000f),
                    AdsPosition = new Vector3(0.000f, -0.178f, 0.800f),
                    Primary = Hex(0x2A2C33), Secondary = Hex(0xC9972F),
                    Accent = Hex(0x7A1E22), Dark = Hex(0x15161A),
                    Light = Hex(0xE8C877), Emission = Hex(0xE83828),
                    EmissionIntensity = 1.15f,
                    RightPose = GripPose(1f, true), LeftPose = ForegripPose(1f),
                    RightWristOffset = new Vector3(0.060f, -0.060f, -0.080f),
                    LeftWristOffset = new Vector3(-0.030f, -0.055f, -0.090f),
                    Sockets = new[]
                    {
                            Socket("Muzzle", new Vector3(0.000f, 0.020f, 0.680f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("EjectionPort", new Vector3(0.035f, 0.030f, 0.000f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("MagazineSocket", new Vector3(0.000f, -0.045f, 0.030f), new Vector3(8.000f, 0.000f, 0.000f)),
                            Socket("Grip", new Vector3(0.000f, -0.055f, -0.155f), new Vector3(15f, 0.000f, 0.000f)),
                            Socket("Foregrip", new Vector3(0.000f, -0.005f, 0.270f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("ADSPoint", new Vector3(0.000f, 0.088f, -0.160f), new Vector3(0.000f, 0.000f, 0.000f))
                    }
                },
                new WeaponPresentationData
                {
                    Id = "Phantom",
                    HipPosition = new Vector3(0.172f, -0.110f, 0.660f), HipEuler = new Vector3(-2.000f, -9.000f, 2.000f),
                    AdsPosition = new Vector3(0.000f, -0.172f, 0.820f),
                    Primary = Hex(0xE9E7F2), Secondary = Hex(0x8A7FA8),
                    Accent = Hex(0x5C4A80), Dark = Hex(0x4A4666),
                    Light = Hex(0xFFFFFF), Emission = Hex(0xB45CFF),
                    EmissionIntensity = 1.15f,
                    RightPose = GripPose(1f, true), LeftPose = ForegripPose(0.95f),
                    RightWristOffset = new Vector3(0.060f, -0.060f, -0.080f),
                    LeftWristOffset = new Vector3(-0.030f, -0.055f, -0.090f),
                    Sockets = new[]
                    {
                            Socket("Muzzle", new Vector3(0.000f, 0.020f, 0.690f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("EjectionPort", new Vector3(0.035f, 0.030f, 0.010f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("MagazineSocket", new Vector3(0.000f, -0.040f, 0.030f), new Vector3(6.000f, 0.000f, 0.000f)),
                            Socket("Grip", new Vector3(0.000f, -0.052f, -0.152f), new Vector3(17f, 0.000f, 0.000f)),
                            Socket("Foregrip", new Vector3(0.000f, 0.000f, 0.260f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("ADSPoint", new Vector3(0.000f, 0.100f, 0.005f), new Vector3(0.000f, 0.000f, 0.000f))
                    }
                },
                new WeaponPresentationData
                {
                    Id = "Operator",
                    HipPosition = new Vector3(0.179f, -0.114f, 0.700f), HipEuler = new Vector3(-2.000f, -8.000f, 2.000f),
                    AdsPosition = new Vector3(0.000f, -0.122f, 0.820f),
                    Primary = Hex(0xC8CCD2), Secondary = Hex(0x1E242E),
                    Accent = Hex(0x2A5A80), Dark = Hex(0x14181F),
                    Light = Hex(0x8FA3B5), Emission = Hex(0x3FA8E8),
                    EmissionIntensity = 1.15f,
                    RightPose = GripPose(1f, true), LeftPose = ForegripPose(0.9f),
                    RightWristOffset = new Vector3(0.060f, -0.060f, -0.080f),
                    LeftWristOffset = new Vector3(-0.030f, -0.055f, -0.090f),
                    Sockets = new[]
                    {
                            Socket("Muzzle", new Vector3(0.000f, 0.025f, 0.840f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("EjectionPort", new Vector3(0.040f, 0.030f, 0.020f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("MagazineSocket", new Vector3(0.000f, -0.058f, 0.050f), new Vector3(4.000f, 0.000f, 0.000f)),
                            Socket("Grip", new Vector3(0.000f, -0.058f, -0.175f), new Vector3(18f, 0.000f, 0.000f)),
                            Socket("Foregrip", new Vector3(0.000f, 0.002f, 0.300f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("ADSPoint", new Vector3(0.000f, 0.122f, 0.007f), new Vector3(0.000f, 0.000f, 0.000f))
                    }
                },
                new WeaponPresentationData
                {
                    Id = "Ghost",
                    HipPosition = new Vector3(0.126f, -0.094f, 0.550f), HipEuler = new Vector3(-2.000f, -7.000f, 2.000f),
                    AdsPosition = new Vector3(0.000f, -0.085f, 0.700f),
                    Primary = Hex(0x3A2E58), Secondary = Hex(0x4A3670),
                    Accent = Hex(0xD8BE8A), Dark = Hex(0x3B3358),
                    Light = Hex(0xFFFFFF), Emission = Hex(0x8B5CF0),
                    EmissionIntensity = 1.15f,
                    RightPose = GripPose(1f, true), LeftPose = SupportPose(),
                    RightWristOffset = new Vector3(0.060f, -0.060f, -0.080f),
                    LeftWristOffset = new Vector3(-0.030f, -0.055f, -0.090f),
                    Sockets = new[]
                    {
                            Socket("Muzzle", new Vector3(0.000f, 0.035f, 0.390f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("EjectionPort", new Vector3(0.020f, 0.040f, -0.020f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("MagazineSocket", new Vector3(0.000f, -0.150f, -0.100f), new Vector3(14f, 0.000f, 0.000f)),
                            Socket("Grip", new Vector3(0.000f, -0.015f, -0.085f), new Vector3(14f, 0.000f, 0.000f)),
                            Socket("Foregrip", new Vector3(0.000f, -0.040f, -0.060f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("ADSPoint", new Vector3(0.000f, 0.085f, -0.112f), new Vector3(0.000f, 0.000f, 0.000f))
                    }
                },
                new WeaponPresentationData
                {
                    Id = "Sheriff",
                    HipPosition = new Vector3(0.126f, -0.096f, 0.560f), HipEuler = new Vector3(-2.000f, -7.000f, 2.000f),
                    AdsPosition = new Vector3(0.000f, -0.095f, 0.700f),
                    Primary = Hex(0xD2D4D8), Secondary = Hex(0x33353D),
                    Accent = Hex(0xB08A3C), Dark = Hex(0x0E0F12),
                    Light = Hex(0x9AA0AC), Emission = Hex(0xE8B84C),
                    EmissionIntensity = 1.15f,
                    RightPose = GripPose(1.05f, true), LeftPose = SupportPose(),
                    RightWristOffset = new Vector3(0.060f, -0.060f, -0.080f),
                    LeftWristOffset = new Vector3(-0.030f, -0.055f, -0.090f),
                    Sockets = new[]
                    {
                            Socket("Muzzle", new Vector3(0.000f, 0.045f, 0.380f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("EjectionPort", new Vector3(0.030f, 0.016f, 0.000f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("MagazineSocket", new Vector3(0.000f, 0.016f, 0.000f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("Grip", new Vector3(0.000f, -0.045f, -0.095f), new Vector3(16f, 0.000f, 0.000f)),
                            Socket("Foregrip", new Vector3(0.000f, -0.060f, -0.070f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("ADSPoint", new Vector3(0.000f, 0.095f, -0.090f), new Vector3(0.000f, 0.000f, 0.000f))
                    }
                },
                new WeaponPresentationData
                {
                    Id = "Knife",
                    HipPosition = new Vector3(0.098f, -0.108f, 0.390f), HipEuler = new Vector3(-28f, 58f, 8.000f),
                    AdsPosition = new Vector3(0.098f, -0.108f, 0.390f),
                    Primary = Hex(0xE3E0D8), Secondary = Hex(0xC9972F),
                    Accent = Hex(0xB08A3C), Dark = Hex(0x1D122E),
                    Light = Hex(0xE8C877), Emission = Hex(0x5C9CE8),
                    EmissionIntensity = 1.15f,
                    RightPose = KnifePose(), LeftPose = SupportPose(),
                    RightWristOffset = new Vector3(0.050f, -0.088f, 0.058f),
                    LeftWristOffset = new Vector3(-0.030f, -0.055f, -0.090f),
                    Sockets = new[]
                    {
                            Socket("Muzzle", new Vector3(0.000f, 0.058f, 0.220f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("EjectionPort", new Vector3(0.000f, 0.000f, 0.000f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("MagazineSocket", new Vector3(0.000f, 0.000f, 0.000f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("Grip", new Vector3(0.000f, 0.000f, 0.000f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("Foregrip", new Vector3(0.000f, -0.006f, 0.060f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("ADSPoint", new Vector3(0.000f, 0.020f, 0.120f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("Blade_Tip", new Vector3(0.000f, 0.058f, 0.220f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("Ring", new Vector3(0.000f, 0.000f, 0.000f), new Vector3(0.000f, 0.000f, 0.000f)),
                            Socket("Handle", new Vector3(0.000f, -0.006f, 0.060f), new Vector3(0.000f, 0.000f, 0.000f))
                    }
                }            };
        }
    }
}
