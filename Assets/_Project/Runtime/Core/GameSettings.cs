using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Player-facing settings persisted in PlayerPrefs.
    /// Sensitivity follows the common tactical-shooter convention requested for
    /// this trainer: 0.07 degrees per mouse count at sensitivity 1.0.
    /// No smoothing or acceleration is applied anywhere on top of this.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class GameSettings : MonoBehaviour
    {
        public const float DegreesPerCountAtSensitivityOne = 0.07f;
        public const int FixedTickRate = 128;

        private const string SensitivityKey = "stage1.sensitivity";
        private const string DpiKey = "stage1.dpi";
        private const string FovKey = "stage1.horizontalFov";
        private const string FpsCapKey = "stage1.fpsCap";
        private const string VSyncKey = "stage1.vsync";
        private const string FrameTimeKey = "stage1.showFrameTime";
        private const string AdsSensitivityKey = "settings.adsSensitivityMultiplier";
        private const string ScopeSensitivityKey = "settings.scopeSensitivityMultiplier";
        private const string CrosshairPrefix = "settings.crosshair.";
        private const string VolumeKey = "settings.masterVolume";
        private const string ResolutionWidthKey = "settings.resolutionWidth";
        private const string ResolutionHeightKey = "settings.resolutionHeight";
        private const string FullScreenKey = "settings.fullScreen";
        // New key, default 0 = click to aim, so a player upgrading from a
        // build without the option starts on click, not on the old hold.
        private const string AimInputModeKey = "settings.aimInputMode";
        // New keys. A player upgrading has neither, so the defaults below
        // are what they get: medium (the picture they already had, plus
        // SMAA and light bloom) and no red outline.
        private const string GraphicsQualityKey = "settings.graphicsQuality";
        private const string EnemyHighlightKey = "settings.enemyHighlight";
        // New keys, all defaulting to the full feedback: a player upgrading
        // gets the kill sounds, bursts and badge without finding a switch.
        private const string KillEffectsKey = "settings.killEffects";
        private const string KillBadgeKey = "settings.killBadge";
        private const string KillSoundVolumeKey = "settings.killSoundVolume";
        // New keys for the damage-test page. A player upgrading has none
        // of them, so they start exactly where the game always was: no
        // armour, 100 health, damage numbers on, no debug panel.
        private const string TestArmorTierKey = "settings.damageArmorTier";
        private const string TestHealthKey = "settings.damageTestHealth";
        private const string DamageNumbersKey = "settings.damageNumbers";
        private const string DamageDebugPanelKey = "settings.damageDebugPanel";
        // New keys for spread/recoil calibration. Defaults: the spread
        // panel and pull-down assist off, and a fixed seed so a spray is
        // repeatable until the player changes it.
        private const string SpreadDebugPanelKey = "settings.spreadDebugPanel";
        private const string RecoilAssistKey = "settings.recoilAssist";
        private const string SpreadSeedKey = "settings.spreadSeed";
        public const int DefaultSpreadSeed = 12345;
        // New keys for the viewmodel rework. Both default on: the guns
        // arrive lit and performing, and a player who wants a plain,
        // readable gun turns the glow, the theatre, or both off without
        // a timing anywhere changing.
        private const string ViewmodelEmissionKey = "settings.viewmodelEmission";
        private const string ViewmodelThemeEffectsKey = "settings.viewmodelThemeEffects";

        /// <summary>The health the damage-test page may hand out. 1 for a
        /// one-hit check, 500 for counting a long spray; the page's slider
        /// reads these, so the clamp and the control cannot disagree.</summary>
        public const int MinTestHealth = 1;
        public const int MaxTestHealth = 500;
        public const int DefaultTestHealth = 100;

        public float Sensitivity { get; private set; }
        public int Dpi { get; private set; }
        public float HorizontalFov { get; private set; }
        /// <summary>0 means uncapped.</summary>
        public int FpsCap { get; private set; }
        public bool VSync { get; private set; }
        public bool ShowFrameTime { get; private set; }
        /// <summary>User multiplier on top of each weapon's ADS value; 1 = default feel.</summary>
        public float AdsSensitivityMultiplier { get; private set; }
        /// <summary>User multiplier on top of the Operator scope value; 1 = default feel.</summary>
        public float ScopeSensitivityMultiplier { get; private set; }
        public CrosshairSettings Crosshair { get; private set; }
        /// <summary>0..1, applied to AudioListener, so the 3D pool follows it too.</summary>
        public float MasterVolume { get; private set; }
        public int ResolutionWidth { get; private set; }
        public int ResolutionHeight { get; private set; }
        public bool FullScreen { get; private set; }
        /// <summary>Click (default) or hold the right mouse to aim.</summary>
        public AimInputMode AimInputMode { get; private set; }
        /// <summary>0 low / 1 medium / 2 high; see <see cref="GraphicsTiers"/>.
        /// Applied by GraphicsApplier, which listens to GraphicsChanged.</summary>
        public int GraphicsQuality { get; private set; }
        /// <summary>Red rim on targets and bots. Off unless asked for.</summary>
        public bool EnemyHighlight { get; private set; }
        /// <summary>The burst where a target died. On unless turned off.</summary>
        public bool KillEffectsEnabled { get; private set; }
        /// <summary>The emblem under the crosshair. On unless turned off.</summary>
        public bool KillBadgeEnabled { get; private set; }
        /// <summary>0..1, the kill sounds only, under the master volume.
        /// 0 is the off switch, so there is no fourth control to fit.</summary>
        public float KillSoundVolume { get; private set; }
        /// <summary>Armour for ordinary dummies, the peek / 1v1 bots and
        /// the player in the modes that enable player health. None unless
        /// the damage-test page says otherwise; the points per tier are
        /// DamageCalculator's. The clicking and tracking spheres never
        /// get any, and the range player still has no health at all.</summary>
        public ArmorTier TestArmorTier { get; private set; }
        /// <summary>Health for the same cast as <see cref="TestArmorTier"/>,
        /// 100 by default, clamped to Min/MaxTestHealth.</summary>
        public int TestHealth { get; private set; }
        /// <summary>The floating whole-number damage at each hit. On
        /// unless turned off.</summary>
        public bool DamageNumbersEnabled { get; private set; }
        /// <summary>The last-hit readout (weapon, real distance, zone,
        /// staircase step, split). Off unless asked for.</summary>
        public bool DamageDebugPanelEnabled { get; private set; }
        /// <summary>Live base/movement/spray/total and burst index. Off
        /// unless asked for.</summary>
        public bool SpreadDebugPanelEnabled { get; private set; }
        /// <summary>Current shot and accumulated pitch/yaw, for learning
        /// the pull-down. Off unless asked for.</summary>
        public bool RecoilAssistEnabled { get; private set; }
        /// <summary>The spread cone's seed: same seed, same sequence.</summary>
        public int SpreadSeed { get; private set; }
        /// <summary>All viewmodel emission, one switch. The configured
        /// per-weapon intensity is untouched underneath it.</summary>
        public bool ViewmodelEmissionEnabled { get; private set; }
        /// <summary>Theme performance and its particles (wings, halos,
        /// sparkles, circuit flow, sweeps). Clips keep their WeaponData
        /// lengths with it off; only the theatre goes.</summary>
        public bool ViewmodelThemeEffectsEnabled { get; private set; }

        /// <summary>The graphics tier changed. GraphicsApplier is the only
        /// listener; settings stay free of pipeline types.</summary>
        public event Action GraphicsChanged;

        /// <summary>Test armour or health changed. The mode manager is the
        /// only listener: it re-hands the new numbers to a range or
        /// free-practice field already standing, and deliberately leaves a
        /// peek attempt or 1v1 round in progress alone until the next one,
        /// so a settings visit can never revive or heal a round's dead.
        /// The two HUD switches raise nothing - the HUD polls them.</summary>
        public event Action DamageTestChanged;

        /// <summary>Emission or theme effects changed. The viewmodel rig
        /// is the only listener; it re-paints its cached renderers.</summary>
        public event Action ViewmodelPresentationChanged;

        public float DegreesPerCount
        {
            get { return Sensitivity * DegreesPerCountAtSensitivityOne; }
        }

        /// <summary>Physical mouse travel for a full 360-degree turn.</summary>
        public float CmPer360
        {
            get
            {
                float counts = 360f / Mathf.Max(0.0001f, DegreesPerCount);
                return counts / Mathf.Max(1, Dpi) * 2.54f;
            }
        }

        private void Awake()
        {
            // 128 Hz simulation regardless of what a stale TimeManager says.
            // The editor setup writes the same values into ProjectSettings.
            Time.fixedDeltaTime = 1f / FixedTickRate;
            Time.maximumDeltaTime = 0.1f;
            GameState.IsPaused = false;
            GameState.ControlsLocked = false;
            Time.timeScale = 1f;

            Sensitivity = PlayerPrefs.GetFloat(SensitivityKey, 0.35f);
            Dpi = PlayerPrefs.GetInt(DpiKey, 800);
            HorizontalFov = PlayerPrefs.GetFloat(FovKey, 103f);
            FpsCap = PlayerPrefs.GetInt(FpsCapKey, 0);
            VSync = PlayerPrefs.GetInt(VSyncKey, 0) != 0;
            ShowFrameTime = PlayerPrefs.GetInt(FrameTimeKey, 1) != 0;
            AdsSensitivityMultiplier = PlayerPrefs.GetFloat(AdsSensitivityKey, 1f);
            ScopeSensitivityMultiplier = PlayerPrefs.GetFloat(ScopeSensitivityKey, 1f);
            Crosshair = LoadCrosshair();
            MasterVolume = PlayerPrefs.GetFloat(VolumeKey, 1f);
            // Only a resolution the player actually chose is re-applied;
            // a first run keeps Unity's own default for the monitor.
            bool hasResolution = PlayerPrefs.HasKey(ResolutionWidthKey);
            ResolutionWidth = PlayerPrefs.GetInt(ResolutionWidthKey, Screen.width);
            ResolutionHeight = PlayerPrefs.GetInt(ResolutionHeightKey, Screen.height);
            FullScreen = PlayerPrefs.GetInt(FullScreenKey, Screen.fullScreen ? 1 : 0) != 0;
            AimInputMode = SettingsInput.AimInputModeFromStored(
                PlayerPrefs.GetInt(AimInputModeKey, (int)FpsTraining.AimInputMode.Click));
            GraphicsQuality = PlayerPrefs.GetInt(GraphicsQualityKey, GraphicsTiers.Default);
            EnemyHighlight = PlayerPrefs.GetInt(EnemyHighlightKey, 0) != 0;
            KillEffectsEnabled = PlayerPrefs.GetInt(KillEffectsKey, 1) != 0;
            KillBadgeEnabled = PlayerPrefs.GetInt(KillBadgeKey, 1) != 0;
            KillSoundVolume = PlayerPrefs.GetFloat(KillSoundVolumeKey, 1f);
            TestArmorTier = (ArmorTier)Mathf.Clamp(
                PlayerPrefs.GetInt(TestArmorTierKey, (int)ArmorTier.None),
                (int)ArmorTier.None, (int)ArmorTier.Heavy);
            TestHealth = PlayerPrefs.GetInt(TestHealthKey, DefaultTestHealth);
            DamageNumbersEnabled = PlayerPrefs.GetInt(DamageNumbersKey, 1) != 0;
            DamageDebugPanelEnabled = PlayerPrefs.GetInt(DamageDebugPanelKey, 0) != 0;
            SpreadDebugPanelEnabled = PlayerPrefs.GetInt(SpreadDebugPanelKey, 0) != 0;
            RecoilAssistEnabled = PlayerPrefs.GetInt(RecoilAssistKey, 0) != 0;
            SpreadSeed = PlayerPrefs.GetInt(SpreadSeedKey, DefaultSpreadSeed);
            ViewmodelEmissionEnabled = PlayerPrefs.GetInt(ViewmodelEmissionKey, 1) != 0;
            ViewmodelThemeEffectsEnabled = PlayerPrefs.GetInt(ViewmodelThemeEffectsKey, 1) != 0;
            ClampAll();
            // Before the pools are built or after, it does not matter: the
            // registry keeps the flag and new targets read it as they bind.
            FpsTraining.EnemyHighlight.SetEnabled(EnemyHighlight);
            ApplyDisplay();
            AudioListener.volume = MasterVolume;
            if (hasResolution)
                ApplyResolution();
        }

        public void SetSensitivity(float value)
        {
            Sensitivity = Mathf.Clamp(value, 0.01f, 3f);
            PlayerPrefs.SetFloat(SensitivityKey, Sensitivity);
        }

        public void SetDpi(int value)
        {
            Dpi = Mathf.Clamp(value, 100, 6400);
            PlayerPrefs.SetInt(DpiKey, Dpi);
        }

        public void SetHorizontalFov(float value)
        {
            HorizontalFov = Mathf.Clamp(value, 70f, 130f);
            PlayerPrefs.SetFloat(FovKey, HorizontalFov);
        }

        public void SetFpsCap(int value)
        {
            FpsCap = value <= 0 ? 0 : Mathf.Clamp(value, 30, 1000);
            PlayerPrefs.SetInt(FpsCapKey, FpsCap);
            ApplyDisplay();
        }

        public void SetVSync(bool value)
        {
            VSync = value;
            PlayerPrefs.SetInt(VSyncKey, value ? 1 : 0);
            ApplyDisplay();
        }

        public void SetShowFrameTime(bool value)
        {
            ShowFrameTime = value;
            PlayerPrefs.SetInt(FrameTimeKey, value ? 1 : 0);
        }

        public void SetAdsSensitivityMultiplier(float value)
        {
            AdsSensitivityMultiplier = Mathf.Clamp(value, 0.1f, 3f);
            PlayerPrefs.SetFloat(AdsSensitivityKey, AdsSensitivityMultiplier);
        }

        public void SetScopeSensitivityMultiplier(float value)
        {
            ScopeSensitivityMultiplier = Mathf.Clamp(value, 0.1f, 3f);
            PlayerPrefs.SetFloat(ScopeSensitivityKey, ScopeSensitivityMultiplier);
        }

        /// <summary>Clamp and persist the crosshair after any UI edit.</summary>
        public void SaveCrosshair()
        {
            Crosshair.Clamp();
            PlayerPrefs.SetString(CrosshairPrefix + "colour", Crosshair.ColourHex);
            SetBool("dynamicSpread", Crosshair.ShowDynamicSpread);
            SetBool("dot", Crosshair.DotEnabled);
            SetFloat("dotSize", Crosshair.DotSize);
            SetFloat("dotOpacity", Crosshair.DotOpacity);
            SetBool("inner", Crosshair.InnerEnabled);
            SetFloat("innerLength", Crosshair.InnerLength);
            SetFloat("innerThickness", Crosshair.InnerThickness);
            SetFloat("innerOffset", Crosshair.InnerOffset);
            SetFloat("innerOpacity", Crosshair.InnerOpacity);
            SetBool("outer", Crosshair.OuterEnabled);
            SetFloat("outerLength", Crosshair.OuterLength);
            SetFloat("outerThickness", Crosshair.OuterThickness);
            SetFloat("outerOffset", Crosshair.OuterOffset);
            SetFloat("outerOpacity", Crosshair.OuterOpacity);
            SetBool("outline", Crosshair.OutlineEnabled);
            SetFloat("outlineThickness", Crosshair.OutlineThickness);
            SetFloat("outlineOpacity", Crosshair.OutlineOpacity);
        }

        public void SetAimInputMode(AimInputMode value)
        {
            AimInputMode = value;
            PlayerPrefs.SetInt(AimInputModeKey, (int)value);
        }

        /// <summary>Store and apply at once, so the player sees the tier
        /// they picked behind the menu instead of after a restart.</summary>
        public void SetGraphicsQuality(int value)
        {
            GraphicsQuality = GraphicsTiers.Clamp(value);
            PlayerPrefs.SetInt(GraphicsQualityKey, GraphicsQuality);
            if (GraphicsChanged != null)
                GraphicsChanged();
        }

        public void SetEnemyHighlight(bool value)
        {
            EnemyHighlight = value;
            PlayerPrefs.SetInt(EnemyHighlightKey, value ? 1 : 0);
            FpsTraining.EnemyHighlight.SetEnabled(value);
        }

        public void SetKillEffects(bool value)
        {
            KillEffectsEnabled = value;
            PlayerPrefs.SetInt(KillEffectsKey, value ? 1 : 0);
        }

        public void SetKillBadge(bool value)
        {
            KillBadgeEnabled = value;
            PlayerPrefs.SetInt(KillBadgeKey, value ? 1 : 0);
        }

        public void SetKillSoundVolume(float value)
        {
            KillSoundVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(KillSoundVolumeKey, KillSoundVolume);
        }

        public void SetTestArmorTier(ArmorTier value)
        {
            ArmorTier tier = (ArmorTier)Mathf.Clamp((int)value,
                (int)ArmorTier.None, (int)ArmorTier.Heavy);
            if (tier == TestArmorTier)
                return;
            TestArmorTier = tier;
            PlayerPrefs.SetInt(TestArmorTierKey, (int)tier);
            if (DamageTestChanged != null)
                DamageTestChanged();
        }

        public void SetTestHealth(int value)
        {
            int health = Mathf.Clamp(value, MinTestHealth, MaxTestHealth);
            if (health == TestHealth)
                return; // a slider drag re-hands numbers out once per value
            TestHealth = health;
            PlayerPrefs.SetInt(TestHealthKey, health);
            if (DamageTestChanged != null)
                DamageTestChanged();
        }

        public void SetDamageNumbers(bool value)
        {
            DamageNumbersEnabled = value;
            PlayerPrefs.SetInt(DamageNumbersKey, value ? 1 : 0);
        }

        public void SetDamageDebugPanel(bool value)
        {
            DamageDebugPanelEnabled = value;
            PlayerPrefs.SetInt(DamageDebugPanelKey, value ? 1 : 0);
        }

        public void SetSpreadDebugPanel(bool value)
        {
            SpreadDebugPanelEnabled = value;
            PlayerPrefs.SetInt(SpreadDebugPanelKey, value ? 1 : 0);
        }

        public void SetRecoilAssist(bool value)
        {
            RecoilAssistEnabled = value;
            PlayerPrefs.SetInt(RecoilAssistKey, value ? 1 : 0);
        }

        public void SetSpreadSeed(int value)
        {
            SpreadSeed = value;
            PlayerPrefs.SetInt(SpreadSeedKey, value);
        }

        public void SetViewmodelEmission(bool value)
        {
            if (value == ViewmodelEmissionEnabled)
                return;
            ViewmodelEmissionEnabled = value;
            PlayerPrefs.SetInt(ViewmodelEmissionKey, value ? 1 : 0);
            if (ViewmodelPresentationChanged != null)
                ViewmodelPresentationChanged();
        }

        public void SetViewmodelThemeEffects(bool value)
        {
            if (value == ViewmodelThemeEffectsEnabled)
                return;
            ViewmodelThemeEffectsEnabled = value;
            PlayerPrefs.SetInt(ViewmodelThemeEffectsKey, value ? 1 : 0);
            if (ViewmodelPresentationChanged != null)
                ViewmodelPresentationChanged();
        }

        public void SetMasterVolume(float value)
        {
            MasterVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(VolumeKey, MasterVolume);
            AudioListener.volume = MasterVolume;
        }

        /// <summary>Store and apply. Sizes are sanity-clamped; the UI only
        /// offers Screen.resolutions, so this never invents a mode the
        /// monitor does not have. Skipped in the editor.</summary>
        public void SetResolution(int width, int height, bool fullScreen)
        {
            ResolutionWidth = Mathf.Clamp(width, 640, 7680);
            ResolutionHeight = Mathf.Clamp(height, 360, 4320);
            FullScreen = fullScreen;
            PlayerPrefs.SetInt(ResolutionWidthKey, ResolutionWidth);
            PlayerPrefs.SetInt(ResolutionHeightKey, ResolutionHeight);
            PlayerPrefs.SetInt(FullScreenKey, fullScreen ? 1 : 0);
            ApplyResolution();
        }

        private void ApplyResolution()
        {
            if (Application.isEditor)
                return;
            Screen.SetResolution(ResolutionWidth, ResolutionHeight,
                FullScreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        public void ResetBasicSettings()
        {
            SetSensitivity(0.35f);
            SetAdsSensitivityMultiplier(1f);
            SetScopeSensitivityMultiplier(1f);
            SetAimInputMode(FpsTraining.AimInputMode.Click);
            SetDpi(800);
            SetHorizontalFov(103f);
            SetFpsCap(0);
            SetVSync(false);
            SetShowFrameTime(true);
            SetMasterVolume(1f);
            SetEnemyHighlight(false);
            SetKillEffects(true);
            SetKillBadge(true);
            SetKillSoundVolume(1f);
            SetViewmodelEmission(true);
            SetViewmodelThemeEffects(true);
            // The damage-test page survives too: it is a test setup the
            // player chose on its own page, not a basic preference.
            // Resolution and graphics tier deliberately survive a reset: a
            // player who dropped to low to hold their frame rate should not
            // be put back on medium by a button about sensitivity, and no
            // surprise resize either. The outline is a plain preference, so
            // it goes back to its default with the rest.
            Save();
        }

        public void ResetCrosshair()
        {
            Crosshair.CopyFrom(CrosshairSettings.Defaults());
            SaveCrosshair();
            Save();
        }

        private static CrosshairSettings LoadCrosshair()
        {
            CrosshairSettings d = CrosshairSettings.Defaults();
            CrosshairSettings c = new CrosshairSettings();
            c.ColourHex = PlayerPrefs.GetString(CrosshairPrefix + "colour", d.ColourHex);
            c.ShowDynamicSpread = GetBool("dynamicSpread", d.ShowDynamicSpread);
            c.DotEnabled = GetBool("dot", d.DotEnabled);
            c.DotSize = GetFloat("dotSize", d.DotSize);
            c.DotOpacity = GetFloat("dotOpacity", d.DotOpacity);
            c.InnerEnabled = GetBool("inner", d.InnerEnabled);
            c.InnerLength = GetFloat("innerLength", d.InnerLength);
            c.InnerThickness = GetFloat("innerThickness", d.InnerThickness);
            c.InnerOffset = GetFloat("innerOffset", d.InnerOffset);
            c.InnerOpacity = GetFloat("innerOpacity", d.InnerOpacity);
            c.OuterEnabled = GetBool("outer", d.OuterEnabled);
            c.OuterLength = GetFloat("outerLength", d.OuterLength);
            c.OuterThickness = GetFloat("outerThickness", d.OuterThickness);
            c.OuterOffset = GetFloat("outerOffset", d.OuterOffset);
            c.OuterOpacity = GetFloat("outerOpacity", d.OuterOpacity);
            c.OutlineEnabled = GetBool("outline", d.OutlineEnabled);
            c.OutlineThickness = GetFloat("outlineThickness", d.OutlineThickness);
            c.OutlineOpacity = GetFloat("outlineOpacity", d.OutlineOpacity);
            c.Clamp();
            return c;
        }

        private static bool GetBool(string key, bool fallback)
        {
            return PlayerPrefs.GetInt(CrosshairPrefix + key, fallback ? 1 : 0) != 0;
        }

        private static float GetFloat(string key, float fallback)
        {
            return PlayerPrefs.GetFloat(CrosshairPrefix + key, fallback);
        }

        private static void SetBool(string key, bool value)
        {
            PlayerPrefs.SetInt(CrosshairPrefix + key, value ? 1 : 0);
        }

        private static void SetFloat(string key, float value)
        {
            PlayerPrefs.SetFloat(CrosshairPrefix + key, value);
        }

        /// <summary>Flush to disk. Called when the pause menu closes, not per slider tick.</summary>
        public void Save()
        {
            // Stage 5 hard gate: PlayerPrefs are the human's; a probe
            // or batch run never flushes them (review 2026-12-17).
            // Setters still mutate the in-memory prefs, so probes must
            // not call them either - verified by grep at review time,
            // and Unity's quit-time autosave is why that matters.
            if (Stage5.ProbeArgs5.AnyProbeRun()) return;
            PlayerPrefs.Save();
        }

        private void ClampAll()
        {
            Sensitivity = Mathf.Clamp(Sensitivity, 0.01f, 3f);
            Dpi = Mathf.Clamp(Dpi, 100, 6400);
            HorizontalFov = Mathf.Clamp(HorizontalFov, 70f, 130f);
            FpsCap = FpsCap <= 0 ? 0 : Mathf.Clamp(FpsCap, 30, 1000);
            AdsSensitivityMultiplier = Mathf.Clamp(AdsSensitivityMultiplier, 0.1f, 3f);
            ScopeSensitivityMultiplier = Mathf.Clamp(ScopeSensitivityMultiplier, 0.1f, 3f);
            MasterVolume = Mathf.Clamp01(MasterVolume);
            ResolutionWidth = Mathf.Clamp(ResolutionWidth, 640, 7680);
            ResolutionHeight = Mathf.Clamp(ResolutionHeight, 360, 4320);
            GraphicsQuality = GraphicsTiers.Clamp(GraphicsQuality);
            KillSoundVolume = Mathf.Clamp01(KillSoundVolume);
            TestHealth = Mathf.Clamp(TestHealth, MinTestHealth, MaxTestHealth);
            if (Crosshair != null)
                Crosshair.Clamp();
        }

        private void ApplyDisplay()
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            // Unity: -1 = platform default, 0 is not "uncapped" for targetFrameRate.
            Application.targetFrameRate = FpsCap <= 0 ? -1 : FpsCap;
        }
    }
}
