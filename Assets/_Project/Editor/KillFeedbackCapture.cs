using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Real Unity screenshots of the counted kill badge: the finisher's
    /// whole ceremony as a frame sequence (shards in, a pulse per beat,
    /// the fifth beat's burst, the shine, the settle), every theme's
    /// five at the burst, and levels one to four on their last beat.
    /// Editor only, PNGs outside Assets, nothing saved.
    ///
    ///     Unity -batchmode -quit -projectPath &lt;project&gt;
    ///       -executeMethod FpsTraining.EditorTools.KillFeedbackCapture.CaptureKillFeedback
    ///       [-captureOutput &lt;folder&gt;]
    ///
    /// Staged and stated: the real KillBadge and KillBadgeFlash geometry
    /// posed at stated ages through SetAnimationAge, in a canvas built to
    /// the HUD's own numbers (1920x1080 scaler, badge 340x190 anchored
    /// 168 px up from the bottom, the HUD's scale/rise/alpha/flash
    /// functions applied per frame) over the generated scene's own
    /// camera view, with a plain white cross at screen centre standing
    /// in for the reticle so clearance can be judged. No kill is fired
    /// and no sound is played; the beats themselves are proved in
    /// KillBeatTests. ScreenSpaceCamera only so a RenderTexture can see
    /// the canvas - same terms as DamageCapture. Each shot also gets a
    /// badge-region crop, unscaled pixels, because the ceremony is a
    /// banner and banners are small in a 1080p frame.
    /// </summary>
    public static class KillFeedbackCapture
    {
        private const int Width = 1920;
        private const int Height = 1080;
        private const float BadgeY = 168f; // HudAndPause.KillBadgeY

        public static void CaptureKillFeedback()
        {
            Stage4Build.SetupProject();
            string output = ViewmodelCapture.GetCommandLineValue("-captureOutput");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(Directory.GetCurrentDirectory(),
                    "PreviewChecksUnity", "kill-feedback");
            Directory.CreateDirectory(output);

            GameObject mainGo = GameObject.Find("Main Camera");
            Camera main = mainGo != null ? mainGo.GetComponent<Camera>() : null;
            if (main == null)
                throw new InvalidOperationException("Main Camera not in the generated scene.");

            StringBuilder report = new StringBuilder();
            report.AppendLine("Counted kill badge - real Unity capture");
            report.AppendLine("Staged: real badge geometry posed at stated ages in the " +
                "HUD's banner slot over the scene camera; white cross = reticle stand-in; " +
                "no kill fired, no sound. Beats at 0 / 0.115 / 0.230 / 0.345 / 0.460 s.");
            GameObject host = new GameObject("Kill Feedback Capture (never saved)");
            GameObject cameraGo = null;
            RenderTexture target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGB32);
            target.antiAliasing = 4;
            int shots = 0;
            try
            {
                Camera camera = BuildCamera(main, target, out cameraGo);
                KillBadge badge;
                KillBadgeFlash flash;
                RectTransform root = BuildStage(host.transform, camera,
                    out badge, out flash);
                Canvas.ForceUpdateCanvases();
                camera.Render(); // discarded warm-up, as the other tools

                // The ceremony, one theme, start to settle.
                float[] ages = { 0.02f, 0.13f, 0.24f, 0.36f, 0.48f, 0.58f, 0.72f, 0.92f };
                string[] labels =
                {
                    "shards converging, first pulse", "second beat",
                    "third beat, halo turning", "fourth beat",
                    "fifth beat: burst and core flash", "sparks out, shine crossing",
                    "shine leaving, sparks fading", "settling into the fade"
                };
                for (int i = 0; i < ages.Length; i++)
                {
                    string name = "vandal-five-" +
                        Mathf.RoundToInt(ages[i] * 1000f).ToString("000") + "ms.png";
                    Pose(root, badge, flash, KillTheme.Vandal, 5, false, ages[i]);
                    Save(camera, target, Path.Combine(output, name));
                    shots++;
                    report.AppendLine(name + " - " + labels[i] + ".");
                }

                // Every theme's five at the burst, headshot on one.
                for (int t = 0; t < KillThemes.Count; t++)
                {
                    KillTheme theme = (KillTheme)t;
                    string name = theme.ToString().ToLowerInvariant() +
                        "-five-burst.png";
                    Pose(root, badge, flash, theme, 5, theme == KillTheme.Sheriff, 0.56f);
                    Save(camera, target, Path.Combine(output, name));
                    shots++;
                    report.AppendLine(name + " - five at 0.56 s" +
                        (theme == KillTheme.Sheriff ? ", headshot marker." : "."));
                }

                // One to four on their last beat: pulses, no ceremony.
                for (int level = 1; level <= 4; level++)
                {
                    float age = KillSynth.BeatTimeSeconds(level, level - 1) + 0.05f;
                    string name = "vandal-level" + level + "-last-beat.png";
                    Pose(root, badge, flash, KillTheme.Vandal, level, false, age);
                    Save(camera, target, Path.Combine(output, name));
                    shots++;
                    report.AppendLine(name + " - level " + level + " at " +
                        age.ToString("0.000") + " s.");
                }
            }
            finally
            {
                if (cameraGo != null)
                    UnityEngine.Object.DestroyImmediate(cameraGo);
                UnityEngine.Object.DestroyImmediate(host);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                File.WriteAllText(Path.Combine(output, "kill-feedback-capture.txt"),
                    report.ToString());
            }
            Debug.Log("[Stage4] Kill feedback capture: " + shots +
                      " PNGs (plus crops) in " + output + ".");
        }

        /// <summary>The HUD's per-frame badge numbers, applied exactly as
        /// HudAndPause.UpdateKillBadge applies them, plus the overlay
        /// posed at the same age.</summary>
        private static void Pose(RectTransform root, KillBadge badge,
            KillBadgeFlash flash, KillTheme theme, int level, bool headshot,
            float age)
        {
            badge.Show(theme, level, headshot);
            badge.SetAnimationAge(age);
            float scale = KillBadgeLogic.ScaleAt(age);
            badge.rectTransform.localScale = new Vector3(scale, scale, 1f);
            badge.color = new Color(1f, 1f, 1f, KillBadgeLogic.AlphaAt(age));
            root.anchoredPosition = new Vector2(0f,
                BadgeY + KillBadgeLogic.RiseAt(age));
            float flashScale = KillBadgeLogic.FlashScaleAt(age);
            flash.rectTransform.localScale =
                new Vector3(flashScale, flashScale, 1f);
            Color colour = headshot
                ? new Color(1f, 0.35f, 0.18f)
                : KillThemes.Spec(theme).Accent;
            colour.a = KillBadgeLogic.FlashAlphaAt(age);
            flash.color = colour;
            badge.SetAllDirty();
            flash.SetAllDirty();
            badge.canvasRenderer.cull = false;
            flash.canvasRenderer.cull = false;
            Canvas.ForceUpdateCanvases();
        }

        private static RectTransform BuildStage(Transform parent, Camera camera,
            out KillBadge badge, out KillBadgeFlash flash)
        {
            GameObject canvasGo = new GameObject("Kill Capture Canvas");
            canvasGo.transform.SetParent(parent, false);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 0.3f;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // The reticle stand-in: a plain white cross at centre.
            MakeBar(canvasGo.transform, new Vector2(26f, 2f));
            MakeBar(canvasGo.transform, new Vector2(2f, 26f));

            KillBadge.Prebuild();
            RectTransform root = MakeRect("KillBadge", canvasGo.transform);
            root.anchorMin = new Vector2(0.5f, 0f);
            root.anchorMax = new Vector2(0.5f, 0f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.anchoredPosition = new Vector2(0f, BadgeY);
            root.sizeDelta = new Vector2(340f, 190f);

            RectTransform flashRect = MakeRect("KillBadgeFlash", root);
            flashRect.sizeDelta = new Vector2(340f, 190f);
            flash = flashRect.gameObject.AddComponent<KillBadgeFlash>();
            flash.raycastTarget = false;

            RectTransform badgeRect = MakeRect("KillEmblem", root);
            badgeRect.sizeDelta = new Vector2(340f, 190f);
            badge = badgeRect.gameObject.AddComponent<KillBadge>();
            badge.raycastTarget = false;
            return root;
        }

        private static void MakeBar(Transform parent, Vector2 size)
        {
            RectTransform rect = MakeRect("Reticle Stand-In", parent);
            rect.sizeDelta = size;
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white;
            image.raycastTarget = false;
        }

        private static RectTransform MakeRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            return rect;
        }

        private static Camera BuildCamera(Camera main, RenderTexture target,
            out GameObject go)
        {
            go = new GameObject("Kill Feedback Capture Camera");
            Camera camera = go.AddComponent<Camera>();
            camera.clearFlags = main.clearFlags;
            camera.backgroundColor = main.backgroundColor;
            camera.cullingMask = main.cullingMask;
            camera.nearClipPlane = main.nearClipPlane;
            camera.farClipPlane = main.farClipPlane;
            camera.allowHDR = main.allowHDR;
            camera.targetTexture = target;
            camera.aspect = (float)Width / Height;
            camera.transform.position = main.transform.position;
            camera.transform.rotation = main.transform.rotation;
            camera.fieldOfView = 2f * Mathf.Atan(
                Mathf.Tan(ViewmodelCapture.DefaultHorizontalFov * 0.5f * Mathf.Deg2Rad) *
                Height / Width) * Mathf.Rad2Deg;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = true;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            return camera;
        }

        private static void Save(Camera camera, RenderTexture target, string path)
        {
            camera.Render(); // UI mesh rebuild lands, then the real frame
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, image.EncodeToPNG());

            // The banner region, unscaled: centred, bottom 460 px, which
            // holds the widest spark and shows the reticle is not in it.
            const int cropWidth = 820;
            const int cropHeight = 460;
            Texture2D crop = new Texture2D(cropWidth, cropHeight,
                TextureFormat.RGBA32, false);
            crop.SetPixels(image.GetPixels((Width - cropWidth) / 2, 0,
                cropWidth, cropHeight));
            crop.Apply();
            File.WriteAllBytes(path.Substring(0, path.Length - 4) + "-crop.png",
                crop.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(crop);
            UnityEngine.Object.DestroyImmediate(image);
            Debug.Log("[Stage4] Captured " + path);
        }
    }
}
