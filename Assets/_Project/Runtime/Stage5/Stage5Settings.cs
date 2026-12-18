using System;
using System.IO;
using UnityEngine;

namespace FpsTraining.Stage5
{
    public enum MinimapOrientation { FixedNorth = 0, RotateWithView = 1 }
    public enum ScreenCorner
    {
        TopLeft = 0, TopRight = 1, BottomLeft = 2, BottomRight = 3
    }
    public enum OutlineColorId { Red = 0, Yellow = 1, Purple = 2, Cyan = 3 }
    public enum SpatialAudioMode { Stereo = 0, Headphones = 1, Speakers = 2 }
    /// <summary>Spectate is first person only (2026-12-17).
    /// ThirdPerson keeps its numeric value so an old save still
    /// loads; Normalize forces FirstPerson and nothing offers the
    /// choice any more.</summary>
    public enum SpectateViewMode { ThirdPerson = 0, FirstPerson = 1 }

    /// <summary>
    /// Stage-5 settings only, in their own versioned file
    /// (persistentDataPath/stage5-settings.json). The division of labour
    /// is deliberate and must stay that way:
    ///
    /// - GameSettings (PlayerPrefs) still owns sensitivity / DPI / FOV /
    ///   FPS cap / VSync / resolution / crosshair / aim mode / graphics
    ///   tier / enemy-highlight on-off / kill feedback / range test page.
    /// - KeyBindings / MouseBindings still own every binding.
    /// - MatchSettings still owns the match setup and its presets.
    /// - This file owns only what stage 5 added: language, HUD, minimap,
    ///   accessibility, audio groups, gameplay switches, first-run.
    ///
    /// Two deliberate overlaps, resolved by seeding once: audio master
    /// volume and training damage numbers existed in GameSettings, so on
    /// a brand-new file the integrator calls SeedFromLegacy once and
    /// from then on this file is authoritative for the new UI (and should
    /// write master volume back through GameSettings.SetMasterVolume so
    /// AudioListener and old pages agree). Nothing here reads or writes
    /// PlayerPrefs, so an upgrade cannot lose sensitivity, crosshair,
    /// bindings or match settings whatever happens to this file.
    ///
    /// Loading: missing = defaults + IsNewFile; older = defaults with
    /// the stored fields overwritten on top (JsonUtility.FromJsonOverwrite,
    /// so fields the old file never had keep today's defaults); corrupt
    /// or newer = original backed up to .corrupt.bak, defaults in memory,
    /// RecoveryNotice set for the UI to show once. A corrupt file is only
    /// replaced when the player next changes a setting and Save runs.
    /// </summary>
    [Serializable]
    public sealed class Stage5Settings
    {
        public const int CurrentSchemaVersion = 1;
        public const string FileName = "stage5-settings.json";

        public int SchemaVersion = CurrentSchemaVersion;

        /// <summary>
        /// FROZEN schema v1 field table (5-0). JsonUtility has no
        /// dictionaries and silently DROPS unknown fields, so the
        /// contract is: flat serializable fields only, new fields are
        /// additive with defaults (FromJsonOverwrite fills them), a
        /// rename or meaning change bumps the schema and adds a
        /// migration step, and before any migration the original file
        /// is copied whole to .pre-migration.bak - unknown fields are
        /// discarded and logged, never promised back. This list is
        /// what "unknown" is judged against; a test holds it equal to
        /// the serialized output.
        /// </summary>
        public static readonly string[] KnownFieldsV1 =
        {
            "SchemaVersion", "Language", "FirstRunGuideCompleted",
            "ShowLoadingTips", "HudScale", "HudLayoutPreset",
            "ShowTopBar", "ShowTeamPanel", "ShowKillFeed",
            "ShowHealthAndArmor", "ShowAmmoAndWeapons", "ShowCredits",
            "ShowMinimap", "ShowObjective", "ShowBanners",
            "ShowDamageDirection", "ShowHitmarker", "ShowTimer",
            "ShowAliveBlocks", "KillFeedEntries", "NumericCountdown",
            "DebugOverlay", "TrainingDamageNumbers", "MatchDamageNumbers",
            "DeathRecapEnabled", "TeamPanelOnRight", "MinimapOrientation", "MinimapZoom",
            "MinimapSize", "MinimapPosition", "OutlineColor",
            "ReduceScreenShake", "ReduceFlashes", "DisableBlurAndPost",
            "FontSizeScale", "VisualAudioCues", "HighContrastHud",
            "MasterVolume", "SfxVolume", "AmbienceVolume",
            "MusicVolume", "UiVolume", "FootstepBoost",
            "AudioOcclusion", "SpatialMode", "MuteInBackground",
            "AutoOpenBuyMenu", "DefaultSpectateView", "ConfirmBeforeLeaving",
        };

