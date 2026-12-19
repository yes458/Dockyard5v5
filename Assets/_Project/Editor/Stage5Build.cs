using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Stage 5 packaging on top of Stage4Build, not beside it. Setup,
    /// generated assets, validation and the scene list all stay owned by
    /// Stage4Build.SetupProject; this class reads the scene list back
    /// from EditorBuildSettings after setup instead of keeping a second
    /// copy that can drift.
    ///
    /// Identity, on purpose: companyName/productName are NOT touched
    /// here. Stage4Build keeps "FpsTraining" / "FPS Training Stage 3"
    /// because on Windows that pair locates PlayerPrefs
    /// (HKCU\Software\&lt;company&gt;\&lt;product&gt;) and persistentDataPath
    /// (%userprofile%\AppData\LocalLow\&lt;company&gt;\&lt;product&gt;). Renaming
    /// the product would orphan sensitivity, crosshair, bindings and
    /// history. The player-visible name lives in the localization tables
    /// (app.title) and the exe/folder names here; Unity 2022.3 has no
    /// public API to separate the standalone window title from
    /// productName, so the window title stays the internal name until a
    /// Win32 SetWindowText route is verified on the real machine. That
    /// is stated, not papered over.
    ///
    /// Batchmode entry points (two passes as always: SetupProject first
    /// on a fresh machine so Active Input Handling takes effect):
    ///   FpsTraining.EditorTools.Stage5Build.CheckIl2Cpp
    ///   FpsTraining.EditorTools.Stage5Build.BuildIl2CppSmoke
    ///   FpsTraining.EditorTools.Stage5Build.BuildDevelopment
    ///   FpsTraining.EditorTools.Stage5Build.BuildRelease
    ///   FpsTraining.EditorTools.Stage5Build.CollectShaderVariants
    /// Options: -stage5Output &lt;exe path&gt; -stage5Version 0.5.0
    ///   -stage5BuildNumber N -stage5Backend mono|il2cpp
    ///   -stage5RequireIl2cpp -stage5Zip -stage5CollectShaders
    ///   -stage5SkipSetup -stage5SkipAudit
    ///
    /// Per the plan review, IL2CPP is probed early (CheckIl2Cpp, then a
    /// Development smoke build) and Release is accepted on its own run;
    /// a Development result never stands in for Release. Default backend
    /// is Mono, the backend every previous stage actually shipped on.
    /// IL2CPP requested but the module missing: loud error in the log and
    /// build-info.txt, Mono fallback, unless -stage5RequireIl2cpp (the
    /// smoke entry point always requires it), which fails the run.
    /// </summary>
    public static class Stage5Build
    {
        private const string DefaultVersion = "0.5.0";
        private const string ExeName = "Dockyard5v5.exe";
        private const string BuildNumberFile = "Builds/stage5-build-number.txt";
        private const string VariantPath =
            "Assets/_Project/Resources/Stage5/ShaderVariants.shadervariants";

        [MenuItem("FpsTraining/Stage 5/Check IL2CPP Module")]
        public static void CheckIl2Cpp()
        {
            bool present;
            string report = Il2CppReport(out present);
            Debug.Log("[Stage5] IL2CPP check:\n" + report);
            string path = Path.Combine(Directory.GetCurrentDirectory(),
                "Tools", "stage5-il2cpp-check.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, report);
            if (Application.isBatchMode && !present &&
                AssetAudit.HasFlag("-stage5RequireIl2cpp"))
                EditorApplication.Exit(1);
        }

        /// <summary>Early probe from the plan review: IL2CPP Development
        /// build of the current project, before packaging polish. Fails
        /// outright when the module is missing - a Mono build here would
        /// prove nothing about stripping.</summary>
        [MenuItem("FpsTraining/Stage 5/Build IL2CPP Smoke (Development)")]
        public static void BuildIl2CppSmoke()
        {
            Build(true, "il2cpp", true, "Il2CppSmoke");
        }

        [MenuItem("FpsTraining/Stage 5/Build Development")]
        public static void BuildDevelopment()
        {
            Build(true, RequestedBackend(), RequireIl2Cpp(), "Development");
        }

        [MenuItem("FpsTraining/Stage 5/Build Release")]
        public static void BuildRelease()
        {
            Build(false, RequestedBackend(), RequireIl2Cpp(), "Release");
        }

        private static string RequestedBackend()
        {
            string value = AssetAudit.GetCommandLineValue("-stage5Backend");
            return string.IsNullOrEmpty(value)
                ? "mono" : value.ToLowerInvariant();
        }

        private static bool RequireIl2Cpp()
        {
            return AssetAudit.HasFlag("-stage5RequireIl2cpp");
        }

        private static void Build(bool development, string backend,
            bool requireIl2cpp, string label)
        {
            if (backend != "mono" && backend != "il2cpp")
                throw new InvalidOperationException(
                    "-stage5Backend must be mono or il2cpp, got: " + backend);

            string root = Directory.GetCurrentDirectory();
            if (!AssetAudit.HasFlag("-stage5SkipSetup"))
                Stage4Build.SetupProject();
            // After setup, never before: setup rewrites player settings.
            // Both are null-guarded inside and warn instead of failing a
            // build on a missing icon file or AudioManager.
            if (!Stage5Icon.Apply())
                Debug.LogWarning("[Stage5] app icon not applied; see " +
                                 "the Stage5Icon error above.");
            AudioStage5Setup.Apply();
            List<string> localizationProblems;
            if (!LocalizationCheck.Passes(out localizationProblems))
                throw new InvalidOperationException(
                    "[Stage5] Localization check failed, build refused:\n" +
                    string.Join("\n", localizationProblems.ToArray()));

            // Scene list: whatever setup just wrote. Range first is the
            // contract (it is the game that opens); refuse anything else.
            List<string> scenes = new List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
                if (scene.enabled)
                    scenes.Add(scene.path);
            if (scenes.Count == 0 ||
                !scenes[0].EndsWith("/Range.unity", StringComparison.Ordinal))
                throw new InvalidOperationException(
                    "[Stage5] EditorBuildSettings scene list is empty or " +
                    "Range is not first: " + string.Join(", ", scenes.ToArray()));

            string auditNote = "skipped (-stage5SkipAudit)";
            if (!AssetAudit.HasFlag("-stage5SkipAudit"))
            {
                string auditPath;
                int unrecorded = AssetAudit.Run(out auditPath);
                auditNote = unrecorded + " unrecorded (" + auditPath + ")";
                if (unrecorded > 0 && !development)
                    throw new InvalidOperationException(
                        "[Stage5] Release refused: " + auditNote +
                        ". Record the items in ASSET_LICENSES.md first.");
                if (unrecorded > 0)
                    Debug.LogWarning("[Stage5] Asset audit: " + auditNote);
            }

            if (AssetAudit.HasFlag("-stage5CollectShaders"))
                CollectShaderVariants();

            bool il2cppPresent;
            string il2cppReport = Il2CppReport(out il2cppPresent);
            string backendNote = backend;
            if (backend == "il2cpp" && !il2cppPresent)
            {
                string message = "[Stage5] IL2CPP requested but the " +
                    "Windows IL2CPP module was not found.\n" + il2cppReport;
                if (requireIl2cpp)
                {
                    Debug.LogError(message);
                    if (Application.isBatchMode)
                        EditorApplication.Exit(1);
                    throw new InvalidOperationException(message);
                }
                Debug.LogError(message +
                    "\n[Stage5] Falling back to Mono, recorded in build-info.txt.");
                backend = "mono";
                backendNote = "mono (IL2CPP requested, module missing)";
            }

            string version = AssetAudit.GetCommandLineValue("-stage5Version");
            if (string.IsNullOrEmpty(version))
                version = DefaultVersion;
            int buildNumber = NextBuildNumber(root);
            // b23: Application.version carries the build number
            // (0.5.0_b23) so the in-game update check can compare
            // against the GitHub Release tag v0.5.0-b23 and the
            // installer name Dockyard5v5-0.5.0_b23-Setup.exe.
            PlayerSettings.bundleVersion =
                version + "_b" + buildNumber;

            string output = AssetAudit.GetCommandLineValue("-stage5Output");
            if (string.IsNullOrEmpty(output))
            {
                output = Path.Combine(root, "Builds", "Stage5",
                    "Dockyard5v5-" + version + "_b" + buildNumber + "-" +
                    label + "-" + backend, ExeName);
            }
            string outputDir = Path.GetDirectoryName(Path.GetFullPath(output));
            Directory.CreateDirectory(outputDir);

            ScriptingImplementation previousBackend =
                PlayerSettings.GetScriptingBackend(BuildTargetGroup.Standalone);
            ManagedStrippingLevel previousStripping =
                PlayerSettings.GetManagedStrippingLevel(BuildTargetGroup.Standalone);
            BuildReport report;
            try
            {
                // After setup, because Stage4Build.ApplyPlayerSettings
                // writes Mono2x on every setup.
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone,
                    backend == "il2cpp"
                        ? ScriptingImplementation.IL2CPP
                        : ScriptingImplementation.Mono2x);
                if (backend == "il2cpp")
                {
                    // Low, plus the targeted Assets/link.xml. Higher
                    // stripping is a measured decision, not a default.
                    PlayerSettings.SetManagedStrippingLevel(
                        BuildTargetGroup.Standalone, ManagedStrippingLevel.Low);
                }

                BuildPlayerOptions options = new BuildPlayerOptions
                {
                    scenes = scenes.ToArray(),
                    locationPathName = output,
                    targetGroup = BuildTargetGroup.Standalone,
                    target = BuildTarget.StandaloneWindows64,
                    options = development
                        ? BuildOptions.Development
                        : BuildOptions.None
                };
                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(
                    BuildTargetGroup.Standalone, previousBackend);
                PlayerSettings.SetManagedStrippingLevel(
                    BuildTargetGroup.Standalone, previousStripping);
            }

            if (report.summary.result != BuildResult.Succeeded)
            {
                string message = "[Stage5] " + label + " build failed: " +
                    report.summary.result + " (" +
                    report.summary.totalErrors + " errors), backend " +
                    backendNote;
                Debug.LogError(message);
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                throw new InvalidOperationException(message);
            }

            CopyIfPresent(Path.Combine(root, "Packaging", "README.md"),
                Path.Combine(outputDir, "README.md"));
            CopyIfPresent(Path.Combine(root, "ASSET_LICENSES.md"),
                Path.Combine(outputDir, "ASSET_LICENSES.md"));

            StringBuilder info = new StringBuilder();
            info.AppendLine("Dockyard 5v5 build info");
            info.AppendLine("Version: " + version);
            info.AppendLine("Build number: " + buildNumber);
            info.AppendLine("Configuration: " + label +
                            (development ? " (Development)" : " (Release)"));
            info.AppendLine("Scripting backend: " + backendNote);
            info.AppendLine("Unity: " + Application.unityVersion);
            info.AppendLine("Built (UTC): " +
                            DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"));
            info.AppendLine("Internal identity (save location, do not " +
                            "rename): " + PlayerSettings.companyName + " / " +
                            PlayerSettings.productName);
            info.AppendLine("Scenes: " + string.Join(", ", scenes.ToArray()));
            info.AppendLine("Asset audit: " + auditNote);
            info.AppendLine("Build size bytes: " + report.summary.totalSize);
            info.AppendLine();
            info.AppendLine(il2cppReport);
            File.WriteAllText(Path.Combine(outputDir, "build-info.txt"),
                info.ToString());

            if (AssetAudit.HasFlag("-stage5Zip"))
                ZipOutput(outputDir);

            Debug.Log("[Stage5] " + label + " build succeeded: " + output +
                      " backend=" + backendNote + " version=" + version +
                      " build=" + buildNumber);
        }

        /// <summary>
        /// What can actually be checked from the Editor, no more:
        /// the Windows target is supported, a WindowsStandaloneSupport
        /// variation folder naming IL2CPP exists, the il2cpp compiler
        /// folder exists, and Visual Studio's installer probe is present.
        /// Whether the C++ workload and Windows SDK are really installed
        /// is only proven by BuildIl2CppSmoke succeeding; this report
        /// says so instead of claiming it.
        /// </summary>
        internal static string Il2CppReport(out bool modulePresent)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("IL2CPP availability (Editor-side check only)");
            sb.AppendLine("Unity: " + Application.unityVersion);
            bool target = BuildPipeline.IsBuildTargetSupported(
                BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            sb.AppendLine("StandaloneWindows64 supported: " + target);

            string contents = EditorApplication.applicationContentsPath;
            string support = Path.Combine(contents, "PlaybackEngines",
                "WindowsStandaloneSupport");
            sb.AppendLine("WindowsStandaloneSupport: " + support +
                          " exists=" + Directory.Exists(support));
            List<string> il2cppDirs = new List<string>();
            if (Directory.Exists(support))
            {
                foreach (string dir in Directory.GetDirectories(
                             support, "*", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(dir).ToLowerInvariant()
                            .Contains("il2cpp"))
                        il2cppDirs.Add(dir);
                }
            }
            sb.AppendLine("IL2CPP variation folders: " +
                (il2cppDirs.Count == 0
                    ? "none found"
                    : string.Join("; ", il2cppDirs.ToArray())));
            string compiler = Path.Combine(contents, "il2cpp");
            sb.AppendLine("il2cpp compiler folder: " + compiler +
                          " exists=" + Directory.Exists(compiler));

            string vswhere = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft Visual Studio", "Installer", "vswhere.exe");
            sb.AppendLine("Visual Studio installer probe (vswhere): " +
                          File.Exists(vswhere) +
                          " - presence only; C++ tools + Windows 10+ SDK " +
                          "are proven only by a successful IL2CPP build.");

            modulePresent = target && il2cppDirs.Count > 0 &&
                            Directory.Exists(compiler);
            sb.AppendLine("Module present (target + variation + compiler): " +
                          modulePresent);
            return sb.ToString();
        }

        /// <summary>
        /// Shader variant collection from what the project really uses:
        /// every material asset under Assets/_Project (shader + its
        /// keyword set), plus the bare shaders runtime code creates
        /// materials from by name (URP Lit/Unlit, Sprites/Default and the
        /// two original shaders - see the AssetAudit stripping surface).
        /// Pass types are tried and only accepted variants counted, so
        /// the log states what landed. Procedural runtime materials can
        /// still enable keywords no asset carries (per-quality URP
        /// keywords especially); first-entry frame spikes on the real
        /// machine are the evidence, WarmUp having been called is not.
        /// </summary>
        [MenuItem("FpsTraining/Stage 5/Collect Shader Variants")]
        public static void CollectShaderVariants()
        {
            ShaderVariantCollection collection = new ShaderVariantCollection();
            PassType[] passes =
            {
                PassType.ScriptableRenderPipeline,
                PassType.ScriptableRenderPipelineDefaultUnlit,
                PassType.ShadowCaster, PassType.Normal
            };
            int accepted = 0;
            int refused = 0;

            Action<Shader, string[]> add = (shader, keywords) =>
            {
                if (shader == null)
                    return;
                foreach (PassType pass in passes)
                {
                    try
                    {
                        if (collection.Add(new ShaderVariantCollection
                                .ShaderVariant(shader, pass, keywords)))
                            accepted++;
                        else
                            refused++;
                    }
                    catch (Exception)
                    {
                        refused++;
                    }
                }
            };

            foreach (string guid in AssetDatabase.FindAssets(
                         "t:Material", new[] { "Assets/_Project" }))
            {
                Material material = AssetDatabase.LoadAssetAtPath<Material>(
                    AssetDatabase.GUIDToAssetPath(guid));
                if (material != null)
                    add(material.shader, material.shaderKeywords);
            }
            string[] runtimeShaders =
            {
                "Universal Render Pipeline/Lit",
                "Universal Render Pipeline/Unlit",
                "Sprites/Default", "Skybox/Procedural",
                "FpsTraining/DockyardText",
                "FpsTraining/ViewmodelVertexColor"
            };
            foreach (string name in runtimeShaders)
                add(Shader.Find(name), new string[0]);

            string dir = Path.GetDirectoryName(VariantPath);
            if (!AssetDatabase.IsValidFolder(dir.Replace('\\', '/')))
            {
                Directory.CreateDirectory(dir);
                AssetDatabase.Refresh();
            }
            ShaderVariantCollection existing =
                AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(VariantPath);
            if (existing != null)
                AssetDatabase.DeleteAsset(VariantPath);
            AssetDatabase.CreateAsset(collection, VariantPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Stage5] Shader variants: " + collection.shaderCount +
                      " shaders, " + collection.variantCount +
                      " variants (" + accepted + " accepted, " + refused +
                      " refused pass/keyword tries) -> " + VariantPath);
        }

        private static int NextBuildNumber(string root)
        {
            string arg = AssetAudit.GetCommandLineValue("-stage5BuildNumber");
            int parsed;
            string path = Path.Combine(root, BuildNumberFile);
            if (!string.IsNullOrEmpty(arg) && int.TryParse(arg, out parsed))
            {
                // Persist it too, or the next unflagged build reads the
                // stale counter and can overwrite this build's folder.
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, parsed.ToString());
                return parsed;
            }
            int current = 0;
            if (File.Exists(path))
                int.TryParse(File.ReadAllText(path).Trim(), out current);
            current++;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, current.ToString());
            return current;
        }

        private static void CopyIfPresent(string from, string to)
        {
            if (File.Exists(from))
                File.Copy(from, to, true);
            else
                Debug.LogWarning("[Stage5] Packaging file missing, not " +
                                 "copied: " + from);
        }

        /// <summary>Windows-only convenience: PowerShell Compress-Archive,
        /// which ships with Windows 10/11. The standalone script
        /// Tools/packaging/make-zip.ps1 does the same outside Unity.</summary>
        private static void ZipOutput(string outputDir)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
            {
                Debug.LogWarning("[Stage5] -stage5Zip needs the Windows " +
                                 "Editor; folder left unzipped: " + outputDir);
                return;
            }
            string zip = outputDir.TrimEnd('\\', '/') + ".zip";
            string command = "Compress-Archive -Force -Path '" +
                outputDir.Replace("'", "''") + "\\*' -DestinationPath '" +
                zip.Replace("'", "''") + "'";
            ProcessStartInfo start = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -Command \"" + command + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            using (Process process = Process.Start(start))
            {
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0 || !File.Exists(zip))
                    throw new InvalidOperationException(
                        "[Stage5] Compress-Archive failed (" +
                        process.ExitCode + "): " + error);
            }
            Debug.Log("[Stage5] Zipped: " + zip);
        }
    }
}
