using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Real Unity screenshots of the range's distance lane and of the
    /// damage feedback, for the 2026-12-15 damage-system round. Editor
    /// only, never in the player; the PNGs and a plain-text report land
    /// outside Assets (PreviewChecksUnity/damage beside the project, or
    /// -captureOutput &lt;folder&gt;), so nothing here can enter a build.
    ///
    ///   Unity -batchmode -quit -projectPath . -executeMethod
    ///     FpsTraining.EditorTools.DamageCapture.CaptureDamage
    ///     [-captureOutput &lt;folder&gt;]
    ///
    /// SetupProject runs first, so the scene, the weapon assets and all
    /// validation are current; everything after that is posed in memory
    /// and never saved. CaptureAll in ViewmodelCapture is untouched -
    /// this is a second entry point, sharing only its materials reader,
    /// its default FOV and its command-line flag.
    ///
    /// The world shots build the real arenas from the ModeManager's
    /// serialised materials and stand the lane's seven dummies exactly
    /// where ModeManager.SetupRange stands them (ArenaLayout's stations,
    /// turned to the pad, the damage-test page's default health and no
    /// armour, the config's respawn). The range's eleven ordinary
    /// targets are deliberately not pooled in: these shots judge the
    /// lane - pad, arcs, boards, stations - and a moving dummy crossing
    /// the gravel would only be set dressing in the way. That is a
    /// stated difference from a live session, not a hidden one. Shots:
    /// the player's own eye on the pad at the default FOV, a high
    /// oblique that holds the pad and all seven stations, and the 30 m
    /// board close enough to read, found by the name ArenaFactory gave
    /// its lettering rather than by restating the board's offset.
    ///
    /// The HUD shots are the runtime HUD itself, not a drawing of it.
    /// HudAndPause builds a ScreenSpaceOverlay canvas in Awake, and an
    /// overlay canvas never reaches a RenderTexture, so the capture
    /// builds the real component on a throwaway host, calls its Awake
    /// (the editor does not call it for a plain MonoBehaviour), then
    /// moves that one canvas to ScreenSpaceCamera on the capture camera
    /// for the photograph. Same uGUI objects, same scaler, same font,
    /// same layout code; only the canvas's route to the screen changes,
    /// which is the one thing a RenderTexture demands. The hits fed to
    /// it are equally real where it counts: a physics ray from the eye
    /// to the dummy's own collider (the closest thing in the world mask,
    /// as a shot is judged), the distance from that eye to the surface
    /// actually met, DamageCalculator reading the serialised weapon
    /// asset's staircase, TargetHealth.ApplyDamage deciding the split
    /// and the remainders, and the resulting HitEvent pushed into a real
    /// WeaponController's ring for the HUD's own UpdateDamageFeedback to
    /// drain. No damage number is written in this file: the Operator leg
    /// shot shows whatever the asset and the calculator say, and if the
    /// asset ever changes the picture changes with it. What is staged,
    /// and said so in the report, is the aim (dead on a leg, dead on a
    /// torso - no spread, no recoil, no simulation tick) and the clock
    /// (the number is photographed at the age the HUD spawned it, the
    /// Phantom dummy still wearing its hit flash, the Operator's dummy
    /// already down with its carrier left, exactly as the hit left it).
    /// Readouts that need a running simulation - ammo, weapon name, FPS -
    /// stay empty or hidden rather than being invented; the mode line,
    /// the hint, the crosshair, the panel and the number are the HUD's.
    ///
    /// A HUD shot is only saved after it proves itself: the debug
    /// panel's text must carry the hit's damage, an active damage number
    /// must read it, and the same view rendered with the canvas off must
    /// differ by a panel's worth of pixels. If any of that fails - an
    /// editor quirk in canvas layout, a ray that meets something else -
    /// the shot is not faked or saved; the world shots already on disk
    /// stand, and the report says plainly what could not be photographed
    /// and why. Reflection is used only to start components the editor
    /// will not start and to hand them the state a session would have
    /// (settings defaults without touching the operator's PlayerPrefs, a
    /// legal ModeSession move into the range); no runtime logic is
    /// reimplemented beyond mirroring WeaponController.ApplyHit's event
    /// assembly, whose numbers all come from the calculator, the asset
    /// and ApplyDamage.
    /// </summary>
    public static class DamageCapture
    {
        // 1080p, the HUD scaler's own reference: the debug panel's 19 pt
        // lines and a 50 m dummy are both judged at the size a player on
        // a 1080p monitor gets, not shrunk by the viewmodel shots' 720p.
        private const int Width = 1920;
        private const int Height = 1080;

        public static void CaptureDamage()
        {
            Stage4Build.SetupProject();

            string output = ViewmodelCapture.GetCommandLineValue("-captureOutput");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(Directory.GetCurrentDirectory(),
                    "PreviewChecksUnity", "damage");
            Directory.CreateDirectory(output);

            GameObject systems = GameObject.Find("Systems");
            ModeManager sceneModes =
                systems != null ? systems.GetComponent<ModeManager>() : null;
            if (sceneModes == null)
                throw new InvalidOperationException("No ModeManager on Systems.");
            GameObject mainGo = GameObject.Find("Main Camera");
            Camera main = mainGo != null ? mainGo.GetComponent<Camera>() : null;
            if (main == null)
                throw new InvalidOperationException("Main Camera not in the generated scene.");
            GameObject player = GameObject.Find("Player");
            WeaponController sceneWeapons =
                player != null ? player.GetComponent<WeaponController>() : null;
            if (sceneWeapons == null)
                throw new InvalidOperationException("No WeaponController on Player.");

            TrainingConfig config = SerializedObjectOf<TrainingConfig>(sceneModes, "_config");
            if (config == null)
                throw new InvalidOperationException("ModeManager has no serialised _config.");
            WeaponData[] weapons = ReadWeapons(sceneWeapons);

            StringBuilder report = new StringBuilder();
            report.AppendLine("Distance lane and damage feedback - real Unity capture");
            report.AppendLine("World: ArenaFactory arenas, the lane's seven dummies only " +
                              "(the range's eleven ordinary targets are not pooled in).");
            report.AppendLine();

            GameObject arenas = new GameObject("Damage Capture Arenas (never saved)");
            GameObject cameraGo = null;
            RenderTexture target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGB32);
            target.antiAliasing = 4;
            int shots = 0;
            try
            {
                ArenaMaterials materials = ViewmodelCapture.ReadArenaMaterials(sceneModes);
                ArenaFactory.BuildArenas(arenas.transform, materials);
                Transform[] roots;
                TargetHealth[] health;
                PlaceLaneDummies(arenas.transform, materials, config, out roots, out health);

                Camera camera = BuildWorldCamera(main, target, out cameraGo);
                // One discarded render first, as in ViewmodelCapture: the
                // first render of a freshly built scene can carry stale
                // environment lighting and unwarmed shadows.
                camera.Render();

                // The eye is the generated scene's own camera height -
                // standing eye over the spawn - read off the component,
                // so the pad shot cannot drift from the player's view.
                float eyeHeight = main.transform.position.y;
                shots += CaptureWorld(camera, target, arenas.transform, eyeHeight,
                    output, report);
                shots += CaptureHud(camera, target, config, weapons, roots, health,
                    eyeHeight, output, report);
            }
            finally
            {
                if (cameraGo != null)
                    UnityEngine.Object.DestroyImmediate(cameraGo);
                UnityEngine.Object.DestroyImmediate(arenas);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                File.WriteAllText(Path.Combine(output, "damage-capture.txt"),
                    report.ToString());
            }
            Debug.Log("[Stage4] Damage capture: " + shots + " PNGs and " +
                      "damage-capture.txt in " + output + ".");
        }

        // ---- The lane ---------------------------------------------------------------

        /// <summary>The seven stations as ModeManager.SetupRange places
        /// them: ArenaLayout's positions, each dummy turned to the pad,
        /// the damage-test page's defaults (its default health, no
        /// armour) and the config's dummy respawn.</summary>
        private static void PlaceLaneDummies(Transform parent, ArenaMaterials materials,
            TrainingConfig config, out Transform[] roots, out TargetHealth[] health)
        {
            DistanceTarget[] stations = ArenaLayout.DistanceTargets;
            roots = new Transform[stations.Length];
            health = new TargetHealth[stations.Length];
            for (int i = 0; i < stations.Length; i++)
            {
                TargetHealth dummyHealth;
                GameObject root = ArenaFactory.BuildDummy(parent, materials,
                    out dummyHealth);
                root.transform.position = stations[i].Position;
                Vector3 direction = ArenaLayout.DistancePad - stations[i].Position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.01f)
                    root.transform.rotation =
                        Quaternion.LookRotation(direction.normalized);
                dummyHealth.ConfigureHealth(GameSettings.DefaultTestHealth,
                    DamageCalculator.ArmorPoints(ArmorTier.None),
                    config.DummyRespawnSeconds, true);
                dummyHealth.ResetTarget();
                roots[i] = root.transform;
                health[i] = dummyHealth;
            }
        }

        private static int StationIndex(float nominalDistance)
        {
            DistanceTarget[] stations = ArenaLayout.DistanceTargets;
            for (int i = 0; i < stations.Length; i++)
            {
                if (Mathf.Abs(stations[i].NominalDistance - nominalDistance) < 0.01f)
                    return i;
            }
            throw new InvalidOperationException("The lane has no " + nominalDistance +
                                                " m station to photograph.");
        }

        private static int CaptureWorld(Camera camera, RenderTexture target,
            Transform arenas, float eyeHeight, string output, StringBuilder report)
        {
            Vector3 pad = ArenaLayout.DistancePad;
            DistanceTarget[] stations = ArenaLayout.DistanceTargets;
            Vector3 last = stations[stations.Length - 1].Position;

            // The player's own view: eye on the pad, the default FOV the
            // world camera was built with, looking down the lane a little
            // under torso height so the near arcs and boards stay in
            // frame with all seven stations. The far dummies are small
            // because they are far; the aerial is the layout shot.
            Vector3 eye = new Vector3(pad.x, eyeHeight, pad.z);
            Vector3 laneMid = (pad + last) * 0.5f;
            Place(camera, eye, new Vector3(laneMid.x, 0.9f, laneMid.z),
                DefaultVerticalFov());
            Save(camera, target, Path.Combine(output, "distance-pad.png"));
            report.AppendLine("distance-pad.png - eye on the pad at the scene camera's " +
                              "height, default FOV, all seven stations down the lane.");

            // High oblique from the south-west, placed from the lane's
            // own centre: pad to the far station across the frame, arcs
            // and boards readable as a layout rather than as perspective.
            Place(camera, laneMid + new Vector3(-40f, 34f, -13f),
                new Vector3(laneMid.x, 0f, laneMid.z), 45f);
            Save(camera, target, Path.Combine(output, "distance-aerial.png"));
            report.AppendLine("distance-aerial.png - high oblique, pad and all seven " +
                              "stations with their arcs and boards.");

            // One board close, found by its lettering's name so the
            // board's offset from the dummy is never restated here. The
            // lettering's +Z points away from the pad, so the camera
            // stands on its -Z, a little to the west, far enough back
            // that the dummy and the arc share the frame with the board.
            DistanceTarget station = stations[StationIndex(30f)];
            Transform lettering = FindDeep(arenas, "Distance Text " + station.Label);
            if (lettering == null)
                throw new InvalidOperationException("No lettering named 'Distance Text " +
                                                    station.Label + "' in the arenas.");
            Vector3 board = lettering.position;
            Vector3 away = lettering.forward;
            away.y = 0f;
            away.Normalize();
            Vector3 right = new Vector3(away.z, 0f, -away.x);
            Vector3 boardCamera = board - away * 3.6f - right * 0.4f;
            boardCamera.y = 1.3f;
            Vector3 boardLook = board + right * 0.3f;
            boardLook.y = 0.7f;
            Place(camera, boardCamera, boardLook, 50f);
            Save(camera, target, Path.Combine(output, "distance-board-30m.png"));
            report.AppendLine("distance-board-30m.png - the " + station.Label +
                              " board, its dummy and its arc, from the pad side.");
            report.AppendLine();
            return 3;
        }

        // ---- The HUD ----------------------------------------------------------------

        private sealed class HudStage
        {
            public GameObject Host;
            public HudAndPause Hud;
            public Canvas Canvas;
            public WeaponController Weapons;
            public bool HadEventSystem;
        }

        /// <summary>The two feedback shots, each saved only if it proves
        /// itself (see the class note). A failure is a report line and a
        /// log warning, never a faked picture and never the world shots'
        /// problem.</summary>
        private static int CaptureHud(Camera camera, RenderTexture target,
            TrainingConfig config, WeaponData[] weapons, Transform[] roots,
            TargetHealth[] health, float eyeHeight, string output,
            StringBuilder report)
        {
            HudStage stage = null;
            try
            {
                stage = BuildHud(camera, config);
            }
            catch (Exception e)
            {
                NoteHudFailure(report, "the HUD itself", e);
                DestroyStage(stage);
                return 0;
            }

            int shots = 0;
            try
            {
                // Phantom first, on the 30 m station's torso from an eye
                // five metres up the pad-to-station line, so the real ray
                // lands mid-staircase (about 25 m) rather than a hand's
                // breadth inside a boundary. The exact distance is the
                // ray's, printed in the report; nothing here assumes it.
                int phantomStation = StationIndex(30f);
                Vector3 pad = ArenaLayout.DistancePad;
                Vector3 toStation =
                    ArenaLayout.DistanceTargets[phantomStation].Position - pad;
                toStation.y = 0f;
                Vector3 phantomEye = pad + toStation.normalized * 5f;
                phantomEye.y = eyeHeight;
                shots += CaptureHudShot(stage, camera, target, weapons, "Phantom",
                    phantomEye, roots[phantomStation], health[phantomStation],
                    HumanoidHitboxes.TorsoPosition, HitZone.Body,
                    Path.Combine(output, "hud-phantom-midrange.png"), report);
                // The field back to normal between photographs: the
                // flash off the dummy, the spent number hidden. The hit
                // stays in the ring, as it would in play.
                health[phantomStation].ResetTarget();
                InvokePrivate(stage.Hud, "HideDamageNumbers");

                // The Operator on the 10 m station's leg, from the pad
                // itself: close enough that the dummy, the number and the
                // panel are all judged at a readable size, and the leg is
                // the zone this round corrected. Whatever the asset says
                // a leg is worth is what the panel will read.
                int operatorStation = StationIndex(10f);
                Vector3 operatorEye = new Vector3(pad.x, eyeHeight, pad.z);
                shots += CaptureHudShot(stage, camera, target, weapons, "Operator",
                    operatorEye, roots[operatorStation], health[operatorStation],
                    HumanoidHitboxes.LegLPosition, HitZone.Legs,
                    Path.Combine(output, "hud-operator-legs.png"), report);
            }
            finally
            {
                DestroyStage(stage);
            }
            if (shots > 0)
            {
                report.AppendLine("HUD limits, stated: the aim is staged dead-on (no " +
                                  "spread, recoil or tick), the number is at spawn age, " +
                                  "and ammo / weapon / FPS readouts need a running " +
                                  "simulation and stay empty or hidden. The canvas, " +
                                  "layout, font, panel, number, crosshair, mode line " +
                                  "and hint are the runtime HUD's own, moved to " +
                                  "ScreenSpaceCamera only so a RenderTexture can see it.");
            }
            return shots;
        }

        private static int CaptureHudShot(HudStage stage, Camera camera,
            RenderTexture target, WeaponData[] weapons, string weaponName,
            Vector3 eye, Transform root, TargetHealth dummy, Vector3 localAim,
            HitZone zone, string path, StringBuilder report)
        {
            try
            {
                int index = WeaponIndex(weapons, weaponName);
                Vector3 aim = root.TransformPoint(localAim);
                Place(camera, eye, aim, DefaultVerticalFov());
                // Layout before the hit: the damage number is placed
                // against the HUD rect the scaler made of this texture,
                // so the canvas must have settled at this camera first.
                Canvas.ForceUpdateCanvases();

                HitEvent hit = StageHit(weapons[index], index, eye, aim, dummy, zone);
                stage.Weapons.HitEvents.Add(hit);
                InvokePrivate(stage.Hud, "UpdateDamageFeedback");
                Canvas.ForceUpdateCanvases();

                string panel = VerifyHudText(stage, hit);
                Texture2D image = Render(camera, target);
                try
                {
                    stage.Canvas.gameObject.SetActive(false);
                    Texture2D bare;
                    try
                    {
                        bare = Render(camera, target);
                    }
                    finally
                    {
                        stage.Canvas.gameObject.SetActive(true);
                    }
                    int differing = DifferingPixels(image, bare);
                    UnityEngine.Object.DestroyImmediate(bare);
                    if (differing < 2000)
                        throw new InvalidOperationException(
                            "the canvas changed only " + differing + " pixels of the " +
                            "render, so it did not reach the texture");
                    File.WriteAllBytes(path, image.EncodeToPNG());
                    Debug.Log("[Stage4] Captured " + path);
                    report.AppendLine(Path.GetFileName(path) + " - " + hit.WeaponName +
                                      ", " + hit.Zone + ", real ray " +
                                      hit.Distance.ToString("0.00") + " m, damage " +
                                      hit.Damage + " (armour " + hit.ArmorDamage +
                                      " / health " + hit.HealthDamage + "), remaining " +
                                      hit.RemainingHealth.ToString("0") + " health / " +
                                      hit.RemainingArmor + " armour" +
                                      (hit.Killed ? ", killed" : "") +
                                      "; canvas proved in the texture by " + differing +
                                      " differing pixels.");
                    report.AppendLine("  panel: " + panel.Replace("\n", " | "));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(image);
                }
                return 1;
            }
            catch (Exception e)
            {
                NoteHudFailure(report, Path.GetFileName(path), e);
                return 0;
            }
        }

        private static void NoteHudFailure(StringBuilder report, string what, Exception e)
        {
            // Reflection wraps the real fault; the report wants the fault.
            Exception fault = e is TargetInvocationException && e.InnerException != null
                ? e.InnerException : e;
            report.AppendLine("NOT CAPTURED: " + what + " - " + fault.GetType().Name +
                              ": " + fault.Message);
            report.AppendLine("  No picture was substituted. The HUD is a runtime " +
                              "ScreenSpaceOverlay canvas; if moving the real canvas " +
                              "to ScreenSpaceCamera cannot be proved in the texture, " +
                              "the panel and number need a live player screenshot.");
            Debug.LogWarning("[Stage4] Damage HUD capture skipped for " + what + " (" +
                             fault.Message + "); the world shots stand.\n" +
                             fault.StackTrace);
        }

        /// <summary>One staged hit, real in every number: the closest
        /// physics hit in the shot mask, checked to be the dummy and zone
        /// aimed at, the calculator on the asset at the eye-to-surface
        /// distance, ApplyDamage for the split and remainders, and the
        /// event assembled as WeaponController.ApplyHit assembles it.</summary>
        private static HitEvent StageHit(WeaponData weapon, int weaponIndex,
            Vector3 eye, Vector3 aim, TargetHealth dummy, HitZone zone)
        {
            Physics.SyncTransforms();
            Vector3 direction = (aim - eye).normalized;
            RaycastHit ray;
            if (!Physics.Raycast(eye, direction, out ray, weapon.Range,
                    GameLayers.WorldMask, QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException("the staged " + weapon.DisplayName +
                                                    " ray met nothing in the world mask");
            Hitbox hitbox = ray.collider.GetComponent<Hitbox>();
            if (hitbox == null || hitbox.Target != dummy || hitbox.Zone != zone)
                throw new InvalidOperationException(
                    "the staged " + weapon.DisplayName + " ray met '" +
                    ray.collider.name + "'" +
                    (hitbox == null ? " (no hitbox)" : " (" + hitbox.Zone + ")") +
                    " instead of the aimed dummy's " + zone);

            float distance = Vector3.Distance(eye, ray.point);
            int rangeIndex = DamageCalculator.GetRangeIndex(weapon, distance);
            int damage = DamageCalculator.GetDamage(weapon, hitbox.Zone, distance);
            bool distinctHead = dummy.HasDistinctHead;
            TargetDamageResult result;
            bool killed = dummy.ApplyDamage(damage, hitbox.Zone, out result);
            if (!result.Applied)
                throw new InvalidOperationException("ApplyDamage refused the staged " +
                                                    weapon.DisplayName + " hit");
            DamageRange[] ranges = weapon.DamageRanges;
            return new HitEvent
            {
                WeaponIndex = weaponIndex,
                WeaponName = weapon.DisplayName,
                Zone = hitbox.Zone,
                Distance = distance,
                Point = ray.point,
                RangeIndex = rangeIndex,
                RangeLowerExclusive = rangeIndex > 0
                    ? ranges[rangeIndex - 1].MaxDistance : 0f,
                RangeMaxDistance = rangeIndex >= 0
                    ? ranges[rangeIndex].MaxDistance : 0f,
                Damage = result.Damage,
                ArmorDamage = result.ArmorDamage,
                HealthDamage = result.HealthDamage,
                RemainingHealth = result.RemainingHealth,
                RemainingArmor = result.RemainingArmor,
                Killed = killed,
                Melee = false,
                Heavy = false,
                DistinctHead = distinctHead,
                Time = Time.fixedTimeAsDouble
            };
        }

        /// <summary>The runtime HUD on a throwaway host. The editor calls
        /// no Awake for a plain MonoBehaviour, so HudAndPause's is called
        /// here, once, after Configure - the same order a session gets.
        /// Its neighbours are the least state a session would have:
        /// settings at their defaults set directly, never through the
        /// PlayerPrefs setters, so the operator's own settings are
        /// neither read into the picture nor written over; a mode manager
        /// with the scene's config and profile, moved into the range by
        /// ModeSession's own legal move; a weapon controller whose hit
        /// ring is the real one the HUD drains. Then the one canvas the
        /// HUD built is moved to ScreenSpaceCamera on the capture camera,
        /// close in front of the near plane so no gravel can occlude it.</summary>
        private static HudStage BuildHud(Camera camera, TrainingConfig config)
        {
            HudStage stage = new HudStage();
            stage.HadEventSystem = GameObject.Find("EventSystem") != null;
            stage.Host = new GameObject("Damage Capture HUD (never saved)");

            GameSettings settings = stage.Host.AddComponent<GameSettings>();
            SetProperty(settings, "Sensitivity", 0.35f);
            SetProperty(settings, "Dpi", 800);
            SetProperty(settings, "HorizontalFov", ViewmodelCapture.DefaultHorizontalFov);
            SetProperty(settings, "FpsCap", 0);
            SetProperty(settings, "VSync", false);
            SetProperty(settings, "ShowFrameTime", false);
            SetProperty(settings, "AdsSensitivityMultiplier", 1f);
            SetProperty(settings, "ScopeSensitivityMultiplier", 1f);
            SetProperty(settings, "Crosshair", CrosshairSettings.Defaults());
            SetProperty(settings, "MasterVolume", 1f);
            SetProperty(settings, "ResolutionWidth", Width);
            SetProperty(settings, "ResolutionHeight", Height);
            SetProperty(settings, "FullScreen", false);
            SetProperty(settings, "AimInputMode", AimInputMode.Click);
            SetProperty(settings, "GraphicsQuality", GraphicsTiers.Default);
            SetProperty(settings, "EnemyHighlight", false);
            SetProperty(settings, "KillEffectsEnabled", true);
            SetProperty(settings, "KillBadgeEnabled", true);
            SetProperty(settings, "KillSoundVolume", 1f);
            SetProperty(settings, "TestArmorTier", ArmorTier.None);
            SetProperty(settings, "TestHealth", GameSettings.DefaultTestHealth);
            SetProperty(settings, "DamageNumbersEnabled", true);
            SetProperty(settings, "DamageDebugPanelEnabled", true);

            ModeManager modes = stage.Host.AddComponent<ModeManager>();
            SetField(modes, "_config", config);
            SetField(modes, "_profile", config.ProfileFor(modes.Difficulty));
            ModeSession session = (ModeSession)GetField(modes, "_session");
            if (!session.StartMode(TrainingModeId.Range))
                throw new InvalidOperationException("ModeSession refused the range.");

            stage.Weapons = stage.Host.AddComponent<WeaponController>();
            stage.Hud = stage.Host.AddComponent<HudAndPause>();
            stage.Hud.Configure(settings, stage.Host.AddComponent<InputSampler>(),
                stage.Weapons, modes, stage.Host.AddComponent<PlayerHealth>(), camera);
            InvokePrivate(stage.Hud, "Awake");
            // The readouts a first frame would settle without a
            // simulation: the frame-time line hidden on its switch, the
            // mode line written from the manager.
            InvokePrivate(stage.Hud, "UpdateFpsReadout");
            InvokePrivate(stage.Hud, "UpdateModeHud");

            Transform canvasGo = stage.Host.transform.Find("HUD Canvas");
            stage.Canvas = canvasGo != null ? canvasGo.GetComponent<Canvas>() : null;
            if (stage.Canvas == null)
                throw new InvalidOperationException("HudAndPause built no HUD Canvas.");
            stage.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            stage.Canvas.worldCamera = camera;
            stage.Canvas.planeDistance = 0.3f;
            Canvas.ForceUpdateCanvases();
            return stage;
        }

        private static void DestroyStage(HudStage stage)
        {
            if (stage == null)
                return;
            if (stage.Host != null)
                UnityEngine.Object.DestroyImmediate(stage.Host);
            if (!stage.HadEventSystem)
            {
                GameObject eventSystem = GameObject.Find("EventSystem");
                if (eventSystem != null)
                    UnityEngine.Object.DestroyImmediate(eventSystem);
            }
        }

        /// <summary>The panel and a number, read back off the HUD's own
        /// texts: both must carry this hit's damage before any pixel is
        /// trusted. Returns the panel's lines for the report.</summary>
        private static string VerifyHudText(HudStage stage, HitEvent hit)
        {
            string panel = null;
            bool number = false;
            Text[] texts = stage.Host.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].name == "DamageDebugLines")
                    panel = texts[i].text;
                else if (texts[i].name == "DamageNumber" &&
                         texts[i].gameObject.activeInHierarchy &&
                         texts[i].text == hit.Damage.ToString())
                    number = true;
            }
            if (string.IsNullOrEmpty(panel) || !panel.Contains(hit.Damage.ToString()))
                throw new InvalidOperationException(
                    "the debug panel does not read this hit's damage (" +
                    (panel ?? "no panel text") + ")");
            if (!number)
                throw new InvalidOperationException(
                    "no active damage number reads " + hit.Damage);
            return panel;
        }

        private static int DifferingPixels(Texture2D a, Texture2D b)
        {
            Color32[] left = a.GetPixels32();
            Color32[] right = b.GetPixels32();
            int differing = 0;
            for (int i = 0; i < left.Length; i++)
            {
                if (Mathf.Abs(left[i].r - right[i].r) > 8 ||
                    Mathf.Abs(left[i].g - right[i].g) > 8 ||
                    Mathf.Abs(left[i].b - right[i].b) > 8)
                    differing++;
            }
            return differing;
        }

        // ---- Camera, files, reflection ----------------------------------------------

        /// <summary>The scene camera's own clear, mask, clip planes and
        /// HDR, shadows on and post off as in ViewmodelCapture's arena
        /// shots, so the two tools' pictures can be compared. No
        /// viewmodel overlay: these shots judge the lane and the HUD, and
        /// a gun in the corner would only cover boards.</summary>
        private static Camera BuildWorldCamera(Camera main, RenderTexture target,
            out GameObject go)
        {
            go = new GameObject("Damage Capture Camera");
            Camera camera = go.AddComponent<Camera>();
            camera.transform.position = main.transform.position;
            camera.transform.rotation = main.transform.rotation;
            camera.clearFlags = main.clearFlags;
            camera.backgroundColor = main.backgroundColor;
            camera.cullingMask = main.cullingMask; // everything but the Viewmodel layer
            camera.nearClipPlane = main.nearClipPlane;
            camera.farClipPlane = main.farClipPlane;
            camera.allowHDR = main.allowHDR;
            camera.fieldOfView = DefaultVerticalFov();
            camera.targetTexture = target;
            camera.aspect = (float)Width / Height;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = true;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            return camera;
        }

        /// <summary>FirstPersonCamera's sum at the default: horizontal
        /// FOV through the aspect, never a vertical number restated.</summary>
        private static float DefaultVerticalFov()
        {
            return 2f * Mathf.Atan(
                Mathf.Tan(ViewmodelCapture.DefaultHorizontalFov * 0.5f * Mathf.Deg2Rad) *
                Height / Width) * Mathf.Rad2Deg;
        }

        private static void Place(Camera camera, Vector3 at, Vector3 look, float fov)
        {
            camera.transform.position = at;
            camera.transform.LookAt(look, Vector3.up);
            camera.fieldOfView = fov;
            camera.aspect = (float)Width / Height;
        }

        private static void Save(Camera camera, RenderTexture target, string path)
        {
            // No centre marker, unlike the viewmodel shots: nothing here
            // is judged against the middle pixel, and the HUD shots carry
            // the player's real crosshair.
            Texture2D image = Render(camera, target);
            File.WriteAllBytes(path, image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            Debug.Log("[Stage4] Captured " + path);
        }

        private static Texture2D Render(Camera camera, RenderTexture target)
        {
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            return image;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == name)
                    return all[i];
            }
            return null;
        }

        /// <summary>The weapon assets as the scene serialised them, in the
        /// controller's own order, so a HitEvent's index is the game's.</summary>
        private static WeaponData[] ReadWeapons(WeaponController weapons)
        {
            SerializedProperty property =
                new SerializedObject(weapons).FindProperty("_weapons");
            if (property == null || property.arraySize == 0)
                throw new InvalidOperationException(
                    "WeaponController has no serialised _weapons.");
            WeaponData[] assets = new WeaponData[property.arraySize];
            for (int i = 0; i < assets.Length; i++)
            {
                assets[i] = property.GetArrayElementAtIndex(i)
                    .objectReferenceValue as WeaponData;
                if (assets[i] == null)
                    throw new InvalidOperationException("Weapon asset " + i + " is null.");
            }
            return assets;
        }

        private static int WeaponIndex(WeaponData[] weapons, string displayName)
        {
            for (int i = 0; i < weapons.Length; i++)
            {
                if (weapons[i].DisplayName == displayName)
                    return i;
            }
            throw new InvalidOperationException("No weapon asset named " + displayName + ".");
        }

        private static T SerializedObjectOf<T>(UnityEngine.Object owner, string field)
            where T : UnityEngine.Object
        {
            SerializedProperty property = new SerializedObject(owner).FindProperty(field);
            if (property == null)
                throw new InvalidOperationException(owner.GetType().Name +
                                                    " has no serialised " + field + ".");
            return property.objectReferenceValue as T;
        }

        private const BindingFlags Private =
            BindingFlags.Instance | BindingFlags.NonPublic;

        private static void InvokePrivate(object owner, string method)
        {
            MethodInfo found = owner.GetType().GetMethod(method, Private);
            if (found == null)
                throw new InvalidOperationException(owner.GetType().Name +
                                                    " has no private " + method + "().");
            found.Invoke(owner, null);
        }

        private static object GetField(object owner, string field)
        {
            FieldInfo found = owner.GetType().GetField(field, Private);
            if (found == null)
                throw new InvalidOperationException(owner.GetType().Name +
                                                    " has no field " + field + ".");
            return found.GetValue(owner);
        }

        private static void SetField(object owner, string field, object value)
        {
            FieldInfo found = owner.GetType().GetField(field, Private);
            if (found == null)
                throw new InvalidOperationException(owner.GetType().Name +
                                                    " has no field " + field + ".");
            found.SetValue(owner, value);
        }

        private static void SetProperty(object owner, string property, object value)
        {
            PropertyInfo found = owner.GetType().GetProperty(property);
            MethodInfo setter = found != null ? found.GetSetMethod(true) : null;
            if (setter == null)
                throw new InvalidOperationException(owner.GetType().Name +
                                                    " has no setter for " + property + ".");
            setter.Invoke(owner, new[] { value });
        }
    }
}
