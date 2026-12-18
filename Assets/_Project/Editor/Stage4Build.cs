using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;

namespace FpsTraining.EditorTools
{
    /// <summary>Assets the scene builder needs, created or loaded by Stage4Build.</summary>
    internal sealed class Stage3Assets
    {
        public MovementConfig Movement;
        public WeaponData[] Weapons;
        public WeaponData[] MatchWeapons;
        public MatchConfig MatchConfig;
        public EconomyConfig Economy;
        public BuyCatalog BuyCatalog;
        public SpikeConfig SpikeConfig;
        public TrainingConfig Training;
        public BotConfig Bots;
        public BotDifficultyPreset[] BotPresets;
        public ViewmodelConfig Viewmodels;
        public Material Floor;
        public Material Wall;
        public Material Accent;
        public Material Crate;
        public Material TargetBody;
        public Material TargetHead;
        public Material TargetDark;
        public Material Gunmetal;
        public Material GunLight;
        public Material GunAccent;
        public Material Blade;
        public Material Wood;
        public Material Tracer;
        public Material Decal;
        public Material BotBody;
        public Material BotGlow;
        public Material SphereTarget;
        public Material EnemyOutline;
        // The outdoor range and the people on it. Floor, Wall, Crate,
        // Accent, TargetBody, TargetHead and BotBody above are dressed by
        // SceneTextures too; TargetDark and the gun materials are not, so
        // the viewmodels keep exactly the surfaces they were tuned with.
        public Material Grass;
        public Material Earth;
        public Material Rubber;
        public Material Sandbag;
        public Material Steel;
        public Material WhitePaint;
        public Material Bark;
        public Material Foliage;
        public Material Mountain;
        public Material Vest;
        public Material Skin;
        public Material HardGear;
        public Material Clouds;
        public Material Skybox;
    }

    /// <summary>
    /// One entry point that turns this source-only checkout into a complete
    /// project: player/time settings, URP asset, generated textures and
    /// materials, ScriptableObject configs and the range scene are all
    /// generated in code. No hand-written scene YAML and no art files are
    /// checked in; the arenas themselves are modelled at startup
    /// (ArenaFactory), so the scene is lighting, sky and the player.
    ///
    /// Batchmode, two passes (the first pass switches Active Input Handling
    /// to the Input System package, which Unity only honours after a restart):
    ///   Unity -batchmode -quit -projectPath . -executeMethod FpsTraining.EditorTools.Stage4Build.SetupProject
    ///   Unity -batchmode -quit -projectPath . -executeMethod FpsTraining.EditorTools.Stage4Build.BuildWindows
    /// Optional: -buildOutput &lt;path to .exe&gt;
    ///
    /// SetupProject is idempotent but always regenerates the range scene, so
    /// manual scene edits are overwritten. Config assets and materials are
    /// reused when they already exist, so tuning in them survives.
    /// </summary>
    public static class Stage4Build
    {
        internal const string Root = "Assets/_Project";
        internal const string ScenePath = Root + "/Scenes/Range.unity";

