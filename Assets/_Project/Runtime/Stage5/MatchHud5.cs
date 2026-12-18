using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// The 5A match HUD, replacing MatchUi's HUD and scoreboard in a
    /// match (buy, setup, debug and results panels stay where they
    /// are; 5B/5C own those). Root object keeps the name "MatchHud" so
    /// the human-entry probe's existence check still means something.
    ///
    /// Supply, honestly: phase, death, round end, match end and every
    /// device event arrive as events; damage arrives through
    /// MatchMode.DamageApplied. Health, armour, ammo, credits and the
    /// clock have no event anywhere in the game, so those scalars are
    /// read and compared against a cache and a string is formatted
    /// only when a value moved - no per-frame string building, and the
    /// 10 Hz string DTO of the old HUD is not built at all while this
    /// HUD is up. Team panel and objective refresh at 10 Hz, debug at
    /// 4 Hz, fades per frame as alpha only.
    ///
    /// Crosshair and hitmarker stay the training HUD's (HudAndPause,
    /// 5C's file); this HUD adds the directional damage wedge and, when
    /// the match damage-number switch is on, its own numbers. Training
    /// damage numbers are the old pool's; suppressing that pool inside
    /// a match so the two never double is a named 5C integration item,
    /// because this file may not edit HudAndPause.
    ///
    /// Estimates: banner 2.5 s, damage wedge 0.6 s, kill feed about
    /// six lines for 5 s, damage numbers 0.8 s, latency one frame plus
    /// half a tick. Planted, the clock becomes the device icon unless
    /// the numeric-countdown switch is on (default off: icon).
    /// </summary>
    public sealed class MatchHud5 : MonoBehaviour
    {
        private sealed class TeamRow
        {
            public RectTransform Root;
            public Image Back, Fill, Armor, Weapon, Dead;
            public Text Name, Health;
        }

        private sealed class FeedRow
        {
            public RectTransform Root;
            public Image Back, Weapon, Headshot, Wallbang;
            public Text Killer, Victim;
        }

        private sealed class SlotUi
        {
            public RectTransform Root;
            public Image Back, Icon;
            public Text Key;
        }

        private MatchMode _mode;
        private Stage5Settings _settings;
        private CanvasScaler _scaler;
        private RectTransform _root;
        private readonly Minimap5 _minimap = new Minimap5();
        private readonly Scoreboard5 _scoreboard = new Scoreboard5();
        private readonly KillFeed5 _feed = new KillFeed5(6);
        private readonly HudFrameStats5 _frames = new HudFrameStats5();
        private MatchStateMachine _boundMatch;
        private SpikeController _boundSpike;
        private bool _built;

        /// <summary>Until Stage5Settings grows a team-panel position
        /// field (integration list), the integrator can flip the panel
        /// to the right side here; layout presets move it otherwise.</summary>
        public bool TeamPanelRight;
        /// <summary>Probe/screenshot hooks: hold the board or full map
        /// open without a key. Presentation only, same fairness gate.</summary>
        public bool ForceScoreboard;
        public bool ForceBigMap;

        // Top bar
        private RectTransform _top;
        private Text _scoreAlly, _scoreEnemy, _clock, _phase, _site;
        private Image _clockDevice;
        private readonly List<Image> _blocksAlly = new List<Image>();
        private readonly List<Image> _blocksEnemy = new List<Image>();
        // Team / feed
        private RectTransform _teamRoot, _feedRoot;
        private readonly List<TeamRow> _team = new List<TeamRow>();
        private readonly List<FeedRow> _feedRows = new List<FeedRow>();
        private bool _feedDirty = true;
        // Bottom
        private RectTransform _healthRoot, _ammoRoot;
        private Text _health, _armor, _weaponName, _ammo, _credits;
        private Text _dropHint;
        private Image _healthFill, _armorFill, _armorIcon;
        private readonly List<SlotUi> _slots = new List<SlotUi>();
        private Text _objective;
        private RectTransform _channelRoot;
        private Image _channelFill, _channelMark;
        private Text _channelLabel;
        // Banner / debug / feedback
        private Text _banner, _subBanner, _debug;
        private Text _callout; // patch v2 team text callouts
        private float _calloutUntil;
        private float _bannerUntil, _bannerAt;
        private readonly List<Image> _wedges = new List<Image>();
        private readonly float[] _wedgeAt = new float[6];
        private int _wedgeNext;
        private readonly List<Text> _numbers = new List<Text>();
        private readonly float[] _numberAt = new float[16];
        private readonly Vector2[] _numberPos = new Vector2[16];
        private int _numberNext;

        private int _cScoreA = int.MinValue, _cScoreB, _cAlive, _cHealth,
            _cArmor, _cCredits, _cAmmo, _cReserve, _cSlot, _cClockSecond;
        private string _cWeapon = null, _cObjective = null,
            _cSettings = null, _cDropHint = null;
        private int _cPhaseHash = int.MinValue, _cSlotsHash = int.MinValue;
        private bool _cReloading;
        private float _nextSlow, _nextDebug, _nextSettingsCheck;
        private int _screenW, _screenH;
        private readonly List<AliveBlock5> _blockData =
            new List<AliveBlock5>();

        public Minimap5 Minimap { get { return _minimap; } }
        public Stage5Settings Settings { get { return _settings; } }

        public void Bind(MatchMode mode, Stage5Settings settings)
        {
            _mode = mode;
            _settings = settings ?? Stage5App.Settings ?? Stage5Settings.Load(null);
            if (!Localization.IsInitialized)
                Localization.Initialize(_settings.Language);
            if (!_built) Build();
            _mode.DamageApplied -= OnDamage;
            _mode.DamageApplied += OnDamage;
            _mode.Ai.CalloutReceived -= OnCallout;
            _mode.Ai.CalloutReceived += OnCallout;
            Localization.LanguageChanged -= OnLanguage;
            Localization.LanguageChanged += OnLanguage;
            ApplySettings(true);
        }

        /// <summary>The integrator's shared settings instance, when 5C
        /// has one; until then Bind loads the file itself.</summary>
        public void SetSettings(Stage5Settings settings)
        {
            if (settings == null) return;
            _settings = settings;
            ApplySettings(true);
        }

        private void OnDestroy()
        {
            if (_mode != null)
            {
                _mode.DamageApplied -= OnDamage;
                _mode.Ai.CalloutReceived -= OnCallout;
            }
            Localization.LanguageChanged -= OnLanguage;
            UnbindMatch();
        }

        private void OnLanguage()
        {
            _cPhaseHash = _cSlotsHash = int.MinValue; _cWeapon = null;
            _cObjective = null; _cDropHint = null; _feedDirty = true;
            _cClockSecond = int.MinValue;
            _minimap.RefreshTexts();
            _scoreboard.RefreshTexts();
        }

        // ---- building ----------------------------------------------------

        private void Build()
        {
            _built = true;
            // 38: over the training HUD (0), under MatchUi's buy/setup
            // panels (40), the 5C screens (50) and the device flash (60).
            Canvas canvas = Hud5Ui.MakeCanvas(transform, "Match HUD 5 Canvas",
                38, out _scaler);
            _root = Hud5Ui.Stretch("MatchHud", canvas.transform);
            BuildTop();
            BuildTeam();
            BuildFeed();
            BuildBottom();
            _objective = Hud5Ui.Label("Objective", _root,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 148f), new Vector2(900f, 38f), 26,
                TextAnchor.MiddleCenter, Hud5Ui.Ink, true);
            BuildChannel();
            _banner = Hud5Ui.Label("Banner", _root, new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -218f),
                new Vector2(1100f, 76f), 56, TextAnchor.MiddleCenter,
                Hud5Ui.Ink, true);
            _subBanner = Hud5Ui.Label("SubBanner", _root,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -298f), new Vector2(1100f, 40f), 26,
                TextAnchor.MiddleCenter, Hud5Ui.Muted, false);
            _callout = Hud5Ui.Label("Callout", _root, new Vector2(0f, 0f),
                new Vector2(0f, 0f), new Vector2(26f, 196f),
                new Vector2(560f, 40f), 24, TextAnchor.MiddleLeft,
                Hud5Ui.Accent, true);
            _debug = Hud5Ui.Label("DebugOverlay", _root, new Vector2(0f, 0f),
                new Vector2(0f, 0f), new Vector2(22f, 20f),
                new Vector2(420f, 170f), 20, TextAnchor.LowerLeft,
                Hud5Ui.Accent, false);
            for (int i = 0; i < 6; i++)
            {
                Image wedge = Hud5Ui.Icon("Wedge" + i, _root,
                    new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(300f, 300f), Icons5.Wedge, Hud5Ui.Bad);
                wedge.gameObject.SetActive(false);
                _wedges.Add(wedge);
                _wedgeAt[i] = -10f;
            }
            for (int i = 0; i < 16; i++)
            {
                Text number = Hud5Ui.Label("Damage" + i, _root,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(90f, 36f), 28,
                    TextAnchor.MiddleCenter, Hud5Ui.Ink, true);
                number.gameObject.SetActive(false);
                _numbers.Add(number);
                _numberAt[i] = -10f;
            }
            _minimap.Build(_root);
            _scoreboard.Build(_root);
            _root.gameObject.SetActive(false);
        }

        private void BuildTop()
        {
            _top = Hud5Ui.Rect("TopBar", _root, new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -12f), new Vector2(660f, 124f));
            Image back = _top.gameObject.AddComponent<Image>();
            back.color = Hud5Ui.Panel;
            back.raycastTarget = false;
            _scoreAlly = Hud5Ui.Label("ScoreAlly", _top,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-168f, -6f), new Vector2(120f, 66f), 52,
                TextAnchor.MiddleCenter, Hud5Ui.Ally, true);
            _scoreEnemy = Hud5Ui.Label("ScoreEnemy", _top,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(168f, -6f), new Vector2(120f, 66f), 52,
                TextAnchor.MiddleCenter, Hud5Ui.Enemy, true);
            _clock = Hud5Ui.Label("Clock", _top, new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -8f),
                new Vector2(190f, 62f), 46, TextAnchor.MiddleCenter,
                Hud5Ui.Ink, true);
            _clockDevice = Hud5Ui.Icon("ClockDevice", _top,
                new Vector2(0.5f, 1f), new Vector2(0f, -40f),
                new Vector2(52f, 52f), Icons5.Device, Hud5Ui.Device);
            _site = Hud5Ui.Label("Site", _top, new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(52f, -14f),
                new Vector2(90f, 50f), 34, TextAnchor.MiddleLeft,
                Hud5Ui.Device, true);
            _phase = Hud5Ui.Label("Phase", _top, new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 2f),
                new Vector2(640f, 30f), 20, TextAnchor.MiddleCenter,
                Hud5Ui.Muted, false);
            for (int i = 0; i < 8; i++)
            {
                _blocksAlly.Add(Hud5Ui.PanelImage("AliveA" + i, _top,
                    new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f),
                    new Vector2(-238f + i * 30f, -84f),
                    new Vector2(24f, 12f), Hud5Ui.Ally));
                _blocksEnemy.Add(Hud5Ui.PanelImage("AliveB" + i, _top,
                    new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f),
                    new Vector2(238f - i * 30f, -84f),
                    new Vector2(24f, 12f), Hud5Ui.Enemy));
            }
        }

        private void BuildTeam()
        {
            _teamRoot = Hud5Ui.Rect("TeamPanel", _root, new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(22f, -376f), new Vector2(292f, 440f));
            for (int i = 0; i < 8; i++)
            {
                TeamRow row = new TeamRow();
                row.Root = Hud5Ui.Rect("Mate" + i, _teamRoot,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(0f, 1f), new Vector2(0f, -i * 56f),
                    new Vector2(292f, 50f));
                row.Back = row.Root.gameObject.AddComponent<Image>();
                row.Back.color = Hud5Ui.Panel;
                row.Back.raycastTarget = false;
                row.Name = Hud5Ui.Label("Name", row.Root, new Vector2(0f, 1f),
                    new Vector2(0f, 1f), new Vector2(12f, -3f),
                    new Vector2(170f, 28f), 21, TextAnchor.MiddleLeft,
                    Hud5Ui.Ink, true);
                row.Health = Hud5Ui.Label("Hp", row.Root, new Vector2(0f, 1f),
                    new Vector2(0f, 1f), new Vector2(184f, -3f),
                    new Vector2(52f, 28f), 20, TextAnchor.MiddleRight,
                    Hud5Ui.Ink, false);
                Image barBack = Hud5Ui.PanelImage("BarBack", row.Root,
                    new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(12f, 7f), new Vector2(196f, 9f),
                    new Color(1f, 1f, 1f, 0.14f));
                row.Fill = Hud5Ui.PanelImage("Fill", barBack.transform,
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    Vector2.zero, new Vector2(196f, 9f), Hud5Ui.Good);
                row.Armor = Hud5Ui.Icon("Armor", row.Root,
                    new Vector2(1f, 0.5f), new Vector2(-58f, 0f),
                    new Vector2(22f, 26f), Icons5.ArmorHeavy, Hud5Ui.Accent);
                row.Weapon = Hud5Ui.Icon("Weapon", row.Root,
                    new Vector2(1f, 0.5f), new Vector2(-28f, -8f),
                    new Vector2(52f, 18f), Icons5.Weapon(ItemIds.Vandal),
                    Hud5Ui.Ink);
                row.Dead = Hud5Ui.Icon("Dead", row.Root,
                    new Vector2(1f, 0.5f), new Vector2(-28f, 6f),
                    new Vector2(22f, 22f), Icons5.Cross, Hud5Ui.Bad);
                row.Root.gameObject.SetActive(false);
                _team.Add(row);
            }
        }

        private void BuildFeed()
        {
            _feedRoot = Hud5Ui.Rect("KillFeed", _root, new Vector2(1f, 1f),
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-22f, -22f), new Vector2(470f, 460f));
            for (int i = 0; i < 10; i++)
            {
                FeedRow row = new FeedRow();
                row.Root = Hud5Ui.Rect("Feed" + i, _feedRoot,
                    new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(1f, 1f), new Vector2(0f, -i * 44f),
                    new Vector2(470f, 40f));
                row.Back = row.Root.gameObject.AddComponent<Image>();
                row.Back.color = Hud5Ui.Panel;
                row.Back.raycastTarget = false;
                row.Killer = Hud5Ui.Label("Killer", row.Root,
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(12f, 0f), new Vector2(158f, 34f), 21,
                    TextAnchor.MiddleRight, Hud5Ui.Ink, true);
                row.Weapon = Hud5Ui.Icon("Weapon", row.Root,
                    new Vector2(0f, 0.5f), new Vector2(214f, 0f),
                    new Vector2(84f, 30f), Icons5.Weapon(ItemIds.Vandal),
                    Hud5Ui.Ink);
                row.Wallbang = Hud5Ui.Icon("Wallbang", row.Root,
                    new Vector2(0f, 0.5f), new Vector2(268f, 0f),
                    new Vector2(24f, 24f), Icons5.Wallbang,
                    new Color(0.35f, 0.9f, 1f));
                row.Headshot = Hud5Ui.Icon("Head", row.Root,
                    new Vector2(0f, 0.5f), new Vector2(292f, 0f),
                    new Vector2(24f, 24f), Icons5.Headshot, Hud5Ui.Bad);
                row.Victim = Hud5Ui.Label("Victim", row.Root,
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(312f, 0f), new Vector2(148f, 34f), 21,
                    TextAnchor.MiddleLeft, Hud5Ui.Ink, true);
                row.Root.gameObject.SetActive(false);
                _feedRows.Add(row);
            }
        }

        private void BuildBottom()
        {
            _healthRoot = Hud5Ui.Rect("Health", _root,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 24f),
                new Vector2(420f, 112f));
            _health = Hud5Ui.Label("Hp", _healthRoot, new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(-58f, 30f),
                new Vector2(180f, 74f), 62, TextAnchor.MiddleRight,
                Hud5Ui.Ink, true);
            _armorIcon = Hud5Ui.Icon("ArmorIcon", _healthRoot,
                new Vector2(0.5f, 0f), new Vector2(62f, 66f),
                new Vector2(34f, 40f), Icons5.ArmorHeavy, Hud5Ui.Accent);
            _armor = Hud5Ui.Label("Armor", _healthRoot,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(128f, 38f), new Vector2(100f, 56f), 40,
                TextAnchor.MiddleLeft, Hud5Ui.Accent, true);
            Image hpBack = Hud5Ui.PanelImage("HpBack", _healthRoot,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 16f), new Vector2(360f, 12f),
                new Color(1f, 1f, 1f, 0.16f));
            _healthFill = Hud5Ui.PanelImage("HpFill", hpBack.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(360f, 12f), Hud5Ui.Good);
            Image armorBack = Hud5Ui.PanelImage("ArmorBack", _healthRoot,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 2f), new Vector2(360f, 8f),
                new Color(1f, 1f, 1f, 0.12f));
            _armorFill = Hud5Ui.PanelImage("ArmorFill", armorBack.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(360f, 8f), Hud5Ui.Accent);

            _ammoRoot = Hud5Ui.Rect("Ammo", _root, new Vector2(1f, 0f),
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-22f, 20f), new Vector2(470f, 210f));
            _credits = Hud5Ui.Label("Credits", _ammoRoot,
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, 0f), new Vector2(300f, 38f), 28,
                TextAnchor.MiddleRight, Hud5Ui.Device, true);
            _weaponName = Hud5Ui.Label("WeaponName", _ammoRoot,
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -40f), new Vector2(420f, 36f), 26,
                TextAnchor.MiddleRight, Hud5Ui.Muted, true);
            _ammo = Hud5Ui.Label("Rounds", _ammoRoot, new Vector2(1f, 1f),
                new Vector2(1f, 1f), new Vector2(0f, -76f),
                new Vector2(420f, 72f), 58, TextAnchor.MiddleRight,
                Hud5Ui.Ink, true);
            // Left of the slot row, not above it: at y=58 the hint
            // sat on the ammo numerals (stage-6 screenshot).
            _dropHint = Hud5Ui.Label("DropHint", _ammoRoot,
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-470f, 2f), new Vector2(420f, 28f), 20,
                TextAnchor.MiddleRight, Hud5Ui.Muted, true);
            for (int i = 0; i < 4; i++)
            {
                SlotUi slot = new SlotUi();
                slot.Root = Hud5Ui.Rect("Slot" + i, _ammoRoot,
                    new Vector2(1f, 0f), new Vector2(1f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(-(3 - i) * 112f, 0f),
                    new Vector2(104f, 52f));
                slot.Back = slot.Root.gameObject.AddComponent<Image>();
                slot.Back.color = Hud5Ui.Panel;
                slot.Back.raycastTarget = false;
                slot.Icon = Hud5Ui.Icon("Icon", slot.Root,
                    new Vector2(0.5f, 0.5f), new Vector2(6f, 2f),
                    new Vector2(84f, 28f), Icons5.Weapon(ItemIds.Vandal),
                    Hud5Ui.Ink);
                slot.Key = Hud5Ui.Label("Key", slot.Root,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(6f, -2f), new Vector2(50f, 24f), 18,
                    TextAnchor.MiddleLeft, Hud5Ui.Muted, true);
                _slots.Add(slot);
            }
        }

        private void BuildChannel()
        {
            _channelRoot = Hud5Ui.Rect("Channel", _root,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 196f),
                new Vector2(520f, 58f));
            _channelLabel = Hud5Ui.Label("Label", _channelRoot,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(520f, 32f), 24,
                TextAnchor.MiddleCenter, Hud5Ui.Ink, true);
            Image back = Hud5Ui.PanelImage("Back", _channelRoot,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                Vector2.zero, new Vector2(520f, 16f),
                new Color(1f, 1f, 1f, 0.16f));
            _channelFill = Hud5Ui.PanelImage("Fill", back.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(0f, 16f), Hud5Ui.Accent);
            _channelMark = Hud5Ui.PanelImage("Checkpoint", back.transform,
                new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(260f, 0f), new Vector2(4f, 24f), Hud5Ui.Ink);
            _channelRoot.gameObject.SetActive(false);
        }

        // ---- settings / layout -------------------------------------------

        public void ApplySettings(bool force)
        {
            if (_settings == null || !_built) return;
            string stamp = _settings.HudScale + "|" + _settings.HudLayoutPreset +
                "|" + _settings.ShowTopBar + _settings.ShowTeamPanel +
                _settings.ShowKillFeed + _settings.ShowHealthAndArmor +
                _settings.ShowAmmoAndWeapons + _settings.ShowCredits +
                _settings.ShowObjective + _settings.ShowBanners +
                _settings.ShowTimer + _settings.ShowAliveBlocks +
                _settings.KillFeedEntries + _settings.DebugOverlay +
                _settings.HighContrastHud + TeamPanelRight;
            if (!force && stamp == _cSettings) return;
            _cSettings = stamp;
            Hud5Ui.ApplyScaler(_scaler, _settings.HudScale);
            _feed.SetCapacity(_settings.KillFeedEntries);
            _feedDirty = true;

            string preset = _settings.HudLayoutPreset ?? "standard";
            bool minimal = preset == "minimal";
            bool compact = preset == "compact";
            bool competitive = preset == "competitive";
            Hud5Ui.SetActive(_top.gameObject, _settings.ShowTopBar);
            Hud5Ui.SetActive(_teamRoot.gameObject,
                _settings.ShowTeamPanel && !minimal);
            Hud5Ui.SetActive(_feedRoot.gameObject, _settings.ShowKillFeed);
            Hud5Ui.SetActive(_healthRoot.gameObject,
                _settings.ShowHealthAndArmor);
            Hud5Ui.SetActive(_ammoRoot.gameObject,
                _settings.ShowAmmoAndWeapons || _settings.ShowCredits);
            Hud5Ui.SetActive(_credits, _settings.ShowCredits && !minimal);
            Hud5Ui.SetActive(_objective, _settings.ShowObjective);
            Hud5Ui.SetActive(_debug, _settings.DebugOverlay);
            for (int i = 0; i < _blocksAlly.Count; i++)
            {
                _blocksAlly[i].gameObject.SetActive(false);
                _blocksEnemy[i].gameObject.SetActive(false);
            }
            _cAlive = int.MinValue;

            // Presets move and thin panels; the switches above still win.
            float teamY = competitive ? -150f : -376f;
            if (TeamPanelRight)
            {
                _teamRoot.anchorMin = _teamRoot.anchorMax = new Vector2(1f, 1f);
                _teamRoot.pivot = new Vector2(1f, 1f);
                _teamRoot.anchoredPosition = new Vector2(-22f, teamY - 140f);
            }
            else
            {
                _teamRoot.anchorMin = _teamRoot.anchorMax = new Vector2(0f, 1f);
                _teamRoot.pivot = new Vector2(0f, 1f);
                _teamRoot.anchoredPosition = new Vector2(22f, teamY);
            }
            float rowStep = compact ? 44f : 56f;
            for (int i = 0; i < _team.Count; i++)
                _team[i].Root.anchoredPosition = new Vector2(0f, -i * rowStep);
            _feedRoot.anchoredPosition =
                new Vector2(-22f, competitive ? -150f : -22f);
            Color panel = _settings.HighContrastHud
                ? Hud5Ui.PanelStrong : Hud5Ui.Panel;
            _top.GetComponent<Image>().color = panel;
            for (int i = 0; i < _team.Count; i++) _team[i].Back.color = panel;
        }

        // ---- events --------------------------------------------------------

        private void EnsureBound()
        {
            if (_mode.Match == _boundMatch) return;
            UnbindMatch();
            _boundMatch = _mode.Match;
            _feed.Clear();
            _feedDirty = true;
            _minimap.Reset();
            _scoreboard.Hide();
            _cScoreA = _cAlive = _cHealth = _cClockSecond = int.MinValue;
            _cPhaseHash = _cSlotsHash = int.MinValue;
            _cWeapon = _cObjective = null;
            if (_boundMatch == null) return;
            _boundMatch.PhaseChanged += OnPhase;
            _boundMatch.PlayerDied += OnDied;
            _boundMatch.RoundEnded += OnRoundEnded;
            _boundMatch.MatchEnded += OnMatchEnded;
            _boundSpike = _mode.Spike != null ? _mode.Spike.Controller : null;
            if (_boundSpike != null)
            {
                _boundSpike.Planted += OnPlanted;
                _boundSpike.Defused += OnDefused;
                _boundSpike.Detonated += OnDetonated;
                _boundSpike.DroppedAt += OnDropped;
                _boundSpike.PickedUp += OnPickedUp;
            }
            if (_boundMatch.Phase == MatchPhase.BuyPhase)
                Banner(Localization.Format("banner.round_start",
                        _boundMatch.RoundNumber),
                    Localization.Get("banner.buy_phase"));
        }

        private void UnbindMatch()
        {
            if (_boundMatch != null)
            {
                _boundMatch.PhaseChanged -= OnPhase;
                _boundMatch.PlayerDied -= OnDied;
                _boundMatch.RoundEnded -= OnRoundEnded;
                _boundMatch.MatchEnded -= OnMatchEnded;
            }
            if (_boundSpike != null)
            {
                _boundSpike.Planted -= OnPlanted;
                _boundSpike.Defused -= OnDefused;
                _boundSpike.Detonated -= OnDetonated;
                _boundSpike.DroppedAt -= OnDropped;
                _boundSpike.PickedUp -= OnPickedUp;
            }
            _boundMatch = null;
            _boundSpike = null;
        }

        /// <summary>b19: MatchMode.Banner forwards here so gift /
        /// request announcements reach the stage-5 HUD the player
        /// actually sees (the old DTO banner is fallback only).</summary>
        public void ShowBanner(string text, string sub)
        {
            Banner(text, sub);
        }

        private void Banner(string text, string sub)
        {
            if (_settings != null && !_settings.ShowBanners) return;
            Hud5Ui.SetText(_banner, text);
            Hud5Ui.SetText(_subBanner, sub);
            _bannerAt = Time.unscaledTime;
            _bannerUntil = _bannerAt + 2.5f;
        }

        private void OnPhase(MatchPhase before, MatchPhase after)
        {
            if (_boundMatch == null) return;
            if (after == MatchPhase.BuyPhase)
            {
                _minimap.Reset();
                if (_boundMatch.IsOvertime && _boundMatch.OvertimeRound <= 1)
                    Banner(Localization.Get("banner.overtime"),
                        Localization.Get("banner.buy_phase"));
                else
                    Banner(Localization.Format("banner.round_start",
                            _boundMatch.RoundNumber),
                        Localization.Get("banner.buy_phase"));
            }
            else if (after == MatchPhase.RoundLive)
                Banner(Localization.Get("banner.round_live"), "");
            else if (after == MatchPhase.Halftime)
                Banner(Localization.Get("banner.halftime"),
                    _mode.Human != null
                        ? Localization.Format("banner.switching_sides",
                            DisplayNames.SideName(MatchSides.Other(
                                _mode.Human.Side)))
                        : "");
        }

        private void OnRoundEnded(RoundRecord round)
        {
            if (round == null) return;
            Banner(Localization.Get(round.WinnerTeam == (int)MatchTeam.Alpha
                    ? "banner.round_won" : "banner.round_lost"),
                Localization.Get(RoundReason5.Key(round.Reason)));
        }

        private void OnMatchEnded()
        {
            if (_boundMatch == null) return;
            Banner(Localization.Get(_boundMatch.IsDraw ? "banner.draw"
                    : _boundMatch.WinnerTeam == (int)MatchTeam.Alpha
                        ? "banner.match_won" : "banner.match_lost"),
                _boundMatch.Score(MatchTeam.Alpha) + " : " +
                _boundMatch.Score(MatchTeam.Bravo));
        }

        private void OnPlanted(int site, int player)
        {
            Banner(Localization.Get(site == 1
                ? "banner.device_planted_b" : "banner.device_planted_a"), "");
        }

        private void OnDefused(int player)
        {
            Banner(Localization.Get("banner.device_defused"), "");
        }

        private void OnDetonated()
        {
            Banner(Localization.Get("banner.device_detonated"), "");
        }

        private void OnDropped(Vector3 at)
        {
            // Attackers only: the other side is not told the device is
            // on the ground, here or on the map.
            if (_mode.Human != null && _mode.Human.Side == MatchSide.Attack)
                Banner(Localization.Get("hud.device_dropped"), "");
        }

        private void OnPickedUp(int player)
        {
            if (_mode.Human != null && _mode.Human.Side == MatchSide.Attack)
                Banner(Localization.Get(player == 0
                    ? "hud.device_carried" : "banner.device_picked_up"), "");
        }

        private void OnDied(KillFeedEntry kill)
        {
            if (_boundMatch == null) return;
            PlayerState killer = _boundMatch.PlayerById(kill.KillerId);
            PlayerState victim = _boundMatch.PlayerById(kill.VictimId);
            _feed.Add(new KillFeed5Entry
            {
                KillerId = kill.KillerId,
                VictimId = kill.VictimId,
                KillerName = killer != null ? killer.DisplayName
                    : Localization.Get("hud.device"),
                VictimName = victim != null ? victim.DisplayName : "",
                WeaponId = kill.WeaponId,
                Headshot = kill.Headshot,
                ThroughWall = kill.ThroughWall,
                AssistCount = kill.AssistPlayerIds != null
                    ? kill.AssistPlayerIds.Count : 0,
                InvolvesHuman = kill.KillerId == 0 || kill.VictimId == 0,
                HumanDied = kill.VictimId == 0,
                At = Time.unscaledTime
            });
            _feedDirty = true;
            _cAlive = int.MinValue;
            if (_mode.Human != null && _mode.Human.Alive)
            {
                int alive = 0;
                for (int i = 0; i < _boundMatch.Players.Count; i++)
                    if (_boundMatch.Players[i].Team == MatchTeam.Alpha &&
                        _boundMatch.Players[i].Alive) alive++;
                if (alive == 1)
                    Banner(Localization.Get("banner.last_alive"), "");
            }
        }

        private void OnDamage(ActorDamageRequest request,
            ActorDamageResult result)
        {
            if (_settings == null || !_built) return;
            float now = Time.unscaledTime;
            if (request.VictimId == 0 && _settings.ShowDamageDirection)
            {
                Vector3 source = -request.Direction;
                if (source.sqrMagnitude < 0.01f)
                {
                    // The explosion carries no direction (audit 2.3):
                    // the device itself is the origin.
                    SpikeController s = _mode.Spike != null
                        ? _mode.Spike.Controller : null;
                    if (s != null && s.HasPosition && _mode.Motor != null)
                        source = s.DevicePosition -
                                 _mode.Motor.SimulationPosition;
                }
                if (source.sqrMagnitude > 0.01f)
                {
                    float bearing = Mathf.Atan2(source.x, source.z) *
                                    Mathf.Rad2Deg;
                    float yaw = _mode.Look != null
                        ? _mode.Look.YawDegrees : 0f;
                    Image wedge = _wedges[_wedgeNext];
                    wedge.rectTransform.localRotation = Quaternion.Euler(
                        0f, 0f, -Mathf.DeltaAngle(yaw, bearing));
                    wedge.gameObject.SetActive(true);
                    _wedgeAt[_wedgeNext] = now;
                    _wedgeNext = (_wedgeNext + 1) % _wedges.Count;
                }
            }
            if (request.AttackerId == 0 && _settings.MatchDamageNumbers &&
                _mode.Look != null && _mode.Look.Camera != null)
            {
                Vector3 screen = _mode.Look.Camera.WorldToScreenPoint(
                    request.Point);
                if (screen.z <= 0f) return;
                Vector2 local;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        _root, screen, null, out local))
                    return;
                Text number = _numbers[_numberNext];
                Hud5Ui.SetText(number,
                    (result.HealthDamage + result.ArmorDamage).ToString());
                number.color = request.Headshot ? Hud5Ui.Bad : Hud5Ui.Ink;
                number.gameObject.SetActive(true);
                _numberPos[_numberNext] = local;
                _numberAt[_numberNext] = now;
                _numberNext = (_numberNext + 1) % _numbers.Count;
            }
        }

        // ---- per-frame -----------------------------------------------------

        public void RefreshNow()
        {
            _nextSlow = 0f;
            Tick();
        }

        private void Update() { Tick(); }

        private void Tick()
        {
            if (!_built || _mode == null) return;
            // Batch and bot-only runs get no HUD, no raycasts, no strings.
            if (!_mode.IsActive || _mode.Match == null || _mode.Human == null ||
                !_mode.Human.IsHuman || _mode.ManualDrive ||
                _mode.SuppressPresentation || GameState.IsPaused)
            {
                _root.gameObject.SetActive(false);
                if (!_mode.IsActive) UnbindMatch();
                return;
            }
            _root.gameObject.SetActive(true);
            EnsureBound();
            float now = Time.unscaledTime;
            _frames.Add(Time.unscaledDeltaTime);
            if (Screen.width != _screenW || Screen.height != _screenH)
            {
                _screenW = Screen.width;
                _screenH = Screen.height;
                Hud5Ui.ApplyScaler(_scaler, _settings.HudScale);
            }
            if (now >= _nextSettingsCheck)
            {
                _nextSettingsCheck = now + 0.5f;
                if (Stage5App.Settings != null &&
                    Stage5App.Settings != _settings)
                    _settings = Stage5App.Settings;
                ApplySettings(false);
            }

            // Dead: Spectate5's panel carries the watched team-mate;
            // the human's own health/ammo must not sit under it stale.
            bool alive = _mode.Human.Alive;
            Hud5Ui.SetActive(_healthRoot.gameObject,
                alive && _settings.ShowHealthAndArmor);
            Hud5Ui.SetActive(_ammoRoot.gameObject, alive &&
                (_settings.ShowAmmoAndWeapons || _settings.ShowCredits));
            RefreshTop(now);
            if (alive) RefreshBottom();
            RefreshChannel();
            if (_feed.Prune(now)) _feedDirty = true;
            if (_feedDirty) DrawFeed();
            FadeFeed(now);
            FadeFeedback(now);
            if (now >= _nextSlow)
            {
                _nextSlow = now + 0.1f;
                RefreshTeam();
                RefreshObjective();
            }
            if (_settings.DebugOverlay && now >= _nextDebug)
            {
                _nextDebug = now + 0.25f;
                RefreshDebug();
            }
            bool panels = _mode.PanelsOpen;
            _minimap.ForceBigMap = ForceBigMap;
            _minimap.Tick(_mode, _settings, now, panels);
            _scoreboard.Tick(_mode, ForceScoreboard ||
                (!panels && !_minimap.BigMapOpen && _mode.Input != null &&
                 _mode.Input.ScoreboardHeld));
        }

        private static bool Changed(ref int cache, int value)
        {
            if (cache == value) return false;
            cache = value;
            return true;
        }

        private void RefreshTop(float now)
        {
            MatchStateMachine match = _mode.Match;
            if (Changed(ref _cScoreA, match.Score(MatchTeam.Alpha)))
                Hud5Ui.SetText(_scoreAlly, _cScoreA.ToString());
            if (Changed(ref _cScoreB, match.Score(MatchTeam.Bravo)))
                Hud5Ui.SetText(_scoreEnemy, _cScoreB.ToString());

            int aliveBits = 0;
            for (int i = 0; i < match.Players.Count && i < 24; i++)
                if (match.Players[i].Alive) aliveBits |= 1 << i;
            if (Changed(ref _cAlive, aliveBits))
            {
                DrawBlocks(match, MatchTeam.Alpha, _blocksAlly, Hud5Ui.Ally);
                DrawBlocks(match, MatchTeam.Bravo, _blocksEnemy, Hud5Ui.Enemy);
            }

            SpikeController spike = _mode.Spike != null
                ? _mode.Spike.Controller : null;
            bool planted = spike != null && spike.Phase == SpikePhase.Planted;
            bool iconClock = planted && !_settings.NumericCountdown;
            Hud5Ui.SetActive(_clock, _settings.ShowTimer && !iconClock);
            Hud5Ui.SetActive(_clockDevice, _settings.ShowTimer && iconClock);
            Hud5Ui.SetActive(_site, _settings.ShowTimer && planted);
            if (planted)
            {
                Hud5Ui.SetText(_site, Localization.Get(
                    spike.PlantedSite == 1 ? "hud.site_b" : "hud.site_a"));
                // Beep tier as pulse rate, never a number in icon mode.
                float rate = 1f + spike.BeepTier * 2f;
                _clockDevice.color = Hud5Ui.WithAlpha(Hud5Ui.Device,
                    0.65f + 0.35f * Mathf.Abs(Mathf.Sin(now * rate * 3.14159f)));
            }
            int second = Mathf.CeilToInt(
                Mathf.Max(0f, match.ClockSecondsRemaining));
            int stamp = second * 16 + (int)match.Phase * 2 +
                        (planted ? 1 : 0);
            if (Changed(ref _cClockSecond, stamp))
            {
                Hud5Ui.SetText(_clock, planted && _settings.NumericCountdown
                    ? Mathf.Max(0f, match.ClockSecondsRemaining)
                        .ToString("0")
                    : (second / 60) + ":" + (second % 60).ToString("00"));
                _clock.color = match.Phase == MatchPhase.BuyPhase
                    ? Hud5Ui.Accent
                    : second <= 10 && match.Phase == MatchPhase.RoundLive
                        ? Hud5Ui.Bad : Hud5Ui.Ink;
            }

            int phaseHash = match.RoundNumber * 64 + (int)match.Phase * 8 +
                (int)_mode.Human.Side * 4 + (match.IsOvertime ? 2 : 0) +
                match.OvertimeRound * 512 +
                (match.Phase == MatchPhase.BuyPhase ? second * 8192 : 0);
            if (phaseHash != _cPhaseHash)
            {
                _cPhaseHash = phaseHash;
                string key;
                switch (match.Phase)
                {
                    case MatchPhase.BuyPhase: key = "phase.buy"; break;
                    case MatchPhase.RoundLive: key = "phase.live"; break;
                    case MatchPhase.RoundEnd: key = "phase.round_end"; break;
                    case MatchPhase.Halftime: key = "phase.halftime"; break;
                    case MatchPhase.MatchEnd: key = "phase.match_end"; break;
                    default: key = "phase.setup"; break;
                }
                Hud5Ui.SetText(_phase,
                    (match.IsOvertime
                        ? Localization.Get("phase.overtime") + " " +
                          match.OvertimeRound
                        : Localization.Format("common.round",
                            match.RoundNumber)) +
                    " · " + (match.Phase == MatchPhase.BuyPhase
                        ? Localization.Format("hud.buy_countdown", second)
                        : Localization.Get(key)) + " · " +
                    DisplayNames.SideName(_mode.Human.Side));
            }
        }

        private void DrawBlocks(MatchStateMachine match, MatchTeam team,
            List<Image> images, Color color)
        {
            AliveBlocks5.Fill(match.Players, team, _blockData);
            for (int i = 0; i < images.Count; i++)
            {
                bool shown = _settings.ShowAliveBlocks && i < _blockData.Count;
                images[i].gameObject.SetActive(shown);
                if (!shown) continue;
                images[i].color = _blockData[i].Alive
                    ? (_blockData[i].IsHuman ? Hud5Ui.Ink : color)
                    : Hud5Ui.Dead;
            }
        }

        private void RefreshTeam()
        {
            int used = 0;
            List<PlayerState> players = _mode.Match.Players;
            for (int i = 0; i < players.Count && used < _team.Count; i++)
            {
                PlayerState p = players[i];
                if (p.Team != MatchTeam.Alpha) continue;
                TeamRow row = _team[used++];
                row.Root.gameObject.SetActive(true);
                Hud5Ui.SetText(row.Name, p.DisplayName);
                row.Name.color = !p.Alive ? Hud5Ui.Muted
                    : p.IsHuman ? Hud5Ui.Accent : Hud5Ui.Ink;
                Hud5Ui.SetText(row.Health,
                    p.Alive ? p.Health.ToString() : "");
                float fraction = Mathf.Clamp01(p.Health / 100f);
                row.Fill.rectTransform.sizeDelta =
                    new Vector2(196f * fraction, 9f);
                row.Fill.color = p.Health <= 25 ? Hud5Ui.Bad : Hud5Ui.Good;
                row.Armor.gameObject.SetActive(p.Alive && p.ArmorValue > 0);
                if (p.ArmorValue > 0)
                    row.Armor.sprite = p.Armor == ArmorKind.Heavy
                        ? Icons5.ArmorHeavy : Icons5.ArmorLight;
                string weapon = p.BestWeaponId;
                row.Weapon.gameObject.SetActive(
                    p.Alive && !string.IsNullOrEmpty(weapon));
                if (!string.IsNullOrEmpty(weapon))
                    row.Weapon.sprite = Icons5.Weapon(weapon);
                row.Dead.gameObject.SetActive(!p.Alive);
            }
            for (int i = used; i < _team.Count; i++)
                _team[i].Root.gameObject.SetActive(false);
        }

        private void DrawFeed()
        {
            _feedDirty = false;
            for (int i = 0; i < _feedRows.Count; i++)
            {
                FeedRow row = _feedRows[i];
                bool shown = i < _feed.Count;
                row.Root.gameObject.SetActive(shown);
                if (!shown) continue;
                KillFeed5Entry entry = _feed[i];
                row.Back.color = entry.InvolvesHuman
                    ? new Color(0.05f, 0.30f, 0.28f, 0.92f)
                    : Hud5Ui.Panel;
                Hud5Ui.SetText(row.Killer, entry.KillerName +
                    (entry.AssistCount > 0 ? " +" : ""));
                Hud5Ui.SetText(row.Victim, entry.VictimName);
                row.Killer.color = entry.KillerId == 0
                    ? Hud5Ui.Accent : Hud5Ui.Ink;
                row.Victim.color = entry.HumanDied
                    ? Hud5Ui.Bad : Hud5Ui.Ink;
                row.Weapon.sprite = Icons5.Weapon(entry.WeaponId);
                row.Weapon.gameObject.SetActive(row.Weapon.sprite != null);
                row.Headshot.gameObject.SetActive(entry.Headshot);
                row.Wallbang.gameObject.SetActive(entry.ThroughWall);
            }
        }

        private void FadeFeed(float now)
        {
            for (int i = 0; i < _feed.Count && i < _feedRows.Count; i++)
            {
                float alpha = KillFeed5.AlphaAt(_feed[i], now);
                FeedRow row = _feedRows[i];
                row.Back.color = Hud5Ui.WithAlpha(row.Back.color,
                    (_feed[i].InvolvesHuman ? 0.92f : 0.82f) * alpha);
                row.Killer.color = Hud5Ui.WithAlpha(row.Killer.color, alpha);
                row.Victim.color = Hud5Ui.WithAlpha(row.Victim.color, alpha);
                row.Weapon.color = Hud5Ui.WithAlpha(Hud5Ui.Ink, alpha);
                row.Headshot.color = Hud5Ui.WithAlpha(Hud5Ui.Bad, alpha);
                row.Wallbang.color = Hud5Ui.WithAlpha(
                    new Color(0.35f, 0.9f, 1f), alpha);
            }
        }

        private void RefreshBottom()
        {
            PlayerState p = _mode.Human;
            if (Changed(ref _cHealth, p.Health))
            {
                Hud5Ui.SetText(_health, p.Health.ToString());
                _health.color = p.Health <= 25 ? Hud5Ui.Bad : Hud5Ui.Ink;
                _healthFill.rectTransform.sizeDelta = new Vector2(
                    360f * Mathf.Clamp01(p.Health / 100f), 12f);
                _healthFill.color = p.Health <= 25 ? Hud5Ui.Bad : Hud5Ui.Good;
            }
            if (Changed(ref _cArmor, p.ArmorValue * 4 + (int)p.Armor))
            {
                Hud5Ui.SetText(_armor,
                    p.ArmorValue > 0 ? p.ArmorValue.ToString() : "");
                _armorIcon.gameObject.SetActive(p.ArmorValue > 0);
                _armorIcon.sprite = p.Armor == ArmorKind.Heavy
                    ? Icons5.ArmorHeavy : Icons5.ArmorLight;
                _armorFill.rectTransform.sizeDelta = new Vector2(
                    360f * Mathf.Clamp01(p.ArmorValue / 50f), 8f);
            }
            if (Changed(ref _cCredits, p.Credits))
                Hud5Ui.SetText(_credits,
                    Localization.Format("common.credits", p.Credits));

            bool deviceOut = _mode.Spike != null && _mode.Spike.HumanEquipped;
            WeaponData current = _mode.Weapons != null
                ? _mode.Weapons.Current : null;
            string weaponId = deviceOut ? "Device"
                : current != null ? current.WeaponId : "";
            bool reloading = _mode.Weapons != null && _mode.Weapons.IsReloading;
            if (weaponId != _cWeapon || reloading != _cReloading)
            {
                _cWeapon = weaponId;
                _cReloading = reloading;
                Hud5Ui.SetText(_weaponName, deviceOut
                    ? Localization.Get("hud.device")
                    : DisplayNames.WeaponName(weaponId) +
                      (reloading
                          ? "  " + Localization.Get("hud.reloading") : ""));
                _cAmmo = int.MinValue;
            }
            int ammo = _mode.Weapons != null ? _mode.Weapons.Ammo : 0;
            int reserve = _mode.Weapons != null ? _mode.Weapons.Reserve : 0;
            if (Changed(ref _cAmmo, ammo) | Changed(ref _cReserve, reserve))
            {
                bool melee = deviceOut || weaponId == ItemIds.Knife;
                Hud5Ui.SetText(_ammo, melee
                    ? Localization.Get("scoreboard.hidden")
                    : ammo + " / " + reserve);
                _ammo.color = !melee && ammo == 0 ? Hud5Ui.Bad
                    : !melee && current != null &&
                      ammo <= Mathf.Max(1, current.MagazineSize / 4)
                        ? Hud5Ui.Device : Hud5Ui.Ink;
            }

            SpikeController spike = _mode.Spike != null
                ? _mode.Spike.Controller : null;
            bool carrying = spike != null && spike.CarrierPlayerId == 0;
            int slot = deviceOut ? 3
                : _mode.Weapons != null ? _mode.Weapons.Slot : 0;
            RefreshDropHint(p, deviceOut);
            int slotsHash = unchecked(
                (p.Primary != null ? p.Primary.WeaponId.GetHashCode() : 0) * 31 +
                (p.Sidearm != null ? p.Sidearm.WeaponId.GetHashCode() : 0) +
                (carrying ? 7 : 0) + slot * 131 +
                (int)KeyBindings.For(BindableAction.SlotPrimary) * 1009 +
                (int)KeyBindings.For(BindableAction.SlotSidearm) * 917 +
                (int)KeyBindings.For(BindableAction.SlotKnife) * 811 +
                (int)KeyBindings.For(BindableAction.SlotSpike) * 701);
            if (slotsHash != _cSlotsHash)
            {
                _cSlotsHash = slotsHash;
                string[] ids =
                {
                    p.Primary != null ? p.Primary.WeaponId : null,
                    p.Sidearm != null ? p.Sidearm.WeaponId : null,
                    ItemIds.Knife,
                    carrying ? "Device" : null
                };
                BindableAction[] actions =
                {
                    BindableAction.SlotPrimary, BindableAction.SlotSidearm,
                    BindableAction.SlotKnife, BindableAction.SlotSpike
                };
                for (int i = 0; i < _slots.Count; i++)
                {
                    bool has = !string.IsNullOrEmpty(ids[i]);
                    _slots[i].Root.gameObject.SetActive(has);
                    if (!has) continue;
                    _slots[i].Icon.sprite = Icons5.Weapon(ids[i]);
                    _slots[i].Icon.color = i == 3
                        ? Hud5Ui.Device : Hud5Ui.Ink;
                    _slots[i].Back.color = i == slot
                        ? new Color(0.16f, 0.78f, 0.72f, 0.35f)
                        : Hud5Ui.Panel;
                    Hud5Ui.SetText(_slots[i].Key,
                        KeyBindings.Display(KeyBindings.For(actions[i])));
                }
            }
        }

        private void RefreshDropHint(PlayerState p, bool deviceOut)
        {
            int slot = _mode.Weapons != null ? _mode.Weapons.Slot : 2;
            bool droppable = !deviceOut &&
                (_mode.Match.Phase == MatchPhase.BuyPhase ||
                 _mode.Match.Phase == MatchPhase.RoundLive) &&
                ((slot == 0 && p.Primary != null) ||
                 (slot == 1 && p.Sidearm != null));
            string stamp = droppable
                ? KeyBindings.Display(KeyBindings.For(
                    BindableAction.DropWeapon))
                : "";
            if (stamp == _cDropHint) return;
            _cDropHint = stamp;
            Hud5Ui.SetActive(_dropHint, droppable);
            if (droppable)
                Hud5Ui.SetText(_dropHint, Localization.Format(
                    "hud.drop_weapon_hint", stamp));
        }

        private void RefreshObjective()
        {
            if (!_settings.ShowObjective) return;
            MatchStateMachine match = _mode.Match;
            PlayerState p = _mode.Human;
            SpikeController s = _mode.Spike != null
                ? _mode.Spike.Controller : null;
            Vector3 at = _mode.Motor != null
                ? _mode.Motor.SimulationPosition : Vector3.zero;
            ObjectiveFacts5 facts = new ObjectiveFacts5
            {
                Phase = match.Phase,
                Side = p.Side,
                Alive = p.Alive,
                PlantedSite = -1
            };
            if (s != null)
            {
                facts.Carrying = s.CarrierPlayerId == 0;
                facts.DeviceEquipped = _mode.Spike.HumanEquipped;
                int site;
                facts.InPlantZone = _mode.Spike.SiteAt(at, out site);
                facts.PlantTimeEnough =
                    match.RoundClockTicksRemaining >= s.MinPlantRoundTicks;
                facts.Planted = s.Phase == SpikePhase.Planted;
                facts.PlantedSite = s.PlantedSite;
                float defuseRadius = _mode.Spike.Config != null
                    ? _mode.Spike.Config.DefuseRadiusMetres : 2f;
                facts.NearPlantedDevice = facts.Planted && s.HasPosition &&
                    Vector3.Distance(at, s.DevicePosition) <= defuseRadius;
                // Dropped-device facts are filled for attackers only.
                if (p.Side == MatchSide.Attack)
                {
                    facts.DeviceDropped = s.Phase == SpikePhase.Dropped;
                    float pickup = _mode.Spike.Config != null
                        ? _mode.Spike.Config.PickupRadiusMetres : 1.5f;
                    facts.NearDroppedDevice = facts.DeviceDropped &&
                        s.HasPosition &&
                        Vector3.Distance(at, s.DevicePosition) <= pickup + 0.7f;
                }
            }
            // Live bindings + inventory settings, read now, so the
            // prompt says what the channel logic will accept: plant
            // is SpikeRuntime.PlantKeyLabel (slot key always, fire
            // too unless 4-only), the slot key alone while a gun is
            // out, defuse follows its setting (F or slot key),
            // pickup stays F, buy is CyclePrimary.
            string slotKey = KeyBindings.Display(
                KeyBindings.For(BindableAction.SlotSpike));
            string plantKey = _mode.Spike != null
                ? _mode.Spike.PlantKeyLabel() : slotKey;
            string useKey = _mode.Spike != null &&
                _mode.Spike.Inventory.Config.DefuseInput ==
                    DefuseInputMode.HoldSlotKey &&
                facts.Planted
                ? slotKey : KeyBindings.Display(Key.F);
            ObjectivePrompt5 prompt = ObjectivePrompts5.Resolve(facts,
                plantKey,
                useKey,
                KeyBindings.Display(KeyBindings.For(
                    BindableAction.CyclePrimary)),
                Localization.Get("hud.site_a"),
                Localization.Get("hud.site_b"),
                slotKey);
            string stamp = prompt.LocalizationKey + "|" + prompt.Argument;
            if (stamp == _cObjective) return;
            _cObjective = stamp;
            Hud5Ui.SetText(_objective,
                string.IsNullOrEmpty(prompt.LocalizationKey) ? ""
                : string.IsNullOrEmpty(prompt.Argument)
                    ? Localization.Get(prompt.LocalizationKey)
                    : Localization.Format(prompt.LocalizationKey,
                        prompt.Argument));
        }

        private void RefreshChannel()
        {
            SpikeController s = _mode.Spike != null
                ? _mode.Spike.Controller : null;
            bool own = s != null && s.ActiveChannel != SpikeChannel.None &&
                       s.ChannelPlayerId == 0;
            bool checkpoint = s != null && !own &&
                s.Phase == SpikePhase.Planted && s.DefuseSavedTicks > 0 &&
                _mode.Human.Side == MatchSide.Defense;
            _channelRoot.gameObject.SetActive(own || checkpoint);
            if (!own && !checkpoint) return;
            float fraction = Mathf.Clamp01(s.ChannelFraction);
            _channelFill.rectTransform.sizeDelta =
                new Vector2(520f * fraction, 16f);
            bool defuse = checkpoint || s.ActiveChannel == SpikeChannel.Defuse;
            _channelMark.gameObject.SetActive(defuse);
            if (defuse && s.DefuseTicks > 0)
                _channelMark.rectTransform.anchoredPosition = new Vector2(
                    520f * s.CheckpointTicks / s.DefuseTicks, 0f);
            Hud5Ui.SetText(_channelLabel, checkpoint
                ? Localization.Get("hud.defuse_checkpoint")
                : Localization.Get(s.ActiveChannel == SpikeChannel.Plant
                    ? "hud.planting" : "hud.defusing"));
        }

        private void RefreshDebug()
        {
            float frameMs = _frames.AverageFrameMs;
            Hud5Ui.SetText(_debug,
                Localization.Format("hud.debug_fps",
                    _frames.AverageFps.ToString("0")) + "\n" +
                Localization.Format("hud.debug_frame_ms",
                    frameMs.ToString("0.0")) + "\n" +
                Localization.Get("benchmark.one_percent_low") + " " +
                _frames.OnePercentLowFps.ToString("0") + "\n" +
                Localization.Format("hud.debug_latency",
                    HudFrameStats5.EstimatedLatencyMs(frameMs,
                        _mode.Match.TicksPerSecond).ToString("0.0")) + "\n" +
                Localization.Format("hud.debug_tick", _mode.CurrentTick));
        }

        private void OnCallout(CalloutEvent e)
        {
            if (_callout == null) return;
            _callout.text = Localization.CurrentLanguage == "en"
                ? CalloutText.FormatEnglish(e)
                : CalloutText.FormatChinese(e);
            _calloutUntil = Time.unscaledTime + 4f;
        }

        private void FadeFeedback(float now)
        {
            float bannerAlpha = now >= _bannerUntil ? 0f
                : Mathf.Clamp01((_bannerUntil - now) / 0.4f);
            _banner.color = Hud5Ui.WithAlpha(Hud5Ui.Ink, bannerAlpha);
            _subBanner.color = Hud5Ui.WithAlpha(Hud5Ui.Muted, bannerAlpha);
            if (_callout != null)
                _callout.color = Hud5Ui.WithAlpha(Hud5Ui.Accent,
                    now >= _calloutUntil ? 0f
                        : Mathf.Clamp01((_calloutUntil - now) / 0.4f));
            for (int i = 0; i < _wedges.Count; i++)
            {
                float age = now - _wedgeAt[i];
                if (age >= 0.6f)
                {
                    _wedges[i].gameObject.SetActive(false);
                    continue;
                }
                _wedges[i].color = Hud5Ui.WithAlpha(Hud5Ui.Bad,
                    0.9f * (1f - age / 0.6f));
            }
            for (int i = 0; i < _numbers.Count; i++)
            {
                float age = now - _numberAt[i];
                if (age >= 0.8f)
                {
                    _numbers[i].gameObject.SetActive(false);
                    continue;
                }
                _numbers[i].rectTransform.anchoredPosition =
                    _numberPos[i] + new Vector2(0f, age * 70f);
                _numbers[i].color = Hud5Ui.WithAlpha(_numbers[i].color,
                    1f - age / 0.8f);
            }
        }
    }
}
