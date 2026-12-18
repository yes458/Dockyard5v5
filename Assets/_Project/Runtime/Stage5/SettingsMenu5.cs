using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    public enum KeyBindVerdict { Ok, Reserved, FixedGameKey, Conflict }

    /// <summary>Pure key-conflict rules for the settings page. On top of
    /// KeyBindings' reserved set, the fixed game keys are refused here:
    /// F (use/defuse/pick up - binding it silently killed interaction,
    /// audit 5.5), F8/F9 (debug), M (big map), arrows (spectate).
    /// A key another action holds is a CONFLICT the player confirms;
    /// the confirmed bind still goes through KeyBindings.TryBind, whose
    /// swap guarantees no action is ever left keyless.</summary>
    public static class KeyConflictLogic
    {
        public static readonly Key[] FixedGameKeys =
        {
            Key.F, Key.F8, Key.F9, Key.M, Key.LeftArrow, Key.RightArrow
        };

        public static bool IsFixed(Key key)
        {
            for (int i = 0; i < FixedGameKeys.Length; i++)
                if (FixedGameKeys[i] == key) return true;
            return false;
        }

        public static KeyBindVerdict Evaluate(Key[] bindings, int action,
            Key key, out int otherAction)
        {
            otherAction = -1;
            if (bindings == null || action < 0 || action >= bindings.Length ||
                KeyBindings.IsReserved(key))
                return KeyBindVerdict.Reserved;
            if (IsFixed(key)) return KeyBindVerdict.FixedGameKey;
            for (int i = 0; i < bindings.Length; i++)
                if (i != action && bindings[i] == key)
                {
                    otherAction = i;
                    return KeyBindVerdict.Conflict;
                }
            return KeyBindVerdict.Ok;
        }

        public static Key[] Current()
        {
            Key[] keys = new Key[KeyBindings.ActionCount];
            for (int i = 0; i < keys.Length; i++)
                keys[i] = KeyBindings.For((BindableAction)i);
            return keys;
        }
    }

    /// <summary>Seven settings pages, auto-saved (debounced file write,
    /// no Apply button except resolution, which needs its 15 s
    /// confirmation). Ownership stays where the foundation put it:
    /// sensitivity/DPI/FOV/crosshair/bindings/resolution/tier in the
    /// legacy PlayerPrefs via GameSettings, stage-5 switches in
    /// Stage5Settings, so an upgrade cannot lose the old values.
    /// Things this build cannot do are shown disabled with the reason
    /// (audio output device, crouch/walk toggle, raw-input off), never
    /// as switches that lie.</summary>
    public sealed class SettingsMenu5
    {
        private static readonly string[] PageKeys =
        {
            "settings.general", "settings.controls", "settings.crosshair",
            "settings.video", "settings.audio", "settings.accessibility",
            "settings.gameplay"
        };

        public readonly GameObject Root;
        public int Page { get; private set; }
        private readonly AppFlow5 _flow;
        private readonly Transform _panel;
        private readonly Image[] _tabs = new Image[7];
        private GameObject _pageRoot;
        private Text _status;
        private int _capturing = -1, _capturingMouse = -1;
        private bool _mouseArmed;
        private GameObject _overlay;
        private Text _overlayText;
        private Action _overlayYes;
        private Button _overlayYesButton;
        private readonly ResolutionConfirm5 _resolution = new ResolutionConfirm5();
        private Text _cmText;

        private Stage5Settings S { get { return Stage5App.Settings; } }
        private GameSettings L { get { return _flow.Refs.Legacy; } }

        public SettingsMenu5(AppFlow5 flow, Transform parent)
        {
            _flow = flow;
            Root = Ui5.Screen(parent, "Settings5", 0.9f);
            Image panel = Ui5.Image("Panel", Root.transform, Ui5.Panel,
                Vector2.zero, new Vector2(1660f, 980f));
            _panel = panel.transform;
            Ui5.KeyText(_panel, "settings.title", 38, TextAnchor.MiddleLeft,
                new Vector2(-650f, 438f), new Vector2(320f, 52f));
            for (int i = 0; i < PageKeys.Length; i++)
            {
                int page = i;
                Button b = Ui5.KeyButton(_panel, "settings.tab." + i,
                    PageKeys[i], new Vector2(-690f + i * 222f, 372f),
                    new Vector2(210f, 54f), delegate { Show(page); }, 21);
                _tabs[i] = b.GetComponent<Image>();
            }
            _status = Ui5.RawText("Status", _panel, "", 19,
                TextAnchor.MiddleLeft, new Vector2(-300f, -448f),
                new Vector2(1000f, 36f));
            _status.color = Ui5.Warn;
            Ui5.KeyButton(_panel, "settings.back", "common.back",
                new Vector2(660f, -448f), new Vector2(240f, 56f),
                delegate { _flow.CloseSettings(); }, 22);

            _overlay = Ui5.Screen(Root.transform, "Overlay", 0.72f);
            Image box = Ui5.Image("Box", _overlay.transform, Ui5.Panel,
                Vector2.zero, new Vector2(760f, 320f));
            _overlayText = Ui5.RawText("Text", box.transform, "", 23,
                TextAnchor.MiddleCenter, new Vector2(0f, 66f),
                new Vector2(680f, 130f));
            _overlayYesButton = Ui5.KeyButton(box.transform, "overlay.yes",
                "common.confirm", new Vector2(-150f, -86f),
                new Vector2(260f, 60f), delegate
                {
                    Action a = _overlayYes; HideOverlay();
                    if (a != null) a();
                }, 23);
            Ui5.KeyButton(box.transform, "overlay.no", "common.cancel",
                new Vector2(150f, -86f), new Vector2(260f, 60f),
                delegate { CancelOverlay(); }, 23);
            _overlay.SetActive(false);
            Root.SetActive(false);
        }

        public void Show(int page)
        {
            Page = Mathf.Clamp(page, 0, 6);
            _capturing = _capturingMouse = -1;
            for (int i = 0; i < _tabs.Length; i++)
                _tabs[i].color = i == Page ? Ui5.Accent : Ui5.ButtonC;
            if (_pageRoot != null) UnityEngine.Object.Destroy(_pageRoot);
            Transform content = Ui5.Scroll(_panel, "Page",
                new Vector2(0f, -36f), new Vector2(1560f, 748f));
            _pageRoot = content.parent.parent.gameObject;
            RowCursor5 c = new RowCursor5(content, 1500f);
            switch (Page)
            {
                case 0: General(c); break;
                case 1: Controls(c); break;
                case 2: Crosshair(c); break;
                case 3: Video(c); break;
                case 4: Audio(c); break;
                case 5: Accessibility(c); break;
                default: Gameplay(c); break;
            }
            c.Finish();
            Root.SetActive(true);
        }

        private void Changed()
        {
            Stage5App.MarkDirty();
            if (AudioBus5.Instance != null) AudioBus5.Instance.ApplySettings(S);
            _status.text = Localization.Get("settings.saved");
        }

        public bool HandleEscape()
        {
            if (_capturing >= 0 || _capturingMouse >= 0)
            {
                _capturing = _capturingMouse = -1; HideOverlay(); return true;
            }
            if (_overlay.activeSelf) { CancelOverlay(); return true; }
            _flow.CloseSettings();
            return true;
        }

        private void HideOverlay() { _overlay.SetActive(false); _overlayYes = null; }

        private void CancelOverlay()
        {
            _capturing = _capturingMouse = -1;
            if (_resolution.State == ResolutionConfirmState.Pending)
                RevertResolution();
            HideOverlay();
        }

        private void Ask(string text, Action yes, bool showYes = true)
        {
            _overlayText.text = text;
            _overlayYes = yes;
            _overlayYesButton.gameObject.SetActive(showYes);
            _overlay.SetActive(true);
        }

        // ---- row kit ------------------------------------------------------
        private void Toggle(RowCursor5 c, string key, Func<bool> get,
            Action<bool> set)
        {
            float y = c.Next();
            c.Label(key, y, 760f);
            Button b = null;
            b = Ui5.Button(c.Root, key + ".toggle",
                Localization.Get(get() ? "common.on" : "common.off"),
                new Vector2(430f, y), new Vector2(220f, 48f), delegate
                {
                    set(!get()); Changed();
                    Ui5.LabelOf(b).text =
                        Localization.Get(get() ? "common.on" : "common.off");
                });
        }

        private void Cycle(RowCursor5 c, string key, string[] labels,
            Func<int> get, Action<int> set)
        {
            float y = c.Next();
            c.Label(key, y, 760f);
            Button b = null;
            b = Ui5.Button(c.Root, key + ".cycle",
                labels[Mathf.Clamp(get(), 0, labels.Length - 1)],
                new Vector2(430f, y), new Vector2(360f, 48f), delegate
                {
                    int next = (get() + 1) % labels.Length;
                    set(next); Changed();
                    if (b != null) Ui5.LabelOf(b).text = labels[next];
                });
        }

        private void SliderRow(RowCursor5 c, string key, float min, float max,
            Func<float> get, Action<float> set, Func<float, string> format)
        {
            float y = c.Next();
            c.Label(key, y, 560f);
            Text value = Ui5.RawText("Value", c.Root, format(get()), 20,
                TextAnchor.MiddleLeft, new Vector2(560f, y),
                new Vector2(260f, 40f));
            Ui5.Slider(c.Root, new Vector2(170f, y), 480f, min, max, get(),
                delegate(float v)
                {
                    set(v); Changed(); value.text = format(get());
                    RefreshCm();
                });
        }

        private void Percent(RowCursor5 c, string key, Func<float> get,
            Action<float> set)
        {
            SliderRow(c, key, 0f, 1f, get, set,
                delegate(float v) { return Mathf.RoundToInt(v * 100f) + "%"; });
        }

        private Button ActionRow(RowCursor5 c, string id, string label,
            Action onClick)
        {
            float y = c.Next();
            return Ui5.Button(c.Root, id, label, new Vector2(-300f, y),
                new Vector2(560f, 50f), onClick);
        }

        private void RefreshCm()
        {
            if (_cmText != null && L != null)
                _cmText.text = Localization.Format("settings.cm_per_360",
                    SensitivityMath.CmPer360(L.Sensitivity, L.Dpi)
                        .ToString("0.0")) +
                    "   eDPI " + Mathf.RoundToInt(
                        SensitivityMath.Edpi(L.Sensitivity, L.Dpi)) +
                    "   0.07°/count";
        }

        // ---- pages ----------------------------------------------------------
        private void General(RowCursor5 c)
        {
            Cycle(c, "settings.language",
                new[] { Localization.Get("settings.language.zh_cn"),
                        Localization.Get("settings.language.en") },
                delegate { return S.Language == Localization.English ? 1 : 0; },
                delegate(int i)
                {
                    S.Language = i == 1 ? Localization.English
                                        : Localization.Chinese;
                    Localization.SetLanguage(S.Language);
                    Stage5App.MarkDirty();
                    _flow.Rebuild(); // every label, no stale strings
                });
            SliderRow(c, "settings.hud_scale", 0.6f, 1.6f,
                delegate { return S.HudScale; },
                delegate(float v) { S.HudScale = v; },
                delegate(float v) { return v.ToString("0.00"); });
            string[] layouts = { "standard", "compact", "minimal", "competitive" };
            Cycle(c, "settings.hud_layout",
                new[] { Localization.Get("settings.hud_layout.standard"),
                        Localization.Get("settings.hud_layout.compact"),
                        Localization.Get("settings.hud_layout.minimal"),
                        Localization.Get("settings.hud_layout.competitive") },
                delegate { return Mathf.Max(0, Array.IndexOf(layouts, S.HudLayoutPreset)); },
                delegate(int i) { S.HudLayoutPreset = layouts[i]; });
            c.Heading("settings.hud");
            Toggle(c, "settings.show_top_bar", delegate { return S.ShowTopBar; },
                delegate(bool v) { S.ShowTopBar = v; });
            Toggle(c, "settings.show_team_panel", delegate { return S.ShowTeamPanel; },
                delegate(bool v) { S.ShowTeamPanel = v; });
            Toggle(c, "settings.team_panel_right",
                delegate { return S.TeamPanelOnRight; },
                delegate(bool v) { S.TeamPanelOnRight = v; });
            Toggle(c, "settings.show_alive_blocks", delegate { return S.ShowAliveBlocks; },
                delegate(bool v) { S.ShowAliveBlocks = v; });
            Toggle(c, "settings.show_timer", delegate { return S.ShowTimer; },
                delegate(bool v) { S.ShowTimer = v; });
            Toggle(c, "settings.show_health", delegate { return S.ShowHealthAndArmor; },
                delegate(bool v) { S.ShowHealthAndArmor = v; });
            Toggle(c, "settings.show_ammo", delegate { return S.ShowAmmoAndWeapons; },
                delegate(bool v) { S.ShowAmmoAndWeapons = v; });
            Toggle(c, "settings.show_credits", delegate { return S.ShowCredits; },
                delegate(bool v) { S.ShowCredits = v; });
            Toggle(c, "settings.show_objective", delegate { return S.ShowObjective; },
                delegate(bool v) { S.ShowObjective = v; });
            Toggle(c, "settings.show_banners", delegate { return S.ShowBanners; },
                delegate(bool v) { S.ShowBanners = v; });
            Toggle(c, "settings.show_damage_direction",
                delegate { return S.ShowDamageDirection; },
                delegate(bool v) { S.ShowDamageDirection = v; });
            Toggle(c, "settings.show_hitmarker", delegate { return S.ShowHitmarker; },
                delegate(bool v) { S.ShowHitmarker = v; });
            Toggle(c, "settings.show_killfeed", delegate { return S.ShowKillFeed; },
                delegate(bool v) { S.ShowKillFeed = v; });
            Toggle(c, "settings.show_minimap", delegate { return S.ShowMinimap; },
                delegate(bool v) { S.ShowMinimap = v; });
            Cycle(c, "settings.minimap_position",
                new[] { Localization.Get("settings.position_top_left"),
                        Localization.Get("settings.position_top_right"),
                        Localization.Get("settings.position_bottom_left"),
                        Localization.Get("settings.position_bottom_right") },
                delegate { return (int)S.MinimapPosition; },
                delegate(int i) { S.MinimapPosition = (ScreenCorner)i; });
            SliderRow(c, "settings.minimap_size", 0.6f, 1.8f,
                delegate { return S.MinimapSize; },
                delegate(float v) { S.MinimapSize = v; },
                delegate(float v) { return v.ToString("0.00"); });
            Toggle(c, "settings.damage_numbers_training",
                delegate { return S.TrainingDamageNumbers; },
                delegate(bool v)
                {
                    S.TrainingDamageNumbers = v;
                    if (L != null) L.SetDamageNumbers(v);
                });
            Toggle(c, "settings.damage_numbers_match",
                delegate { return S.MatchDamageNumbers; },
                delegate(bool v) { S.MatchDamageNumbers = v; });
            Toggle(c, "settings.death_recap", delegate { return S.DeathRecapEnabled; },
                delegate(bool v) { S.DeathRecapEnabled = v; });
            Toggle(c, "settings.numeric_countdown",
                delegate { return S.NumericCountdown; },
                delegate(bool v) { S.NumericCountdown = v; });
            Toggle(c, "settings.tips", delegate { return S.ShowLoadingTips; },
                delegate(bool v) { S.ShowLoadingTips = v; });
            Toggle(c, "settings.show_frame_time",
                delegate { return L != null && L.ShowFrameTime; },
                delegate(bool v) { if (L != null) L.SetShowFrameTime(v); });
            Toggle(c, "settings.debug_overlay", delegate { return S.DebugOverlay; },
                delegate(bool v) { S.DebugOverlay = v; });
            ActionRow(c, "settings.openLogs",
                Localization.Get("about.logs") + " · " +
                Localization.Get("about.open_folder"), delegate
                {
                    try
                    {
                        Directory.CreateDirectory(GameLog.LogDirectory);
                        Application.OpenURL("file:///" +
                            GameLog.LogDirectory.Replace('\\', '/'));
                    }
                    catch (Exception e) { _status.text = e.Message; }
                });
        }

        private void Controls(RowCursor5 c)
        {
            SliderRow(c, "settings.sensitivity", 0.05f, 1.5f,
                delegate { return L.Sensitivity; },
                delegate(float v) { L.SetSensitivity(v); },
                delegate(float v) { return v.ToString("0.000"); });
            SliderRow(c, "settings.dpi", 400f, 3200f,
                delegate { return L.Dpi; },
                delegate(float v) { L.SetDpi(Mathf.RoundToInt(v / 50f) * 50); },
                delegate(float v) { return Mathf.RoundToInt(v).ToString(); });
            float y = c.Next(46f);
            _cmText = Ui5.RawText("Cm360", c.Root, "", 20,
                TextAnchor.MiddleLeft, new Vector2(0f, y),
                new Vector2(1400f, 40f));
            _cmText.color = Ui5.Accent;
            RefreshCm();
            SliderRow(c, "settings.ads_sensitivity", 0.1f, 3f,
                delegate { return L.AdsSensitivityMultiplier; },
                delegate(float v) { L.SetAdsSensitivityMultiplier(v); },
                delegate(float v) { return v.ToString("0.00"); });
            SliderRow(c, "settings.scope_sensitivity", 0.1f, 3f,
                delegate { return L.ScopeSensitivityMultiplier; },
                delegate(float v) { L.SetScopeSensitivityMultiplier(v); },
                delegate(float v) { return v.ToString("0.00"); });
            Cycle(c, "settings.aim_mode",
                new[] { Localization.Get("settings.aim_click"),
                        Localization.Get("settings.aim_hold") },
                delegate { return (int)L.AimInputMode; },
                delegate(int i) { L.SetAimInputMode((AimInputMode)i); });
            // Always raw counts (InputSampler reads Mouse.delta, no
            // smoothing/acceleration anywhere): shown on and disabled,
            // because an "off" would have to invent acceleration.
            float ry = c.Next();
            c.Label("settings.raw_input", ry, 760f);
            Button raw = Ui5.Button(c.Root, "settings.rawInput",
                Localization.Get("common.on"), new Vector2(430f, ry),
                new Vector2(220f, 48f), null);
            raw.interactable = false;
            c.Note("settings.hold_only_note"); // crouch/walk toggle: no input channel yet
            c.Heading("settings.key_bindings");
            for (int i = 0; i < KeyBindings.ActionCount; i++)
            {
                int action = i;
                float rowY = c.Next(52f);
                Ui5.RawText("Action", c.Root,
                    DisplayNames.ActionName((BindableAction)action), 20,
                    TextAnchor.MiddleLeft, new Vector2(-360f, rowY),
                    new Vector2(720f, 40f));
                Ui5.Button(c.Root, "key." + (BindableAction)action,
                    KeyBindings.Display(KeyBindings.For((BindableAction)action)),
                    new Vector2(430f, rowY), new Vector2(300f, 46f), delegate
                    {
                        _capturing = action; _capturingMouse = -1;
                        Ask(Localization.Get("settings.press_new_key"), null, false);
                    });
            }
            // Fixed keys, listed so the full control set is visible.
            string[] fixedRows =
            {
                "action.use|F", "action.scoreboard|Tab", "action.map|M",
                "action.spectate_switch|←/→",
                "action.pause|Esc", "action.buy|" +
                    KeyBindings.Display(KeyBindings.For(BindableAction.CyclePrimary))
            };
            for (int i = 0; i < fixedRows.Length; i++)
            {
                string[] parts = fixedRows[i].Split('|');
                float rowY = c.Next(52f);
                Ui5.RawText("Fixed", c.Root, Localization.Get(parts[0]), 20,
                    TextAnchor.MiddleLeft, new Vector2(-360f, rowY),
                    new Vector2(720f, 40f));
                Button b = Ui5.Button(c.Root, "key.fixed." + i, parts[1],
                    new Vector2(430f, rowY), new Vector2(300f, 46f), null);
                b.interactable = false;
            }
            c.Heading("settings.mouse_bindings");
            string[] mouseKeys = { "action.fire", "action.aim" };
            for (int i = 0; i < MouseBindings.ActionCount; i++)
            {
                int action = i;
                float rowY = c.Next(52f);
                Ui5.RawText("Mouse", c.Root, Localization.Get(mouseKeys[i]),
                    20, TextAnchor.MiddleLeft, new Vector2(-360f, rowY),
                    new Vector2(720f, 40f));
                Ui5.Button(c.Root, "mouse." + action,
                    MouseBindings.Display(MouseBindings.For((MouseAction)action)),
                    new Vector2(430f, rowY), new Vector2(300f, 46f), delegate
                    {
                        _capturingMouse = action; _capturing = -1;
                        _mouseArmed = false;
                        Ask(Localization.Get("settings.press_new_key"), null, false);
                    });
            }
            ActionRow(c, "settings.resetKeys",
                Localization.Get("settings.reset_keys"), delegate
                {
                    KeyBindings.ResetAll(); MouseBindings.ResetAll();
                    Show(Page);
                });
        }

        private void Crosshair(RowCursor5 c)
        {
            c.Note("settings.crosshair_note");
            ActionRow(c, "settings.crosshairEditor",
                Localization.Get("settings.crosshair_editor"), delegate
                {
                    // The existing editor (preview, hex, every line) is
                    // reused whole, not rewritten; it returns here.
                    if (_flow.Refs.OpenLegacySettingsPage != null)
                        _flow.Refs.OpenLegacySettingsPage(1);
                });
            float y = c.Next(70f);
            InputField code = Ui5.Input(c.Root, "crosshair.code",
                new Vector2(-120f, y), new Vector2(980f, 54f),
                L != null ? CrosshairCode.Export(L.Crosshair) : "");
            ActionRow(c, "settings.crosshairCopy",
                Localization.Get("settings.crosshair_copy_code"), delegate
                {
                    code.text = CrosshairCode.Export(L.Crosshair);
                    GUIUtility.systemCopyBuffer = code.text;
                    _status.text = Localization.Get("settings.saved");
                });
            ActionRow(c, "settings.crosshairImport",
                Localization.Get("settings.crosshair_import_code"), delegate
                {
                    CrosshairSettings parsed;
                    if (CrosshairCode.TryImport(code.text, out parsed))
                    {
                        L.Crosshair.CopyFrom(parsed);
                        L.SaveCrosshair(); Changed();
                    }
                    else _status.text = Localization.Format("error.generic",
                        Localization.Get("settings.crosshair_bad_code"));
                });
        }

        private List<Vector2Int> ResolutionOptions()
        {
            List<Vector2Int> list = new List<Vector2Int>();
            Resolution[] all = Screen.resolutions;
            for (int i = 0; i < all.Length; i++)
            {
                Vector2Int v = new Vector2Int(all[i].width, all[i].height);
                if (!list.Contains(v)) list.Add(v);
            }
            Vector2Int current = new Vector2Int(L.ResolutionWidth, L.ResolutionHeight);
            if (!list.Contains(current)) list.Add(current);
            list.Sort(delegate(Vector2Int a, Vector2Int b)
            { return a.x != b.x ? a.x - b.x : a.y - b.y; });
            return list;
        }

        private int _resIndex = -1;
        private bool _resFullScreen = true;

        private void Video(RowCursor5 c)
        {
            List<Vector2Int> options = ResolutionOptions();
            if (_resIndex < 0 || _resIndex >= options.Count)
            {
                _resIndex = Mathf.Max(0, options.IndexOf(
                    new Vector2Int(L.ResolutionWidth, L.ResolutionHeight)));
                _resFullScreen = L.FullScreen;
            }
            string[] labels = new string[options.Count];
            for (int i = 0; i < options.Count; i++)
                labels[i] = options[i].x + " × " + options[i].y;
            Cycle(c, "settings.resolution", labels,
                delegate { return _resIndex; },
                delegate(int i) { _resIndex = i; });
            Cycle(c, "settings.display_mode",
                new[] { Localization.Get("settings.borderless"),
                        Localization.Get("settings.windowed") },
                delegate { return _resFullScreen ? 0 : 1; },
                delegate(int i) { _resFullScreen = i == 0; });
            c.Note("settings.display_mode_note");
            ActionRow(c, "settings.resolutionApply",
                Localization.Get("common.apply"), delegate
                {
                    BeginResolution(new ResolutionChoice5(
                        options[_resIndex].x, options[_resIndex].y,
                        _resFullScreen));
                });
            int[] caps = { 0, 60, 120, 144, 165, 240, 360 };
            string[] capLabels = new string[caps.Length];
            capLabels[0] = Localization.Get("settings.fps_cap_unlimited");
            for (int i = 1; i < caps.Length; i++) capLabels[i] = caps[i].ToString();
            Cycle(c, "settings.fps_cap", capLabels,
                delegate { return Mathf.Max(0, Array.IndexOf(caps, L.FpsCap)); },
                delegate(int i) { L.SetFpsCap(caps[i]); });
            Toggle(c, "settings.vsync", delegate { return L.VSync; },
                delegate(bool v) { L.SetVSync(v); });
            SliderRow(c, "settings.fov", 70f, 130f,
                delegate { return L.HorizontalFov; },
                delegate(float v) { L.SetHorizontalFov(Mathf.Round(v)); },
                delegate(float v) { return Mathf.RoundToInt(v) + "°"; });
            c.Note("settings.fov_note");
            Cycle(c, "settings.quality",
                new[] { Localization.Get("settings.quality_low"),
                        Localization.Get("settings.quality_medium"),
                        Localization.Get("settings.quality_high") },
                delegate { return L.GraphicsQuality; },
                delegate(int i)
                {
                    QualityPresets.Apply(
                        QualityPresets.For(QualityPresets.FromLegacyTier(i)),
                        L, _flow.Refs.Camera, S.DisableBlurAndPost);
                });
            Toggle(c, "settings.enemy_highlight",
                delegate { return L.EnemyHighlight; },
                delegate(bool v) { L.SetEnemyHighlight(v); _flow.TintOutline(); });
            Toggle(c, "settings.kill_effects",
                delegate { return L.KillEffectsEnabled; },
                delegate(bool v) { L.SetKillEffects(v); });
            Toggle(c, "settings.kill_badge",
                delegate { return L.KillBadgeEnabled; },
                delegate(bool v) { L.SetKillBadge(v); });
            Toggle(c, "settings.viewmodel_emission",
                delegate { return L.ViewmodelEmissionEnabled; },
                delegate(bool v) { L.SetViewmodelEmission(v); });
            Toggle(c, "settings.viewmodel_effects",
                delegate { return L.ViewmodelThemeEffectsEnabled; },
                delegate(bool v) { L.SetViewmodelThemeEffects(v); });
        }

        private void BeginResolution(ResolutionChoice5 candidate)
        {
            ResolutionChoice5 previous = new ResolutionChoice5(
                L.ResolutionWidth, L.ResolutionHeight, L.FullScreen);
            if (!_resolution.Begin(previous, candidate, Time.unscaledTime))
            {
                _status.text = Localization.Get("settings.saved");
                return;
            }
            try
            {
                string error;
                SaveStore.WriteAtomic(AppFlow5.ResolutionPendingPath,
                    JsonUtility.ToJson(new ResolutionPendingFile5
                    { Previous = previous, Candidate = candidate }, true),
                    out error);
            }
            catch (Exception e) { GameLog.Exception("video", e); }
            ApplyScreen(candidate); // screen only, NOT persisted
            Ask("", delegate
            {
                ResolutionChoice5 ok = _resolution.Confirm();
                if (ok != null)
                {
                    L.SetResolution(ok.Width, ok.Height, ok.FullScreen);
                    L.Save();
                }
                DeletePending();
            });
        }

        private static void ApplyScreen(ResolutionChoice5 c)
        {
            if (Application.isEditor || c == null) return;
            Screen.SetResolution(c.Width, c.Height, c.FullScreen
                ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        private void RevertResolution()
        {
            // Esc/cancel left the state Pending (review 2026-12-17):
            // Tick kept counting a hidden overlay and reverted again
            // at the deadline, rebuilding the page under the player.
            _resolution.Cancel();
            ApplyScreen(_resolution.Previous);
            DeletePending();
            _status.text = Localization.Get("settings.resolution_reverted");
            _resIndex = -1;
        }

        private static void DeletePending()
        {
            try
            {
                if (File.Exists(AppFlow5.ResolutionPendingPath))
                    File.Delete(AppFlow5.ResolutionPendingPath);
            }
            catch (Exception) { }
        }

        private void Audio(RowCursor5 c)
        {
            Percent(c, "settings.master_volume", delegate { return S.MasterVolume; },
                delegate(float v) { S.MasterVolume = v; if (L != null) L.SetMasterVolume(v); });
            Percent(c, "settings.sfx_volume", delegate { return S.SfxVolume; },
                delegate(float v) { S.SfxVolume = v; });
            Percent(c, "settings.ambience_volume", delegate { return S.AmbienceVolume; },
                delegate(float v) { S.AmbienceVolume = v; });
            Percent(c, "settings.music_volume", delegate { return S.MusicVolume; },
                delegate(float v) { S.MusicVolume = v; });
            Percent(c, "settings.ui_volume", delegate { return S.UiVolume; },
                delegate(float v) { S.UiVolume = v; });
            Percent(c, "settings.kill_sound_volume",
                delegate { return L.KillSoundVolume; },
                delegate(float v) { L.SetKillSoundVolume(v); });
            Percent(c, "settings.footstep_boost", delegate { return S.FootstepBoost; },
                delegate(float v) { S.FootstepBoost = v; });
            Toggle(c, "settings.occlusion", delegate { return S.AudioOcclusion; },
                delegate(bool v) { S.AudioOcclusion = v; });
            Cycle(c, "settings.spatial_mode",
                new[] { Localization.Get("settings.spatial_stereo"),
                        Localization.Get("settings.spatial_headphones"),
                        Localization.Get("settings.spatial_speakers") },
                delegate { return (int)S.SpatialMode; },
                delegate(int i) { S.SpatialMode = (SpatialAudioMode)i; });
            Toggle(c, "settings.mute_in_background",
                delegate { return S.MuteInBackground; },
                delegate(bool v) { S.MuteInBackground = v; });
            float y = c.Next();
            c.Label("settings.output_device", y, 760f);
            Button device = Ui5.Button(c.Root, "settings.outputDevice",
                Localization.Get("settings.output_device_system"),
                new Vector2(430f, y), new Vector2(360f, 48f), null);
            device.interactable = false;
            c.Note("settings.output_device_note");
        }

        private void Accessibility(RowCursor5 c)
        {
            Toggle(c, "settings.enemy_highlight",
                delegate { return L.EnemyHighlight; },
                delegate(bool v) { L.SetEnemyHighlight(v); _flow.TintOutline(); });
            Cycle(c, "settings.outline_color",
                new[] { Localization.Get("color.red"),
                        Localization.Get("color.yellow"),
                        Localization.Get("color.purple"),
                        Localization.Get("color.cyan") },
                delegate { return (int)S.OutlineColor; },
                delegate(int i)
                {
                    S.OutlineColor = (OutlineColorId)i; _flow.TintOutline();
                });
            Toggle(c, "settings.reduce_shake", delegate { return S.ReduceScreenShake; },
                delegate(bool v) { S.ReduceScreenShake = v; });
            Toggle(c, "settings.reduce_flash", delegate { return S.ReduceFlashes; },
                delegate(bool v) { S.ReduceFlashes = v; });
            Toggle(c, "settings.disable_blur_post",
                delegate { return S.DisableBlurAndPost; },
                delegate(bool v)
                {
                    S.DisableBlurAndPost = v;
                    QualityPresets.Apply(QualityPresets.For(
                        QualityPresets.FromLegacyTier(L.GraphicsQuality)),
                        L, _flow.Refs.Camera, v);
                });
            float[] fonts = { 0.9f, 1f, 1.15f, 1.3f };
            Cycle(c, "settings.font_size",
                new[] { Localization.Get("settings.font_small"),
                        Localization.Get("settings.font_normal"),
                        Localization.Get("settings.font_large"),
                        Localization.Get("settings.font_extra_large") },
                delegate
                {
                    int best = 1;
                    for (int i = 0; i < fonts.Length; i++)
                        if (Mathf.Abs(fonts[i] - S.FontSizeScale) <
                            Mathf.Abs(fonts[best] - S.FontSizeScale)) best = i;
                    return best;
                },
                delegate(int i)
                {
                    S.FontSizeScale = fonts[i];
                    Stage5App.MarkDirty(); _flow.Rebuild();
                });
            Toggle(c, "settings.visual_audio_cues",
                delegate { return S.VisualAudioCues; },
                delegate(bool v) { S.VisualAudioCues = v; });
            c.Note("settings.visual_audio_cues_note");
            Toggle(c, "settings.high_contrast_hud",
                delegate { return S.HighContrastHud; },
                delegate(bool v) { S.HighContrastHud = v; });
            c.Note("settings.colorblind_note");
        }

        /// <summary>Persist inventory options and push them into the
        /// live match at once (auto-pickup, plant/defuse input).</summary>
        private void SaveInventory(InventoryConfig cfg)
        {
            InventorySettings.Save(cfg);
            if (_flow.Refs.Match != null)
                _flow.Refs.Match.RefreshInventoryConfig();
        }

        private void Gameplay(RowCursor5 c)
        {
            Toggle(c, "settings.auto_open_buy", delegate { return S.AutoOpenBuyMenu; },
                delegate(bool v) { S.AutoOpenBuyMenu = v; });
            float y = c.Next();
            c.Label("action.buy", y, 760f);
            Ui5.RawText("BuyKey", c.Root,
                KeyBindings.Display(KeyBindings.For(BindableAction.CyclePrimary)) +
                "  ·  1-9", 20, TextAnchor.MiddleCenter,
                new Vector2(430f, y), new Vector2(360f, 44f));
            SliderRow(c, "settings.killfeed_count", 0f, 10f,
                delegate { return S.KillFeedEntries; },
                delegate(float v) { S.KillFeedEntries = Mathf.RoundToInt(v); },
                delegate(float v) { return Mathf.RoundToInt(v).ToString(); });
            Cycle(c, "settings.minimap_mode",
                new[] { Localization.Get("settings.minimap_north"),
                        Localization.Get("settings.minimap_rotate") },
                delegate { return (int)S.MinimapOrientation; },
                delegate(int i) { S.MinimapOrientation = (MinimapOrientation)i; });
            SliderRow(c, "settings.minimap_zoom", 0.5f, 2.5f,
                delegate { return S.MinimapZoom; },
                delegate(float v) { S.MinimapZoom = v; },
                delegate(float v) { return v.ToString("0.00"); });
            // No spectate-view setting: first person only.
            Toggle(c, "settings.confirm_leave",
                delegate { return S.ConfirmBeforeLeaving; },
                delegate(bool v) { S.ConfirmBeforeLeaving = v; });
            // Inventory options (PlayerPrefs via InventorySettings).
            // Saving refreshes the live match immediately (b19:
            // previously only promised in this comment).
            Cycle(c, "settings.plant_input",
                new[] { Localization.Get("settings.plant_hold_fire"),
                        Localization.Get("settings.plant_hold_slot") },
                delegate { return (int)InventorySettings.Load().PlantInput; },
                delegate(int i) { InventoryConfig cfg =
                    InventorySettings.Load();
                    cfg.PlantInput = (PlantInputMode)i;
                    SaveInventory(cfg); });
            Cycle(c, "settings.defuse_input",
                new[] { Localization.Get("settings.defuse_hold_f"),
                        Localization.Get("settings.defuse_hold_slot") },
                delegate { return (int)InventorySettings.Load().DefuseInput; },
                delegate(int i) { InventoryConfig cfg =
                    InventorySettings.Load();
                    cfg.DefuseInput = (DefuseInputMode)i;
                    SaveInventory(cfg); });
            Toggle(c, "settings.toggle_spike",
                delegate { return InventorySettings.Load()
                    .ToggleSpikeReturnsToPrevious; },
                delegate(bool v) { InventoryConfig cfg =
                    InventorySettings.Load();
                    cfg.ToggleSpikeReturnsToPrevious = v;
                    SaveInventory(cfg); });
            Toggle(c, "settings.drop_starting_pistol",
                delegate { return InventorySettings.Load()
                    .CanDropStartingPistol; },
                delegate(bool v) { InventoryConfig cfg =
                    InventorySettings.Load();
                    cfg.CanDropStartingPistol = v;
                    SaveInventory(cfg); });
            Toggle(c, "settings.auto_pickup",
                delegate { return InventorySettings.Load().AutoPickup; },
                delegate(bool v) { InventoryConfig cfg =
                    InventorySettings.Load();
                    cfg.AutoPickup = v;
                    SaveInventory(cfg); });
            c.Note("settings.auto_pickup_note");
            ActionRow(c, "settings.damageTest",
                Localization.Get("settings.damage_test"), delegate
                {
                    if (_flow.Refs.OpenLegacySettingsPage != null)
                        _flow.Refs.OpenLegacySettingsPage(3);
                });
        }

        // ---- per-frame: capture + resolution countdown ---------------------
        public void Tick()
        {
            if (_resolution.State == ResolutionConfirmState.Pending)
            {
                _overlayText.text = Localization.Format(
                    "settings.resolution_confirm",
                    Mathf.CeilToInt(_resolution.SecondsLeft(Time.unscaledTime)));
                if (_resolution.Tick(Time.unscaledTime))
                {
                    RevertResolution(); HideOverlay(); Show(Page);
                }
                return;
            }
            if (_capturing >= 0)
            {
                Key key;
                if (!KeyBindings.TryCapture(Keyboard.current, out key)) return;
                if (key == Key.Escape) { _capturing = -1; HideOverlay(); return; }
                int action = _capturing; _capturing = -1;
                int other;
                KeyBindVerdict verdict = KeyConflictLogic.Evaluate(
                    KeyConflictLogic.Current(), action, key, out other);
                if (verdict == KeyBindVerdict.Reserved ||
                    verdict == KeyBindVerdict.FixedGameKey)
                {
                    HideOverlay();
                    _status.text = Localization.Get("settings.key_reserved");
                    return;
                }
                if (verdict == KeyBindVerdict.Conflict)
                {
                    Ask(Localization.Format("settings.key_swapped",
                        DisplayNames.ActionName((BindableAction)other)), delegate
                    {
                        KeyBindings.Bind((BindableAction)action, key);
                        Show(Page);
                    });
                    return;
                }
                HideOverlay();
                KeyBindings.Bind((BindableAction)action, key);
                Show(Page);
                return;
            }
            if (_capturingMouse >= 0)
            {
                Mouse mouse = Mouse.current;
                if (mouse == null) return;
                if (!_mouseArmed)
                {
                    if (!MouseBindings.AnyButtonPressed(mouse)) _mouseArmed = true;
                    return;
                }
                BindableMouseButton button;
                if (!MouseBindings.TryCapture(mouse, out button)) return;
                int action = _capturingMouse; _capturingMouse = -1;
                HideOverlay();
                MouseBindings.Bind((MouseAction)action, button); // swaps
                Show(Page);
            }
        }
    }
}
