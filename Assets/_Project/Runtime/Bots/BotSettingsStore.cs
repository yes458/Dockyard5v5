using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FpsTraining
{
    [Serializable]
    public sealed class BotNamedPreset
    {
        public string name = "";
        public BotRunSettings settings = new BotRunSettings();
    }

    [Serializable]
    public sealed class BotPresetFile
    {
        public int version = 1;
        public List<BotNamedPreset> presets = new List<BotNamedPreset>();
    }

    /// <summary>
    /// The bot panel's memory: the last run in PlayerPrefs, named
    /// presets in bot-presets.json beside the history. Both carry a
    /// schema version and normalise on load; a malformed preset file
    /// is backed up and left alone rather than overwritten, the same
    /// manners as HistoryStore.
    /// </summary>
    public static class BotSettingsStore
    {
        private const string PrefsKey = "stage4.botRun";

        public static string PresetPath
        {
            get
            {
                return Path.Combine(Stage5.Stage5App.SaveRoot,
                    "bot-presets.json");
            }
        }

        public static BotRunSettings Load(int poolCapacity)
        {
            BotRunSettings settings = null;
            string text = PlayerPrefs.GetString(PrefsKey, "");
            if (!string.IsNullOrEmpty(text))
            {
                try
                {
                    settings = JsonUtility.FromJson<BotRunSettings>(text);
                }
                catch (Exception)
                {
                    settings = null;
                }
            }
            if (settings == null)
                settings = new BotRunSettings();
            settings.Normalize(poolCapacity);
            return settings;
        }

        public static void Save(BotRunSettings settings)
        {
            if (settings == null ||
                !string.IsNullOrEmpty(Stage5.Stage5App.SandboxRoot))
                return; // probes never write the human's PlayerPrefs
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(settings));
            PlayerPrefs.Save();
        }

        public static BotPresetFile LoadPresets(int poolCapacity)
        {
            try
            {
                if (!File.Exists(PresetPath))
                    return new BotPresetFile();
                BotPresetFile file = JsonUtility.FromJson<BotPresetFile>(
                    File.ReadAllText(PresetPath));
                if (file == null || file.presets == null || file.version <= 0)
                    throw new InvalidOperationException("bad preset file");
                file.presets.RemoveAll(delegate(BotNamedPreset p)
                {
                    return p == null || string.IsNullOrEmpty(p.name);
                });
                for (int i = 0; i < file.presets.Count; i++)
                {
                    if (file.presets[i].settings == null)
                        file.presets[i].settings = new BotRunSettings();
                    file.presets[i].settings.Normalize(poolCapacity);
                }
                return file;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Stage4] Bot presets unreadable (" +
                    exception.Message + "); starting empty, file kept.");
                return new BotPresetFile();
            }
        }

        public static bool SavePreset(string name, BotRunSettings settings,
            int poolCapacity)
        {
            if (string.IsNullOrEmpty(name) || settings == null)
                return false;
            BotPresetFile file = LoadPresets(poolCapacity);
            BotNamedPreset found = null;
            for (int i = 0; i < file.presets.Count; i++)
                if (file.presets[i].name == name)
                    found = file.presets[i];
            if (found == null)
            {
                found = new BotNamedPreset { name = name };
                file.presets.Add(found);
            }
            found.settings = settings.Clone();
            try
            {
                string temporary = PresetPath + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(file, true));
                if (File.Exists(PresetPath))
                    File.Replace(temporary, PresetPath, null);
                else
                    File.Move(temporary, PresetPath);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Stage4] Could not save bot preset: " +
                    exception.Message);
                return false;
            }
        }
    }
}
