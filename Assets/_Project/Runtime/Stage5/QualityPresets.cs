using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FpsTraining.Stage5
{
    public enum QualityPresetId { Low = 0, Medium = 1, High = 2, Custom = 3 }

    /// <summary>One preset as plain numbers. The pipeline half mirrors
    /// GraphicsTiers so the two tables can never drift; the rest is what
    /// stage 5 adds on top.</summary>
    public struct QualityPreset
    {
        public QualityPresetId Id;
        /// <summary>GraphicsTiers index this preset drives, -1 = custom
        /// values applied directly.</summary>
        public int LegacyTier;
        public int MsaaSamples;
        public float RenderScale;
        public float ShadowDistance;
        public int ShadowCascades;
        /// <summary>Desired main-light shadowmap size. URP 14 exposes
        /// UniversalRenderPipelineAsset.mainLightShadowmapResolution as
        /// get-only, so this is NOT applied at runtime - it is recorded
        /// for the build task, which can set the asset in the Editor.
        /// ApplyResult.ShadowResolutionApplied stays false on purpose.</summary>
        public int DesiredShadowResolution;
        /// <summary>-1 = no SMAA, else AntialiasingQuality 0..2.</summary>
        public int SmaaQuality;
        public float BloomIntensity;
        /// <summary>Budget the effects pools should honour. Nothing in
        /// the current build consumes it yet (EffectsPool sizes are
        /// compile-time constants), so it is advisory until the
        /// integrator wires it - not a claim that low spawns less.</summary>
        public int ParticleBudget;
        /// <summary>0 low / 1 medium / 2 high, same advisory status.</summary>
        public int EffectsQuality;
        /// <summary>Always true, every preset: enemy outlines are
        /// readability, not decoration, and low quality keeps them.</summary>
        public bool KeepEnemyOutline;

        public bool PostProcessing
        {
            get { return BloomIntensity > 0f || SmaaQuality >= 0; }
        }
    }

    /// <summary>What Apply actually did, so the settings page and the
    /// final report never claim more than the pipeline allowed.</summary>
    public struct QualityApplyResult
    {
        public bool PipelineApplied;
        public bool CameraApplied;
        public bool BloomApplied;
        public bool ShadowCascadesApplied;
        public bool ShadowResolutionApplied;
        public string Note;
    }

    /// <summary>
    /// Low / medium / high / custom over the pipeline that really exists:
    /// URP 14, MSAA + render scale + shadow distance on the asset, SMAA
    /// and a code-built bloom Volume owned by GraphicsApplier. Named
    /// presets therefore go THROUGH GameSettings.SetGraphicsQuality,
    /// which fires GraphicsChanged and lets GraphicsApplier do its own
    /// work (bloom included); this class only adds shadow cascades.
    /// Custom values cannot reach that private bloom Volume, so a custom
    /// apply sets pipeline + camera directly and reports
    /// BloomApplied=false instead of pretending.
    ///
    /// There is no TAA, motion blur, depth of field or tonemapping in
    /// this project to toggle, and no runtime shadow-resolution setter
    /// in URP 14. Particle/effects numbers are budgets for the
    /// integrator. All preset numbers are project estimates.
    /// </summary>
    public static class QualityPresets
    {
        public static QualityPreset For(QualityPresetId id)
        {
            switch (id)
            {
                case QualityPresetId.Low:
                    return FromTier(id, GraphicsTiers.Low, 1, 1024, 128, 0);
                case QualityPresetId.High:
                    return FromTier(id, GraphicsTiers.High, 4, 2048, 1024, 2);
                case QualityPresetId.Custom:
                    QualityPreset custom = FromTier(QualityPresetId.Custom,
                        GraphicsTiers.Medium, 2, 2048, 384, 1);
                    custom.LegacyTier = -1;
                    return custom;
                default:
                    return FromTier(QualityPresetId.Medium,
                        GraphicsTiers.Medium, 2, 2048, 384, 1);
            }
        }

        private static QualityPreset FromTier(QualityPresetId id, int tier,
            int cascades, int shadowResolution, int particles, int effects)
        {
            GraphicsTier t = GraphicsTiers.For(tier);
            return new QualityPreset
            {
                Id = id,
                LegacyTier = tier,
                MsaaSamples = t.MsaaSamples,
                RenderScale = t.RenderScale,
                ShadowDistance = t.ShadowDistance,
                ShadowCascades = cascades,
                DesiredShadowResolution = shadowResolution,
                SmaaQuality = t.SmaaQuality,
                BloomIntensity = t.BloomIntensity,
                ParticleBudget = particles,
                EffectsQuality = effects,
                KeepEnemyOutline = true
            };
        }

        public static QualityPresetId FromLegacyTier(int tier)
        {
            switch (GraphicsTiers.Clamp(tier))
            {
                case GraphicsTiers.Low: return QualityPresetId.Low;
                case GraphicsTiers.High: return QualityPresetId.High;
                default: return QualityPresetId.Medium;
            }
        }

        public static string NameKey(QualityPresetId id)
        {
            switch (id)
            {
                case QualityPresetId.Low: return "settings.quality_low";
                case QualityPresetId.High: return "settings.quality_high";
                case QualityPresetId.Custom: return "settings.quality_custom";
                default: return "settings.quality_medium";
            }
        }

        /// <summary>
        /// Apply a preset. settings may be null only for a custom preset
        /// in a probe; mainCamera may be null (camera half reported as
        /// not applied). disableBlurAndPost is the accessibility switch:
        /// it wins over the preset and turns camera post-processing off
        /// after everything else. Never touches EnemyHighlight.
        /// </summary>
        public static QualityApplyResult Apply(QualityPreset preset,
            GameSettings settings, Camera mainCamera, bool disableBlurAndPost)
        {
            QualityApplyResult result = new QualityApplyResult
            {
                Note = "shadow resolution is get-only in URP 14; " +
                       "particle/effects budgets are advisory"
            };

            if (preset.LegacyTier >= 0 && settings != null)
            {
                // Fires GraphicsChanged -> GraphicsApplier sets MSAA,
                // render scale, shadow distance, SMAA and bloom.
                settings.SetGraphicsQuality(preset.LegacyTier);
                result.PipelineApplied = true;
                result.CameraApplied = mainCamera != null;
                result.BloomApplied = true;
            }
            else
            {
                UniversalRenderPipelineAsset pipeline = Pipeline();
                if (pipeline != null)
                {
                    pipeline.msaaSampleCount = preset.MsaaSamples;
                    pipeline.renderScale = preset.RenderScale;
                    pipeline.shadowDistance = preset.ShadowDistance;
                    pipeline.supportsHDR = true;
                    result.PipelineApplied = true;
                }
                result.CameraApplied = ApplyCamera(mainCamera, preset);
                result.BloomApplied = false;
                result.Note += "; custom bloom needs GraphicsApplier " +
                               "to expose its Volume";
            }

            UniversalRenderPipelineAsset asset = Pipeline();
            if (asset != null)
            {
                asset.shadowCascadeCount =
                    Mathf.Clamp(preset.ShadowCascades, 1, 4);
                result.ShadowCascadesApplied = true;
            }
            result.ShadowResolutionApplied = false;

            if (disableBlurAndPost && mainCamera != null)
            {
                UniversalAdditionalCameraData data =
                    mainCamera.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = false;
            }
            return result;
        }

        private static bool ApplyCamera(Camera mainCamera,
            QualityPreset preset)
        {
            if (mainCamera == null) return false;
            UniversalAdditionalCameraData data =
                mainCamera.GetUniversalAdditionalCameraData();
            if (data == null) return false;
            data.renderPostProcessing = preset.PostProcessing;
            data.antialiasing = preset.SmaaQuality >= 0
                ? AntialiasingMode.SubpixelMorphologicalAntiAliasing
                : AntialiasingMode.None;
            if (preset.SmaaQuality >= 0)
                data.antialiasingQuality =
                    (AntialiasingQuality)Mathf.Clamp(preset.SmaaQuality, 0, 2);
            return true;
        }

        private static UniversalRenderPipelineAsset Pipeline()
        {
            UniversalRenderPipelineAsset pipeline =
                GraphicsSettings.currentRenderPipeline
                    as UniversalRenderPipelineAsset;
            return pipeline != null
                ? pipeline
                : GraphicsSettings.defaultRenderPipeline
                    as UniversalRenderPipelineAsset;
        }
    }
}
