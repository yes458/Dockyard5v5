using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FpsTraining
{
    /// <summary>One graphics tier, as plain numbers.</summary>
    public struct GraphicsTier
    {
        public int MsaaSamples;
        public float RenderScale;
        public float ShadowDistance;
        /// <summary>-1 = no SMAA, otherwise AntialiasingQuality (0 low,
        /// 1 medium, 2 high). An int so the table stays assertable without
        /// a pipeline.</summary>
        public int SmaaQuality;
        public float BloomThreshold;
        public float BloomIntensity;
        public float BloomScatter;

        public bool PostProcessing { get { return BloomIntensity > 0f || SmaaQuality >= 0; } }
    }

    /// <summary>
    /// Low / medium / high. Medium is the default and is deliberately the
    /// game as it already shipped - MSAA 4x, native render scale, URP's
    /// 50 m shadows - plus SMAA and a light bloom, so upgrading does not
    /// quietly make the picture softer or the frame longer than a post pass
    /// on a scene of flat primitives. Nothing here supersamples and nothing
    /// blurs: no TAA (it smears exactly the fast flicks this trainer is
    /// for), no depth of field, no motion blur, no tonemapping change.
    ///
    /// Bloom threshold is 1.0, above anything lit or painted in the arenas.
    /// Only the tracer and bot-glow materials are pushed past it (see
    /// Stage4Build), so shots and visors glow a little and walls, sky and
    /// targets stay crisp. The clicking sphere is left under the threshold
    /// on purpose: its edge is what you are aiming at.
    /// </summary>
    public static class GraphicsTiers
    {
        public const int Low = 0;
        public const int Medium = 1;
        public const int High = 2;
        public const int Default = Medium;

        public static int Clamp(int quality)
        {
            return Mathf.Clamp(quality, Low, High);
        }

        public static GraphicsTier For(int quality)
        {
            switch (Clamp(quality))
            {
                case Low:
                    // The 144 fps escape hatch: no MSAA, no post at all, a
                    // slightly smaller render target and shadows only where
                    // the fight is. Softer, and honest about it.
                    return new GraphicsTier
                    {
                        MsaaSamples = 1, RenderScale = 0.85f, ShadowDistance = 30f,
                        SmaaQuality = -1, BloomThreshold = 1f, BloomIntensity = 0f,
                        BloomScatter = 0.55f
                    };
                case High:
                    return new GraphicsTier
                    {
                        MsaaSamples = 8, RenderScale = 1f, ShadowDistance = 80f,
                        SmaaQuality = 2, BloomThreshold = 1f, BloomIntensity = 0.35f,
                        BloomScatter = 0.6f
                    };
                default:
                    return new GraphicsTier
                    {
                        MsaaSamples = 4, RenderScale = 1f, ShadowDistance = 50f,
                        SmaaQuality = 1, BloomThreshold = 1f, BloomIntensity = 0.28f,
                        BloomScatter = 0.55f
                    };
            }
        }
    }

    /// <summary>
    /// Puts <see cref="GraphicsTiers"/> onto the live pipeline: MSAA, render
    /// scale and shadow distance on the URP asset, SMAA and post-processing
    /// on the main camera, and one global Volume holding nothing but bloom,
    /// built in code so there is no profile asset to drift from the table.
    ///
    /// Post-processing is switched on for the BASE camera only. URP applies
    /// a base camera's post to that camera's own output and renders the
    /// overlay stack on top afterwards, so the viewmodel keeps its hard
    /// edges and its own colours - no bloom off a tracer washing over the
    /// gun, no SMAA softening it. MSAA and render scale are pipeline-wide
    /// and do reach the viewmodel, which is what you want from both.
    ///
    /// Runs on a settings change and once at startup. Never per frame.
    /// </summary>
    public sealed class GraphicsApplier : MonoBehaviour
    {
        [SerializeField] private GameSettings _settings;
        [SerializeField] private Camera _mainCamera;

        private Volume _volume;
        private Bloom _bloom;

        public void Configure(GameSettings settings, Camera mainCamera)
        {
            _settings = settings;
            _mainCamera = mainCamera;
        }

        private void Awake()
        {
            BuildBloomVolume();
            if (_settings != null)
            {
                // GameSettings wakes first (-200), so the stored tier is
                // already loaded; this also catches every later change.
                _settings.GraphicsChanged += Apply;
                Apply();
            }
        }

        private void OnDestroy()
        {
            if (_settings != null)
                _settings.GraphicsChanged -= Apply;
        }

        public void Apply()
        {
            if (_settings == null)
                return;
            GraphicsTier tier = GraphicsTiers.For(_settings.GraphicsQuality);

            UniversalRenderPipelineAsset pipeline =
                GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline == null)
                pipeline = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null)
            {
                pipeline.msaaSampleCount = tier.MsaaSamples;
                pipeline.renderScale = tier.RenderScale;
                pipeline.shadowDistance = tier.ShadowDistance;
                // Bloom above 1.0 needs an HDR buffer to see anything.
                pipeline.supportsHDR = true;
            }
            else
            {
                Debug.LogWarning("[Stage4] No URP asset is current; graphics " +
                                 "tier applied to the camera only.");
            }

            if (_mainCamera != null)
            {
                UniversalAdditionalCameraData data =
                    _mainCamera.GetUniversalAdditionalCameraData();
                if (data != null)
                {
                    data.renderPostProcessing = tier.PostProcessing;
                    data.antialiasing = tier.SmaaQuality >= 0
                        ? AntialiasingMode.SubpixelMorphologicalAntiAliasing
                        : AntialiasingMode.None;
                    if (tier.SmaaQuality >= 0)
                        data.antialiasingQuality = (AntialiasingQuality)tier.SmaaQuality;
                }
            }

            if (_bloom != null)
            {
                _bloom.threshold.Override(tier.BloomThreshold);
                _bloom.intensity.Override(tier.BloomIntensity);
                _bloom.scatter.Override(tier.BloomScatter);
            }
            if (_volume != null)
                _volume.enabled = tier.BloomIntensity > 0f;
        }

        private void BuildBloomVolume()
        {
            GameObject go = new GameObject("Global Bloom Volume");
            go.transform.SetParent(transform, false);
            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _bloom = profile.Add<Bloom>(true);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 0f;
            _volume.weight = 1f;
            // sharedProfile, not profile: this profile is ours alone and
            // reading .profile would clone it out from under _bloom.
            _volume.sharedProfile = profile;
        }
    }
}
