using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>One key/value row. A list of these, not a JSON object map,
    /// because JsonUtility has no dictionaries and a table that silently
    /// drops half its keys is worse than a slightly longer file.</summary>
    [Serializable]
    public sealed class LocalizationEntry
    {
        public string key = "";
        public string value = "";
    }

    [Serializable]
    public sealed class LocalizationTable
    {
        public string language = "";
        public List<LocalizationEntry> entries = new List<LocalizationEntry>();
    }

    /// <summary>
    /// The stage-5 text table: Resources/Localization/zh-CN.json and
    /// en.json, same key set in both (an EditMode test and the Editor
    /// LocalizationCheck both hold that line). Simplified Chinese is the
    /// default and the fallback; a key missing from the current language
    /// falls back to Chinese, a key missing everywhere falls back to the
    /// key name itself so the hole is visible on screen instead of blank,
    /// and either way it is logged once per key per language - never once
    /// per frame.
    ///
    /// Internal ids never reach the screen through here: callers pass a
    /// localization key ("weapon.vandal"), and DisplayNames is the one
    /// place that knows which internal id maps to which key.
    ///
    /// Hot path: Get is two dictionary lookups and returns the cached
    /// string. Format allocates, so HUD code should call it on a dirty
    /// flag, not per frame.
    /// </summary>
    public static class Localization
    {
        public const string Chinese = "zh-CN";
        public const string English = "en";
        public const string DefaultLanguage = Chinese;
        public const string ResourcesFolder = "Localization/";

        public static readonly string[] AvailableLanguages =
            { Chinese, English };

        private static Dictionary<string, string> _current =
            new Dictionary<string, string>();
        private static Dictionary<string, string> _fallback =
            new Dictionary<string, string>();
        private static readonly HashSet<string> LoggedMissing =
            new HashSet<string>();
        private static string _language = DefaultLanguage;
        private static bool _initialized;

        /// <summary>Raised after the table actually changed. UI rebuilds
        /// its labels here; nothing polls the language per frame.</summary>
        public static event Action LanguageChanged;

        public static string CurrentLanguage { get { return _language; } }
        public static bool IsInitialized { get { return _initialized; } }
        public static int KeyCount { get { return _current.Count; } }

        public static string NormalizeLanguage(string language)
        {
            if (string.IsNullOrEmpty(language)) return DefaultLanguage;
            for (int i = 0; i < AvailableLanguages.Length; i++)
                if (string.Equals(AvailableLanguages[i], language,
                        StringComparison.OrdinalIgnoreCase))
                    return AvailableLanguages[i];
            // "zh", "zh-Hans", "en-US" and kin land on the nearest table
            // we actually ship instead of failing to load anything.
            if (language.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                return Chinese;
            if (language.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                return English;
            return DefaultLanguage;
        }

        /// <summary>Load from Resources. Safe to call again; a missing or
        /// corrupt asset logs an error and leaves the previous table (or
        /// key-name fallback) standing rather than throwing into boot.</summary>
        public static bool Initialize(string language)
        {
            string wanted = NormalizeLanguage(language);
            Dictionary<string, string> fallback = LoadResourceTable(Chinese);
            Dictionary<string, string> current = wanted == Chinese
                ? fallback : LoadResourceTable(wanted);
            if (current == null && fallback == null)
            {
                Debug.LogError("[Stage5] No localization table could be " +
                               "loaded; UI will show key names.");
                _initialized = true;
                return false;
            }
            Install(wanted, current ?? fallback, fallback ?? current);
            return true;
        }

        public static bool SetLanguage(string language)
        {
            string wanted = NormalizeLanguage(language);
            if (_initialized && wanted == _language) return true;
            return Initialize(wanted);
        }

        /// <summary>Test / tool seam: install tables parsed from JSON the
        /// caller already holds, so EditMode never depends on Resources
        /// import state. Either JSON may be null.</summary>
        public static bool InitializeFromJson(string language,
            string currentJson, string fallbackJson, out string error)
        {
            error = "";
            Dictionary<string, string> current = null;
            Dictionary<string, string> fallback = null;
            if (!string.IsNullOrEmpty(currentJson) &&
                !TryParseTable(currentJson, out current, out error))
                return false;
            if (!string.IsNullOrEmpty(fallbackJson) &&
                !TryParseTable(fallbackJson, out fallback, out error))
                return false;
            if (current == null && fallback == null)
            {
                error = "no localization JSON supplied";
                return false;
            }
            Install(NormalizeLanguage(language),
                current ?? fallback, fallback ?? current);
            return true;
        }

        private static void Install(string language,
            Dictionary<string, string> current,
            Dictionary<string, string> fallback)
        {
            _language = language;
            _current = current;
            _fallback = fallback;
            LoggedMissing.Clear();
            _initialized = true;
            Action handler = LanguageChanged;
            if (handler != null) handler();
        }

        private static Dictionary<string, string> LoadResourceTable(
            string language)
        {
            TextAsset asset = Resources.Load<TextAsset>(
                ResourcesFolder + language);
            if (asset == null)
            {
                Debug.LogError("[Stage5] Missing Resources/" +
                               ResourcesFolder + language + ".json");
                return null;
            }
            Dictionary<string, string> table;
            string error;
            if (!TryParseTable(asset.text, out table, out error))
            {
                Debug.LogError("[Stage5] Localization " + language +
                               " did not parse: " + error);
                return null;
            }
            return table;
        }

        /// <summary>Strict parse: empty, duplicate keys and blank keys or
        /// values are errors, because a table with a silent duplicate is
        /// a translation bug nobody finds.</summary>
        public static bool TryParseTable(string json,
            out Dictionary<string, string> table, out string error)
        {
            table = null;
            error = "";
            if (string.IsNullOrEmpty(json))
            {
                error = "empty localization JSON";
                return false;
            }
            LocalizationTable parsed;
            try
            {
                parsed = JsonUtility.FromJson<LocalizationTable>(json);
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
            if (parsed == null || parsed.entries == null ||
                parsed.entries.Count == 0)
            {
                error = "localization JSON has no entries";
                return false;
            }
            Dictionary<string, string> map =
                new Dictionary<string, string>(parsed.entries.Count);
            for (int i = 0; i < parsed.entries.Count; i++)
            {
                LocalizationEntry entry = parsed.entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.key))
                {
                    error = "entry " + i + " has no key";
                    return false;
                }
                if (string.IsNullOrEmpty(entry.value))
                {
                    error = "key " + entry.key + " has no value";
                    return false;
                }
                if (map.ContainsKey(entry.key))
                {
                    error = "duplicate key " + entry.key;
                    return false;
                }
                map.Add(entry.key, entry.value);
            }
            table = map;
            return true;
        }

        public static bool Has(string key)
        {
            return !string.IsNullOrEmpty(key) &&
                   (_current.ContainsKey(key) || _fallback.ContainsKey(key));
        }

        public static string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string value;
            if (_current.TryGetValue(key, out value)) return value;
            if (_fallback.TryGetValue(key, out value))
            {
                LogMissingOnce(key, "missing in " + _language +
                                    ", using " + Chinese);
                return value;
            }
            LogMissingOnce(key, "missing in every table");
            return key;
        }

        /// <summary>string.Format over the table text. A bad placeholder
        /// count returns the raw template and logs once, instead of
        /// throwing inside a HUD refresh.</summary>
        public static string Format(string key, params object[] args)
        {
            string template = Get(key);
            if (args == null || args.Length == 0) return template;
            try
            {
                return string.Format(template, args);
            }
            catch (FormatException)
            {
                LogMissingOnce(key + "#format",
                    "placeholders do not match " + args.Length + " args");
                return template;
            }
        }

        /// <summary>Sorted copy of the current keys, for checks and debug
        /// pages. Not a hot path.</summary>
        public static List<string> Keys()
        {
            List<string> keys = new List<string>(_current.Keys);
            keys.Sort(StringComparer.Ordinal);
            return keys;
        }

        private static void LogMissingOnce(string key, string why)
        {
            if (!LoggedMissing.Add(_language + "|" + key)) return;
            Debug.LogWarning("[Stage5] Localization key '" + key + "' " +
                             why + ".");
            GameLog.Warn("localization", "key '" + key + "' " + why);
        }
    }
}
