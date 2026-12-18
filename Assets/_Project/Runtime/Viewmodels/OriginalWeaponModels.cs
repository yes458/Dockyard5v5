using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Catalogue of the original models (2026-12-16 visual rework: first person is the restored C# procedural geometry in ViewmodelBuilder; FBX remains only as third-person low models and unused files): where the FBXs live, what
    /// parts and sockets each must carry, and the script-data triangle counts
    /// the import is checked against. Geometry is not in C#; it is in
    /// Tools/blender/viewmodel_model_data.py and the exported FBX.
    ///
    /// 2026-12-16 status: Blender's official download answered the cloud
    /// with HTTP 403 and was never retried; the FBXs were exported the same
    /// night by the Ubuntu apt repository's Blender 4.0.2, isolated in the
    /// cloud, and re-import verified (Tools/blender/output/fbx-verify.json).
    /// Unity has not imported them yet. A missing file is still reported as
    /// missing, never replaced by procedural C# geometry.
    /// </summary>
    public static class OriginalWeaponModels
    {
        public const string ViewmodelFolder = "Assets/_Project/Models/Viewmodels";
        public const string ThirdPersonResourceFolder = "ViewmodelTP";
        public const string ArmsId = "GloveArms";

        /// <summary>Script-data counts (PreviewChecks counts.json). Unity
        /// re-measures after import; a difference is an import finding.</summary>
        public static readonly int[] ScriptTriangles =
            { 7612, 7992, 7996, 4352, 7544, 3992 };
        public const int ArmsScriptTriangles = 4968;
        public static readonly int[] ThirdPersonScriptTriangles =
            { 760, 856, 1084, 1184, 1336, 948 };
        /// <summary>Script-data material counts: lit + emission per gun,
        /// one flat material for the knife and the arms.</summary>
        public static readonly int[] ScriptMaterials = { 2, 2, 2, 2, 2, 1 };
        public static readonly int[] ThirdPersonScriptMaterials =
            { 2, 2, 2, 2, 2, 1 };
        public const int ArmsScriptMaterials = 1;

        /// <summary>ADS guard tops (local y, z), grip-based, mirrored from
        /// ADS_GUARDS in Tools/blender/viewmodel_model_data.py and held
        /// equal to it by Tools/viewmodel_cloud_check.py. Vandal order:
        /// rear housing, front ring, wings, butt. Phantom: charm, wings,
        /// front, saddle, butt. These are the tops that must stay down
        /// under the HUD shapes; ADSPoint aligns nothing.</summary>
        public static readonly Vector2[] VandalAdsTops =
        {
            new Vector2(0.088f, -0.160f), new Vector2(0.080f, 0.420f),
            new Vector2(0.075f, -0.005f), new Vector2(0.032f, -0.460f)
        };
        public static readonly Vector2[] PhantomAdsTops =
        {
            new Vector2(0.100f, 0.005f), new Vector2(0.089f, -0.045f),
            new Vector2(0.062f, 0.340f), new Vector2(0.080f, -0.160f),
            new Vector2(-0.009f, -0.452f)
        };
        /// <summary>The short Operator magazine, from the model data.</summary>
        public const float OperatorMagazineTopY = -0.058f;
        public const float OperatorMagazineBottomY = -0.129f;
        public const float OperatorGripBottomY = -0.198f;

        /// <summary>Movable parts per weapon, exact imported names. Glow
        /// children ride their part (SlideGlow under Slide and so on), so
        /// the animation rig's exact-name lookup moves the whole assembly.</summary>
        public static readonly string[][] MovableParts =
        {
            new[] { "BoltCarrier", "Magazine", "Trigger" },
            new[] { "BoltCarrier", "MagazineCrystal", "Trigger" },
            new[] { "BoltBody", "BoltHandle", "BoltKnob", "Magazine", "Trigger" },
            new[] { "Slide", "Hammer", "MagazineBaseplate", "Trigger" },
            new[] { "Cylinder", "CylinderFlutes", "CylinderChambers", "Hammer", "Trigger" },
            new[] { "BladeGold", "FingerRing", "KnifeFingers", "KnifeThumb" }
        };

        public static string ViewmodelPath(int index)
        {
            return ViewmodelFolder + "/" + ViewmodelConfig.WeaponIds[index] + ".fbx";
        }

        public static string ArmsPath()
        {
            return ViewmodelFolder + "/" + ArmsId + ".fbx";
        }

        public static string ThirdPersonResource(int index)
        {
            return ThirdPersonResourceFolder + "/" +
                   ViewmodelConfig.WeaponIds[index] + "_TP";
        }

        public static int IndexOf(string id)
        {
            for (int i = 0; i < ViewmodelConfig.WeaponIds.Length; i++)
                if (ViewmodelConfig.WeaponIds[i] == id)
                    return i;
            return -1;
        }

        /// <summary>Missing names in an imported hierarchy, for validation
        /// and the capture report. Empty means the contract held.</summary>
        public static string[] MissingParts(Transform root, int index)
        {
            System.Collections.Generic.List<string> missing =
                new System.Collections.Generic.List<string>();
            if (root == null)
                return new[] { "<no model>" };
            string[] wanted = MovableParts[index];
            for (int i = 0; i < wanted.Length; i++)
                if (WeaponViewmodels.FindDeep(root, wanted[i]) == null)
                    missing.Add(wanted[i]);
            for (int i = 0; i < ViewmodelConfig.SocketNames.Length; i++)
                if (WeaponViewmodels.FindDeep(root,
                        ViewmodelConfig.SocketNames[i]) == null)
                    missing.Add(ViewmodelConfig.SocketNames[i]);
            if (index == 5)
                for (int i = 0; i < ViewmodelConfig.KnifeSocketNames.Length; i++)
                    if (WeaponViewmodels.FindDeep(root,
                            ViewmodelConfig.KnifeSocketNames[i]) == null)
                        missing.Add(ViewmodelConfig.KnifeSocketNames[i]);
            return missing.ToArray();
        }
    }
}
