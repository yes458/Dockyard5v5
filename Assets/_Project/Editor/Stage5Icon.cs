using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Applies the original Dockyard app icon (Tools/generate_app_icon.py,
    /// Assets/_Project/Resources/Stage5/AppIcon-*.png) to the standalone
    /// player. Written cloud-side 2026-12-17 and NOT yet run: the laptop
    /// was off, so SetIcons, the sizes this Unity actually asks for, and
    /// the icon on the built exe are all real-machine checks. See
    /// Tools/stage5-icon-wiring-2026-12-17.md.
    ///
    /// Deliberately not called from anywhere yet: the integrator calls
    /// Apply() from Stage5Build.Build after SetupProject (Setup rewrites
    /// player settings, so icons applied before it may not survive), or
    /// runs the menu / batchmode entry once and verifies
    /// ProjectSettings keeps them.
    ///
    ///   Unity -batchmode -quit -projectPath . -executeMethod
    ///     FpsTraining.EditorTools.Stage5Icon.ApplyBatch
    /// </summary>
    public static class Stage5Icon
    {
        private static readonly int[] Available =
            { 1024, 512, 256, 128, 64, 48, 32, 16 };

        [MenuItem("FpsTraining/Stage 5/Apply App Icon")]
        public static void ApplyMenu()
        {
            Apply();
        }

        public static void ApplyBatch()
        {
            EditorApplication.Exit(Apply() ? 0 : 1);
        }

        public static bool Apply()
        {
            int[] sizes = PlayerSettings.GetIconSizes(
                NamedBuildTarget.Standalone, IconKind.Application);
            Texture2D[] icons = new Texture2D[sizes.Length];
            for (int i = 0; i < sizes.Length; i++)
            {
                int best = Available[0];
                for (int a = 0; a < Available.Length; a++)
                    if (Math.Abs(Available[a] - sizes[i]) <
                        Math.Abs(best - sizes[i]))
                        best = Available[a];
                string path = "Assets/_Project/Resources/Stage5/AppIcon-" +
                              best + ".png";
                icons[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (icons[i] == null)
                {
                    Debug.LogError("[Stage5Icon] missing " + path +
                        " (run Tools/generate_app_icon.py, then let " +
                        "Unity import); icons not changed.");
                    return false;
                }
                if (best != sizes[i])
                    Debug.LogWarning("[Stage5Icon] Unity asked for " +
                        sizes[i] + " px, nearest original is " + best +
                        " px; Unity will scale it.");
            }
            PlayerSettings.SetIcons(NamedBuildTarget.Standalone, icons,
                IconKind.Application);
            AssetDatabase.SaveAssets();
            Debug.Log("[Stage5Icon] applied " + sizes.Length +
                " icon sizes: " + string.Join(",", sizes) +
                ". Verify on the built exe, not just here.");
            return true;
        }
    }
}
