using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>Where tactical assets live. Under Resources so the
    /// runtime loads the catalog without scene-builder wiring, and the
    /// plans it references ship in the build.</summary>
    internal static class TacticalAssetPaths
    {
        public static string Dir(string root) { return root + "/Resources/Tactical"; }
        public static string Catalog(string root) { return Dir(root) + "/TacticalCatalog.asset"; }
        public static string Analysis(string root) { return Dir(root) + "/MapAnalysisData.asset"; }

        public static void EnsureFolders(string root)
        {
            string[] folders =
            {
                root + "/Resources", Dir(root), Dir(root) + "/Plans",
                Dir(root) + "/Personalities", Dir(root) + "/Difficulties"
            };
            for (int i = 0; i < folders.Length; i++)
            {
                if (AssetDatabase.IsValidFolder(folders[i])) continue;
                int slash = folders[i].LastIndexOf('/');
                AssetDatabase.CreateFolder(folders[i].Substring(0, slash),
                    folders[i].Substring(slash + 1));
            }
        }
    }

    /// <summary>
    /// Writes the editable tactical assets from TacticalDefaultContent:
    /// attack Default/Rush/Split/MidControl/FakeHit/SlowLurk x A/B,
    /// defence 2-1-2/1-3-1/StackA/StackB/Aggressive/Conservative,
    /// post-plant 3 per site, retake 2 per site, six personalities,
    /// four AI difficulties. Project convention: Setup creates only
    /// what is missing and never overwrites hand tuning; RebuildBatch
    /// is the explicit, named way to refresh content from code.
    ///
    /// Validation throws (batchmode fails loudly): every step node must
    /// be a real DockyardLayout id, and when a MapAnalysisData matrix
    /// exists, consecutive steps must have a complete NavMesh path in
    /// it (a PathPartial was recorded as -1 by the analyzer and fails
    /// here - partial is never "arrived").
    ///
    ///   -executeMethod FpsTraining.EditorTools.TacticalCatalogBuilder.RunBatch
    ///   -executeMethod FpsTraining.EditorTools.TacticalCatalogBuilder.RebuildBatch
    /// </summary>
    public static class TacticalCatalogBuilder
    {
        private const string DefaultRoot = "Assets/_Project";

        [MenuItem("FpsTraining/Ensure Tactical Catalog")]
        public static void RunFromMenu() { EnsureCatalog(DefaultRoot); }

        public static void RunBatch() { EnsureCatalog(DefaultRoot); }

        public static void RebuildBatch() { EnsureCatalog(DefaultRoot, true); }

        /// <summary>Safe inside Stage4Build.SetupProject: asset IO only,
        /// no scene, no NavMesh. MapAnalyzer is the separate step that
        /// builds the map and fills Catalog.Analysis.</summary>
        public static TacticalCatalog EnsureCatalog(string root,
            bool forceContent = false)
        {
            TacticalAssetPaths.EnsureFolders(root);
            string dir = TacticalAssetPaths.Dir(root);

            List<TacticPlan> plans = new List<TacticPlan>();
            List<TacticPlan> defaultPlans = TacticalDefaultContent.CreatePlans();
            for (int i = 0; i < defaultPlans.Count; i++)
                plans.Add(Place(defaultPlans[i],
                    dir + "/Plans/" + defaultPlans[i].Id + ".asset", forceContent));

            List<BotPersonality> personalities = new List<BotPersonality>();
            List<BotPersonality> defaultPeople =
                TacticalDefaultContent.CreatePersonalities();
            for (int i = 0; i < defaultPeople.Count; i++)
                personalities.Add(Place(defaultPeople[i],
                    dir + "/Personalities/" + defaultPeople[i].Id + ".asset",
                    forceContent));

            List<AIDifficultyPreset> difficulties = new List<AIDifficultyPreset>();
            List<AIDifficultyPreset> defaultDifficulties =
                TacticalDefaultContent.CreateDifficulties();
            for (int i = 0; i < defaultDifficulties.Count; i++)
                // Always refresh difficulty assets: new preset fields
                // (Tier, belief numbers) must land on existing assets,
                // not just fresh ones, or validation sees duplicates.
                difficulties.Add(Place(defaultDifficulties[i],
                    dir + "/Difficulties/AI" + defaultDifficulties[i].Id + ".asset",
                    true));

            string catalogPath = TacticalAssetPaths.Catalog(root);
            TacticalCatalog catalog =
                AssetDatabase.LoadAssetAtPath<TacticalCatalog>(catalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<TacticalCatalog>();
                AssetDatabase.CreateAsset(catalog, catalogPath);
            }
            else if (forceContent)
            {
                // Refresh global estimates too, then rewire references
                // below (CopySerialized would copy the empty lists).
                TacticalCatalog fresh =
                    ScriptableObject.CreateInstance<TacticalCatalog>();
                EditorUtility.CopySerialized(fresh, catalog);
                UnityEngine.Object.DestroyImmediate(fresh);
            }
            catalog.Plans = plans;
            catalog.Personalities = personalities;
            catalog.DifficultyPresets = difficulties;
            MapAnalysisData analysis = AssetDatabase.LoadAssetAtPath<MapAnalysisData>(
                TacticalAssetPaths.Analysis(root));
            if (analysis != null) catalog.Analysis = analysis;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();

            List<string> problems = catalog.Problems();
            if (problems.Count > 0)
                throw new InvalidOperationException("[Tactical] validation:\n" +
                    string.Join("\n", problems.ToArray()));
            Debug.Log("[Tactical] catalog ok: " + plans.Count + " plans, " +
                personalities.Count + " personalities, " + difficulties.Count +
                " AI difficulties, analysis " +
                (catalog.Analysis != null && catalog.Analysis.HasMatrix
                    ? catalog.Analysis.NodeCount + " nodes measured"
                    : "NOT MEASURED YET (run MapAnalyzer.RunBatch)") +
                " -> " + catalogPath);
            return catalog;
        }

        private static T Place<T>(T fresh, string path, bool forceContent)
            where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(fresh, path);
                return fresh;
            }
            if (forceContent)
            {
                EditorUtility.CopySerialized(fresh, existing);
                EditorUtility.SetDirty(existing);
            }
            UnityEngine.Object.DestroyImmediate(fresh);
            return existing;
        }
    }
}