        // General
        public string Language = Localization.DefaultLanguage;
        public bool FirstRunGuideCompleted;
        public bool ShowLoadingTips = true;

        // HUD
        public float HudScale = 1f;
        public string HudLayoutPreset = "standard";
        public bool ShowTopBar = true;
        public bool ShowTeamPanel = true;
        public bool ShowKillFeed = true;
        public bool ShowHealthAndArmor = true;
        public bool ShowAmmoAndWeapons = true;
        public bool ShowCredits = true;
        public bool ShowMinimap = true;
        public bool ShowObjective = true;
        public bool ShowBanners = true;
        public bool ShowDamageDirection = true;
        public bool ShowHitmarker = true;
        public bool ShowTimer = true;
        public bool ShowAliveBlocks = true;
        public int KillFeedEntries = 6;          // estimate: 6 entries
        public bool NumericCountdown; // spec: device icon by default, numbers opt-in (5A)
        public bool DebugOverlay;
        public bool TrainingDamageNumbers = true;
        public bool MatchDamageNumbers;          // off in matches by design
        public bool DeathRecapEnabled = true;
        /// <summary>Team panel on the right instead of the left (5A
        /// MatchHud5.TeamPanelRight). Additive pre-ship v1 field: no
        /// stage-5 save has shipped, and FromJsonOverwrite gives an
        /// older file the false default either way.</summary>
        public bool TeamPanelOnRight;

        // Minimap
        public MinimapOrientation MinimapOrientation =
            MinimapOrientation.FixedNorth;
        public float MinimapZoom = 1f;
        public float MinimapSize = 1f;
        public ScreenCorner MinimapPosition = ScreenCorner.TopLeft;

        // Accessibility
        public OutlineColorId OutlineColor = OutlineColorId.Red;
        public bool ReduceScreenShake;
        public bool ReduceFlashes;
        public bool DisableBlurAndPost;
        public float FontSizeScale = 1f;
        /// <summary>Off by default, and fair by construction when on:
        /// it may only mark sounds the player could already hear.</summary>
        public bool VisualAudioCues;
        public bool HighContrastHud;

        // Audio groups (0..1). Music ships quiet; ambience is a bed,
        // not an event. Estimates, tuned by the audio task.
        public float MasterVolume = 1f;
        public float SfxVolume = 1f;
        public float AmbienceVolume = 0.6f;
        public float MusicVolume = 0.5f;
        public float UiVolume = 0.8f;
        public float FootstepBoost;              // 0..1, 0 = mix as built
        public bool AudioOcclusion = true;
        public SpatialAudioMode SpatialMode = SpatialAudioMode.Headphones;
        public bool MuteInBackground;

        // Gameplay switches
        public bool AutoOpenBuyMenu;             // off by design
        /// <summary>Retired choice, kept in the frozen schema so old
        /// saves load whole; always FirstPerson after Normalize.</summary>
        public SpectateViewMode DefaultSpectateView =
            SpectateViewMode.FirstPerson;
        public bool ConfirmBeforeLeaving = true;

        // ---- load state, never serialized ----
        [NonSerialized] public SaveLoadStatus LoadStatus;
        [NonSerialized] public string RecoveryNotice = "";
        [NonSerialized] public string BackupPath = "";
        [NonSerialized] private string _path = "";

        public bool IsNewFile
        {
            get { return LoadStatus == SaveLoadStatus.Missing; }
        }

        public string PathOnDisk { get { return _path; } }

        public static string DefaultPath
        {
            get { return Path.Combine(Application.persistentDataPath, FileName); }
        }

