using System;
using System.Collections.Generic;
using System.IO;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>Main menu over the live 3D map corner (camera orbit in
    /// AppFlow5): start match (full setup), training, weapon range,
    /// statistics, settings, about, quit. Buttons carry stable ids,
    /// labels come from the localization table, and every door that
    /// starts a session goes through the loading page's real steps.
    /// The weapon range is honestly the existing calibration wall
    /// (F5/F6/F7 = 5/10/20 m, spray recording) plus free practice
    /// targets and the viewer, gathered under one door - not a new
    /// empty arena pretending to be one.</summary>
    public sealed class MainMenu5
    {
        public readonly GameObject Root;
        private readonly AppFlow5 _flow;
        private readonly GameObject _panelHost;
        private GameObject _panel;
        private string _panelId = "";
        private Text _notice;
        private MatchSettings _setup;
        private readonly UpdateService5 _update;
        private Button _updateButton;
        private Text _updateStatus;

        public MainMenu5(AppFlow5 flow, Transform parent)
        {
            _flow = flow;
            Root = Ui5.Screen(parent, "MainMenu5", 0.28f);
            Transform r = Root.transform;
            // Left rail, map visible on the right.
            Image rail = Ui5.Image("Rail", r, Ui5.Ink,
                new Vector2(-690f, 0f), new Vector2(540f, 1080f));
            Transform railT = rail.transform;
            Ui5.KeyText(railT, "app.title", 52, TextAnchor.MiddleLeft,
                new Vector2(10f, 440f), new Vector2(470f, 72f));
            Text sub = Ui5.KeyText(railT, "app.subtitle", 19,
                TextAnchor.MiddleLeft, new Vector2(10f, 382f),
                new Vector2(470f, 36f));
            sub.color = Ui5.Muted;
            string[] ids = { "menu.match", "menu.training", "menu.weaponRange",
                "menu.stats", "menu.settings", "menu.about", "menu.quit" };
            string[] keys = { "menu.start_match", "menu.training",
                "menu.weapon_range", "menu.statistics", "menu.settings",
                "menu.about", "menu.quit" };
            for (int i = 0; i < ids.Length; i++)
            {
                int index = i;
                Ui5.KeyButton(railT, ids[i], keys[i],
                    new Vector2(0f, 286f - i * 84f), new Vector2(440f, 68f),
                    delegate { OnRail(index); }, 26);
            }
            // Update check (b23): resident button + status line in
            // the rail's free space under Quit, above the version
            // text. Auto-checks once when the menu first shows
            // (status line only, never a popup, never auto-download);
            // the button becomes "update to X" when a newer GitHub
            // Release exists. See UpdateService5 / UpdateLogic5.
            _update = new UpdateService5(flow, delegate
            {
                Stage5App.FlushIfDue(_flow.Refs.Legacy, true);
            });
            _updateButton = Ui5.KeyButton(railT, "menu.update",
                "update.check", new Vector2(0f, -330f),
                new Vector2(440f, 56f), OnUpdateButton, 23);
            _updateStatus = Ui5.RawText("UpdateStatus", railT, "", 17,
                TextAnchor.UpperLeft, new Vector2(10f, -398f),
                new Vector2(470f, 52f));
            _updateStatus.color = Ui5.Muted;
            _update.Changed += RenderUpdate;
            Localization.LanguageChanged += RenderUpdate;
            RenderUpdate();
            Text version = Ui5.RawText("Version", railT,
                Localization.Format("app.version", Application.version) +
                "  ·  " + DisplayNames.MapName("Dockyard"), 17,
                TextAnchor.MiddleLeft, new Vector2(10f, -486f),
                new Vector2(470f, 30f));
            version.color = Ui5.Muted;
            _notice = Ui5.RawText("Notice", r, "", 20,
                TextAnchor.MiddleCenter, new Vector2(270f, -486f),
                new Vector2(1200f, 60f));
            _notice.color = Ui5.Warn;
            _panelHost = Ui5.Rect("PanelHost", r).gameObject;
            Root.SetActive(false);
        }

        public void Refresh()
        {
            _notice.text = Stage5App.Notice ?? "";
            RenderUpdate();
            _update.AutoCheckOnce();
        }

        private void OnUpdateButton()
        {
            switch (_update.State)
            {
                case UpdateState5.Available:
                    _update.StartUpdate();
                    break;
                case UpdateState5.Downloading:
                    _update.CancelDownload();
                    break;
                case UpdateState5.Checking:
                case UpdateState5.Verifying:
                case UpdateState5.Launching:
                    break;
                case UpdateState5.Failed:
                    if (_update.DownloadFailed) _update.StartUpdate();
                    else _update.Check();
                    break;
                default:
                    _update.Check();
                    break;
            }
        }

        private void RenderUpdate()
        {
            if (_updateButton == null || _updateStatus == null) return;
            Text label = Ui5.LabelOf(_updateButton);
            Image face = _updateButton.GetComponent<Image>();
            string latest = _update.HasLatestVersion
                ? _update.LatestVersion.ToString()
                : Application.version;
            _updateButton.interactable = true;
            face.color = Ui5.ButtonC;
            _updateStatus.color = Ui5.Muted;
            switch (_update.State)
            {
                case UpdateState5.Checking:
                    label.text = Localization.Get("update.checking_btn");
                    _updateStatus.text =
                        Localization.Get("update.checking");
                    _updateButton.interactable = false;
                    break;
                case UpdateState5.UpToDate:
                    label.text = Localization.Get("update.check");
                    _updateStatus.text = Localization.Format(
                        "update.uptodate", latest);
                    break;
                case UpdateState5.Available:
                    label.text = Localization.Format(
                        "update.update_to", latest);
                    _updateStatus.text = Localization.Format(
                        "update.available", latest,
                        Math.Max(1, _update.InstallerBytes /
                            (1024 * 1024)));
                    face.color = Ui5.Accent;
                    _updateStatus.color = Ui5.Warn;
                    break;
                case UpdateState5.Downloading:
                    label.text =
                        Localization.Get("update.cancel_download");
                    _updateStatus.text = Localization.Format(
                        "update.downloading", _update.DownloadPercent);
                    break;
                case UpdateState5.Verifying:
                    label.text = Localization.Get("update.please_wait");
                    _updateStatus.text =
                        Localization.Get("update.verifying");
                    _updateButton.interactable = false;
                    break;
                case UpdateState5.Launching:
                    label.text = Localization.Get("update.please_wait");
                    _updateStatus.text =
                        Localization.Get("update.launching");
                    _updateButton.interactable = false;
                    break;
                case UpdateState5.Failed:
                    // An automatic check that failed (offline, rate
                    // limit) stays quiet: normal button, muted note.
                    // Only a manual check failure shouts retry.
                    label.text = Localization.Get(
                        _update.LastCheckWasManual
                            ? "update.retry" : "update.check");
                    _updateStatus.text = Localization.Get(
                        string.IsNullOrEmpty(_update.FailKeyOverride)
                            ? UpdateLogic5.StatusKey(
                                _update.FailedOutcome)
                            : _update.FailKeyOverride);
                    _updateStatus.color = _update.LastCheckWasManual
                        ? Ui5.Warn : Ui5.Muted;
                    break;
                default:
                    label.text = Localization.Get("update.check");
                    _updateStatus.text = "";
                    break;
            }
        }

        public bool HandleEscape()
        {
            if (_panelId.Length == 0) return false;
            ClosePanel();
            return true;
        }

        private void OnRail(int index)
        {
            switch (index)
            {
                case 0: OpenSetup(); break;
                case 1: OpenTraining(); break;
                case 2: OpenWeaponRange(); break;
                case 3: OpenStats(); break;
                case 4: _flow.OpenSettings(); break;
                case 5: OpenAbout(); break;
                default:
                    Stage5App.FlushIfDue(_flow.Refs.Legacy, true);
                    Application.Quit();
                    break;
            }
        }

        private Transform NewPanel(string id, string titleKey)
        {
            ClosePanel();
            _panelId = id;
            Image panel = Ui5.Image(id, _panelHost.transform, Ui5.Panel,
                new Vector2(270f, 0f), new Vector2(1240f, 960f));
            _panel = panel.gameObject;
            Ui5.KeyText(panel.transform, titleKey, 36, TextAnchor.MiddleLeft,
                new Vector2(-380f, 428f), new Vector2(700f, 54f));
            Ui5.KeyButton(panel.transform, id + ".back", "common.back",
                new Vector2(470f, 428f), new Vector2(200f, 54f),
                delegate { ClosePanel(); }, 21);
            return panel.transform;
        }

        private void ClosePanel()
        {
            _panelId = "";
            if (_panel != null) UnityEngine.Object.Destroy(_panel);
            _panel = null;
        }

        private RowCursor5 Scroll(Transform panel)
        {
            return Scroll(panel, new Vector2(0f, -50f),
                new Vector2(1160f, 800f));
        }

        private RowCursor5 Scroll(Transform panel, Vector2 pos, Vector2 size)
        {
            return new RowCursor5(Ui5.Scroll(panel, "Rows", pos, size),
                1100f);
        }

        // ---- small row kit (setup panel) -----------------------------------
        private void Cycle(RowCursor5 c, string key, string[] labels,
            Func<int> get, Action<int> set)
        {
            float y = c.Next(54f);
            c.Label(key, y, 520f);
            Button b = null;
            b = Ui5.Button(c.Root, key + ".cycle",
                labels[Mathf.Clamp(get(), 0, labels.Length - 1)],
                new Vector2(300f, y), new Vector2(380f, 48f), delegate
                {
                    int next = (get() + 1) % labels.Length;
                    set(next);
                    Ui5.LabelOf(b).text = labels[next];
                });
        }

        private void Toggle(RowCursor5 c, string key, Func<bool> get,
            Action<bool> set)
        {
            float y = c.Next(54f);
            c.Label(key, y, 520f);
            Button b = null;
            b = Ui5.Button(c.Root, key + ".toggle",
                Localization.Get(get() ? "common.on" : "common.off"),
                new Vector2(300f, y), new Vector2(220f, 48f), delegate
                {
                    set(!get());
                    Ui5.LabelOf(b).text =
                        Localization.Get(get() ? "common.on" : "common.off");
                });
        }

        private void Stepper(RowCursor5 c, string key, Func<int> get,
            Action<int> set, int min, int max)
        {
            float y = c.Next(54f);
            c.Label(key, y, 520f);
            Text value = Ui5.RawText("Value", c.Root, get().ToString(), 22,
                TextAnchor.MiddleCenter, new Vector2(300f, y),
                new Vector2(140f, 44f));
            Ui5.Button(c.Root, key + ".minus", "−", new Vector2(170f, y),
                new Vector2(70f, 48f), delegate
                {
                    set(Mathf.Clamp(get() - 1, min, max));
                    value.text = get().ToString();
                });
            Ui5.Button(c.Root, key + ".plus", "+", new Vector2(430f, y),
                new Vector2(70f, 48f), delegate
                {
                    set(Mathf.Clamp(get() + 1, min, max));
                    value.text = get().ToString();
                });
        }

        // ---- match setup ------------------------------------------------------
        private void OpenSetup()
        {
            _setup = MatchSettings.FromJson(string.IsNullOrEmpty(Stage5App.SandboxRoot)
                ? PlayerPrefs.GetString("match.settings", "") : "").AsHumanMatch();
            BuildSetup();
        }

        private void BuildSetup()
        {
            MatchSettings s = _setup;
            Transform panel = NewPanel("setup", "setup.title");
            // Shorter scroll area: the start button is pinned to the
            // panel bottom below, never at the end of the scroll list
            // (human playtest 2026-12-17 could not reach it).
            RowCursor5 c = Scroll(panel, new Vector2(0f, 35f),
                new Vector2(1160f, 710f));
            float mapY = c.Next(54f);
            c.Label("setup.map", mapY, 520f);
            Ui5.RawText("Map", c.Root, DisplayNames.MapName(s.MapId), 21,
                TextAnchor.MiddleCenter, new Vector2(300f, mapY),
                new Vector2(380f, 44f));
            Cycle(c, "setup.side",
                new[] { Localization.Get("side.attack"),
                        Localization.Get("side.defense"),
                        Localization.Get("setup.side_random") },
                delegate { return (int)s.Side; },
                delegate(int i) { s.Side = (SideChoice)i; });
            Stepper(c, "setup.team_size", delegate { return s.TeamSize; },
                delegate(int v) { s.TeamSize = v; }, 1, 5);
            string[] aim = { Localization.Get("setup.difficulty.easy"),
                Localization.Get("setup.difficulty.normal"),
                Localization.Get("setup.difficulty.hard"),
                Localization.Get("setup.difficulty.expert"),
                Localization.Get("common.custom"),
                Localization.Get("setup.side_random"),
                Localization.Get("setup.difficulty.master"),
                Localization.Get("setup.difficulty.apex") };
            string[] tactics = { aim[0], aim[1], aim[2], aim[3],
                aim[6], aim[7] };
            Cycle(c, "setup.ally_difficulty", aim,
                delegate { return s.AllyDifficultyIndex; },
                delegate(int i) { s.AllyDifficultyIndex = i; });
            Cycle(c, "setup.enemy_difficulty", aim,
                delegate { return s.EnemyDifficultyIndex; },
                delegate(int i) { s.EnemyDifficultyIndex = i; });
            Cycle(c, "setup.ally_tactics", tactics,
                delegate { return s.AllyTacticalIndex; },
                delegate(int i) { s.AllyTacticalIndex = i; });
            Cycle(c, "setup.enemy_tactics", tactics,
                delegate { return s.EnemyTacticalIndex; },
                delegate(int i) { s.EnemyTacticalIndex = i; });
            Toggle(c, "setup.tactical_ai", delegate { return s.TacticalAI; },
                delegate(bool v) { s.TacticalAI = v; });
            Toggle(c, "setup.adaptive_ai", delegate { return s.AdaptiveAI; },
                delegate(bool v) { s.AdaptiveAI = v; });
            Cycle(c, "setup.format",
                new[] { Localization.Get("setup.format.standard"),
                        Localization.Get("setup.format.short"),
                        Localization.Get("setup.format.custom") },
                delegate { return (int)s.Format; },
                delegate(int i) { s.Format = (MatchFormat)i; });
            Stepper(c, "setup.rounds_to_win",
                delegate { return s.CustomRoundsToWin; },
                delegate(int v) { s.CustomRoundsToWin = v; }, 1, 30);
            Stepper(c, "setup.rounds_per_half",
                delegate { return s.CustomRoundsPerHalf; },
                delegate(int v) { s.CustomRoundsPerHalf = v; }, 1, 30);
            Toggle(c, "setup.overtime", delegate { return s.OvertimeEnabled; },
                delegate(bool v) { s.OvertimeEnabled = v; });
            Toggle(c, "setup.friendly_fire", delegate { return s.FriendlyFire; },
                delegate(bool v) { s.FriendlyFire = v; });
            c.Heading("setup.practice");
            Toggle(c, "setup.unlimited_credits",
                delegate { return s.UnlimitedCredits; },
                delegate(bool v) { s.UnlimitedCredits = v; });
            Toggle(c, "settings.numeric_countdown",
                delegate { return Stage5App.Settings.NumericCountdown; },
                delegate(bool v)
                {
                    Stage5App.Settings.NumericCountdown = v;
                    Stage5App.MarkDirty();
                });
            Toggle(c, "setup.disable_kill_reward",
                delegate { return s.DisableKillReward; },
                delegate(bool v) { s.DisableKillReward = v; });
            Toggle(c, "settings.death_recap",
                delegate { return Stage5App.Settings.DeathRecapEnabled; },
                delegate(bool v)
                {
                    Stage5App.Settings.DeathRecapEnabled = v;
                    Stage5App.MarkDirty();
                });
            Toggle(c, "setup.skip_round_end",
                delegate { return s.SkipRoundEndDelay; },
                delegate(bool v) { s.SkipRoundEndDelay = v; });
            float seedY = c.Next(62f);
            c.Label("setup.seed", seedY, 520f);
            InputField seed = Ui5.Input(c.Root, "setup.seedInput",
                new Vector2(220f, seedY), new Vector2(300f, 50f),
                s.Seed.ToString());
            Ui5.KeyButton(c.Root, "setup.randomSeed", "setup.random_seed",
                new Vector2(470f, seedY), new Vector2(160f, 50f), delegate
                {
                    s.Seed = Math.Abs((long)Guid.NewGuid().GetHashCode() * 7919L +
                                      DateTime.UtcNow.Ticks % 100000000L);
                    seed.text = s.Seed.ToString();
                }, 20);
            float presetY = c.Next(66f);
            Ui5.KeyButton(c.Root, "setup.savePreset", "setup.preset_save",
                new Vector2(-260f, presetY), new Vector2(360f, 54f), delegate
                {
                    ReadSeed(s, seed);
                    if (string.IsNullOrEmpty(Stage5App.SandboxRoot))
                    {
                        PlayerPrefs.SetString("match.preset",
                            s.AsHumanMatch().ToJson());
                        PlayerPrefs.Save();
                    }
                }, 21);
            Ui5.KeyButton(c.Root, "setup.loadPreset", "setup.preset_load",
                new Vector2(160f, presetY), new Vector2(360f, 54f), delegate
                {
                    string json = string.IsNullOrEmpty(Stage5App.SandboxRoot)
                        ? PlayerPrefs.GetString("match.preset", "") : "";
                    if (!string.IsNullOrEmpty(json))
                    {
                        _setup = MatchSettings.FromJson(json).AsHumanMatch();
                        BuildSetup();
                    }
                }, 21);
            c.Finish();
            Button start = Ui5.KeyButton(panel, "setup.start", "setup.start",
                new Vector2(0f, -405f), new Vector2(520f, 72f), delegate
                {
                    ReadSeed(s, seed);
                    StartMatch(s.AsHumanMatch());
                }, 28);
            start.GetComponent<Image>().color = Ui5.Accent;
        }

        private static void ReadSeed(MatchSettings s, InputField seed)
        {
            long value;
            if (long.TryParse((seed.text ?? "").Trim(), out value))
                s.Seed = value;
        }

        private void StartMatch(MatchSettings settings)
        {
            ClosePanel();
            List<LoadStep5> steps = _flow.CommonSteps(true);
            steps.Add(new LoadStep5("loading.step_match", delegate
            {
                if (_flow.Refs.Match == null ||
                    !_flow.Refs.Match.StartMatchWith(settings))
                    throw new InvalidOperationException(
                        Localization.Get("loading.match_failed"));
            }));
            steps.Add(new LoadStep5("loading.step_verify", delegate
            {
                int humans = 0;
                for (int i = 0; i < _flow.Refs.Match.Actors.Count; i++)
                    if (_flow.Refs.Match.Actors[i].IsHuman) humans++;
                GameLog.Info("flow", "match entry: humans " + humans +
                    ", actors " + _flow.Refs.Match.Actors.Count +
                    ", phase " + _flow.Refs.Modes.Phase);
                if (humans != 1)
                    throw new InvalidOperationException(
                        "human roster " + humans);
            }));
            _flow.Load("mode.match", steps);
        }

        // ---- training / weapon range -------------------------------------------
        private void StartTraining(TrainingModeId mode)
        {
            ClosePanel();
            List<LoadStep5> steps = _flow.CommonSteps(false);
            steps.Add(new LoadStep5("loading.step_range", delegate
            { _flow.Refs.Modes.StartMode(mode); }));
            _flow.Load(DisplayNames.ModeKey(mode) ?? "menu.training", steps);
        }

        private void OpenTraining()
        {
            Transform panel = NewPanel("training", "training.title");
            RowCursor5 c = Scroll(panel);
            Cycle(c, "training.difficulty",
                new[] { Localization.Get("setup.difficulty.easy"),
                        Localization.Get("setup.difficulty.normal"),
                        Localization.Get("setup.difficulty.hard") },
                delegate { return (int)_flow.Refs.Modes.Difficulty; },
                delegate(int i) { _flow.Refs.Modes.SetDifficulty((TrainingDifficulty)i); });
            TrainingModeId[] modes = { TrainingModeId.Range,
                TrainingModeId.Clicking, TrainingModeId.Tracking,
                TrainingModeId.Peek, TrainingModeId.Duel,
                TrainingModeId.FreePractice };
            for (int i = 0; i < modes.Length; i++)
            {
                TrainingModeId mode = modes[i];
                float y = c.Next(76f);
                Ui5.Button(c.Root, "training." + mode,
                    DisplayNames.ModeName(mode), new Vector2(0f, y),
                    new Vector2(760f, 64f), delegate { StartTraining(mode); }, 25);
            }
            float botY = c.Next(76f);
            Ui5.KeyButton(c.Root, "training.botRange", "menu.bot_range",
                new Vector2(0f, botY), new Vector2(760f, 64f), delegate
                {
                    ClosePanel();
                    if (_flow.Refs.BotUi != null) _flow.Refs.BotUi.Open();
                }, 25);
            float moveY = c.Next(76f);
            Ui5.KeyButton(c.Root, "training.movement", "map.movement_range",
                new Vector2(0f, moveY), new Vector2(760f, 64f), delegate
                {
                    ClosePanel();
                    if (_flow.Refs.Movement != null) _flow.Refs.Movement.Enter();
                }, 25);
            float drillY = c.Next(76f);
            Ui5.KeyButton(c.Root, "training.drill", "training.device_drill",
                new Vector2(0f, drillY), new Vector2(760f, 64f), delegate
                {
                    ClosePanel();
                    List<LoadStep5> steps = _flow.CommonSteps(true);
                    steps.Add(new LoadStep5("loading.step_match", delegate
                    { _flow.Refs.Match.StartSpikeDrill(); }));
                    _flow.Load("training.device_drill", steps);
                }, 25);
            float walkY = c.Next(76f);
            Ui5.KeyButton(c.Root, "training.walkMap", "training.walk_map",
                new Vector2(0f, walkY), new Vector2(760f, 64f), delegate
                {
                    ClosePanel();
                    if (_flow.Refs.Dockyard != null) _flow.Refs.Dockyard.Enter();
                }, 25);
            c.Finish();
        }

        private void OpenWeaponRange()
        {
            Transform panel = NewPanel("weaponRange", "menu.weapon_range");
            RowCursor5 c = Scroll(panel);
            c.Note("weapon_range.note");
            string[] weapons = { "Vandal", "Phantom", "Operator", "Ghost",
                "Sheriff", "Knife" };
            for (int i = 0; i < weapons.Length; i++)
            {
                float y = c.Next(58f);
                Ui5.RawText("Weapon", c.Root,
                    DisplayNames.WeaponName(weapons[i]) + "  ·  " +
                    DisplayNames.WeaponDescription(weapons[i]), 20,
                    TextAnchor.MiddleLeft, new Vector2(0f, y),
                    new Vector2(1040f, 50f));
            }
            float a = c.Next(82f);
            Ui5.KeyButton(c.Root, "weaponRange.calibration",
                "weapon_range.calibration", new Vector2(0f, a),
                new Vector2(760f, 68f), delegate
                {
                    ClosePanel();
                    if (_flow.Refs.Calibration != null)
                        _flow.Refs.Calibration.Enter();
                }, 25);
            float b = c.Next(82f);
            Ui5.Button(c.Root, "weaponRange.free",
                DisplayNames.ModeName(TrainingModeId.FreePractice),
                new Vector2(0f, b), new Vector2(760f, 68f),
                delegate { StartTraining(TrainingModeId.FreePractice); }, 25);
            float d = c.Next(82f);
            Ui5.KeyButton(c.Root, "weaponRange.viewer", "menu.view_weapons",
                new Vector2(0f, d), new Vector2(760f, 68f), delegate
                {
                    if (_flow.Refs.Viewer != null) _flow.Refs.Viewer.Open();
                }, 25);
            c.Finish();
        }

        // ---- stats / about --------------------------------------------------------
        private void OpenStats()
        {
            // One statistics page in the game: 5B's, which joins match
            // history, stage-5 recordings and training history under the
            // current (possibly sandboxed) root. The simple summary this
            // menu used to draw itself is deleted, not kept beside it.
            MatchPresentation5 presentation = _flow.Presentation;
            if (presentation == null) return;
            ClosePanel();
            _flow.SetLegacyUp(true); // shell hides until the page closes
            presentation.OpenStatistics(delegate
            {
                presentation.Results.CloseScreen();
                _flow.SetLegacyUp(false);
            });
        }

        private void OpenAbout()
        {
            Transform panel = NewPanel("about", "about.title");
            RowCursor5 c = Scroll(panel);
            float y = c.Next(70f);
            Ui5.KeyText(c.Root, "about.game", 32, TextAnchor.MiddleLeft,
                new Vector2(0f, y), new Vector2(1040f, 56f));
            c.Note("about.description");
            float v = c.Next(54f);
            Ui5.RawText("Version", c.Root,
                Localization.Format("app.version", Application.version) +
                "  ·  " + Localization.Get("about.engine"), 20,
                TextAnchor.MiddleLeft, new Vector2(0f, v),
                new Vector2(1040f, 44f));
            c.Heading("about.licenses");
            TextAsset asset = Resources.Load<TextAsset>("Stage5/AboutLicenses");
            string text = asset != null ? asset.text
                : Localization.Get("about.font");
            float bodyY = c.Next(430f);
            Text body = Ui5.RawText("Licenses", c.Root, text, 19,
                TextAnchor.UpperLeft, new Vector2(0f, bodyY - 180f),
                new Vector2(1040f, 420f));
            body.lineSpacing = 1.25f;
            float logs = c.Next(76f);
            Ui5.KeyButton(c.Root, "about.logs", "about.logs",
                new Vector2(-270f, logs), new Vector2(480f, 62f),
                delegate { OpenFolder(GameLog.LogDirectory); }, 22);
            Ui5.KeyButton(c.Root, "about.saves", "about.save_folder",
                new Vector2(270f, logs), new Vector2(480f, 62f),
                delegate { OpenFolder(Stage5App.SaveRoot); }, 22);
            c.Finish();
        }

        private static void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Application.OpenURL("file:///" + path.Replace('\\', '/'));
            }
            catch (Exception e) { GameLog.Exception("about", e); }
        }
    }
}
