using System;
using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace FpsTraining.MatchUI
{
    /// <summary>
    /// The match screens, whole: setup, HUD, buy menu with the income
    /// breakdown, scoreboard, round result, match end and the debug
    /// panel. Built once in code, slots pre-generated (shop cards,
    /// scoreboard rows, kill-feed lines), text rewritten only when
    /// Runtime hands over a fresh DTO - which it does at 10 Hz and on
    /// changes, so no frame here allocates a string of its own.
    ///
    /// Original presentation: deep slate, one teal accent, warm amber
    /// for the other team, plain Chinese labels. No shipped game's
    /// layout, logo or wording is reproduced; the rules numbers arrive
    /// in the DTOs from the config assets.
    /// </summary>
    public sealed class MatchUi : MonoBehaviour
    {
        private static readonly Color Panel = new Color(0.07f, 0.09f, 0.13f, 1f);
        private static readonly Color PanelSoft = new Color(0.11f, 0.14f, 0.20f, 0.92f);
        private static readonly Color ButtonColour = new Color(0.16f, 0.20f, 0.27f, 1f);
        private static readonly Color Accent = new Color(0.05f, 0.58f, 0.54f, 1f);
        private static readonly Color Amber = new Color(0.85f, 0.52f, 0.16f, 1f);
        private static readonly Color Muted = new Color(1f, 1f, 1f, 0.62f);
        private static readonly Color Good = new Color(0.35f, 0.90f, 0.75f, 1f);
        private static readonly Color Bad = new Color(0.95f, 0.42f, 0.36f, 1f);

        private Font _font;
        private MatchUiCallbacks _callbacks;
        private MatchSetupDefaults _defaults = new MatchSetupDefaults();
        private MatchSettings _settings = new MatchSettings();
        private bool _built;
        private CanvasScaler _scaler;
        private int _scalerW, _scalerH;

        /// <summary>The stage-5 scaler rule, duplicated in four lines
        /// because this assembly cannot reference Runtime/Stage5
        /// (circular): wider than 16:9 matches height, narrower matches
        /// width, re-chosen when the resolution changes instead of once
        /// at initialize.</summary>
        private void ApplyScalerRule()
        {
            _scalerW = Screen.width; _scalerH = Screen.height;
            if (_scaler != null)
                _scaler.matchWidthOrHeight =
                    Screen.width / (float)Mathf.Max(1, Screen.height)
                        < 1920f / 1080f ? 0f : 1f;
        }

        private void Update()
        {
            if (Screen.width != _scalerW || Screen.height != _scalerH)
                ApplyScalerRule();
        }

        private GameObject _hudRoot;
        private GameObject _setupRoot;
        private GameObject _buyRoot;
        private GameObject _incomeRoot;
        private GameObject _scoreRoot;
        private GameObject _roundRoot;
        private GameObject _endRoot;
        private GameObject _debugRoot;

        // HUD
        private Text _scoreText;
        private Text _clockText;
        private Text _phaseText;
        private Text _aliveText;
        private Text _healthText;
        private Text _creditsText;
        private Text _weaponText;
        private Text _deviceText;
        private Text _bannerText;
        private Text _subBannerText;
        private Text _promptText;
        private Text _spectateText;
        private RawImage _minimap;
        private RectTransform _minimapDot;
        private GameObject _channelRoot;
        private RectTransform _channelFill, _channelMark, _spikeDot;
        private RawImage _spikeCore, _spikeOuter;
        private Text _channelText;
        private readonly Text[] _feed = new Text[6];
        private readonly Image[] _feedBacks = new Image[6];

        // Setup
        private sealed class SetupRow
        {
            public Text Value;
            public Func<string> Get;
        }
        private readonly List<SetupRow> _setupRows = new List<SetupRow>();
        private Text _setupNote;

        // Buy
        private sealed class ShopCard
        {
            public GameObject Root;
            public Image Back;
            public Button Button;
            public Text Name;
            public Text Detail;
            public Text Price;
            public Text Status;
            public string ItemId = "";
            public bool Clickable;
        }
        private sealed class TeammateButton
        {
            public GameObject Root;
            public Image Back;
            public Text Label;
            public int PlayerId = -1;
            public string RequestItemId = "";
            public string RefundableItemId = "";
        }
        /// <summary>Right-click only. Left-click stays Button.onClick,
        /// so one press can never buy twice or buy for both people.</summary>
        private sealed class ShopCardPointerHandler : MonoBehaviour,
            IPointerClickHandler
        {
            public MatchUi Owner;
            public ShopCard Card;
            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Right)
                    return;
                if (Owner == null || Card == null ||
                    Owner._callbacks == null ||
                    string.IsNullOrEmpty(Card.ItemId))
                    return;
                // b19: right-click always means "team-mates, buy
                // this for me" - Shift changes nothing. Buying FOR a
                // mate happens by clicking their requesting card.
                if (Owner._callbacks.RequestWeapon != null)
                    Owner._callbacks.RequestWeapon(Card.ItemId);
            }
        }
        private readonly ShopCard[,] _cards = new ShopCard[4, 3];
        private readonly TeammateButton[] _teammateButtons =
            new TeammateButton[4];
        private int _selectedTeammateId = -1;
        private Text _giftSelectLabel;
        private Text _buyTitle;
        private Text _buyCredits;
        private Text _buyMinNext;
        private Text _buyTeam;
        private Text _buyNote;
        private Text _incomeText;

        // Scoreboard
        private Text _scoreTitle;
        private Text _scoreHistory;
        private readonly Text[,] _scoreCells = new Text[12, 7];
        private readonly Image[] _scoreBacks = new Image[12];

        private Text _roundTitle;
        private Text _roundLines;
        private Text _endTitle;
        private Text _endSubtitle;
        private Text _endLines;
        private Text _debugText;

        public bool SetupOpen { get { return _setupRoot != null && _setupRoot.activeSelf; } }
        public bool BuyOpen { get { return _buyRoot != null && _buyRoot.activeSelf; } }
        public bool IncomeOpen { get { return _incomeRoot != null && _incomeRoot.activeSelf; } }
        public bool DebugOpen { get { return _debugRoot != null && _debugRoot.activeSelf; } }
        public bool EndOpen { get { return _endRoot != null && _endRoot.activeSelf; } }
        public MatchSettings EditedSettings { get { return _settings; } }

        public void Initialize(Font font, MatchUiCallbacks callbacks)
        {
            _font = font;
            _callbacks = callbacks ?? new MatchUiCallbacks();
            if (_built)
                return;
            _built = true;
            if (EventSystem.current == null)
            {
                GameObject eventSystem = new GameObject("EventSystem");
                eventSystem.AddComponent<EventSystem>();
                eventSystem.AddComponent<InputSystemUIInputModule>();
            }
            GameObject canvasGo = new GameObject("Match Canvas");
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40; // over the training HUD, under nothing it needs
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            // Fit the limiting dimension so 16:10 never clips the side
            // panels and ultrawide never clips top/bottom.
            _scaler = scaler;
            ApplyScalerRule();
            canvasGo.AddComponent<GraphicRaycaster>();

            BuildHud(canvasGo.transform);
            BuildScoreboard(canvasGo.transform);
            BuildBuy(canvasGo.transform);
            BuildRound(canvasGo.transform);
            BuildDebug(canvasGo.transform);
            BuildSetup(canvasGo.transform);
            BuildEnd(canvasGo.transform);
            HideAll();
        }

        public void SetMinimap(Texture2D texture)
        {
            if (_minimap != null && texture != null)
            {
                _minimap.texture = texture;
                _minimap.color = new Color(1f, 1f, 1f, 0.88f);
            }
        }

        public void HideAll()
        {
            SetActive(_hudRoot, false);
            SetActive(_setupRoot, false);
            SetActive(_buyRoot, false);
            SetActive(_incomeRoot, false);
            SetActive(_scoreRoot, false);
            SetActive(_roundRoot, false);
            SetActive(_endRoot, false);
            SetActive(_debugRoot, false);
        }

        private static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
                go.SetActive(active);
        }

        // ---- HUD -----------------------------------------------------------

        public void ShowHud(MatchHudData data)
        {
            if (data == null)
                return;
            SetActive(_hudRoot, true);
            _scoreText.text = data.ScoreAlpha + "   :   " + data.ScoreBravo;
            _clockText.text = data.Clock;
            _clockText.color = data.ClockUrgent ? Bad : Color.white;
            _phaseText.text = data.PhaseLine;
            _aliveText.text = "存活  " + data.AliveAlpha + "  ·  " + data.AliveBravo;
            _healthText.text = data.Health + (data.Armor > 0
                ? "    甲 " + data.Armor + " " + data.ArmorName : "");
            _healthText.color = data.Health <= 25 ? Bad : Color.white;
            _creditsText.text = data.Credits + " 点";
            _weaponText.text = data.WeaponName + "\n" + data.AmmoLine +
                (string.IsNullOrEmpty(data.LoadoutLine)
                    ? "" : "\n" + data.LoadoutLine);
            _deviceText.text = data.DeviceLine;
            _bannerText.text = data.Banner;
            _subBannerText.text = data.SubBanner;
            _promptText.text = data.Prompt;
            _spectateText.text = data.SpectateLine;
            if (_minimapDot != null)
                _minimapDot.anchoredPosition = new Vector2(
                    (Mathf.Clamp01(data.MinimapX) - 0.5f) * 150f,
                    (Mathf.Clamp01(data.MinimapY) - 0.5f) * 220f);
            if (_channelRoot != null)
            {
                _channelRoot.SetActive(data.ChannelVisible);
                if (data.ChannelVisible)
                {
                    float f = Mathf.Clamp01(data.ChannelFraction);
                    _channelFill.sizeDelta = new Vector2(520f * f, 18f);
                    _channelFill.anchoredPosition = new Vector2(-260f + 260f * f, 0f);
                    _channelText.text = data.ChannelLabel + "  " +
                        Mathf.RoundToInt(f * 100f) + "%";
                    _channelMark.gameObject.SetActive(data.ChannelCheckpoint >= 0f);
                    if (data.ChannelCheckpoint >= 0f)
                        _channelMark.anchoredPosition = new Vector2(
                            -260f + 520f * Mathf.Clamp01(data.ChannelCheckpoint), 0f);
                }
            }
            if (_spikeDot != null)
            {
                _spikeDot.gameObject.SetActive(data.SpikeMapVisible);
                _spikeCore.gameObject.SetActive(data.SpikeMapVisible && data.SpikeKillRadius);
                _spikeOuter.gameObject.SetActive(data.SpikeMapVisible && data.SpikeKillRadius);
                if (data.SpikeMapVisible)
                {
                    Vector2 at = new Vector2(
                        (Mathf.Clamp01(data.SpikeMapX) - 0.5f) * 150f,
                        (Mathf.Clamp01(data.SpikeMapY) - 0.5f) * 220f);
                    _spikeDot.anchoredPosition = at;
                    // Map is 150x220 for a non-square world; circles use
                    // the x scale on x and the same metres on y.
                    _spikeCore.rectTransform.anchoredPosition = at;
                    _spikeOuter.rectTransform.anchoredPosition = at;
                    _spikeCore.rectTransform.sizeDelta = new Vector2(
                        data.SpikeCoreMapRadius * 300f, data.SpikeCoreMapRadius * 300f);
                    _spikeOuter.rectTransform.sizeDelta = new Vector2(
                        data.SpikeOuterMapRadius * 300f, data.SpikeOuterMapRadius * 300f);
                }
            }
            for (int i = 0; i < _feed.Length; i++)
            {
                bool shown = i < data.Feed.Count;
                _feedBacks[i].gameObject.SetActive(shown);
                if (!shown)
                    continue;
                _feed[i].text = data.Feed[i].Text;
                _feed[i].color = data.Feed[i].HumanDied ? Bad
                    : data.Feed[i].InvolvesHuman ? Good : Color.white;
                _feedBacks[i].color = data.Feed[i].InvolvesHuman
                    ? new Color(0.05f, 0.30f, 0.28f, 0.92f)
                    : new Color(0.07f, 0.09f, 0.13f, 0.82f);
            }
        }

        public void HideHud() { SetActive(_hudRoot, false); }

        private void BuildHud(Transform parent)
        {
            _hudRoot = MakeRect("MatchHud", parent).gameObject;
            Stretch((RectTransform)_hudRoot.transform);
            Transform root = _hudRoot.transform;

            Image top = MakeImage("TopBar", root, Panel,
                new Vector2(0f, 492f), new Vector2(700f, 92f));
            top.raycastTarget = false;
            Image stripeA = MakeImage("StripeA", top.transform, Accent,
                new Vector2(-344f, 0f), new Vector2(8f, 92f));
            stripeA.raycastTarget = false;
            Image stripeB = MakeImage("StripeB", top.transform, Amber,
                new Vector2(344f, 0f), new Vector2(8f, 92f));
            stripeB.raycastTarget = false;
            _scoreText = TextAt(top.transform, "", 40, TextAnchor.MiddleCenter,
                new Vector2(0f, 16f), new Vector2(300f, 50f));
            _clockText = TextAt(top.transform, "", 30, TextAnchor.MiddleCenter,
                new Vector2(0f, -26f), new Vector2(200f, 36f));
            _phaseText = TextAt(top.transform, "", 19, TextAnchor.MiddleLeft,
                new Vector2(-225f, -6f), new Vector2(215f, 70f));
            _phaseText.color = Muted;
            _aliveText = TextAt(top.transform, "", 19, TextAnchor.MiddleRight,
                new Vector2(225f, -6f), new Vector2(215f, 70f));
            _aliveText.color = Muted;

            _bannerText = TextAt(root, "", 54, TextAnchor.MiddleCenter,
                new Vector2(0f, 330f), new Vector2(1100f, 76f));
            _subBannerText = TextAt(root, "", 24, TextAnchor.MiddleCenter,
                new Vector2(0f, 272f), new Vector2(1100f, 40f));
            _subBannerText.color = Muted;
            _promptText = TextAt(root, "", 24, TextAnchor.MiddleCenter,
                new Vector2(0f, -150f), new Vector2(900f, 40f));
            _promptText.color = Good;
            _spectateText = TextAt(root, "", 24, TextAnchor.MiddleCenter,
                new Vector2(0f, -455f), new Vector2(1100f, 40f));

            Image left = MakeImage("Vitals", root, PanelSoft,
                new Vector2(-790f, -460f), new Vector2(320f, 130f));
            left.raycastTarget = false;
            _healthText = TextAt(left.transform, "", 44, TextAnchor.MiddleLeft,
                new Vector2(0f, 24f), new Vector2(290f, 58f));
            _creditsText = TextAt(left.transform, "", 26, TextAnchor.MiddleLeft,
                new Vector2(0f, -32f), new Vector2(290f, 38f));
            _creditsText.color = Good;

            Image right = MakeImage("Weapon", root, PanelSoft,
                new Vector2(750f, -460f), new Vector2(400f, 130f));
            right.raycastTarget = false;
            _weaponText = TextAt(right.transform, "", 24, TextAnchor.MiddleRight,
                new Vector2(0f, 0f), new Vector2(380f, 120f));
            _deviceText = TextAt(root, "", 21, TextAnchor.MiddleRight,
                new Vector2(780f, -372f), new Vector2(340f, 32f));
            _deviceText.color = new Color(1f, 0.78f, 0.35f, 1f);

            // Kill feed, top right, newest first.
            for (int i = 0; i < _feed.Length; i++)
            {
                _feedBacks[i] = MakeImage("Feed" + i, root, PanelSoft,
                    new Vector2(700f, 470f - i * 44f), new Vector2(480f, 38f));
                _feedBacks[i].raycastTarget = false;
                _feed[i] = TextAt(_feedBacks[i].transform, "", 21,
                    TextAnchor.MiddleRight, Vector2.zero, new Vector2(460f, 36f));
            }

            // Minimap: the generated Dockyard base texture, player dot
            // over it. Enemy dots are deliberately not a thing.
            Image mapBack = MakeImage("MinimapBack", root, Panel,
                new Vector2(-835f, 360f), new Vector2(170f, 240f));
            mapBack.raycastTarget = false;
            mapBack.gameObject.AddComponent<RectMask2D>(); // kill rings clip to the map
            GameObject mapGo = new GameObject("Minimap");
            mapGo.transform.SetParent(mapBack.transform, false);
            _minimap = mapGo.AddComponent<RawImage>();
            _minimap.color = new Color(1f, 1f, 1f, 0.25f);
            _minimap.raycastTarget = false;
            Place(_minimap.rectTransform, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(150f, 220f));
            Image dot = MakeImage("PlayerDot", mapBack.transform, Good,
                Vector2.zero, new Vector2(12f, 12f));
            dot.raycastTarget = false;
            _minimapDot = dot.rectTransform;
            _spikeOuter = RingImage(mapBack.transform, new Color(1f, 0.7f, 0.2f, 0.8f));
            _spikeCore = RingImage(mapBack.transform, new Color(1f, 0.2f, 0.1f, 0.95f));
            Image spikeDot = MakeImage("SpikeDot", mapBack.transform,
                new Color(1f, 0.35f, 0.1f, 1f), Vector2.zero, new Vector2(14f, 14f));
            spikeDot.raycastTarget = false;
            _spikeDot = spikeDot.rectTransform;
            // Channel bar with checkpoint tick.
            Image barBack = MakeImage("ChannelBar", root, Panel,
                new Vector2(0f, -215f), new Vector2(560f, 64f));
            barBack.raycastTarget = false;
            _channelRoot = barBack.gameObject;
            Image track = MakeImage("Track", barBack.transform,
                new Color(1f, 1f, 1f, 0.18f), new Vector2(0f, -12f), new Vector2(520f, 18f));
            track.raycastTarget = false;
            Image fill = MakeImage("Fill", track.transform,
                new Color(1f, 0.55f, 0.15f, 1f), Vector2.zero, new Vector2(0f, 18f));
            fill.raycastTarget = false;
            _channelFill = fill.rectTransform;
            Image mark = MakeImage("Checkpoint", track.transform, Color.white,
                Vector2.zero, new Vector2(4f, 30f));
            mark.raycastTarget = false;
            _channelMark = mark.rectTransform;
            _channelText = TextAt(barBack.transform, "", 22, TextAnchor.MiddleCenter,
                new Vector2(0f, 16f), new Vector2(520f, 30f));
            _channelRoot.SetActive(false);
        }

        private static Texture2D _ringTexture;
        private RawImage RingImage(Transform parent, Color color)
        {
            if (_ringTexture == null)
            {
                _ringTexture = new Texture2D(128, 128, TextureFormat.RGBA32, false);
                for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(63.5f, 63.5f));
                    _ringTexture.SetPixel(x, y,
                        d > 58f && d < 63f ? Color.white : Color.clear);
                }
                _ringTexture.Apply();
            }
            GameObject go = new GameObject("SpikeRing");
            go.transform.SetParent(parent, false);
            RawImage image = go.AddComponent<RawImage>();
            image.texture = _ringTexture;
            image.color = color;
            image.raycastTarget = false;
            Place(image.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(60f, 60f));
            go.SetActive(false);
            return image;
        }

        // ---- setup -----------------------------------------------------------

        public void ShowSetup(MatchSettings settings, MatchSetupDefaults defaults)
        {
            _defaults = defaults ?? new MatchSetupDefaults();
            _settings = settings != null
                ? MatchSettings.FromJson(settings.ToJson()) : new MatchSettings();
            SetActive(_setupRoot, true);
            RefreshSetup();
        }

        public void HideSetup() { SetActive(_setupRoot, false); }

        private void RefreshSetup()
        {
            for (int i = 0; i < _setupRows.Count; i++)
                _setupRows[i].Value.text = _setupRows[i].Get();
            _setupNote.text = "Dockyard · 团队战术AI（枪法与战术分开调）· 爆能器真实机制 · F9 战术调试" +
                (string.IsNullOrEmpty(_defaults.LastMatchLine)
                    ? "" : "\n上一场：" + _defaults.LastMatchLine);
        }

        private static string DifficultyName(int index)
        {
            string[] names = { "简单", "中等", "困难", "专家", "自定义", "随机", "大师", "巅峰" };
            return names[Mathf.Clamp(index, 0, names.Length - 1)];
        }

        // Tactical index space differs: 4/5 are Master/Apex, there is
        // no Custom/Random brain.
        private static string TacticalName(int index)
        {
            string[] names = { "简单", "中等", "困难", "专家", "大师", "巅峰" };
            return names[Mathf.Clamp(index, 0, names.Length - 1)];
        }

        private static int Cycle(int value, int step, int count)
        {
            return ((value + step) % count + count) % count;
        }

        private void BuildSetup(Transform parent)
        {
            _setupRoot = MakeScreen(parent, "MatchSetup", 0.92f);
            Image panel = MakeImage("Panel", _setupRoot.transform, Panel,
                Vector2.zero, new Vector2(1540f, 940f));
            Transform root = panel.transform;
            Text title = TextAt(root, "Dockyard 5v5 · 比赛设置", 42,
                TextAnchor.MiddleCenter, new Vector2(0f, 412f),
                new Vector2(900f, 60f));
            title.color = Color.white;
            Image stripe = MakeImage("Stripe", root, Accent,
                new Vector2(0f, 372f), new Vector2(1380f, 5f));
            stripe.raycastTarget = false;

            MakeButton(root, "标准赛制", new Vector2(-540f, 322f),
                new Vector2(220f, 48f), 21, delegate
                {
                    _settings = new MatchSettings();
                    RefreshSetup();
                });
            MakeButton(root, "短赛制", new Vector2(-300f, 322f),
                new Vector2(220f, 48f), 21, delegate
                {
                    MatchSettings s = MatchSettings.ShortPreset();
                    s.TeamSize = _settings.TeamSize;
                    s.Side = _settings.Side;
                    s.AllyDifficultyIndex = _settings.AllyDifficultyIndex;
                    s.EnemyDifficultyIndex = _settings.EnemyDifficultyIndex;
                    s.Seed = _settings.Seed;
                    _settings = s;
                    RefreshSetup();
                });
            MakeButton(root, "已保存预设", new Vector2(-60f, 322f),
                new Vector2(220f, 48f), 21, delegate
                {
                    if (_defaults.SavedPreset != null)
                        _settings = MatchSettings.FromJson(
                            _defaults.SavedPreset.ToJson());
                    RefreshSetup();
                });
            MakeButton(root, "保存为预设", new Vector2(180f, 322f),
                new Vector2(220f, 48f), 21, delegate
                {
                    if (_callbacks.SavePreset != null)
                        _callbacks.SavePreset(_settings);
                    _defaults.SavedPreset =
                        MatchSettings.FromJson(_settings.ToJson());
                    RefreshSetup();
                });
            MakeButton(root, "随机种子", new Vector2(420f, 322f),
                new Vector2(220f, 48f), 21, delegate
                {
                    _settings.Seed = UnityEngine.Random.Range(1, 99999999);
                    RefreshSetup();
                });

            float y = 252f;
            const float stepY = 52f;
            const float left = -385f;
            const float right = 385f;
            SetupRowAt(root, left, y, "阵营", delegate
            {
                return _settings.Side == SideChoice.Attack ? "进攻"
                    : _settings.Side == SideChoice.Defense ? "防守" : "随机";
            }, delegate(int d)
            {
                _settings.Side = (SideChoice)Cycle((int)_settings.Side, d, 3);
            });
            SetupRowAt(root, left, y - stepY, "每队人数",
                delegate { return _settings.TeamSize + " 人"; },
                delegate(int d)
                {
                    _settings.TeamSize = Mathf.Clamp(_settings.TeamSize + d, 1, 5);
                });
            SetupRowAt(root, left, y - stepY * 2, "队友枪法",
                delegate { return DifficultyName(_settings.AllyDifficultyIndex); },
                delegate(int d)
                {
                    _settings.AllyDifficultyIndex =
                        Cycle(_settings.AllyDifficultyIndex, d, 8);
                });
            SetupRowAt(root, left, y - stepY * 3, "敌方枪法",
                delegate { return DifficultyName(_settings.EnemyDifficultyIndex); },
                delegate(int d)
                {
                    _settings.EnemyDifficultyIndex =
                        Cycle(_settings.EnemyDifficultyIndex, d, 8);
                });
            SetupRowAt(root, left, y - stepY * 4, "地图",
                delegate { return "Dockyard"; }, delegate(int d) { });
            SetupRowAt(root, left, y - stepY * 5, "赛制", delegate
            {
                return _settings.Format == MatchFormat.Standard
                    ? "标准 " + _defaults.StandardRoundsToWin + " 胜 / " +
                      _defaults.StandardRoundsPerHalf + " 半场"
                    : _settings.Format == MatchFormat.Short
                        ? "短 " + _defaults.ShortRoundsToWin + " 胜 / " +
                          _defaults.ShortRoundsPerHalf + " 半场"
                        : "自定义";
            }, delegate(int d)
            {
                _settings.Format =
                    (MatchFormat)Cycle((int)_settings.Format, d, 3);
            });
            SetupRowAt(root, left, y - stepY * 6, "自定义胜场",
                delegate { return _settings.CustomRoundsToWin.ToString(); },
                delegate(int d)
                {
                    _settings.CustomRoundsToWin =
                        Mathf.Clamp(_settings.CustomRoundsToWin + d, 1, 30);
                    _settings.Format = MatchFormat.Custom;
                });
            SetupRowAt(root, left, y - stepY * 7, "自定义半场",
                delegate { return _settings.CustomRoundsPerHalf.ToString(); },
                delegate(int d)
                {
                    _settings.CustomRoundsPerHalf =
                        Mathf.Clamp(_settings.CustomRoundsPerHalf + d, 1, 30);
                    _settings.Format = MatchFormat.Custom;
                });
            SetupRowAt(root, left, y - stepY * 8, "加时",
                delegate { return _settings.OvertimeEnabled ? "开（领先2）" : "关"; },
                delegate(int d)
                {
                    _settings.OvertimeEnabled = !_settings.OvertimeEnabled;
                });

            SetupRowAt(root, right, y, "购买时间", delegate
            {
                return Seconds(_settings.BuyPhaseSecondsOverride,
                    _defaults.BuySeconds);
            }, delegate(int d)
            {
                _settings.BuyPhaseSecondsOverride = Mathf.Clamp(
                    Current(_settings.BuyPhaseSecondsOverride,
                        _defaults.BuySeconds) + d * 5f, 5f, 90f);
            });
            SetupRowAt(root, right, y - stepY, "半场首回合购买", delegate
            {
                return Seconds(_settings.FirstRoundBuyPhaseSecondsOverride,
                    _defaults.FirstBuySeconds);
            }, delegate(int d)
            {
                _settings.FirstRoundBuyPhaseSecondsOverride = Mathf.Clamp(
                    Current(_settings.FirstRoundBuyPhaseSecondsOverride,
                        _defaults.FirstBuySeconds) + d * 5f, 5f, 120f);
            });
            SetupRowAt(root, right, y - stepY * 2, "回合时间", delegate
            {
                return Seconds(_settings.RoundSecondsOverride,
                    _defaults.RoundSeconds);
            }, delegate(int d)
            {
                _settings.RoundSecondsOverride = Mathf.Clamp(
                    Current(_settings.RoundSecondsOverride,
                        _defaults.RoundSeconds) + d * 10f, 20f, 240f);
            });
            SetupRowAt(root, right, y - stepY * 3, "起始点数", delegate
            {
                return (_settings.StartingCreditsOverride >= 0
                    ? _settings.StartingCreditsOverride
                    : _defaults.StartingCredits).ToString();
            }, delegate(int d)
            {
                int now = _settings.StartingCreditsOverride >= 0
                    ? _settings.StartingCreditsOverride
                    : _defaults.StartingCredits;
                _settings.StartingCreditsOverride =
                    Mathf.Clamp(now + d * 100, 0, 9000);
            });
            SetupRowAt(root, right, y - stepY * 4, "无限点数",
                delegate { return _settings.UnlimitedCredits ? "开" : "关"; },
                delegate(int d)
                {
                    _settings.UnlimitedCredits = !_settings.UnlimitedCredits;
                });
            SetupRowAt(root, right, y - stepY * 5, "击杀奖励",
                delegate { return _settings.DisableKillReward ? "关" : "开"; },
                delegate(int d)
                {
                    _settings.DisableKillReward = !_settings.DisableKillReward;
                });
            SetupRowAt(root, right, y - stepY * 6, "回合结算停顿",
                delegate { return _settings.SkipRoundEndDelay ? "跳过" : "正常"; },
                delegate(int d)
                {
                    _settings.SkipRoundEndDelay = !_settings.SkipRoundEndDelay;
                });
            SetupRowAt(root, right, y - stepY * 7, "友军伤害",
                delegate { return _settings.FriendlyFire ? "开" : "关"; },
                delegate(int d)
                {
                    _settings.FriendlyFire = !_settings.FriendlyFire;
                });
            SetupRowAt(root, right, y - stepY * 8, "种子",
                delegate { return _settings.Seed.ToString(); },
                delegate(int d) { _settings.Seed += d; });

            SetupRowAt(root, left, y - stepY * 9, "队友战术",
                delegate { return TacticalName(_settings.AllyTacticalIndex); },
                delegate(int d)
                {
                    _settings.AllyTacticalIndex =
                        Cycle(_settings.AllyTacticalIndex, d, 6);
                });
            SetupRowAt(root, left, y - stepY * 10, "敌方战术",
                delegate { return TacticalName(_settings.EnemyTacticalIndex); },
                delegate(int d)
                {
                    _settings.EnemyTacticalIndex =
                        Cycle(_settings.EnemyTacticalIndex, d, 6);
                });
            SetupRowAt(root, right, y - stepY * 9, "自适应AI",
                delegate { return _settings.AdaptiveAI ? "开（只记被看到）" : "关"; },
                delegate(int d) { _settings.AdaptiveAI = !_settings.AdaptiveAI; });
            SetupRowAt(root, right, y - stepY * 10, "战术AI",
                delegate { return _settings.TacticalAI ? "开" : "关（阶段3）"; },
                delegate(int d) { _settings.TacticalAI = !_settings.TacticalAI; });

            _setupNote = TextAt(root, "", 19, TextAnchor.MiddleCenter,
                new Vector2(0f, -330f), new Vector2(1400f, 64f));
            _setupNote.color = Muted;
            MakeButton(root, "开始比赛", new Vector2(-180f, -412f),
                new Vector2(320f, 64f), 27, delegate
                {
                    if (_callbacks.StartMatch != null)
                        _callbacks.StartMatch(_settings.AsHumanMatch());
                }, Accent);
            MakeButton(root, "返回", new Vector2(180f, -412f),
                new Vector2(320f, 64f), 24, delegate
                {
                    if (_callbacks.CloseSetup != null)
                        _callbacks.CloseSetup();
                });
        }

        private static float Current(float value, float fallback)
        {
            return value > 0f ? value : fallback;
        }

        private static string Seconds(float value, float fallback)
        {
            return Mathf.RoundToInt(Current(value, fallback)) + " 秒" +
                   (value > 0f ? "" : "（默认）");
        }

        private void SetupRowAt(Transform root, float x, float y, string label,
            Func<string> get, Action<int> step)
        {
            Text name = TextAt(root, label, 22, TextAnchor.MiddleRight,
                new Vector2(x - 190f, y), new Vector2(220f, 44f));
            name.color = Muted;
            MakeButton(root, "‹", new Vector2(x - 52f, y),
                new Vector2(52f, 46f), 28, delegate
                {
                    step(-1);
                    RefreshSetup();
                });
            Text value = TextAt(root, "", 23, TextAnchor.MiddleCenter,
                new Vector2(x + 105f, y), new Vector2(250f, 46f));
            MakeButton(root, "›", new Vector2(x + 262f, y),
                new Vector2(52f, 46f), 28, delegate
                {
                    step(1);
                    RefreshSetup();
                });
            _setupRows.Add(new SetupRow { Value = value, Get = get });
        }

        // ---- buy -----------------------------------------------------------

        public void ShowBuy(MatchBuyData data)
        {
            if (data == null)
                return;
            SetActive(_buyRoot, true);
            _buyTitle.text = "购买 · " + data.ClockLine;
            _buyCredits.text = data.UnlimitedCredits
                ? "无限点数" : data.Credits + " 点";
            _buyMinNext.text = data.MinNextLine;
            _buyTeam.text = data.TeamLine;
            _buyNote.text = string.IsNullOrEmpty(data.GiftHint)
                ? data.Note : data.Note + " · " + data.GiftHint;
            if (_giftSelectLabel != null)
                _giftSelectLabel.text = data.GiftSelectLabel;
            bool selectionValid = false;
            for (int i = 0; i < data.Teammates.Count; i++)
                if (data.Teammates[i].PlayerId == _selectedTeammateId)
                    selectionValid = true;
            if (!selectionValid)
            {
                _selectedTeammateId = -1;
                for (int i = 0; i < data.Teammates.Count; i++)
                    if (data.Teammates[i].NeedsPrimary)
                    {
                        _selectedTeammateId = data.Teammates[i].PlayerId;
                        break;
                    }
                if (_selectedTeammateId < 0 && data.Teammates.Count > 0)
                    _selectedTeammateId = data.Teammates[0].PlayerId;
            }
            for (int i = 0; i < _teammateButtons.Length; i++)
            {
                TeammateButton button = _teammateButtons[i];
                if (button == null) continue;
                if (i >= data.Teammates.Count)
                {
                    button.Root.SetActive(false);
                    button.PlayerId = -1;
                    button.RequestItemId = "";
                    button.RefundableItemId = "";
                    continue;
                }
                BuyTeammateData mate = data.Teammates[i];
                button.Root.SetActive(true);
                // Stable probe/UI-test name (b21 gift click evidence).
                button.Root.name = "teammate-card-" + mate.PlayerId;
                button.PlayerId = mate.PlayerId;
                button.RequestItemId = mate.HasHumanRequest
                    ? mate.RequestItemId : "";
                button.RefundableItemId = mate.RefundableItemId;
                button.Label.text = mate.DisplayName + "  " +
                    mate.Credits + "\n" + mate.WeaponName + " · " +
                    mate.StatusLine;
                // Requesting mates glow amber (click to buy), a
                // refundable gift teal (click to refund), selection
                // accent, everyone else plain.
                button.Back.color = mate.HasHumanRequest
                    ? new Color(0.48f, 0.33f, 0.05f, 1f)
                    : !string.IsNullOrEmpty(mate.RefundableItemId)
                        ? new Color(0.06f, 0.34f, 0.30f, 1f)
                        : mate.PlayerId == _selectedTeammateId
                            ? Accent : ButtonColour;
            }
            _buyNote.color = data.InBuyZone ? Muted : Bad;
            _incomeText.text = data.IncomeText;
            // Column order is presentation, not enum order:
            // sidearm / rifle / sniper / armor (SMG and heavy columns
            // left with the six removed primaries, b19).
            BuyCategory[] columnCats =
            {
                BuyCategory.Sidearm, BuyCategory.Rifle,
                BuyCategory.Sniper, BuyCategory.Armor
            };
            for (int c = 0; c < 4; c++)
            {
                int slot = 0;
                for (int i = 0; i < data.Items.Count && slot < 3; i++)
                {
                    if (data.Items[i].Category != columnCats[c])
                        continue;
                    FillCard(_cards[c, slot++], data.Items[i]);
                }
                for (; slot < 3; slot++)
                    _cards[c, slot].Root.SetActive(false);
            }
        }

        private void FillCard(ShopCard card, BuyItemData item)
        {
            card.Root.SetActive(true);
            card.ItemId = item.ItemId;
            card.Name.text = item.DisplayName +
                (string.IsNullOrEmpty(item.Shortcut)
                    ? "" : "   [" + item.Shortcut + "]");
            card.Detail.text = item.Detail;
            card.Price.text = item.Status == BuyStatus.Refundable
                ? "退款" : item.Price + " 点";
            card.Status.text = item.StatusLine;
            card.Clickable = item.Clickable;
            // Always interactable: a card the human cannot buy for
            // themself (already equipped) must still receive the
            // right-click that buys it for a team-mate. The left-click
            // listener checks Clickable itself.
            card.Button.interactable = true;
            card.Back.color = item.Status == BuyStatus.Refundable
                ? new Color(0.06f, 0.34f, 0.30f, 1f)
                : item.Status == BuyStatus.Equipped
                    ? new Color(0.10f, 0.26f, 0.24f, 1f)
                    : item.Clickable ? ButtonColour
                    : new Color(0.10f, 0.11f, 0.14f, 1f);
            card.Price.color = item.Status == BuyStatus.InsufficientCredits
                ? Bad : Good;
            card.Name.color = item.Clickable ||
                item.Status == BuyStatus.Equipped ? Color.white : Muted;
        }

        public void HideBuy()
        {
            _selectedTeammateId = -1;
            SetActive(_buyRoot, false);
            SetActive(_incomeRoot, false);
        }

        public void ShowIncome(bool shown) { SetActive(_incomeRoot, shown); }

        private void BuildBuy(Transform parent)
        {
            _buyRoot = MakeScreen(parent, "MatchBuy", 0.78f);
            Image panel = MakeImage("Panel", _buyRoot.transform, Panel,
                Vector2.zero, new Vector2(1620f, 900f));
            Transform root = panel.transform;
            _buyTitle = TextAt(root, "购买", 40, TextAnchor.MiddleLeft,
                new Vector2(-430f, 396f), new Vector2(700f, 56f));
            _buyCredits = TextAt(root, "", 40, TextAnchor.MiddleRight,
                new Vector2(520f, 396f), new Vector2(420f, 56f));
            _buyCredits.color = Good;
            _buyMinNext = TextAt(root, "", 21, TextAnchor.MiddleLeft,
                new Vector2(-260f, 338f), new Vector2(1040f, 36f));
            _buyMinNext.color = Muted;
            MakeButton(root, "收益明细", new Vector2(560f, 338f),
                new Vector2(200f, 46f), 21, delegate
                {
                    ShowIncome(!IncomeOpen);
                });
            MakeButton(root, "关闭", new Vector2(730f, 338f),
                new Vector2(120f, 46f), 21, delegate
                {
                    if (_callbacks.CloseBuy != null)
                        _callbacks.CloseBuy();
                });

            string[] columns = { "副武器", "步枪", "狙击", "护甲" };
            for (int c = 0; c < 4; c++)
            {
                float x = -585f + c * 390f;
                Text head = TextAt(root, columns[c], 23,
                    TextAnchor.MiddleCenter, new Vector2(x, 282f),
                    new Vector2(360f, 40f));
                head.color = Muted;
                for (int r = 0; r < 3; r++)
                {
                    ShopCard card = new ShopCard();
                    Image back = MakeImage("Card" + c + "_" + r, root,
                        ButtonColour, new Vector2(x, 180f - r * 168f),
                        new Vector2(360f, 148f));
                    card.Root = back.gameObject;
                    card.Back = back;
                    card.Button = back.gameObject.AddComponent<Button>();
                    card.Button.targetGraphic = back;
                    ShopCard captured = card;
                    card.Button.onClick.AddListener(delegate
                    {
                        if (captured.Clickable &&
                            _callbacks.BuyOrRefund != null &&
                            !string.IsNullOrEmpty(captured.ItemId))
                            _callbacks.BuyOrRefund(captured.ItemId);
                    });
                    ShopCardPointerHandler pointer =
                        back.gameObject.AddComponent<ShopCardPointerHandler>();
                    pointer.Owner = this;
                    pointer.Card = card;
                    card.Name = TextAt(back.transform, "", 23,
                        TextAnchor.MiddleLeft, new Vector2(0f, 46f),
                        new Vector2(344f, 42f));
                    card.Detail = TextAt(back.transform, "", 17,
                        TextAnchor.MiddleLeft, new Vector2(0f, 4f),
                        new Vector2(344f, 36f));
                    card.Detail.color = Muted;
                    card.Price = TextAt(back.transform, "", 22,
                        TextAnchor.MiddleLeft, new Vector2(-86f, -46f),
                        new Vector2(170f, 38f));
                    card.Status = TextAt(back.transform, "", 17,
                        TextAnchor.MiddleRight, new Vector2(86f, -46f),
                        new Vector2(170f, 38f));
                    card.Status.color = Muted;
                    _cards[c, r] = card;
                }
            }
            _giftSelectLabel = TextAt(root, "", 21,
                TextAnchor.MiddleLeft, new Vector2(-690f, -262f),
                new Vector2(180f, 44f));
            _giftSelectLabel.color = Muted;
            for (int i = 0; i < _teammateButtons.Length; i++)
            {
                TeammateButton mate = new TeammateButton();
                float x = -430f + i * 285f;
                Image back = MakeButton(root, "", new Vector2(x, -262f),
                    new Vector2(270f, 52f), 18, delegate { });
                mate.Root = back.gameObject;
                mate.Back = back;
                mate.Label = back.GetComponentInChildren<Text>();
                TeammateButton captured = mate;
                back.GetComponent<Button>().onClick.AddListener(delegate
                {
                    if (captured.PlayerId < 0) return;
                    _selectedTeammateId = captured.PlayerId;
                    // b19: a requesting card buys on click; a
                    // refundable card refunds; a plain card only
                    // selects.
                    string item = !string.IsNullOrEmpty(
                            captured.RequestItemId)
                        ? captured.RequestItemId
                        : captured.RefundableItemId;
                    if (!string.IsNullOrEmpty(item) &&
                        _callbacks.BuyForTeammate != null)
                        _callbacks.BuyForTeammate(item,
                            captured.PlayerId);
                });
                _teammateButtons[i] = mate;
            }
            _buyTeam = TextAt(root, "", 20, TextAnchor.UpperLeft,
                new Vector2(0f, -352f), new Vector2(1500f, 54f));
            _buyTeam.color = Muted;
            _buyNote = TextAt(root, "", 20, TextAnchor.MiddleCenter,
                new Vector2(0f, -412f), new Vector2(1500f, 34f));

            _incomeRoot = MakeImage("Income", _buyRoot.transform, Panel,
                new Vector2(360f, 0f), new Vector2(640f, 700f)).gameObject;
            Text incomeTitle = TextAt(_incomeRoot.transform, "上一回合收益明细",
                30, TextAnchor.MiddleCenter, new Vector2(0f, 300f),
                new Vector2(560f, 48f));
            incomeTitle.color = Good;
            _incomeText = TextAt(_incomeRoot.transform, "", 24,
                TextAnchor.UpperLeft, new Vector2(0f, 10f),
                new Vector2(560f, 520f));
            _incomeText.lineSpacing = 1.35f;
            MakeButton(_incomeRoot.transform, "收起", new Vector2(0f, -300f),
                new Vector2(200f, 50f), 21, delegate { ShowIncome(false); });
        }

        // ---- scoreboard ------------------------------------------------------

        public void ShowScoreboard(MatchScoreboardData data)
        {
            if (data == null)
                return;
            SetActive(_scoreRoot, true);
            _scoreTitle.text = data.Title;
            _scoreHistory.text = data.HistoryText;
            int row = 0;
            for (int team = 0; team < 2 && row < 12; team++)
            {
                FillScoreHeader(row++, team == 0 ? "我方" : "敌方");
                for (int i = 0; i < data.Rows.Count && row < 12; i++)
                {
                    ScoreboardRow r = data.Rows[i];
                    if ((int)r.Team != team)
                        continue;
                    _scoreBacks[row].gameObject.SetActive(true);
                    _scoreBacks[row].color = r.IsHuman
                        ? new Color(0.06f, 0.30f, 0.27f, 0.95f)
                        : PanelSoft;
                    _scoreCells[row, 0].text =
                        (r.Alive ? "" : "✕ ") + r.DisplayName +
                        (r.HasDevice ? "  ◆" : "");
                    _scoreCells[row, 0].color = r.Alive ? Color.white : Muted;
                    _scoreCells[row, 1].text = r.Kills + " / " + r.Deaths +
                        " / " + r.Assists;
                    _scoreCells[row, 2].text =
                        Mathf.RoundToInt(r.Adr).ToString();
                    _scoreCells[row, 3].text = r.FirstKills.ToString();
                    _scoreCells[row, 4].text = r.Credits >= 0
                        ? r.Credits.ToString()
                        : r.RoundStartCredits >= 0
                            ? r.RoundStartCredits + "（开局）" : "—";
                    _scoreCells[row, 5].text = string.IsNullOrEmpty(r.WeaponId)
                        ? "—" : r.WeaponId;
                    _scoreCells[row, 6].text = r.ArmorValue > 0
                        ? (r.ArmorKindValue == 2 ? "重 " : "轻 ") + r.ArmorValue
                        : r.ArmorValue == 0 ? "无" : "—";
                    row++;
                }
            }
            for (; row < 12; row++)
                _scoreBacks[row].gameObject.SetActive(false);
        }

        private void FillScoreHeader(int row, string label)
        {
            _scoreBacks[row].gameObject.SetActive(true);
            _scoreBacks[row].color = new Color(0.05f, 0.07f, 0.10f, 0.95f);
            string[] heads = { label, "K / D / A", "ADR", "首杀", "点数", "武器", "护甲" };
            for (int c = 0; c < 7; c++)
            {
                _scoreCells[row, c].text = heads[c];
                _scoreCells[row, c].color = Muted;
            }
        }

        public void HideScoreboard() { SetActive(_scoreRoot, false); }

        private void BuildScoreboard(Transform parent)
        {
            _scoreRoot = MakeImage("Scoreboard", parent, Panel,
                new Vector2(0f, 20f), new Vector2(1380f, 860f)).gameObject;
            Transform root = _scoreRoot.transform;
            _scoreTitle = TextAt(root, "", 36, TextAnchor.MiddleCenter,
                new Vector2(0f, 384f), new Vector2(1200f, 52f));
            float[] xs = { -500f, -210f, -40f, 80f, 230f, 430f, 590f };
            float[] ws = { 300f, 190f, 110f, 100f, 190f, 190f, 130f };
            for (int r = 0; r < 12; r++)
            {
                _scoreBacks[r] = MakeImage("Row" + r, root, PanelSoft,
                    new Vector2(0f, 316f - r * 50f), new Vector2(1300f, 44f));
                _scoreBacks[r].raycastTarget = false;
                for (int c = 0; c < 7; c++)
                    _scoreCells[r, c] = TextAt(_scoreBacks[r].transform, "",
                        22, c == 0 ? TextAnchor.MiddleLeft
                            : TextAnchor.MiddleCenter,
                        new Vector2(xs[c], 0f), new Vector2(ws[c], 42f));
            }
            _scoreHistory = TextAt(root, "", 20, TextAnchor.UpperLeft,
                new Vector2(0f, -360f), new Vector2(1300f, 110f));
            _scoreHistory.color = Muted;
            _scoreHistory.lineSpacing = 1.3f;
        }

        // ---- results and debug ------------------------------------------------

        public void ShowRoundResult(MatchResultData data)
        {
            if (data == null)
            {
                SetActive(_roundRoot, false);
                return;
            }
            SetActive(_roundRoot, true);
            _roundTitle.text = data.Title;
            _roundTitle.color = data.HumanWon ? Good : Bad;
            _roundLines.text = data.Subtitle + "\n" + data.Lines;
        }

        public void HideRoundResult() { SetActive(_roundRoot, false); }

        public void ShowMatchEnd(MatchResultData data)
        {
            if (data == null)
                return;
            SetActive(_endRoot, true);
            _endTitle.text = data.Title;
            _endTitle.color = data.HumanWon ? Good : Color.white;
            _endSubtitle.text = data.Subtitle;
            _endLines.text = data.Lines;
        }

        public void HideMatchEnd() { SetActive(_endRoot, false); }

        public void ShowDebug(string text)
        {
            SetActive(_debugRoot, true);
            _debugText.text = text;
        }

        public void HideDebug() { SetActive(_debugRoot, false); }

        private void BuildRound(Transform parent)
        {
            Image panel = MakeImage("RoundResult", parent, Panel,
                new Vector2(0f, 250f), new Vector2(760f, 250f));
            panel.raycastTarget = false; // round end still walks
            _roundRoot = panel.gameObject;
            _roundTitle = TextAt(panel.transform, "", 46,
                TextAnchor.MiddleCenter, new Vector2(0f, 72f),
                new Vector2(700f, 64f));
            _roundLines = TextAt(panel.transform, "", 23,
                TextAnchor.UpperCenter, new Vector2(0f, -35f),
                new Vector2(700f, 140f));
            _roundLines.lineSpacing = 1.35f;
        }

        private void BuildEnd(Transform parent)
        {
            _endRoot = MakeScreen(parent, "MatchEnd", 0.90f);
            Image panel = MakeImage("Panel", _endRoot.transform, Panel,
                Vector2.zero, new Vector2(1180f, 900f));
            Transform root = panel.transform;
            _endTitle = TextAt(root, "", 58, TextAnchor.MiddleCenter,
                new Vector2(0f, 372f), new Vector2(1000f, 80f));
            _endSubtitle = TextAt(root, "", 26, TextAnchor.MiddleCenter,
                new Vector2(0f, 308f), new Vector2(1000f, 42f));
            _endSubtitle.color = Muted;
            _endLines = TextAt(root, "", 25, TextAnchor.UpperLeft,
                new Vector2(0f, 10f), new Vector2(1020f, 520f));
            _endLines.lineSpacing = 1.4f;
            MakeButton(root, "再来一场", new Vector2(-190f, -382f),
                new Vector2(320f, 64f), 26, delegate
                {
                    if (_callbacks.RestartMatch != null)
                        _callbacks.RestartMatch();
                }, Accent);
            MakeButton(root, "返回菜单", new Vector2(190f, -382f),
                new Vector2(320f, 64f), 24, delegate
                {
                    if (_callbacks.ExitToMenu != null)
                        _callbacks.ExitToMenu();
                });
        }

        private void BuildDebug(Transform parent)
        {
            Image panel = MakeImage("MatchDebug", parent, Panel,
                new Vector2(-560f, 0f), new Vector2(720f, 980f));
            _debugRoot = panel.gameObject;
            Transform root = panel.transform;
            Text title = TextAt(root, "比赛调试（F8）", 32,
                TextAnchor.MiddleCenter, new Vector2(0f, 440f),
                new Vector2(640f, 50f));
            title.color = new Color(1f, 0.78f, 0.35f, 1f);
            _debugText = TextAt(root, "", 20, TextAnchor.UpperLeft,
                new Vector2(0f, 320f), new Vector2(660f, 190f));
            _debugText.lineSpacing = 1.3f;
            string[,] verbs =
            {
                { "一键安装 A", "plant-a" }, { "一键安装 B", "plant-b" },
                { "一键拆除", "defuse" }, { "一键爆炸", "detonate" },
                { "携带者阵亡", "carrier-died" }, { "结束本阶段", "end-phase" },
                { "强制我方胜", "win-alpha" }, { "强制敌方胜", "win-bravo" },
                { "+3000 点", "credits" }, { "跳到半场", "halftime" },
                { "跳到加时", "overtime" }, { "快速跑完整场", "fast-match" },
                { "传送到敌方出生", "teleport-enemy" },
                { "强制中路交火", "force-fight" },
                { "自己阵亡（观战）", "kill-self" }, { "给我爆能器", "spike-give" },
                { "传送到A安装点", "spike-teleport" }, { "传送到装置", "spike-to-device" },
                { "半径圈开关", "spike-rings" }, { "Stub/真实切换", "spike-stub" },
                { "数字倒计时开关", "spike-numeric" }, { "事件提示开关", "spike-prompts" },
                { "Dockyard演练", "spike-drill" }, { "关闭", "close" }
            };
            for (int i = 0; i < verbs.GetLength(0); i++)
            {
                string verb = verbs[i, 1];
                float x = i % 2 == 0 ? -172f : 172f;
                float y = 200f - (i / 2) * 57f;
                MakeButton(root, verbs[i, 0], new Vector2(x, y),
                    new Vector2(320f, 50f), 20, delegate
                    {
                        if (_callbacks.Debug != null)
                            _callbacks.Debug(verb);
                    });
            }
        }

        // ---- primitives --------------------------------------------------------

        private GameObject MakeScreen(Transform parent, string name, float alpha)
        {
            Image dim = MakeImage(name, parent,
                new Color(0.02f, 0.03f, 0.05f, alpha), Vector2.zero, Vector2.zero);
            dim.raycastTarget = true;
            Stretch(dim.rectTransform);
            return dim.gameObject;
        }

        private Image MakeButton(Transform parent, string label, Vector2 at,
            Vector2 size, int fontSize, Action onClick)
        {
            return MakeButton(parent, label, at, size, fontSize, onClick,
                ButtonColour);
        }

        private Image MakeButton(Transform parent, string label, Vector2 at,
            Vector2 size, int fontSize, Action onClick, Color colour)
        {
            Image image = MakeImage(label + " Button", parent, colour, at, size);
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colours = button.colors;
            colours.normalColor = Color.white;
            colours.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            colours.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            colours.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.7f);
            button.colors = colours;
            if (onClick != null)
                button.onClick.AddListener(delegate { onClick(); });
            Text text = TextAt(image.transform, label, fontSize,
                TextAnchor.MiddleCenter, Vector2.zero, size);
            text.raycastTarget = false;
            return image;
        }

        private Text TextAt(Transform parent, string content, int size,
            TextAnchor anchor, Vector2 at, Vector2 box)
        {
            GameObject go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            Text text = go.AddComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = Color.white;
            text.text = content;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            Place(text.rectTransform, new Vector2(0.5f, 0.5f), at, box);
            return text;
        }

        private static RectTransform MakeRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private Image MakeImage(string name, Transform parent, Color colour,
            Vector2 at, Vector2 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.color = colour;
            Place(image.rectTransform, new Vector2(0.5f, 0.5f), at, size);
            return image;
        }

        private static void Place(RectTransform rect, Vector2 anchor,
            Vector2 at, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = at;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