        /// <summary>path null = production file. Tests and probes MUST
        /// pass an isolated path; batch work never touches a human save.</summary>
        public static Stage5Settings Load(string path)
        {
            Stage5Settings settings = new Stage5Settings();
            settings._path = string.IsNullOrEmpty(path) ? DefaultPath : path;
            string error;
            string json = SaveStore.ReadText(settings._path, out error);
            if (json == null)
            {
                // A backup with no main file is a damaged old save, not
                // a new player: no first-run guide over the wreckage.
                bool wreckage = File.Exists(settings._path +
                                            SaveStore.CorruptSuffix);
                settings.LoadStatus =
                    string.IsNullOrEmpty(error) && !wreckage
                        ? SaveLoadStatus.Missing
                        : SaveLoadStatus.CorruptBackedUp;
                if (wreckage && string.IsNullOrEmpty(error))
                {
                    settings.BackupPath = settings._path +
                                          SaveStore.CorruptSuffix;
                    settings.RecoveryNotice =
                        "settings file missing but a backup exists";
                }
                if (!string.IsNullOrEmpty(error))
                {
                    settings.BackupPath = SaveStore.BackupCorrupt(settings._path);
                    settings.RecoveryNotice = error;
                }
                settings.Normalize();
                return settings;
            }
            if (!SaveStore.LooksLikeJsonObject(json))
                return Recover(settings, SaveLoadStatus.CorruptBackedUp,
                    "settings file is not a JSON object");

            // Version first, on a throwaway, so a newer file is never
            // half-applied to the defaults we are about to hand out.
            Stage5Settings probe = new Stage5Settings();
            try
            {
                JsonUtility.FromJsonOverwrite(json, probe);
            }
            catch (Exception e)
            {
                return Recover(settings, SaveLoadStatus.CorruptBackedUp,
                    e.Message);
            }
            if (probe.SchemaVersion > CurrentSchemaVersion)
                return Recover(settings, SaveLoadStatus.NewerVersion,
                    "settings schema " + probe.SchemaVersion +
                    " is newer than " + CurrentSchemaVersion);

            bool migrated = probe.SchemaVersion < CurrentSchemaVersion;
            string unknown = UnknownFields(json);
            if (migrated || unknown.Length > 0)
            {
                // Whole original aside BEFORE anything can re-save over
                // it: JsonUtility drops unknown fields, so this copy is
                // the only place they survive.
                try
                {
                    File.Copy(settings._path,
                        settings._path + ".pre-migration.bak", true);
                }
                catch (Exception) { /* logged below either way */ }
                GameLog.Warn("settings", "schema " + probe.SchemaVersion +
                    " -> " + CurrentSchemaVersion +
                    (unknown.Length > 0
                        ? ", unknown fields discarded: " + unknown : "") +
                    "; original kept as .pre-migration.bak");
            }
            // probe already is defaults + stored fields, which is the
            // whole migration for additive schemas. A future breaking
            // change adds its step here, keyed on the stored version.
            probe._path = settings._path;
            probe.SchemaVersion = CurrentSchemaVersion;
            probe.LoadStatus = migrated
                ? SaveLoadStatus.Migrated : SaveLoadStatus.Loaded;
            probe.Normalize();
            return probe;
        }

        /// <summary>Top-level keys in the file that schema v1 does not
        /// know, comma-joined. A deliberately small scan - our files
        /// are flat, and this only feeds a log line.</summary>
        public static string UnknownFields(string json)
        {
            System.Collections.Generic.List<string> unknown =
                new System.Collections.Generic.List<string>();
            foreach (System.Text.RegularExpressions.Match match in
                     System.Text.RegularExpressions.Regex.Matches(
                         json ?? "", "\"([A-Za-z_]\\w*)\"\\s*:"))
            {
                string key = match.Groups[1].Value;
                bool known = false;
                for (int i = 0; i < KnownFieldsV1.Length; i++)
                    if (KnownFieldsV1[i] == key) { known = true; break; }
                if (!known && !unknown.Contains(key)) unknown.Add(key);
            }
            return string.Join(",", unknown.ToArray());
        }

        private static Stage5Settings Recover(Stage5Settings settings,
            SaveLoadStatus status, string why)
        {
            settings.LoadStatus = status;
            settings.BackupPath = SaveStore.BackupCorrupt(settings._path);
            settings.RecoveryNotice = why;
            GameLog.Warn("settings", why + "; backed up to " +
                                     settings.BackupPath +
                                     ", defaults in use");
            settings.Normalize();
            return settings;
        }

        public bool Save(out string error)
        {
            Normalize();
            if (string.IsNullOrEmpty(_path)) _path = DefaultPath;
            // In-memory defaults from a refused probe have no path and
            // would default to the human file; a probe may only write
            // under its established sandbox (review 2026-12-17).
            if (ProbeArgs5.AnyProbeRun() &&
                (string.IsNullOrEmpty(Stage5App.SandboxRoot) ||
                 !Path.GetFullPath(_path).StartsWith(
                     Path.GetFullPath(Stage5App.SandboxRoot)
                         .TrimEnd(Path.DirectorySeparatorChar,
                                  Path.AltDirectorySeparatorChar) +
                     Path.DirectorySeparatorChar,
                     StringComparison.OrdinalIgnoreCase)))
            {
                error = "probe settings save outside sandbox refused";
                return false;
            }
            return SaveStore.WriteAtomic(_path,
                JsonUtility.ToJson(this, true), out error);
        }