        [MenuItem("FpsTraining/Setup Project (Stage 4)")]
        public static void SetupProject()
        {
            EnsureFolders();
            ApplyPlayerSettings();
            ApplyTimeSettings();
            ApplyAudioSettings();
            EnsureUrpAsset();
            ApplyLayerSettings();

            Stage3Assets assets = new Stage3Assets
            {
                Movement = LoadOrCreate<MovementConfig>(Root + "/Config/MovementConfig.asset"),
                Weapons = WeaponCatalog.CreateAll(Root),
                Training = LoadOrCreate<TrainingConfig>(Root + "/Config/TrainingConfig.asset"),
                Bots = BotCatalog.Config(Root),
                BotPresets = BotCatalog.Presets(Root),
                Viewmodels = LoadOrCreate<ViewmodelConfig>(Root + "/Config/ViewmodelConfig.asset"),
                Floor = Lit("Floor", new Color(0.23f, 0.26f, 0.30f), 0.15f),
                Wall = Lit("Wall", new Color(0.62f, 0.68f, 0.74f), 0.1f),
                Accent = Lit("Accent", new Color(0.05f, 0.55f, 0.52f), 0.3f),
                Crate = Lit("Crate", new Color(0.45f, 0.38f, 0.30f), 0.1f),
                TargetBody = Lit("TargetBody", new Color(0.85f, 0.32f, 0.22f), 0.25f),
                TargetHead = Lit("TargetHead", new Color(0.92f, 0.82f, 0.68f), 0.25f),
                TargetDark = Lit("TargetDark", new Color(0.13f, 0.14f, 0.17f), 0.2f),
                Gunmetal = Lit("Gunmetal", new Color(0.09f, 0.10f, 0.12f), 0.45f),
                GunLight = Lit("GunLight", new Color(0.32f, 0.35f, 0.40f), 0.5f),
                GunAccent = Lit("GunAccent", new Color(0.05f, 0.60f, 0.56f), 0.4f),
                Blade = Lit("Blade", new Color(0.72f, 0.78f, 0.85f), 0.85f),
                Wood = Lit("Wood", new Color(0.42f, 0.26f, 0.15f), 0.25f),
                Tracer = Unlit("Tracer", new Color(1f, 0.8f, 0.3f)),
                Decal = Unlit("ImpactDecal", new Color(0.04f, 0.04f, 0.05f)),
                BotBody = Lit("BotBody", new Color(0.15f, 0.17f, 0.22f), 0.45f),
                // Unlit on purpose: a bot's visor and a clicking target must
                // read at a glance whatever the lighting is doing.
                BotGlow = Unlit("BotGlow", new Color(0.1f, 0.95f, 1f)),
                SphereTarget = Unlit("SphereTarget", new Color(1f, 0.45f, 0.08f)),
                EnemyOutline = Unlit("EnemyOutline", new Color(1f, 0.04f, 0.04f)),
                // Fallback colours only: SceneTextures puts generated
                // albedo, normal and smoothness maps on all of these below.
                Grass = Lit("Grass", new Color(0.16f, 0.22f, 0.11f), 0.08f),
                Earth = Lit("Earth", new Color(0.20f, 0.20f, 0.12f), 0.08f),
                Rubber = Lit("Rubber", new Color(0.05f, 0.05f, 0.06f), 0.25f),
                Sandbag = Lit("Sandbag", new Color(0.32f, 0.28f, 0.19f), 0.1f),
                Steel = Lit("Steel", new Color(0.38f, 0.42f, 0.46f), 0.5f),
                WhitePaint = Lit("WhitePaint", new Color(0.72f, 0.71f, 0.67f), 0.35f),
                Bark = Lit("Bark", new Color(0.14f, 0.11f, 0.08f), 0.1f),
                Foliage = Lit("Foliage", new Color(0.07f, 0.13f, 0.06f), 0.15f),
                Mountain = Lit("Mountain", new Color(0.22f, 0.25f, 0.24f), 0.1f),
                Vest = Lit("Vest", new Color(0.06f, 0.06f, 0.07f), 0.25f),
                Skin = Lit("Skin", new Color(0.62f, 0.42f, 0.31f), 0.35f),
                HardGear = Lit("HardGear", new Color(0.07f, 0.07f, 0.09f), 0.4f),
                Clouds = Unlit("Clouds", Color.white)
            };
            // Seed only what is missing; Inspector sockets and colours
            // already tuned in the asset are never overwritten.
            assets.Viewmodels.EnsureDefaults();
            EditorUtility.SetDirty(assets.Viewmodels);
            // One-time migration of a pre-shared-motor MovementConfig:
            // fields that did not exist when it was serialised may load
            // as 0, and the crouch height / jump lockout changed meaning.
            assets.Movement.EnsureDefaults();
            EditorUtility.SetDirty(assets.Movement);
            ApplyGlowAndOutline(assets);
            // Every setup, for the same reason ApplyGlowAndOutline is: the
            // materials already exist on a machine that built an earlier
            // stage, and LoadOrCreateMaterial would hand back flat colours.
            // The PNGs themselves are only rewritten when their bytes
            // change, so this costs the noise, not a reimport.
            SceneTextures.Apply(assets);
            assets.Skybox = SceneTextures.Skybox();

            // Throws (and fails the batchmode run) if a weapon, the
            // accuracy model, a mode, the state machine or a difficulty
            // no longer behaves as designed.
            Stage2Validation.Validate(assets.Weapons);
            Stage3Validation.Validate(assets.Training);
            Stage4Validation.Validate();
            assets.MatchWeapons = WeaponCatalog.CreateMatchWeapons(Root);
            assets.MatchConfig = MatchCatalog.Config(Root);
            assets.Economy = MatchCatalog.Economy(Root, assets.MatchConfig);
            assets.BuyCatalog = MatchCatalog.Catalog(Root, assets.MatchConfig);
            assets.SpikeConfig = MatchCatalog.Spike(Root);
            MatchCatalog.Validate(assets.MatchConfig, assets.Economy, assets.BuyCatalog, assets.Weapons, assets.MatchWeapons);

            // The range first, in the exact order setup always used:
            // switching scenes unloads assets no open scene references
            // (verified on the laptop 2026-12-16 - building Dockyard
            // first left ViewmodelConfig a fake null), and the range
            // needs the whole Stage3Assets set. Dockyard needs only
            // the skybox, which it reloads if unloaded. Setup still
            // ends with the range open, as the captures that call
            // setup and then look for Systems and the player require.
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RangeSceneBuilder.Build(assets);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save generated scene to " + ScenePath);

            DockyardSceneBuilder.BuildAll(assets);
            MovementRangeSceneBuilder.BuildAll(assets);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // After all scene switches (its asset imports unloaded
            // ViewmodelConfig to a fake null mid-setup, measured 2026-12-16).
            // Stage-4 tactical assets: IO only, missing-only, no scene
            // or NavMesh (MapAnalyzer.RunBatch is the separate measuring
            // step and replaces the open scene, so it never runs here).
            // Loaded at runtime from Resources, so no Stage3Assets field
            // to go fake-null across the scene switches below.
            TacticalCatalogBuilder.EnsureCatalog(Root);

            // Range first - it is the game that opens; the Dockyard
            // and Movement_Range scenes ride along, and the exe's
            // copies of both are the lazy in-scene ones, not loads.
            // This list and BuildWindows' are the two that must agree.
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene(DockyardSceneBuilder.MainScenePath, true),
                new EditorBuildSettingsScene(DockyardSceneBuilder.TestScenePath, true),
                new EditorBuildSettingsScene(MovementRangeSceneBuilder.ScenePath, true)
            };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Stage4] Setup complete: " + ScenePath + ", " +
                DockyardSceneBuilder.MainScenePath + ", " +
                DockyardSceneBuilder.TestScenePath + ", " +
                MovementRangeSceneBuilder.ScenePath);
        }

        [MenuItem("FpsTraining/Build Windows x64 (Stage 4)")]
        public static void BuildWindows()
        {
            SetupProject();

            string output = GetCommandLineValue("-buildOutput");
            if (string.IsNullOrEmpty(output))
            {
                output = Path.Combine(Directory.GetCurrentDirectory(),
                    "Builds", "Windows", "FpsTrainingStage4.exe");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = new[]
                {
                    ScenePath,
                    DockyardSceneBuilder.MainScenePath,
                    DockyardSceneBuilder.TestScenePath,
                    MovementRangeSceneBuilder.ScenePath
                },
                locationPathName = output,
                targetGroup = BuildTargetGroup.Standalone,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                string message = "[Stage4] Build failed: " + report.summary.result +
                    " (" + report.summary.totalErrors + " errors)";
                Debug.LogError(message);
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                throw new InvalidOperationException(message);
            }
            Debug.Log("[Stage4] Build succeeded: " + output);
        }

        // ---- Settings -----------------------------------------------------------

        private static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "FpsTraining";
            // Deliberately still the stage-3 product name: company+product
            // decide PlayerPrefs and persistentDataPath on Windows, so
            // keeping them keeps sensitivity, crosshair, difficulty and
            // puts history.json beside them. Only the exe is Stage4.
            PlayerSettings.productName = "FPS Training Stage 3";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetApiCompatibilityLevel(BuildTargetGroup.Standalone,
                ApiCompatibilityLevel.NET_Standard);

            // Active Input Handling has no public API in 2022.3.
            // 0 = old Input Manager, 1 = Input System package, 2 = both.
            SerializedProperty inputHandler = FindProjectSetting(
                "ProjectSettings/ProjectSettings.asset", "activeInputHandler");
            if (inputHandler != null && inputHandler.intValue != 1)
            {
                inputHandler.intValue = 1;
                inputHandler.serializedObject.ApplyModifiedProperties();
                Debug.Log("[Stage4] Active Input Handling set to Input System package; " +
                          "restart the editor (or run the build as a second batchmode pass) before playing.");
            }
        }

        private static void ApplyLayerSettings()
        {
            // Name layer 8 for the inspector. The code uses the number
            // (GameLayers.Viewmodel), so a missing TagManager is not fatal.
            SerializedProperty layers = FindProjectSetting(
                "ProjectSettings/TagManager.asset", "layers");
            if (layers == null || !layers.isArray || layers.arraySize <= GameLayers.Viewmodel)
                return;
            SerializedProperty layer = layers.GetArrayElementAtIndex(GameLayers.Viewmodel);
            if (layer.stringValue != "Viewmodel")
            {
                layer.stringValue = "Viewmodel";
                layers.serializedObject.ApplyModifiedProperties();
            }
        }

        private static void ApplyTimeSettings()
        {
            // 128 Hz simulation. GameSettings also enforces this at runtime.
            SerializedProperty fixedTimestep = FindProjectSetting(
                "ProjectSettings/TimeManager.asset", "Fixed Timestep");
            if (fixedTimestep != null)
            {
                fixedTimestep.floatValue = 1f / 128f;
                fixedTimestep.serializedObject.ApplyModifiedProperties();
            }
            SerializedProperty maximumTimestep = FindProjectSetting(
                "ProjectSettings/TimeManager.asset", "Maximum Allowed Timestep");
            if (maximumTimestep != null)
            {
                maximumTimestep.floatValue = 0.1f;
                maximumTimestep.serializedObject.ApplyModifiedProperties();
            }
        }

        /// <summary>
        /// Low-latency audio. 256 samples is Unity's "Best Latency" preset
        /// (512 good latency, 1024 best performance, 0 device default);
        /// at 48 kHz that is about 5 ms of buffer instead of 21, which is
        /// most of the delay between a click and its gunshot. Only the
        /// requested size is written - m_DSPBufferSize beside it is what
        /// the device actually granted, and Unity owns that one, so an
        /// output that cannot do 256 quietly gets its own floor instead of
        /// crackling. The player log prints the granted size at startup
        /// (EffectsPool). A missing asset or field warns and carries on:
        /// audio latency is not worth failing a build over.
        /// </summary>
        private static void ApplyAudioSettings()
        {
            const int bestLatency = 256;
            SerializedProperty requested = FindProjectSetting(
                "ProjectSettings/AudioManager.asset", "m_RequestedDSPBufferSize");
            if (requested == null)
                return;
            if (requested.intValue != bestLatency)
            {
                requested.intValue = bestLatency;
                requested.serializedObject.ApplyModifiedProperties();
            }
            Debug.Log("[Stage4] Audio DSP buffer requested: " + bestLatency +
                      " samples (best latency).");
        }

        /// <summary>
        /// The two materials allowed past the bloom threshold, and the
        /// outline's culling. Written every setup rather than only on
        /// creation, because the materials already exist on a machine that
        /// has built an earlier stage and LoadOrCreateMaterial would hand
        /// back the old, under-threshold colours - bloom would then be a
        /// post pass that does nothing. Colours are the originals scaled,
        /// not new ones; in the low tier (no bloom) they simply clip a
        /// little brighter. The sphere target is deliberately not here:
        /// its edge is what the player aims at.
        /// </summary>
        private static void ApplyGlowAndOutline(Stage3Assets assets)
        {
            SetMaterialColor(assets.Tracer, new Color(1.6f, 1.28f, 0.48f, 1f));
            SetMaterialColor(assets.BotGlow, new Color(0.14f, 1.33f, 1.4f, 1f));
            EnemyHighlight.ConfigureOutlineMaterial(assets.EnemyOutline);
            EditorUtility.SetDirty(assets.EnemyOutline);
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            if (material == null)
                return;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            material.color = color;
            EditorUtility.SetDirty(material);
        }

        private static SerializedProperty FindProjectSetting(string path, string propertyName)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
            if (assets == null || assets.Length == 0 || assets[0] == null)
            {
                Debug.LogWarning("[Stage4] " + path + " not found yet; skipping " + propertyName);
                return null;
            }
            SerializedObject serialized = new SerializedObject(assets[0]);
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property == null)
                Debug.LogWarning("[Stage4] Property " + propertyName + " not found in " + path);
            return property;
        }

        private static void EnsureUrpAsset()
        {
            string pipelinePath = Root + "/Settings/Stage4UrpAsset.asset";
            UniversalRenderPipelineAsset pipeline =
                AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);

            if (pipeline == null)
            {
                string rendererPath = Root + "/Settings/Stage4Renderer.asset";
                UniversalRendererData renderer =
                    AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
                if (renderer == null)
                {
                    renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                    AssetDatabase.CreateAsset(renderer, rendererPath);
                }

                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, pipelinePath);
            }

            // The medium tier as the asset's resting state, rewritten every
            // setup: GraphicsApplier moves these at runtime, and in the
            // editor that edit would otherwise stick to the asset and ship
            // as somebody's last menu choice.
            GraphicsTier medium = GraphicsTiers.For(GraphicsTiers.Medium);
            pipeline.msaaSampleCount = medium.MsaaSamples;
            pipeline.renderScale = medium.RenderScale;
            pipeline.shadowDistance = medium.ShadowDistance;
            pipeline.supportsHDR = true; // bloom reads above 1.0

            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            EditorUtility.SetDirty(pipeline);
        }

        // ---- Asset helpers --------------------------------------------------------

        private static void EnsureFolders()
        {
            string[] folders =
            {
                Root, Root + "/Scenes", Root + "/Config", Root + "/Materials", Root + "/Settings",
                Root + "/Textures", Root + "/Models", Root + "/Models/Viewmodels",
                Root + "/Resources", Root + "/Resources/ViewmodelTP"
            };
            foreach (string folder in folders)
            {
                if (AssetDatabase.IsValidFolder(folder))
                    continue;
                int slash = folder.LastIndexOf('/');
                AssetDatabase.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
            }
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        private static Material Lit(string name, Color color, float smoothness)
        {
            Material material = LoadOrCreateMaterial(name, "Universal Render Pipeline/Lit", color);
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material Unlit(string name, Color color)
        {
            return LoadOrCreateMaterial(name, "Universal Render Pipeline/Unlit", color);
        }

        private static Material LoadOrCreateMaterial(string name, string shaderName, Color color)
        {
            string path = Root + "/Materials/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;

            Shader shader = Shader.Find(shaderName);
            if (shader == null)
                throw new InvalidOperationException(
                    "Shader not found: " + shaderName + ". Is the URP package imported?");
            material = new Material(shader);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            material.color = color;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static string GetCommandLineValue(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == flag)
                    return args[i + 1];
            }
            return null;
        }
    }
}
