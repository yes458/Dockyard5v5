using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Licence / provenance audit for stage 5 packaging. Walks every file
    /// under Assets (skipping .meta) plus Packages/manifest.json and
    /// packages-lock.json, and classifies each one against the rules that
    /// mirror ASSET_LICENSES.md at the project root. Anything no rule
    /// covers is reported as UNRECORDED - never guessed, never silently
    /// waved through. Generated textures are matched by exact file name
    /// (not "any png in Textures/"), so an externally sourced image
    /// dropped into a generated folder still shows up unrecorded.
    ///
    /// The same run also prints the IL2CPP-stripping surface the plan
    /// review asked for up front: every Resources.Load, Shader.Find and
    /// reflection token in runtime code, so link.xml can stay targeted
    /// instead of preserve-everything.
    ///
    /// Batchmode:
    ///   Unity -batchmode -quit -projectPath . -executeMethod
    ///     FpsTraining.EditorTools.AssetAudit.RunBatch
    ///     [-assetAuditOutput &lt;path&gt;] [-assetAuditAllowUnrecorded]
    /// Default report: Tools/stage5-asset-audit.txt (project root).
    /// RunBatch exits 1 when unrecorded items exist, unless
    /// -assetAuditAllowUnrecorded is passed. The menu item never exits.
    /// </summary>
    public static class AssetAudit
    {
        private const string DefaultReport = "Tools/stage5-asset-audit.txt";

        // SceneTextures.cs output, exact names (58). Regenerate this list
        // only together with ASSET_LICENSES.md when SceneTextures changes.
        private static readonly HashSet<string> SceneTextureNames =
            new HashSet<string>
            {
                "Bark.png", "BarkGloss.png", "BarkNormal.png",
                "CamoUniform.png", "CamoUniformGloss.png", "CamoUniformNormal.png",
                "Clouds.png",
                "Concrete.png", "ConcreteGloss.png", "ConcreteNormal.png",
                "DarkNylon.png", "DarkNylonGloss.png", "DarkNylonNormal.png",
                "Earth.png", "EarthGloss.png", "EarthNormal.png",
                "Foliage.png", "FoliageGloss.png", "FoliageNormal.png",
                "GalvanisedSteel.png", "GalvanisedSteelGloss.png",
                "GalvanisedSteelNormal.png",
                "Grass.png", "GrassGloss.png", "GrassNormal.png",
                "Gravel.png", "GravelGloss.png", "GravelNormal.png",
                "MattePolymer.png", "MattePolymerGloss.png", "MattePolymerNormal.png",
                "MountainRock.png", "MountainRockGloss.png", "MountainRockNormal.png",
                "OrangePaint.png", "OrangePaintGloss.png", "OrangePaintNormal.png",
                "PaleCanvas.png", "PaleCanvasGloss.png", "PaleCanvasNormal.png",
                "RubberPanels.png", "RubberPanelsGloss.png", "RubberPanelsNormal.png",
                "RustCanvas.png", "RustCanvasGloss.png", "RustCanvasNormal.png",
                "SandbagCanvas.png", "SandbagCanvasGloss.png", "SandbagCanvasNormal.png",
                "Skin.png", "SkinGloss.png", "SkinNormal.png",
                "WhitePaint.png", "WhitePaintGloss.png", "WhitePaintNormal.png",
                "WoodPlanks.png", "WoodPlanksGloss.png", "WoodPlanksNormal.png"
            };

        // WeaponModelKit.cs output, exact names (15).
        private static readonly HashSet<string> ViewmodelTextureNames =
            new HashSet<string>
            {
                "VM_BrushedMetal_Base.png", "VM_BrushedMetal_Mask.png",
                "VM_BrushedMetal_Normal.png",
                "VM_FabricWeave_Base.png", "VM_FabricWeave_Mask.png",
                "VM_FabricWeave_Normal.png",
                "VM_GripCheckering_Base.png", "VM_GripCheckering_Mask.png",
                "VM_GripCheckering_Normal.png",
                "VM_PolymerStipple_Base.png", "VM_PolymerStipple_Mask.png",
                "VM_PolymerStipple_Normal.png",
                "VM_SkinDetail_Base.png", "VM_SkinDetail_Mask.png",
                "VM_SkinDetail_Normal.png"
            };

        // Tools/blender/build_viewmodels_bpy.py output, exact names (13).
        private static readonly HashSet<string> FbxNames = new HashSet<string>
        {
            "Vandal.fbx", "Phantom.fbx", "Operator.fbx", "Ghost.fbx",
            "Sheriff.fbx", "Knife.fbx", "GloveArms.fbx",
            "Vandal_TP.fbx", "Phantom_TP.fbx", "Operator_TP.fbx",
            "Ghost_TP.fbx", "Sheriff_TP.fbx", "Knife_TP.fbx"
        };

        private static readonly HashSet<string> SceneNames = new HashSet<string>
        {
            "Range.unity", "Dockyard_Main.unity", "Dockyard_Test.unity",
            "Movement_Range.unity", "Wallbang_Range.unity"
        };

        private static readonly HashSet<string> ShaderNames = new HashSet<string>
        {
            "DockyardText.shader", "ViewmodelVertexColor.shader"
        };

        // Packages recorded in ASSET_LICENSES.md. com.unity.modules.* are
        // engine modules and matched by prefix; everything else is exact,
        // so a new package fails the audit until it is recorded.
        private static readonly HashSet<string> KnownPackages =
            new HashSet<string>
            {
                "com.unity.animation.rigging", "com.unity.burst",
                "com.unity.ext.nunit", "com.unity.inputsystem",
                "com.unity.mathematics",
                "com.unity.render-pipelines.core",
                "com.unity.render-pipelines.universal",
                "com.unity.render-pipelines.universal-config",
                "com.unity.searcher", "com.unity.shadergraph",
                "com.unity.test-framework", "com.unity.ugui"
            };

        [MenuItem("FpsTraining/Asset Audit (Stage 5)")]
        public static void RunMenu()
        {
            string report;
            int unrecorded = Run(out report);
            Debug.Log("[AssetAudit] " + unrecorded +
                      " unrecorded item(s). Report: " + report);
        }

        public static void RunBatch()
        {
            string report;
            int unrecorded = Run(out report);
            Debug.Log("[AssetAudit] " + unrecorded +
                      " unrecorded item(s). Report: " + report);
            if (unrecorded > 0 && !HasFlag("-assetAuditAllowUnrecorded"))
                EditorApplication.Exit(1);
        }

        /// <summary>Runs the audit, writes the report file and returns the
        /// unrecorded count. Public so Stage5Build can gate a release.</summary>
        public static int Run(out string reportPath)
        {
            string root = Directory.GetCurrentDirectory();
            reportPath = GetCommandLineValue("-assetAuditOutput");
            if (string.IsNullOrEmpty(reportPath))
                reportPath = Path.Combine(root, DefaultReport);

            Dictionary<string, List<string>> byCategory =
                new Dictionary<string, List<string>>();
            List<string> warnings = new List<string>();

            string assetsDir = Path.Combine(root, "Assets");
            if (Directory.Exists(assetsDir))
            {
                string[] files = Directory.GetFiles(
                    assetsDir, "*", SearchOption.AllDirectories);
                Array.Sort(files, StringComparer.Ordinal);
                foreach (string file in files)
                {
                    if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                        continue;
                    string rel = Relative(root, file);
                    string category = Classify(rel, warnings);
                    Add(byCategory, category, rel);
                }
            }
            else
            {
                warnings.Add("Assets/ not found under " + root);
            }

            AuditPackages(root, byCategory, warnings);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Stage 5 asset audit");
            sb.AppendLine("Generated (UTC): " +
                          DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Rules mirror ASSET_LICENSES.md. UNRECORDED means " +
                          "no provenance rule covers the item; record it " +
                          "there and here, or remove it. Do not guess.");
            sb.AppendLine();

            int unrecorded = 0;
            List<string> categories = new List<string>(byCategory.Keys);
            categories.Sort(StringComparer.Ordinal);
            foreach (string category in categories)
            {
                List<string> items = byCategory[category];
                if (category == "UNRECORDED")
                    unrecorded = items.Count;
                sb.AppendLine("== " + category + " (" + items.Count + ")");
                foreach (string item in items)
                    sb.AppendLine("  " + item);
                sb.AppendLine();
            }
            if (!byCategory.ContainsKey("UNRECORDED"))
                sb.AppendLine("== UNRECORDED (0)\n");

            sb.AppendLine("== Warnings (" + warnings.Count + ")");
            foreach (string warning in warnings)
                sb.AppendLine("  " + warning);
            sb.AppendLine();

            AppendStrippingSurface(root, sb);
            sb.AppendLine("Unrecorded total: " + unrecorded);

            Directory.CreateDirectory(Path.GetDirectoryName(
                Path.GetFullPath(reportPath)));
            File.WriteAllText(reportPath, sb.ToString());
            return unrecorded;
        }

        private static string Classify(string rel, List<string> warnings)
        {
            string name = Path.GetFileName(rel);
            string ext = Path.GetExtension(rel).ToLowerInvariant();

            if (rel == "Assets/link.xml")
                return "Project config (targeted IL2CPP preservation)";
            if (rel == "Assets/UniversalRenderPipelineGlobalSettings.asset")
                return "Unity-generated URP global settings";
            if (rel.StartsWith("Assets/InitTestScene", StringComparison.Ordinal))
            {
                warnings.Add(rel + " is a Test Framework transient scene; " +
                             "it must not be in the build scene list.");
                return "Unity Test Framework transient (do not ship)";
            }
            if (!rel.StartsWith("Assets/_Project/", StringComparison.Ordinal))
                return "UNRECORDED";

            if (ext == ".cs" || ext == ".asmdef")
                return "Original project code";
            if (rel.StartsWith("Assets/_Project/Resources/Localization/",
                    StringComparison.Ordinal) && ext == ".json")
                return "Original localization tables";
            if (rel == "Assets/_Project/Resources/Stage5/AboutLicenses.txt")
                return "Original about-page licence text";
            if (rel == "Assets/_Project/Resources/Stage5/ShaderVariants.shadervariants")
                return "Generated shader variant collection (Stage5Build)";
            if (rel.StartsWith("Assets/_Project/Resources/Stage5/",
                    StringComparison.Ordinal) &&
                (name == "AppIcon-1024.png" || name == "AppIcon-512.png" ||
                 name == "AppIcon-256.png" || name == "AppIcon-128.png" ||
                 name == "AppIcon-64.png" || name == "AppIcon-48.png" ||
                 name == "AppIcon-32.png" || name == "AppIcon-16.png"))
                return "Original app icon (Tools/generate_app_icon.py)";
            if (rel.StartsWith("Assets/_Project/Resources/Shaders/",
                    StringComparison.Ordinal) && ShaderNames.Contains(name))
                return "Original shaders";
            if (ext == ".fbx" && FbxNames.Contains(name) &&
                (rel.StartsWith("Assets/_Project/Models/Viewmodels/",
                     StringComparison.Ordinal) ||
                 rel.StartsWith("Assets/_Project/Resources/ViewmodelTP/",
                     StringComparison.Ordinal)))
                return "Original Blender-scripted FBX (Tools/blender)";
            if (rel == "Assets/_Project/Maps/DockyardMinimap.png" ||
                rel == "Assets/_Project/Resources/Dockyard/DockyardMinimapBase.png")
                return "Generated minimap renders (DockyardSceneBuilder)";
            if (rel.StartsWith("Assets/_Project/Textures/",
                    StringComparison.Ordinal) && SceneTextureNames.Contains(name))
                return "Procedural textures (SceneTextures)";
            if (rel.StartsWith(
                    "Assets/_Project/Materials/WeaponViewmodels/Textures/",
                    StringComparison.Ordinal) &&
                ViewmodelTextureNames.Contains(name))
                return "Procedural textures (WeaponModelKit)";
            if (rel.StartsWith("Assets/_Project/Scenes/",
                    StringComparison.Ordinal) && SceneNames.Contains(name))
                return "Code-generated scenes (Stage4Build builders)";

            // Code-generated Unity YAML. The generator owns the folder;
            // a foreign binary in one of these still fails because only
            // .asset/.mat are accepted here.
            if ((ext == ".asset" || ext == ".mat") &&
                (rel.StartsWith("Assets/_Project/Config/", StringComparison.Ordinal) ||
                 rel.StartsWith("Assets/_Project/Settings/", StringComparison.Ordinal) ||
                 rel.StartsWith("Assets/_Project/Materials/", StringComparison.Ordinal) ||
                 rel.StartsWith("Assets/_Project/Meshes/", StringComparison.Ordinal) ||
                 rel.StartsWith("Assets/_Project/Maps/Generated/", StringComparison.Ordinal) ||
                 rel.StartsWith("Assets/_Project/Movement/Generated/", StringComparison.Ordinal) ||
                 rel.StartsWith("Assets/_Project/Models/Viewmodels/Generated/",
                     StringComparison.Ordinal) ||
                 rel.StartsWith("Assets/_Project/Resources/Tactical/",
                     StringComparison.Ordinal) ||
                 rel.StartsWith(
                     "Assets/_Project/Resources/SurfaceProfiles/",
                     StringComparison.Ordinal) ||
                 rel == "Assets/_Project/Resources/" +
                     "PenetrationConfig.asset"))
                return "Code-generated assets/materials (builders and catalogs)";

            return "UNRECORDED";
        }

        private static void AuditPackages(string root,
            Dictionary<string, List<string>> byCategory,
            List<string> warnings)
        {
            string[] files =
            {
                Path.Combine(root, "Packages", "manifest.json"),
                Path.Combine(root, "Packages", "packages-lock.json")
            };
            HashSet<string> seen = new HashSet<string>();
            foreach (string file in files)
            {
                if (!File.Exists(file))
                {
                    warnings.Add("Missing " + Relative(root, file));
                    continue;
                }
                // Package ids only; a full JSON parser buys nothing here
                // and JsonUtility cannot read arbitrary dictionaries.
                string text = File.ReadAllText(file);
                int i = 0;
                while ((i = text.IndexOf("\"com.unity.", i,
                           StringComparison.Ordinal)) >= 0)
                {
                    int start = i + 1;
                    int end = text.IndexOf('"', start);
                    if (end < 0)
                        break;
                    string id = text.Substring(start, end - start);
                    i = end + 1;
                    if (!seen.Add(id))
                        continue;
                    bool known = KnownPackages.Contains(id) ||
                        id.StartsWith("com.unity.modules.",
                            StringComparison.Ordinal);
                    Add(byCategory,
                        known ? "Unity packages (see ASSET_LICENSES.md)"
                              : "UNRECORDED",
                        "Packages: " + id);
                }
            }
        }

        /// <summary>IL2CPP stripping surface: string-based loads and
        /// reflection in runtime code. Editor and test code is listed
        /// separately because it never ships in the player.</summary>
        private static void AppendStrippingSurface(string root, StringBuilder sb)
        {
            string[] tokens =
            {
                "Resources.Load", "Shader.Find", "Type.GetType",
                "Activator.", "System.Reflection", "GetMethod(",
                "GetField(", "GetProperty(", "SendMessage",
                "JsonUtility.FromJson"
            };
            sb.AppendLine("== IL2CPP stripping surface (runtime code)");
            sb.AppendLine("  Review against Assets/link.xml; preserve only " +
                          "what is listed here, never everything.");
            string assetsDir = Path.Combine(root, "Assets");
            if (!Directory.Exists(assetsDir))
                return;
            string[] files = Directory.GetFiles(
                assetsDir, "*.cs", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string file in files)
            {
                string rel = Relative(root, file);
                if (rel.Contains("/Editor/") || rel.Contains("/Tests/"))
                    continue;
                string[] lines = File.ReadAllLines(file);
                for (int n = 0; n < lines.Length; n++)
                {
                    string line = lines[n].Trim();
                    if (line.StartsWith("//", StringComparison.Ordinal) ||
                        line.StartsWith("///", StringComparison.Ordinal) ||
                        line.StartsWith("*", StringComparison.Ordinal))
                        continue;
                    foreach (string token in tokens)
                    {
                        if (line.Contains(token))
                        {
                            sb.AppendLine("  " + rel + ":" + (n + 1) +
                                          "  " + line);
                            break;
                        }
                    }
                }
            }
            sb.AppendLine();
        }

        private static void Add(Dictionary<string, List<string>> map,
            string key, string value)
        {
            List<string> list;
            if (!map.TryGetValue(key, out list))
            {
                list = new List<string>();
                map[key] = list;
            }
            list.Add(value);
        }

        private static string Relative(string root, string path)
        {
            string full = Path.GetFullPath(path);
            string basePath = Path.GetFullPath(root);
            if (full.StartsWith(basePath, StringComparison.OrdinalIgnoreCase))
                full = full.Substring(basePath.Length)
                    .TrimStart(Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar);
            return full.Replace('\\', '/');
        }

        internal static bool HasFlag(string flag)
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg == flag)
                    return true;
            return false;
        }

        internal static string GetCommandLineValue(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == flag)
                    return args[i + 1];
            return null;
        }
    }
}
