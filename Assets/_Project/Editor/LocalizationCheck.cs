using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using FpsTraining.Stage5;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Pre-build localization report: both tables parse, key sets and
    /// placeholders match, every key the code asks for exists, and keys
    /// nothing asks for are listed. Missing is an error (the build task
    /// should stop on Problems), unused is only a report - stage 5
    /// tables were written for UI that lands across several tasks, and
    /// a key can also be reached through DisplayNames or a built string
    /// this scan cannot see.
    ///
    /// The scan reads string literals that look like our keys
    /// (lowercase dotted) out of every .cs under Assets/_Project, plus
    /// DisplayNames.AllKeys() and the quality name keys, which are the
    /// indirect routes we know about. It is a net, not a proof: the
    /// runtime still logs a missing key once if one slips through.
    /// </summary>
    public static class LocalizationCheck
    {
        private static readonly Regex KeyLiteral = new Regex(
            "\"([a-z][a-z0-9_]*(?:\\.[a-z0-9_]+)+)\"",
            RegexOptions.Compiled);
        private static readonly Regex Placeholder = new Regex(
            @"\{\d+\}", RegexOptions.Compiled);
        /// <summary>Dotted literals that look like keys but are stable
        /// uGUI button ids or PlayerPrefs keys. Keep in sync with
        /// Tools/stage5_static_check.py, which reads this list.</summary>
        private static readonly string[] NotKeys =
        {
            "menu.match", "menu.stats", "menu.update", "about.saves",
            "settings.back",
            "training.drill", "training.movement",
            "settings.crosshair.colour"
        };

        [MenuItem("FpsTraining/Check Localization (Stage 5)")]
        public static void RunFromMenu()
        {
            List<string> problems;
            string report = Run(out problems);
            Debug.Log(report);
            if (problems.Count > 0)
                Debug.LogError("[Stage5] Localization problems:\n" +
                               string.Join("\n", problems.ToArray()));
        }

        /// <summary>Returns the human report; problems holds only what
        /// should block a build.</summary>
        public static string Run(out List<string> problems)
        {
            problems = new List<string>();
            StringBuilder report = new StringBuilder();
            Dictionary<string, string> zh = Load("zh-CN", problems);
            Dictionary<string, string> en = Load("en", problems);
            if (zh == null || en == null)
            {
                report.AppendLine("Localization: a table failed to load.");
                return report.ToString();
            }
            report.AppendLine("Localization: zh-CN " + zh.Count +
                              " keys, en " + en.Count + " keys.");

            foreach (KeyValuePair<string, string> pair in zh)
            {
                string other;
                if (!en.TryGetValue(pair.Key, out other))
                    problems.Add("en missing " + pair.Key);
                else if (Placeholders(pair.Value) != Placeholders(other))
                    problems.Add("placeholder mismatch " + pair.Key);
            }
            foreach (string key in en.Keys)
                if (!zh.ContainsKey(key))
                    problems.Add("zh-CN missing " + key);

            HashSet<string> referenced = ScanCode();
            List<string> missing = new List<string>();
            foreach (string key in referenced)
                if (!zh.ContainsKey(key)) missing.Add(key);
            missing.Sort(StringComparer.Ordinal);
            for (int i = 0; i < missing.Count; i++)
                problems.Add("code asks for missing key " + missing[i]);

            List<string> unused = new List<string>();
            foreach (string key in zh.Keys)
                if (!referenced.Contains(key)) unused.Add(key);
            unused.Sort(StringComparer.Ordinal);
            report.AppendLine("Referenced keys: " + referenced.Count +
                              ", missing: " + missing.Count +
                              ", not referenced yet: " + unused.Count);
            for (int i = 0; i < unused.Count; i++)
                report.AppendLine("  unused? " + unused[i]);
            return report.ToString();
        }

        /// <summary>For the build task: true when nothing blocks.</summary>
        public static bool Passes(out List<string> problems)
        {
            Run(out problems);
            return problems.Count == 0;
        }

        private static Dictionary<string, string> Load(string language,
            List<string> problems)
        {
            string path = Path.Combine(Application.dataPath, "_Project",
                "Resources", "Localization", language + ".json");
            if (!File.Exists(path))
            {
                problems.Add("missing table " + path);
                return null;
            }
            Dictionary<string, string> table;
            string error;
            if (!Localization.TryParseTable(File.ReadAllText(path),
                    out table, out error))
            {
                problems.Add(language + " did not parse: " + error);
                return null;
            }
            return table;
        }

        private static HashSet<string> ScanCode()
        {
            HashSet<string> keys = new HashSet<string>();
            string root = Path.Combine(Application.dataPath, "_Project");
            string[] files = Directory.GetFiles(root, "*.cs",
                SearchOption.AllDirectories);
            // Only our own prefixes, so "settings.key." PlayerPrefs
            // strings and asset paths do not read as localization keys.
            string[] prefixes =
            {
                "app.", "common.", "menu.", "setup.", "side.", "phase.",
                "reason.", "hud.", "banner.", "objective.", "killfeed.",
                "scoreboard.", "buy.", "death.", "spectate.", "results.",
                "stats.", "settings.", "color.", "loading.", "tip.",
                "firstrun.", "about.", "benchmark.", "error.", "weapon.",
                "item.", "map.", "mode.", "region.", "action.", "training."
            };
            for (int f = 0; f < files.Length; f++)
            {
                if (files[f].EndsWith("LocalizationCheck.cs",
                        StringComparison.Ordinal))
                    continue;
                string text = File.ReadAllText(files[f]);
                foreach (System.Text.RegularExpressions.Match match in KeyLiteral.Matches(text))
                {
                    string key = match.Groups[1].Value;
                    for (int p = 0; p < prefixes.Length; p++)
                    {
                        if (!key.StartsWith(prefixes[p],
                                StringComparison.Ordinal))
                            continue;
                        // PlayerPrefs keys share the settings. prefix,
                        // and capture code has file names like menu.png.
                        if (key.StartsWith("settings.key.",
                                StringComparison.Ordinal) ||
                            key.EndsWith(".png", StringComparison.Ordinal) ||
                            key.EndsWith(".json", StringComparison.Ordinal) ||
                            key.EndsWith(".cs", StringComparison.Ordinal) ||
                            key.EndsWith(".txt", StringComparison.Ordinal) ||
                            key.EndsWith(".log", StringComparison.Ordinal) ||
                            Array.IndexOf(NotKeys, key) >= 0)
                            break;
                        keys.Add(key);
                        break;
                    }
                }
            }
            List<string> indirect = DisplayNames.AllKeys();
            for (int i = 0; i < indirect.Count; i++) keys.Add(indirect[i]);
            keys.Add(QualityPresets.NameKey(QualityPresetId.Low));
            keys.Add(QualityPresets.NameKey(QualityPresetId.Medium));
            keys.Add(QualityPresets.NameKey(QualityPresetId.High));
            keys.Add(QualityPresets.NameKey(QualityPresetId.Custom));
            return keys;
        }

        private static string Placeholders(string text)
        {
            List<string> found = new List<string>();
            foreach (System.Text.RegularExpressions.Match match in Placeholder.Matches(text))
                found.Add(match.Value);
            found.Sort(StringComparer.Ordinal);
            return string.Join(",", found.ToArray());
        }
    }
}
