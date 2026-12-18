using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Builds the one scene: late-morning light, a procedural sky, and the
    /// player rig with its overlay viewmodel camera and six weapons. The
    /// arenas, the country round them, the dummies, bots and spheres are
    /// all modelled at runtime by ArenaFactory - generated meshes with
    /// metre-scaled UVs would otherwise need a mesh asset per wall and
    /// crate, and the range would be a second code path from the other
    /// four arenas. Every mesh and texture is generated in code, so the
    /// project contains no third-party art, maps or sounds.
    /// The player starts at z = -18 looking down +Z, behind the mode menu.
    /// </summary>
    internal static class RangeSceneBuilder
    {
        /// <summary>The overlay lens, named so the viewmodel anchors
        /// can be projected through the same number the camera gets.</summary>
        internal const float ViewmodelFieldOfView = 47f;

        public static void Build(Stage3Assets assets)
        {
            BuildLighting(assets);

            GameObject systems = new GameObject("Systems");
            EffectsPool effects = systems.AddComponent<EffectsPool>();
            effects.Configure(assets.Tracer, assets.Decal);
            ModeManager modes = systems.AddComponent<ModeManager>();
            HudAndPause hud = systems.AddComponent<HudAndPause>();
            CalibrationWall calibration = systems.AddComponent<CalibrationWall>();
            BotSettingsUi botUi = systems.AddComponent<BotSettingsUi>();
            botUi.Configure(modes);
            // The Dockyard door only: the map itself is built lazily on
            // first entry, so daily startup pays nothing for it.
            DockyardEntry dockyard = systems.AddComponent<DockyardEntry>();
            // Same terms: the movement range is built on first entry.
            MovementRange movement = systems.AddComponent<MovementRange>();
            MatchMode match = systems.AddComponent<MatchMode>();
            systems.AddComponent<MatchProbes>();
            systems.AddComponent<TacticalProbes>();

            BuildPlayer(assets, effects, hud, modes, calibration, botUi, dockyard,
                movement, match);
        }

        // ---- Environment ----------------------------------------------------------

        // Internal so the Dockyard scenes get the same sun, ambient
        // and skybox from one place; they switch the fog back off.
        internal static void BuildLighting(Stage3Assets assets)
        {
            GameObject sunGo = new GameObject("Sun");
            // High, and behind the firing point off the right shoulder.
            // Targets face the player, so this lights the side of them the
            // player aims at, throws their shadows away down the lane, and
            // keeps the treelines' shadows on berms and grass rather than
            // across a lane. A low, pretty sun would backlight every bot.
            sunGo.transform.rotation = Quaternion.Euler(55f, -24f, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.88f;
            sun.color = new Color(1f, 0.95f, 0.86f);

            // Trilight rather than skybox ambient: predictable on every
            // machine, no GI bake to go stale, and blue from above with
            // warm bounce from the gravel is most of what outdoor light is.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.38f, 0.44f, 0.54f);
            RenderSettings.ambientEquatorColor = new Color(0.32f, 0.33f, 0.30f);
            RenderSettings.ambientGroundColor = new Color(0.20f, 0.18f, 0.14f);
            RenderSettings.skybox = assets.Skybox;
            RenderSettings.sun = sun;

            // Haze for the ridges only. 75 m is past every arena's whole
            // diagonal (the longest, the lengthened range, is 72; its
            // 50 m distance station is about 68 from the far corner), so
            // no target, wall or bot is ever fogged from anywhere a player
            // can stand, and it is the skybox horizon's colour, so the
            // hills sit in it instead of ending at a line.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.72f, 0.79f, 0.86f).linear;
            RenderSettings.fogStartDistance = 75f;
            RenderSettings.fogEndDistance = 330f;
        }

        // ---- Player -------------------------------------------------------------------

        private static void BuildPlayer(Stage3Assets a, EffectsPool effects, HudAndPause hud,
            ModeManager modes, CalibrationWall calibration, BotSettingsUi botUi,
            DockyardEntry dockyard, MovementRange movement, MatchMode match)
        {
            GameObject player = new GameObject("Player");
            player.transform.position = new Vector3(0f, 0.05f, -18f);
            player.layer = 2; // Ignore Raycast: own shots can never hit the capsule

            // A plain capsule, not a CharacterController: the shared
            // KinematicMotor moves the player (CapsuleCast collide-and-
            // slide, step 0.4, slope 45, all in MovementConfig) and syncs
            // this collider's height to the simulation every tick.
            CapsuleCollider capsule = player.AddComponent<CapsuleCollider>();
            capsule.direction = 1; // Y
            capsule.radius = a.Movement.Radius;
            capsule.height = a.Movement.StandingHeight;
            capsule.center = new Vector3(0f, a.Movement.StandingHeight * 0.5f, 0f);

            GameObject pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(player.transform, false);
            pivot.transform.localPosition = new Vector3(0f, a.Movement.StandingEyeHeight, 0f);

            GameObject cameraGo = new GameObject("Main Camera");
            cameraGo.tag = "MainCamera";
            cameraGo.transform.SetParent(pivot.transform, false);
            Camera camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = a.Skybox != null
                ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.52f, 0.68f, 0.82f);
            // The capsule keeps the eye 0.3 m off a wall, so 0.1 costs
            // nothing and buys depth precision for painted lines now that
            // the far plane has ridges and a cloud dome to hold. The
            // viewmodel has its own camera and its own near plane.
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 450f;
            camera.cullingMask = ~(1 << GameLayers.Viewmodel);
            // The one listener, on the camera rather than the capsule, so
            // 3D shots and impacts pan with where the player is looking.
            cameraGo.AddComponent<AudioListener>();

            Camera viewmodelCamera = BuildViewmodelCamera(camera);
            Transform[] roots;
            Transform[] muzzles;
            Vector3[] adsPositions;
            ViewmodelBuilder.BuildAll(viewmodelCamera.transform, a,
                out roots, out muzzles, out adsPositions);
            WeaponViewmodels viewmodels = viewmodelCamera.gameObject.AddComponent<WeaponViewmodels>();

            GameSettings settings = player.AddComponent<GameSettings>();
            InputSampler input = player.AddComponent<InputSampler>();
            PlayerMotor motor = player.AddComponent<PlayerMotor>();
            motor.Configure(a.Movement, input, pivot.transform, effects);
            FirstPersonCamera look = player.AddComponent<FirstPersonCamera>();
            look.Configure(input, settings, pivot.transform, camera);
            viewmodels.Configure(input, motor, roots, muzzles, adsPositions);
            // Config tuning, theme colours, Animation Rigging arms, viewer.
            ViewmodelViewer viewer = ViewmodelBuilder.FinishPresentation(
                viewmodels, settings, a.MatchWeapons, player);

            WeaponController weapons = player.AddComponent<WeaponController>();
            weapons.Configure(a.MatchWeapons, input, look, motor, effects, viewmodels, settings);

            PlayerHealth playerHealth = player.AddComponent<PlayerHealth>();
            // Graphics tier onto the pipeline and this camera, bloom volume
            // included. It wakes after GameSettings and follows the menu.
            player.AddComponent<GraphicsApplier>().Configure(settings, camera);
            modes.Configure(a.Training, input, motor, look, weapons, effects, playerHealth,
                new ArenaMaterials
                {
                    Floor = a.Floor, Wall = a.Wall, Accent = a.Accent, Crate = a.Crate,
                    TargetBody = a.TargetBody, TargetHead = a.TargetHead,
                    TargetDark = a.TargetDark, BotBody = a.BotBody, BotGlow = a.BotGlow,
                    SphereTarget = a.SphereTarget, EnemyOutline = a.EnemyOutline,
                    Grass = a.Grass, Earth = a.Earth, Rubber = a.Rubber,
                    Sandbag = a.Sandbag, Steel = a.Steel, WhitePaint = a.WhitePaint,
                    Bark = a.Bark, Foliage = a.Foliage, Mountain = a.Mountain,
                    Vest = a.Vest, Skin = a.Skin, HardGear = a.HardGear,
                    Clouds = a.Clouds
                }, settings, a.Bots, a.BotPresets);
            // The main camera by reference, for projecting damage numbers
            // onto their hit points - never a per-frame Camera.main hunt.
            calibration.Configure(modes, motor, look, weapons, settings);
            dockyard.Configure(modes, motor, look, settings);
            movement.Configure(modes, motor, look);
            match.Configure(modes, dockyard, motor, look, weapons, input, effects,
                playerHealth, a.MatchConfig, a.Economy, a.BuyCatalog, a.SpikeConfig);
            hud.Configure(settings, input, weapons, modes, playerHealth, camera,
                calibration, botUi, viewer, dockyard, movement, match);
        }

        /// <summary>
        /// URP overlay camera for the guns, stacked on the main camera: own
        /// fixed FOV (zooming or widening the world never stretches the
        /// viewmodel), depth cleared by the stack, only the Viewmodel layer,
        /// so a barrel can never clip into a wall. Post-processing stays
        /// off here and on the base camera only (GraphicsApplier), so URP
        /// blooms and SMAAs the world and then draws the gun over it sharp.
        /// </summary>
        private static Camera BuildViewmodelCamera(Camera main)
        {
            GameObject go = new GameObject("Viewmodel Camera");
            go.transform.SetParent(main.transform, false);
            Camera camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Depth;
            camera.cullingMask = 1 << GameLayers.Viewmodel;
            // Vertical, fixed, and much narrower than the world's: at 65
            // degrees a correctly proportioned rifle read as a small toy
            // in the corner. Measured against reference hip poses - a
            // rifle about 40% of the screen's width and half its height,
            // muzzle ending near 60% of the width, the near receiver
            // large - 47 degrees is the lens that puts these roots there
            // without scaling a single part, so proportions, sight lines
            // and the ADS identity are all untouched. The near plane
            // stays at 0.01: at this FOV the stock and the hands are
            // close, and nothing may clip into the eye.
            camera.fieldOfView = ViewmodelFieldOfView;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 5f;

            UniversalAdditionalCameraData overlay = camera.GetUniversalAdditionalCameraData();
            overlay.renderType = CameraRenderType.Overlay;
            overlay.renderShadows = false;
            overlay.renderPostProcessing = false;
            overlay.antialiasing = AntialiasingMode.None;

            UniversalAdditionalCameraData baseData = main.GetUniversalAdditionalCameraData();
            baseData.renderType = CameraRenderType.Base;
            if (!baseData.cameraStack.Contains(camera))
                baseData.cameraStack.Add(camera);
            return camera;
        }

    }
}
