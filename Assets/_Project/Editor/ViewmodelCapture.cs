using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Real Unity screenshots of the six viewmodels, for checking what a
    /// cloud software preview cannot: URP Lit materials, the two viewmodel
    /// point lights, the sun and trilight ambient, linear colour and the
    /// actual overlay FOV. Editor only, never in the player; the PNGs land
    /// outside Assets (PreviewChecksUnity/v5 beside the project, or
    /// -captureOutput &lt;folder&gt;), so nothing here can enter a build.
    ///
    ///   Unity -batchmode -quit -projectPath . -executeMethod
    ///     FpsTraining.EditorTools.ViewmodelCapture.CaptureAll
    ///
    /// SetupProject runs first, so the meshes are the current code and all
    /// validation has passed; the scene is then posed in memory and never
    /// saved. Hip and ADS use a base camera copied from the viewmodel
    /// overlay (its own FOV and clip planes, read off the component -
    /// nothing here restates them, so the shots cannot drift from the
    /// game - Viewmodel layer only, no shadows or post) because an
    /// overlay camera will not render on its own. ADS is posed with the
    /// root turned square, exactly as WeaponViewmodels slerps it there:
    /// photographing the hip cant at the ADS position would judge the
    /// sights against a pose no player sees. The neutral background is
    /// then made up for by the scene shots below. A small cyan cross is
    /// drawn at the exact centre pixel after rendering, so an ADS sight
    /// can be judged against it - it is a marker, not the game's
    /// crosshair. The Vandal's ADS shot carries its HUD frame as well,
    /// and a centre crop of the same render beside it: the HUD is a
    /// runtime ScreenSpaceOverlay canvas, which cannot be rendered
    /// into this texture, so the frame is rasterised here from
    /// VandalAdsReticleLogic - the same segments, widths and colours
    /// the uGUI graphic triangulates, at the capture's share of the
    /// 1080p reference. Same shape by construction, not a picture
    /// pasted on; only the antialiasing of a two-pixel line can differ
    /// a shade from uGUI's. The Phantom's ADS shot carries its arch the same way, from
    /// PhantomAdsReticleLogic, with phantom-ads-centre.png beside it.
    /// No other shot gets either, hip included. The
    /// Operator gets no ADS shot: scoped play hides its
    /// root behind the HUD mask, so a centred rifle would be a picture of
    /// something no player sees. The knife likewise has no ADS; instead
    /// its equip, both light arcs and the heavy arc are sampled at
    /// their beats, composed the way the rig composes them at rest.
    /// Side shots are a true profile from the gun's right with the hands
    /// hidden, fitted to the gun's own renderer bounds - a sleeve in the
    /// bounds would shrink the gun the shot exists to judge. Close-ups
    /// (2026-12-15 hand and claw rework) then judge what a hip shot is
    /// too small to: every rifle's handguard and grip hand, both pistol
    /// grips, the knife fist, the blade's grind and hooked tip, and a
    /// knife profile with the hand on it. If separated tapering fingers,
    /// the glove partition, the thin spine or the blue edge bevel cannot
    /// be seen in those, the model has not passed, however the hip shot
    /// looks. Close-up cameras are placed in root space, so they follow
    /// the anchors if a root ever moves.
    ///
    /// Last, and only last, the arenas are built in memory from the
    /// materials serialised on the ModeManager and every hip pose is shot
    /// again through a world base camera with a viewmodel overlay stacked
    /// on it, the way play composites them. That block is wrapped: if the
    /// arena build or the stack fails for any reason it logs and the
    /// neutral shots already on disk stand. Nothing is saved either way.
    /// </summary>
    public static class ViewmodelCapture
    {
        private const int Width = 1280;
        private const int Height = 720;
        // GameSettings' default horizontal FOV. Restated here rather than
        // read from PlayerPrefs: a capture must be the same picture on
        // every machine, not the editor operator's own setting. If the
        // default ever moves, this is the one number to move with it.
        internal const float DefaultHorizontalFov = 103f;

        public static void CaptureAll()
        {
            Stage4Build.SetupProject();

            string output = GetCommandLineValue("-captureOutput");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(Directory.GetCurrentDirectory(), "PreviewChecksUnity", "v5");
            Directory.CreateDirectory(output);

            GameObject overlayGo = GameObject.Find("Viewmodel Camera");
            if (overlayGo == null)
                throw new InvalidOperationException("Viewmodel Camera not in the generated scene.");
            Transform overlay = overlayGo.transform;
            Camera overlayCamera = overlayGo.GetComponent<Camera>();
            if (overlayCamera == null)
                throw new InvalidOperationException("Viewmodel Camera has no Camera component.");

            string[] names = { "Vandal", "Phantom", "Operator", "Ghost", "Sheriff", "Knife" };
            // Configured ADS positions of the active models, never the
            // dead procedural anchors.
            ViewmodelConfig viewmodelConfig =
                AssetDatabase.LoadAssetAtPath<ViewmodelConfig>(
                    "Assets/_Project/Config/ViewmodelConfig.asset");
            WeaponPresentationData[] presentations = viewmodelConfig != null
                ? viewmodelConfig.Weapons : ViewmodelConfig.CreateDefaults();
            Vector3[] ads = new Vector3[names.Length];
            for (int i = 0; i < ads.Length; i++)
                ads[i] = presentations[i].AdsPosition;
            Transform[] roots = new Transform[names.Length];
            Vector3[] basePositions = new Vector3[names.Length];
            Quaternion[] baseRotations = new Quaternion[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                Transform root = WeaponViewmodels.FindDeep(overlay, names[i] + " Viewmodel");
                if (root == null)
                    throw new InvalidOperationException(names[i] + " Viewmodel not under the viewmodel camera.");
                roots[i] = root;
                basePositions[i] = root.localPosition;
                baseRotations[i] = root.localRotation;
            }

            Camera camera = BuildCaptureCamera();
            RenderTexture target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            target.antiAliasing = 4;
            camera.targetTexture = target;
            // One discarded render first: the first Camera.Render of a
            // freshly generated scene can carry stale environment
            // lighting (the first hip shot came out copper, every later
            // shot of the same gun black), and no player ever sees it.
            PlaceAtOverlay(camera, overlay, overlayCamera);
            camera.Render();
            int shots = 0;
            bool neutralDone = false;
            try
            {
                for (int i = 0; i < names.Length; i++)
                {
                    for (int j = 0; j < roots.Length; j++)
                        roots[j].gameObject.SetActive(j == i);
                    Transform root = roots[i];

                    // Hip, exactly as the rig rests.
                    root.localPosition = basePositions[i];
                    root.localRotation = baseRotations[i];
                    if (names[i] == "Knife")
                        ApplyKnifeHand(root, KnifeAnimationLogic.Idle);
                    PlaceAtOverlay(camera, overlay, overlayCamera);
                    Save(camera, target, Path.Combine(output, names[i].ToLowerInvariant() + "-hip.png"));
                    shots++;

                    if (names[i] != "Operator" && names[i] != "Knife")
                    {
                        // Square, not the hip cant: the rig slerps the
                        // base rotation to identity as the aim blends in.
                        root.localPosition = ads[i];
                        root.localRotation = Quaternion.identity;
                        PlaceAtOverlay(camera, overlay, overlayCamera);
                        bool vandal = names[i] == "Vandal";
                        bool phantom = names[i] == "Phantom";
                        Save(camera, target, Path.Combine(output, names[i].ToLowerInvariant() + "-ads.png"),
                            vandal,
                            vandal ? Path.Combine(output, "vandal-ads-centre.png")
                                : phantom ? Path.Combine(output, "phantom-ads-centre.png") : null,
                            phantom);
                        shots += (vandal || phantom) ? 2 : 1;
                    }

                    // True profile: base place, no cant (the knife's idle
                    // rotation would foreshorten the blade), from the
                    // right, hands and sleeves out of the bounds.
                    root.localPosition = basePositions[i];
                    root.localRotation = Quaternion.identity;
                    if (names[i] == "Knife")
                        ApplyKnifeHand(root, KnifeAnimationLogic.Idle);
                    shots += CaptureSide(camera, target, root,
                        Path.Combine(output, names[i].ToLowerInvariant() + "-side.png"));
                    shots += CaptureCloseups(camera, target, root, names[i], output);
                }

                shots += CaptureOperatorReload(camera, target, overlay, overlayCamera,
                    roots, basePositions, baseRotations, output);
                shots += CaptureKnifeFrames(camera, target, overlay, overlayCamera,
                    roots, basePositions, baseRotations, output);
                neutralDone = true;
            }
            finally
            {
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
                if (!neutralDone)
                {
                    target.Release();
                    UnityEngine.Object.DestroyImmediate(target);
                }
            }

            // The arena shots go last and cannot take the neutral ones
            // with them: a failure in here is a log line, not a lost run.
            int sceneShots = 0;
            try
            {
                sceneShots = CaptureSceneHips(target, overlay, overlayCamera,
                    names, roots, basePositions, baseRotations, output);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Stage4] Scene capture skipped (" + e.Message +
                                 "); the neutral shots stand.\n" + e.StackTrace);
            }
            finally
            {
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }
            Debug.Log("[Stage4] Viewmodel capture: " + (shots + sceneShots) + " PNGs in " + output +
                      " (" + sceneShots + " of them in the arena; Operator and Knife have no ADS " +
                      "shot: the scope hides the root, the knife cannot aim).");
        }

        /// <summary>The bolt rifle's phased reload at its beats, through
        /// OperatorReloadLogic itself - present, magazine out, the
        /// hidden swap, fresh magazine low, seated, bolt back, settle -
        /// named by millisecond of the 3.7 s reload so a contact sheet
        /// sorted by name is the animation. Parts are restored exactly
        /// (zero offset, visible) whatever happens.</summary>
        private static int CaptureOperatorReload(Camera camera, RenderTexture target,
            Transform overlay, Camera overlayCamera, Transform[] roots,
            Vector3[] basePositions, Quaternion[] baseRotations, string output)
        {
            int index = 2; // catalog order: Vandal, Phantom, Operator
            for (int j = 0; j < roots.Length; j++)
                roots[j].gameObject.SetActive(j == index);
            Transform root = roots[index];
            Transform[] magazine = FindParts(root,
                new[] { "Magazine", "MagazineBaseplate" });
            Transform[] bolt = FindParts(root,
                new[] { "BoltBody", "BoltHandle", "BoltKnob" });
            // Imported pivots are the rest pose; offsets ride on them and
            // the finally restores them, never zero.
            Vector3[] magazineRest = new Vector3[magazine.Length];
            for (int j = 0; j < magazine.Length; j++)
                magazineRest[j] = magazine[j].localPosition;
            Vector3[] boltRest = new Vector3[bolt.Length];
            for (int j = 0; j < bolt.Length; j++)
                boltRest[j] = bolt[j].localPosition;
            PlaceAtOverlay(camera, overlay, overlayCamera);
            float[] progress =
                { 0f, 0.10f, 0.20f, 0.30f, 0.45f, 0.58f, 0.70f, 0.82f, 0.92f, 1f };
            try
            {
                for (int i = 0; i < progress.Length; i++)
                {
                    OperatorReloadLogic.Pose pose =
                        OperatorReloadLogic.At(progress[i]);
                    root.localPosition = basePositions[index] + pose.Position;
                    root.localRotation =
                        baseRotations[index] * Quaternion.Euler(pose.Euler);
                    for (int j = 0; j < magazine.Length; j++)
                    {
                        magazine[j].localPosition = magazineRest[j] + pose.Magazine;
                        magazine[j].gameObject.SetActive(pose.MagazineVisible);
                    }
                    for (int j = 0; j < bolt.Length; j++)
                        bolt[j].localPosition = boltRest[j] +
                            new Vector3(0f, 0f, -0.082f * pose.Bolt);
                    string beat = Mathf.RoundToInt(progress[i] * 3700f)
                        .ToString("0000");
                    Save(camera, target, Path.Combine(output,
                        "operator-reload-" + beat + ".png"));
                }
            }
            finally
            {
                root.localPosition = basePositions[index];
                root.localRotation = baseRotations[index];
                for (int j = 0; j < magazine.Length; j++)
                {
                    magazine[j].localPosition = magazineRest[j];
                    magazine[j].gameObject.SetActive(true);
                }
                for (int j = 0; j < bolt.Length; j++)
                    bolt[j].localPosition = boltRest[j];
            }
            return progress.Length;
        }

        // ---- Knife beats ------------------------------------------------------------

        /// <summary>The knife at its beats, on the neutral background at
        /// the overlay's own lens. The pose is composed exactly as
        /// WeaponViewmodels composes it at rest - base position plus the
        /// keyframed offset, base rotation times the keyframed Euler, and
        /// the hand in its own orientation with the finger, thumb and
        /// forearm groups parked by the rig's own ApplyHandGroups. Sway, bob and kick
        /// are zero at rest and the knife never aims, so nothing else in
        /// Update contributes. File names carry the beat in milliseconds
        /// (knife-equip-380.png is the flip starting), so a contact sheet
        /// sorted by name is the animation.</summary>
        private static int CaptureKnifeFrames(Camera camera, RenderTexture target,
            Transform overlay, Camera overlayCamera, Transform[] roots,
            Vector3[] basePositions, Quaternion[] baseRotations, string output)
        {
            int index = roots.Length - 1; // the knife is last in catalog order
            for (int j = 0; j < roots.Length; j++)
                roots[j].gameObject.SetActive(j == index);
            Transform root = roots[index];
            Transform[] hands = FindParts(root, WeaponViewmodels.HandPartNames);
            PlaceAtOverlay(camera, overlay, overlayCamera);

            int shots = 0;
            try
            {
                // The raise, the tilted hold, the dip, the flip caught
                // three times with the fingers open, the catch and the
                // settle - plus idle itself, so the sequence can be
                // judged against the hold it returns to.
                shots += CaptureKnifeSequence(camera, target, root, basePositions[index],
                    baseRotations[index], hands, output, "knife-equip",
                    new[]
                    {
                        0f, 0.08f, 0.15f, 0.28f, 0.38f, 0.46f, 0.53f,
                        0.60f, 0.68f, 0.78f, 0.88f, 1f
                    },
                    KnifeAnimationLogic.EquipAt);
                // Both light arcs at the same beats, so the alternation
                // can be read frame against frame: sunk, mid-slash,
                // across, held, low on the way back, idle.
                float[] light = { 0f, 0.05f, 0.07f, 0.115f, 0.16f, 0.22f, 0.30f, 0.38f };
                shots += CaptureKnifeSequence(camera, target, root, basePositions[index],
                    baseRotations[index], hands, output, "knife-light", light,
                    t => KnifeAnimationLogic.LightAt(t, false));
                shots += CaptureKnifeSequence(camera, target, root, basePositions[index],
                    baseRotations[index], hands, output, "knife-light2", light,
                    t => KnifeAnimationLogic.LightAt(t, true));
                // The heavy is a wide arc with a long recovery, so its
                // frames have to show the windup, the centre of the
                // sweep, the far-left end, the exit below the frame and
                // the low re-entry, not just two ends.
                shots += CaptureKnifeSequence(camera, target, root, basePositions[index],
                    baseRotations[index], hands, output, "knife-heavy",
                    new[]
                    {
                        0f, 0.10f, 0.16f, 0.23f, 0.30f, 0.42f, 0.58f,
                        0.72f, 0.82f, 0.90f
                    },
                    KnifeAnimationLogic.HeavyAt);
            }
            finally
            {
                root.localPosition = basePositions[index];
                root.localRotation = baseRotations[index];
                for (int i = 0; i < hands.Length; i++)
                    hands[i].localRotation = Quaternion.identity;
                ApplyKnifeHand(root, KnifeAnimationLogic.Idle);
            }
            return shots;
        }

        private static int CaptureKnifeSequence(Camera camera, RenderTexture target,
            Transform root, Vector3 basePosition, Quaternion baseRotation,
            Transform[] hands, string output, string prefix, float[] times,
            Func<float, KnifeAnimationLogic.Pose> poseAt)
        {
            for (int i = 0; i < times.Length; i++)
            {
                KnifeAnimationLogic.Pose pose = poseAt(times[i]);
                root.localPosition = basePosition + pose.Position;
                root.localRotation = baseRotation * Quaternion.Euler(pose.Euler);
                // The pose carries the hand's own orientation, the
                // finger opening and the forearm bend, on the equip
                // and the swings alike.
                Quaternion handRotation =
                    KnifeAnimationLogic.HandLocalRotation(pose);
                for (int h = 0; h < hands.Length; h++)
                    hands[h].localRotation = handRotation;
                ApplyKnifeHand(root, pose);
                string beat = Mathf.RoundToInt(times[i] * 1000f).ToString("000");
                Save(camera, target, Path.Combine(output, prefix + "-" + beat + ".png"));
            }
            return times.Length;
        }

        /// <summary>The movable hand groups for a pose, through the
        /// rig's own statement of it, so a screenshot can never show
        /// a hand the game would not.</summary>
        private static void ApplyKnifeHand(Transform root,
            KnifeAnimationLogic.Pose pose)
        {
            KnifeAnimationLogic.ApplyHandGroups(root.Find("KnifeFingers"),
                root.Find("KnifeThumb"),
                FindParts(root, new[] { "Sleeves", "KnifeUpperArm" }), pose);
        }

        // ---- The arena ----------------------------------------------------------------

        /// <summary>Every hip pose against the real range: the arenas
        /// ArenaFactory builds at startup, from the ArenaMaterials
        /// serialised on the scene's ModeManager (read through a
        /// SerializedObject, so no material path is restated here to go
        /// stale), shot from where the generated scene already puts the
        /// player - the range firing point, looking down the lane -
        /// through a world base camera with a viewmodel overlay in its
        /// stack, which is how URP composites play. Targets and bots are
        /// ModeManager's pools and are not built: this shot judges the
        /// gun's size, light and silhouette against the place, and a
        /// dummy would only be set dressing. Post stays off, as it is in
        /// the neutral shots, so the two can be compared; shadows are on,
        /// because the world has them. The arenas and both cameras are
        /// destroyed again and the scene is never saved.</summary>
        private static int CaptureSceneHips(RenderTexture target, Transform overlay,
            Camera overlayCamera, string[] names, Transform[] roots,
            Vector3[] basePositions, Quaternion[] baseRotations, string output)
        {
            GameObject systems = GameObject.Find("Systems");
            ModeManager modes = systems != null ? systems.GetComponent<ModeManager>() : null;
            if (modes == null)
                throw new InvalidOperationException("No ModeManager on Systems to take materials from.");
            GameObject mainGo = GameObject.Find("Main Camera");
            Camera main = mainGo != null ? mainGo.GetComponent<Camera>() : null;
            if (main == null)
                throw new InvalidOperationException("Main Camera not in the generated scene.");

            GameObject arenas = new GameObject("Capture Arenas (never saved)");
            GameObject worldGo = null;
            GameObject viewGo = null;
            try
            {
                ArenaFactory.BuildArenas(arenas.transform, ReadArenaMaterials(modes));

                worldGo = new GameObject("Scene Capture Camera");
                Camera world = worldGo.AddComponent<Camera>();
                world.transform.position = main.transform.position;
                world.transform.rotation = main.transform.rotation;
                world.clearFlags = main.clearFlags;
                world.backgroundColor = main.backgroundColor;
                world.cullingMask = main.cullingMask; // everything but the Viewmodel layer
                world.nearClipPlane = main.nearClipPlane;
                world.farClipPlane = main.farClipPlane;
                world.allowHDR = main.allowHDR;
                // The scene camera's own fieldOfView is whatever the
                // editor left there: FirstPersonCamera applies the
                // setting at runtime, converting horizontal through the
                // aspect, so the capture does the same sum at the default.
                world.fieldOfView = 2f * Mathf.Atan(
                    Mathf.Tan(DefaultHorizontalFov * 0.5f * Mathf.Deg2Rad) *
                    Height / Width) * Mathf.Rad2Deg;
                world.targetTexture = target;
                world.aspect = (float)Width / Height;
                UniversalAdditionalCameraData worldData = world.GetUniversalAdditionalCameraData();
                worldData.renderType = CameraRenderType.Base;
                worldData.renderShadows = true;
                worldData.renderPostProcessing = false;
                worldData.antialiasing = AntialiasingMode.None;

                viewGo = new GameObject("Scene Capture Viewmodel Camera");
                Camera view = viewGo.AddComponent<Camera>();
                view.transform.position = overlay.position;
                view.transform.rotation = overlay.rotation;
                view.clearFlags = CameraClearFlags.Depth;
                view.cullingMask = overlayCamera.cullingMask;
                view.fieldOfView = overlayCamera.fieldOfView;
                view.nearClipPlane = overlayCamera.nearClipPlane;
                view.farClipPlane = overlayCamera.farClipPlane;
                view.allowHDR = overlayCamera.allowHDR;
                // No target of its own in a stack, so say what shape the
                // picture is rather than inherit the batch screen's.
                view.aspect = (float)Width / Height;
                UniversalAdditionalCameraData viewData = view.GetUniversalAdditionalCameraData();
                viewData.renderType = CameraRenderType.Overlay;
                viewData.renderShadows = false;
                viewData.renderPostProcessing = false;
                viewData.antialiasing = AntialiasingMode.None;
                worldData.cameraStack.Add(view);

                // The same discarded first render as the neutral shots,
                // now with shadows and a sky to warm up as well.
                world.Render();

                int shots = 0;
                for (int i = 0; i < names.Length; i++)
                {
                    for (int j = 0; j < roots.Length; j++)
                        roots[j].gameObject.SetActive(j == i);
                    roots[i].localPosition = basePositions[i];
                    roots[i].localRotation = baseRotations[i];
                    if (names[i] == "Knife")
                        ApplyKnifeHand(roots[i], KnifeAnimationLogic.Idle);
                    Save(world, target,
                        Path.Combine(output, names[i].ToLowerInvariant() + "-scene-hip.png"));
                    shots++;
                }
                return shots;
            }
            finally
            {
                if (viewGo != null)
                    UnityEngine.Object.DestroyImmediate(viewGo);
                if (worldGo != null)
                    UnityEngine.Object.DestroyImmediate(worldGo);
                UnityEngine.Object.DestroyImmediate(arenas);
            }
        }

        /// <summary>The ModeManager's serialised ArenaMaterials, field by
        /// field. A field the setup did not fill comes back null and
        /// ArenaFactory.Resolve substitutes for it, exactly as at
        /// startup; a missing property is a renamed field and throws, so
        /// the caller logs it instead of photographing magenta.</summary>
        internal static ArenaMaterials ReadArenaMaterials(ModeManager modes)
        {
            SerializedProperty materials =
                new SerializedObject(modes).FindProperty("_materials");
            if (materials == null)
                throw new InvalidOperationException("ModeManager has no serialised _materials.");
            return new ArenaMaterials
            {
                Floor = MaterialOf(materials, "Floor"),
                Wall = MaterialOf(materials, "Wall"),
                Accent = MaterialOf(materials, "Accent"),
                Crate = MaterialOf(materials, "Crate"),
                TargetBody = MaterialOf(materials, "TargetBody"),
                TargetHead = MaterialOf(materials, "TargetHead"),
                TargetDark = MaterialOf(materials, "TargetDark"),
                BotBody = MaterialOf(materials, "BotBody"),
                BotGlow = MaterialOf(materials, "BotGlow"),
                SphereTarget = MaterialOf(materials, "SphereTarget"),
                EnemyOutline = MaterialOf(materials, "EnemyOutline"),
                Grass = MaterialOf(materials, "Grass"),
                Earth = MaterialOf(materials, "Earth"),
                Rubber = MaterialOf(materials, "Rubber"),
                Sandbag = MaterialOf(materials, "Sandbag"),
                Steel = MaterialOf(materials, "Steel"),
                WhitePaint = MaterialOf(materials, "WhitePaint"),
                Bark = MaterialOf(materials, "Bark"),
                Foliage = MaterialOf(materials, "Foliage"),
                Mountain = MaterialOf(materials, "Mountain"),
                Vest = MaterialOf(materials, "Vest"),
                Skin = MaterialOf(materials, "Skin"),
                HardGear = MaterialOf(materials, "HardGear"),
                Clouds = MaterialOf(materials, "Clouds")
            };
        }

        private static Material MaterialOf(SerializedProperty materials, string field)
        {
            SerializedProperty property = materials.FindPropertyRelative(field);
            if (property == null)
                throw new InvalidOperationException("ArenaMaterials has no field " + field + ".");
            return property.objectReferenceValue as Material;
        }

        // ---- Cameras and shots ----------------------------------------------------------

        private static Camera BuildCaptureCamera()
        {
            GameObject go = new GameObject("Viewmodel Capture Camera");
            Camera camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.36f, 0.42f, 0.47f);
            camera.cullingMask = 1 << GameLayers.Viewmodel;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 10f;
            camera.allowHDR = true;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            return camera;
        }

        private static void PlaceAtOverlay(Camera camera, Transform overlay, Camera overlayCamera)
        {
            camera.transform.position = overlay.position;
            camera.transform.rotation = overlay.rotation;
            // The overlay's own lens, never a number restated here.
            camera.fieldOfView = overlayCamera.fieldOfView;
            camera.nearClipPlane = overlayCamera.nearClipPlane;
            camera.farClipPlane = overlayCamera.farClipPlane;
        }

        /// <summary>The hand and blade close-ups for one root, which is
        /// already square at its base place. Guns are photographed from
        /// their left, the side the player sees; the knife from local
        /// +X, the side its idle cant turns to the eye and the side its
        /// fingers wrap down. Targets are the builder's own anchors
        /// (handguard stations, grip tops, ring and blade), restated
        /// only as where to point a camera - a few centimetres of drift
        /// would still frame the hand, never misjudge the model.</summary>
        private static int CaptureCloseups(Camera camera, RenderTexture target,
            Transform root, string name, string output)
        {
            string file = name.ToLowerInvariant();
            switch (name)
            {
                case "Vandal":
                    return Closeup(camera, target, root, output, file + "-handguard-close.png",
                               new Vector3(-0.34f, 0.15f, 0.03f), new Vector3(-0.02f, -0.03f, 0.27f)) +
                           Closeup(camera, target, root, output, file + "-grip-close.png",
                               new Vector3(-0.32f, 0.06f, -0.44f), new Vector3(0f, -0.11f, -0.15f));
                case "Phantom":
                    return Closeup(camera, target, root, output, file + "-handguard-close.png",
                               new Vector3(-0.34f, 0.15f, 0.02f), new Vector3(-0.02f, -0.02f, 0.26f)) +
                           Closeup(camera, target, root, output, file + "-grip-close.png",
                               new Vector3(-0.32f, 0.06f, -0.44f), new Vector3(0f, -0.11f, -0.15f));
                case "Operator":
                    return Closeup(camera, target, root, output, file + "-handguard-close.png",
                               new Vector3(-0.34f, 0.16f, 0.06f), new Vector3(-0.02f, -0.02f, 0.30f)) +
                           Closeup(camera, target, root, output, file + "-grip-close.png",
                               new Vector3(-0.32f, 0.06f, -0.47f), new Vector3(0f, -0.11f, -0.18f)) +
                           Closeup(camera, target, root, output, file + "-window-close.png",
                               new Vector3(-0.46f, 0.14f, -0.06f), new Vector3(0f, 0.01f, -0.01f)) +
                           Closeup(camera, target, root, output, file + "-magazine-close.png",
                               new Vector3(-0.34f, -0.02f, -0.22f), new Vector3(0f, -0.09f, 0.03f));
                case "Ghost":
                    return Closeup(camera, target, root, output, file + "-hands-close.png",
                        new Vector3(-0.30f, 0.09f, -0.38f), new Vector3(0f, -0.09f, -0.09f));
                case "Sheriff":
                    return Closeup(camera, target, root, output, file + "-hands-close.png",
                        new Vector3(-0.30f, 0.07f, -0.39f), new Vector3(0f, -0.11f, -0.10f));
                case "Knife":
                    return Closeup(camera, target, root, output, "knife-hand-close.png",
                               new Vector3(0.32f, 0.10f, -0.20f), new Vector3(0f, -0.03f, 0.05f)) +
                           Closeup(camera, target, root, output, "knife-blade-close.png",
                               new Vector3(0.32f, 0.08f, 0.05f), new Vector3(0f, 0.015f, 0.175f)) +
                           Closeup(camera, target, root, output, "knife-side-hands.png",
                               new Vector3(0.62f, 0.01f, 0.10f), new Vector3(0f, 0f, 0.10f));
                default:
                    return 0;
            }
        }

        /// <summary>One root-space close-up at a longer lens than the
        /// overlay, so a 16 mm finger and a 3.6 mm spine are judged on
        /// their geometry and not on perspective. The centre marker the
        /// save draws means nothing here; these are not sight shots.</summary>
        private static int Closeup(Camera camera, RenderTexture target,
            Transform root, string output, string file,
            Vector3 localCamera, Vector3 localTarget)
        {
            camera.fieldOfView = 38f;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 10f;
            camera.transform.position = root.TransformPoint(localCamera);
            camera.transform.LookAt(root.TransformPoint(localTarget), root.up);
            Save(camera, target, Path.Combine(output, file));
            return 1;
        }

        /// <summary>One profile with the hands and sleeves hidden for the
        /// bounds and the shot, and put back exactly as they were - a
        /// model rebuilt without a part simply has nothing to hide.</summary>
        private static int CaptureSide(Camera camera, RenderTexture target,
            Transform root, string path)
        {
            Transform[] hands = FindParts(root, WeaponViewmodels.HandPartNames);
            bool[] wasActive = new bool[hands.Length];
            try
            {
                for (int i = 0; i < hands.Length; i++)
                {
                    wasActive[i] = hands[i].gameObject.activeSelf;
                    hands[i].gameObject.SetActive(false);
                }
                PlaceSide(camera, root);
                Save(camera, target, path);
                return 1;
            }
            finally
            {
                for (int i = 0; i < hands.Length; i++)
                    hands[i].gameObject.SetActive(wasActive[i]);
            }
        }

        private static void PlaceSide(Camera camera, Transform root)
        {
            // Active renderers only: the hidden hands must not size it.
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
            if (renderers.Length == 0)
                throw new InvalidOperationException(root.name + " has no renderers to photograph.");
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);

            camera.fieldOfView = 40f;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 10f;
            float halfTan = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float distance = Mathf.Max(
                bounds.size.y * 0.5f / halfTan,
                bounds.size.z * 0.5f / (halfTan * Width / Height)) * 1.22f + bounds.size.x;
            camera.transform.position = bounds.center + root.right * distance;
            camera.transform.LookAt(bounds.center, root.up);
        }

        /// <summary>The named direct children a root actually has. Parts
        /// are baked in root space under the root, so a name is the whole
        /// lookup and a missing one is skipped, not an error.</summary>
        private static Transform[] FindParts(Transform root, string[] names)
        {
            List<Transform> found = new List<Transform>();
            for (int i = 0; i < names.Length; i++)
            {
                Transform part = WeaponViewmodels.FindDeep(root, names[i]);
                if (part != null)
                    found.Add(part);
            }
            return found.ToArray();
        }

        private static void Save(Camera camera, RenderTexture target, string path,
            bool vandalFrame = false, string centrePath = null,
            bool phantomFrame = false)
        {
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
            RenderTexture.active = previous;

            // The Vandal frame first, so the centre marker below sits
            // over it exactly as the player's crosshair sits over the
            // HUD's.
            if (vandalFrame)
                DrawVandalFrame(image);
            if (phantomFrame)
                DrawPhantomFrame(image);

            // Centre marker, drawn after the render (see the class note).
            Color marker = new Color(0f, 1f, 0.85f);
            for (int d = -9; d <= 9; d++)
            {
                if (Mathf.Abs(d) < 3)
                    continue;
                image.SetPixel(Width / 2 + d, Height / 2, marker);
                image.SetPixel(Width / 2, Height / 2 + d, marker);
            }
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            Debug.Log("[Stage4] Captured " + path);
            if (centrePath != null)
            {
                // The middle of that same render at its own pixels -
                // frame, marker and the top of the gun, nothing
                // re-rendered at a kinder lens and nothing upscaled.
                // Screen rows 240 to 560 are texture rows 160 to 480:
                // a Texture2D counts from the bottom.
                const int cropWidth = 560;
                const int cropHeight = 320;
                Texture2D crop = new Texture2D(cropWidth, cropHeight,
                    TextureFormat.RGBA32, false);
                crop.SetPixels(image.GetPixels((Width - cropWidth) / 2,
                    Height - 560, cropWidth, cropHeight));
                crop.Apply();
                File.WriteAllBytes(centrePath, crop.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(crop);
                Debug.Log("[Stage4] Captured " + centrePath);
            }
            UnityEngine.Object.DestroyImmediate(image);
        }

        /// <summary>The HUD frame into a capture, from the logic's own
        /// segments (see the class note). The capture is 16:9, so its
        /// share of the 1080p reference is one number; the frame's
        /// origin is the centre pixel the marker is drawn on, glow pass
        /// under core pass, each pixel covered by its distance to the
        /// run - the raster twin of the graphic's two quad passes.</summary>
        private static void DrawVandalFrame(Texture2D image)
        {
            float scale = Height / VandalAdsReticleLogic.ReferenceHeight;
            DrawFramePass(image, scale, VandalAdsReticleLogic.Segments,
                VandalAdsReticleLogic.GlowWidth, VandalAdsReticleLogic.GlowColour);
            DrawFramePass(image, scale, VandalAdsReticleLogic.Segments,
                VandalAdsReticleLogic.CoreWidth, VandalAdsReticleLogic.CoreColour);
        }

        /// <summary>The Phantom arch into a capture, on the Vandal
        /// frame's terms and from its logic's own arrays: glow pass,
        /// core pass, then the stars tested pixel by pixel against
        /// the same eight points the graphic fans. The centre marker
        /// is drawn after, over the centre star, as the player's
        /// crosshair sits over it in play.</summary>
        private static void DrawPhantomFrame(Texture2D image)
        {
            float scale = Height / PhantomAdsReticleLogic.ReferenceHeight;
            DrawFramePass(image, scale, PhantomAdsReticleLogic.Segments,
                PhantomAdsReticleLogic.GlowWidth, PhantomAdsReticleLogic.GlowColour);
            DrawFramePass(image, scale, PhantomAdsReticleLogic.Segments,
                PhantomAdsReticleLogic.CoreWidth, PhantomAdsReticleLogic.CoreColour);
            PhantomAdsReticleLogic.Star[] stars = PhantomAdsReticleLogic.Stars;
            for (int i = 0; i < stars.Length; i++)
                DrawStar(image, scale, stars[i], i == stars.Length - 1
                    ? PhantomAdsReticleLogic.CentreStarColour
                    : PhantomAdsReticleLogic.StarColour);
        }

        private static void DrawStar(Texture2D image, float scale,
            PhantomAdsReticleLogic.Star star, Color colour)
        {
            Vector2[] points = PhantomAdsReticleLogic.StarPoints(star);
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Width / 2 +
                (star.Centre.x - star.Radius - 2f) * scale));
            int x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(Width / 2 +
                (star.Centre.x + star.Radius + 2f) * scale));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Height / 2 +
                (star.Centre.y - star.Radius - 2f) * scale));
            int y1 = Mathf.Min(Height - 1, Mathf.CeilToInt(Height / 2 +
                (star.Centre.y + star.Radius + 2f) * scale));
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 point = new Vector2((x - Width / 2) / scale,
                        (y - Height / 2) / scale);
                    // Even-odd, the star being concave.
                    bool inside = false;
                    for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
                    {
                        if ((points[i].y > point.y) != (points[j].y > point.y) &&
                            point.x < (points[j].x - points[i].x) *
                                (point.y - points[i].y) /
                                (points[j].y - points[i].y) + points[i].x)
                            inside = !inside;
                    }
                    if (!inside)
                        continue;
                    Color under = image.GetPixel(x, y);
                    image.SetPixel(x, y, new Color(
                        colour.r * colour.a + under.r * (1f - colour.a),
                        colour.g * colour.a + under.g * (1f - colour.a),
                        colour.b * colour.a + under.b * (1f - colour.a), 1f));
                }
            }
        }

        private static void DrawFramePass(Texture2D image, float scale,
            VandalAdsReticleLogic.Segment[] segments, float width, Color colour)
        {
            float half = width * 0.5f;
            foreach (VandalAdsReticleLogic.Segment segment in segments)
            {
                float margin = half + 2f / scale;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Width / 2 +
                    (Mathf.Min(segment.A.x, segment.B.x) - margin) * scale));
                int x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(Width / 2 +
                    (Mathf.Max(segment.A.x, segment.B.x) + margin) * scale));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Height / 2 +
                    (Mathf.Min(segment.A.y, segment.B.y) - margin) * scale));
                int y1 = Mathf.Min(Height - 1, Mathf.CeilToInt(Height / 2 +
                    (Mathf.Max(segment.A.y, segment.B.y) + margin) * scale));
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        Vector2 point = new Vector2((x - Width / 2) / scale,
                            (y - Height / 2) / scale);
                        float coverage = Mathf.Clamp01(0.5f +
                            (half - VandalAdsReticleLogic.DistanceToSegment(
                                point, segment)) * scale);
                        if (coverage <= 0f)
                            continue;
                        Color under = image.GetPixel(x, y);
                        float alpha = colour.a * coverage;
                        image.SetPixel(x, y, new Color(
                            colour.r * alpha + under.r * (1f - alpha),
                            colour.g * alpha + under.g * (1f - alpha),
                            colour.b * alpha + under.b * (1f - alpha), 1f));
                    }
                }
            }
        }

        internal static string GetCommandLineValue(string flag)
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
