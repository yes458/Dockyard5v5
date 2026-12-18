using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace FpsTraining.Stage5
{
    /// <summary>What a warmup attempt actually did, so a loading screen
    /// or benchmark never claims more than happened.</summary>
    public struct ShaderWarmupResult
    {
        public bool CollectionFound;
        public int Shaders;
        public int Variants;
        public double Milliseconds;
        public string Note;
    }

    /// <summary>
    /// Shader pre-warming for the loading step. Loads the
    /// ShaderVariantCollection Stage5Build.CollectShaderVariants wrote
    /// to Resources/Stage5/ShaderVariants and warms it once.
    ///
    /// Deliberately NOT auto-called at startup: the integrator wires it
    /// into the loading flow where a hitch is expected and measurable,
    /// and the benchmark compares first entry against repeat entry.
    /// Calling WarmUp is not evidence the spikes are gone - procedural
    /// runtime materials and per-quality URP keywords can still compile
    /// on first use, which only frame times on the real machine show.
    ///
    /// A missing collection is a logged no-op with CollectionFound=false,
    /// not an exception: the game must still start on a build where
    /// CollectShaderVariants was never run.
    /// </summary>
    public static class ShaderWarmup
    {
        public const string ResourcePath = "Stage5/ShaderVariants";

        private static bool _done;

        public static ShaderWarmupResult WarmUp()
        {
            ShaderVariantCollection collection =
                Resources.Load<ShaderVariantCollection>(ResourcePath);
            if (collection == null)
            {
                Debug.LogWarning("[Stage5] No Resources/" + ResourcePath +
                    " shader variant collection; skipping warmup. Run " +
                    "FpsTraining/Stage 5/Collect Shader Variants in the " +
                    "Editor before packaging.");
                return new ShaderWarmupResult
                {
                    CollectionFound = false,
                    Note = "collection missing"
                };
            }
            if (_done)
            {
                return new ShaderWarmupResult
                {
                    CollectionFound = true,
                    Shaders = collection.shaderCount,
                    Variants = collection.variantCount,
                    Note = "already warmed this session"
                };
            }

            Stopwatch watch = Stopwatch.StartNew();
            collection.WarmUp();
            watch.Stop();
            _done = true;
            ShaderWarmupResult result = new ShaderWarmupResult
            {
                CollectionFound = true,
                Shaders = collection.shaderCount,
                Variants = collection.variantCount,
                Milliseconds = watch.Elapsed.TotalMilliseconds,
                Note = "warmed"
            };
            Debug.Log("[Stage5] Shader warmup: " + result.Shaders +
                      " shaders, " + result.Variants + " variants, " +
                      result.Milliseconds.ToString("0.0") + " ms.");
            return result;
        }

        /// <summary>Unity's warm-everything hammer, kept explicit and
        /// separate: it can take seconds and is for a benchmark
        /// comparison run, not the normal loading path.</summary>
        public static double WarmUpAllShadersTimed()
        {
            Stopwatch watch = Stopwatch.StartNew();
            Shader.WarmupAllShaders();
            watch.Stop();
            Debug.Log("[Stage5] Shader.WarmupAllShaders took " +
                      watch.Elapsed.TotalMilliseconds.ToString("0.0") + " ms.");
            return watch.Elapsed.TotalMilliseconds;
        }
    }
}