        public bool Save()
        {
            string error;
            bool ok = Save(out error);
            if (!ok)
                Debug.LogWarning("[Stage5] Settings save failed: " + error);
            return ok;
        }

        /// <summary>Once, on a brand-new file only: carry the two values
        /// that predate this file over from GameSettings so an upgrading
        /// player hears and sees what they had.</summary>
        public void SeedFromLegacy(float masterVolume,
            bool trainingDamageNumbers)
        {
            if (!IsNewFile) return;
            MasterVolume = Mathf.Clamp01(masterVolume);
            TrainingDamageNumbers = trainingDamageNumbers;
        }

        /// <summary>Clamp everything a hand-edited or half-migrated file
        /// could put out of range. Idempotent; runs on load and save.</summary>
        public Stage5Settings Normalize()
        {
            Language = Localization.NormalizeLanguage(Language);
            HudScale = ClampFinite(HudScale, 0.6f, 1.6f, 1f);
            if (string.IsNullOrEmpty(HudLayoutPreset))
                HudLayoutPreset = "standard";
            KillFeedEntries = Mathf.Clamp(KillFeedEntries, 0, 10);
            MinimapZoom = ClampFinite(MinimapZoom, 0.5f, 2.5f, 1f);
            MinimapSize = ClampFinite(MinimapSize, 0.6f, 1.8f, 1f);
            FontSizeScale = ClampFinite(FontSizeScale, 0.8f, 1.5f, 1f);
            MasterVolume = ClampFinite(MasterVolume, 0f, 1f, 1f);
            SfxVolume = ClampFinite(SfxVolume, 0f, 1f, 1f);
            AmbienceVolume = ClampFinite(AmbienceVolume, 0f, 1f, 0.6f);
            MusicVolume = ClampFinite(MusicVolume, 0f, 1f, 0.5f);
            UiVolume = ClampFinite(UiVolume, 0f, 1f, 0.8f);
            FootstepBoost = ClampFinite(FootstepBoost, 0f, 1f, 0f);
            MinimapOrientation = (MinimapOrientation)Mathf.Clamp(
                (int)MinimapOrientation, 0, 1);
            MinimapPosition = (ScreenCorner)Mathf.Clamp(
                (int)MinimapPosition, 0, 3);
            OutlineColor = (OutlineColorId)Mathf.Clamp(
                (int)OutlineColor, 0, 3);
            SpatialMode = (SpatialAudioMode)Mathf.Clamp((int)SpatialMode, 0, 2);
            // First-person spectate only: a stored ThirdPerson (or
            // any hand-edited value) is forced, not clamped into a
            // choice that no longer exists.
            DefaultSpectateView = SpectateViewMode.FirstPerson;
            return this;
        }

        private static float ClampFinite(float value, float min, float max,
            float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return fallback;
            return Mathf.Clamp(value, min, max);
        }

        /// <summary>The outline colour itself. EnemyHighlight still owns
        /// on/off and its material; the integrator tints that material
        /// with this (and low quality must never remove the shells).</summary>
        public Color OutlineUnityColor()
        {
            switch (OutlineColor)
            {
                case OutlineColorId.Yellow: return new Color(1f, 0.85f, 0.05f, 1f);
                case OutlineColorId.Purple: return new Color(0.65f, 0.2f, 1f, 1f);
                case OutlineColorId.Cyan: return new Color(0.05f, 0.9f, 1f, 1f);
                default: return new Color(1f, 0.04f, 0.04f, 1f);
            }
        }
    }

    /// <summary>
    /// Mouse travel conversions, display only. The game's feel already
    /// is the requested convention - GameSettings
    /// DegreesPerCountAtSensitivityOne = 0.07 degrees per count at
    /// sensitivity 1.0, no smoothing or acceleration - so this changes
    /// nothing; it exists so the settings page and tests share one
    /// formula instead of re-deriving it.
    /// </summary>
    public static class SensitivityMath
    {
        public const float DegreesPerCountAtOne =
            GameSettings.DegreesPerCountAtSensitivityOne;

        public static float CmPer360(float sensitivity, int dpi)
        {
            float degreesPerCount = Mathf.Max(0.0001f,
                sensitivity * DegreesPerCountAtOne);
            return 360f / degreesPerCount / Mathf.Max(1, dpi) * 2.54f;
        }

        public static float SensitivityForCmPer360(float cmPer360, int dpi)
        {
            if (cmPer360 <= 0f) return 0f;
            float counts = cmPer360 / 2.54f * Mathf.Max(1, dpi);
            return 360f / counts / DegreesPerCountAtOne;
        }

        public static float Edpi(float sensitivity, int dpi)
        {
            return sensitivity * dpi;
        }
    }
}
