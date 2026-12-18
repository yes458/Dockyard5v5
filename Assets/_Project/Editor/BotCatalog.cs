using UnityEditor;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// The bot assets under Config: BotConfig and the five difficulty
    /// presets, in BotDifficultyChoice order. Checked in as YAML with
    /// stable GUIDs; Setup only writes one that is missing, from
    /// BotDefaults / the config's field defaults, and never touches
    /// an existing asset - a hand-tuned preset survives every Setup,
    /// the same manners as the weapon and training configs.
    /// </summary>
    internal static class BotCatalog
    {
        private static readonly string[] PresetNames =
        {
            "BotEasy", "BotMedium", "BotHard", "BotExpert", "BotCustom",
            "BotMaster", "BotApex"
        };

        public static BotConfig Config(string root)
        {
            string path = root + "/Config/BotConfig.asset";
            BotConfig config = AssetDatabase.LoadAssetAtPath<BotConfig>(path);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<BotConfig>();
                AssetDatabase.CreateAsset(config, path);
                Debug.Log("[Stage4] Bot config was missing; wrote defaults to " +
                    path);
            }
            return config;
        }

        public static BotDifficultyPreset[] Presets(string root)
        {
            BotDifficultyPreset[] presets =
                new BotDifficultyPreset[PresetNames.Length];
            for (int i = 0; i < PresetNames.Length; i++)
            {
                string path = root + "/Config/" + PresetNames[i] + ".asset";
                presets[i] = AssetDatabase.LoadAssetAtPath<BotDifficultyPreset>(path);
                if (presets[i] == null)
                {
                    // Array order is Easy..Custom,Master,Apex; enum
                    // keeps Random=5 for save compatibility, so map
                    // explicitly instead of casting the index.
                    BotDifficultyChoice choice = i < 5
                        ? (BotDifficultyChoice)i
                        : (i == 5 ? BotDifficultyChoice.Master
                                  : BotDifficultyChoice.Apex);
                    presets[i] = BotDefaults.Fill(
                        ScriptableObject.CreateInstance<BotDifficultyPreset>(),
                        choice);
                    AssetDatabase.CreateAsset(presets[i], path);
                    Debug.Log("[Stage4] Bot preset was missing; wrote " +
                        "defaults to " + path);
                }
            }
            return presets;
        }
    }
}
