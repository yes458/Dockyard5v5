using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using FpsTraining.Stage5;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>
    /// The bot range panel, opened from the mode menu: count,
    /// distance (the seven stations plus a stepper), difficulty
    /// including custom and random, weapon including the knife and
    /// random, behaviour including the all-behaviours test field,
    /// health, armour, respawn, fire, invulnerable, outline,
    /// hearing, the statistics filter, the seed, the four skill
    /// overrides, one-click reset and three named preset slots.
    ///
    /// Its own canvas over the HUD's, built once and hidden; rows are
    /// label, minus, value, plus, and every change saves the run to
    /// PlayerPrefs so the panel reopens where it was left.
    /// </summary>
    public sealed class BotSettingsUi : MonoBehaviour
    {
        private static readonly Color PanelColour = new Color(0.10f, 0.12f, 0.16f, 1f);
        private static readonly Color ButtonColour = new Color(0.16f, 0.20f, 0.26f, 1f);
        private static readonly Color AccentColour = new Color(0.05f, 0.55f, 0.52f, 1f);
        private static readonly Color MutedText = new Color(1f, 1f, 1f, 0.65f);
        private static readonly float[] Distances = { 5f, 10f, 15f, 20f, 30f, 40f, 50f };
        private static readonly string[] Difficulties =
            { "Easy", "Medium", "Hard", "Expert", "自定义", "随机",
            "Master", "Apex" };
        private static readonly string[] Weapons =
            { "Vandal", "Phantom", "Operator", "Ghost", "Sheriff", "刀", "随机" };
        private static readonly string[] Behaviors =
        {
            "站立", "平移急停", "反击", "峰窥·大拉", "峰窥·肩膀", "峰窥·抖动",
            "峰窥·架角", "冲锋", "1v1 走位", "全行为测试"
        };
        private static readonly string[] Armors = { "无甲", "轻甲 25", "重甲 50" };
        private static readonly string[] Filters =
            { "全部命中", "只统计爆头", "只统计身体" };

        [SerializeField] private ModeManager _modes;

        private Font _font;
        private GameObject _root;
        private Text _status;
        private BotRunSettings _run;
        private int _slot = 1;
        private readonly List<Action> _refreshers = new List<Action>();

        public bool IsOpen { get { return _root != null && _root.activeSelf; } }
        public BotRunSettings Run { get { return _run; } }

        public void Configure(ModeManager modes)
        {
            _modes = modes;
        }

        private int Capacity
        {
            get
            {
                return _modes != null && _modes.BotConfiguration != null
                    ? _modes.BotConfiguration.PoolCapacity : 50;
            }
        }

        private void Awake()
        {
            _font = UiFont.Load();
            _run = BotSettingsStore.Load(Capacity);
            Build();
            _root.SetActive(false);
        }

        public void Open()
        {
            _run = BotSettingsStore.Load(Capacity);
            _root.SetActive(true);
            Refresh();
            SetStatus("Bot 与你同枪同散布同后坐力 · 反应下限 0.18 秒 · 不透视");
        }

        public void Close()
        {
            BotSettingsStore.Save(_run);
            _root.SetActive(false);
        }

        private void Update()
        {
            if (IsOpen && Keyboard.current != null &&
                Keyboard.current.escapeKey.wasPressedThisFrame)
                Close();
        }

        private void Refresh()
        {
            _run.Normalize(Capacity);
            for (int i = 0; i < _refreshers.Count; i++)
                _refreshers[i]();
        }

        private void Changed()
        {
            Refresh();
            BotSettingsStore.Save(_run);
        }

        private void SetStatus(string text)
        {
            if (_status != null)
                _status.text = text;
        }

        // ---- layout -------------------------------------------------------

        private void Build()
        {
            GameObject canvasGo = new GameObject("Bot Settings Canvas");
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            Stage5.Ui5.RegisterScaler(scaler); // stage 5: one scaler rule
            canvasGo.AddComponent<GraphicRaycaster>();

            Image dim = MakeImage("BotSettings", canvasGo.transform,
                new Color(0.02f, 0.03f, 0.05f, 0.9f), Vector2.zero, Vector2.zero);
            dim.raycastTarget = true;
            RectTransform dimRect = dim.rectTransform;
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = Vector2.zero;
            dimRect.offsetMax = Vector2.zero;
            _root = dim.gameObject;

            Image panel = MakeImage("Panel", _root.transform, PanelColour,
                Vector2.zero, new Vector2(1560f, 960f));
            panel.raycastTarget = true;
            Transform root = panel.transform;
            Text title = MakeText("Title", root, "Bot 靶场", 40,
                TextAnchor.MiddleLeft);
            Place(title.rectTransform, new Vector2(-560f, 424f),
                new Vector2(400f, 56f));
            Text sub = MakeText("Sub", root,
                "同 WeaponData · 同散布后坐力 · 移动不准急停才准 · 路点图走位（不是 NavMesh）",
                19, TextAnchor.MiddleLeft);
            sub.color = MutedText;
            Place(sub.rectTransform, new Vector2(-260f, 376f),
                new Vector2(1000f, 32f));

            float left = -400f;
            float right = 400f;
            float y = 310f;
            float step = 62f;
            Row(root, "数量", left, y,
                delegate { return _run.count + " 个"; },
                delegate(int d) { _run.count += d; });
            Row(root, "难度", right, y,
                delegate { return Difficulties[_run.difficulty]; },
                delegate(int d)
                {
                    _run.difficulty = Wrap(_run.difficulty + d, Difficulties.Length);
                });
            y -= step;
            Row(root, "距离", left, y,
                delegate { return string.Format("{0:0} 米", _run.distanceMetres); },
                delegate(int d) { _run.distanceMetres = NextDistance(d); });
            Row(root, "武器", right, y,
                delegate { return Weapons[_run.weapon]; },
                delegate(int d) { _run.weapon = Wrap(_run.weapon + d, Weapons.Length); });
            y -= step;
            Row(root, "距离微调", left, y,
                delegate { return string.Format("{0:0} 米（自定义）", _run.distanceMetres); },
                delegate(int d) { _run.distanceMetres += d; });
            Row(root, "行为", right, y,
                delegate { return Behaviors[_run.behavior]; },
                delegate(int d)
                {
                    _run.behavior = Wrap(_run.behavior + d, Behaviors.Length);
                });
            y -= step;
            Row(root, "生命", left, y,
                delegate { return string.Format("{0:0}", _run.health); },
                delegate(int d) { _run.health += d * 25f; });
            Row(root, "护甲", right, y,
                delegate { return Armors[_run.armorTier]; },
                delegate(int d) { _run.armorTier = Wrap(_run.armorTier + d, Armors.Length); });
            y -= step;
            Row(root, "重生", left, y,
                delegate { return string.Format("{0:0.0} 秒", _run.respawnSeconds); },
                delegate(int d) { _run.respawnSeconds += d * 0.5f; });
            Row(root, "统计", right, y,
                delegate { return Filters[_run.statFilter]; },
                delegate(int d)
                {
                    _run.statFilter = Wrap(_run.statFilter + d, Filters.Length);
                });
            y -= step;
            Row(root, "开火", left, y,
                delegate { return _run.firingEnabled ? "开" : "关（只练枪）"; },
                delegate(int d) { _run.firingEnabled = !_run.firingEnabled; });
            Row(root, "无敌靶", right, y,
                delegate { return _run.invulnerable ? "开" : "关"; },
                delegate(int d) { _run.invulnerable = !_run.invulnerable; });
            y -= step;
            Row(root, "红色描边", left, y,
                delegate { return _run.outline ? "开" : "关"; },
                delegate(int d) { _run.outline = !_run.outline; });
            Row(root, "听觉", right, y,
                delegate { return _run.hearing ? "开（静步听不见）" : "关"; },
                delegate(int d) { _run.hearing = !_run.hearing; });
            y -= step;
            Row(root, "种子", left, y,
                delegate { return _run.seed.ToString(); },
                delegate(int d) { _run.seed += d; });
            Row(root, "预设槽", right, y,
                delegate { return "预设 " + _slot; },
                delegate(int d) { _slot = Wrap(_slot - 1 + d, 3) + 1; });
            y -= step;
            Text overrides = MakeText("Overrides", root,
                "覆盖预设（「预设」= 不覆盖，点 + 开始改）", 19, TextAnchor.MiddleLeft);
            overrides.color = MutedText;
            Place(overrides.rectTransform, new Vector2(-400f, y + 8f),
                new Vector2(700f, 30f));
            y -= 44f;
            Row(root, "反应覆盖", left, y,
                delegate
                {
                    return _run.reactionOverride < 0f ? "预设"
                        : string.Format("{0:0.00} 秒", _run.reactionOverride);
                },
                delegate(int d)
                {
                    _run.reactionOverride = Override(_run.reactionOverride,
                        0.35f, d * 0.02f, 0.18f);
                });
            Row(root, "转向覆盖", right, y,
                delegate
                {
                    return _run.turnOverride < 0f ? "预设"
                        : string.Format("{0:0} 度/秒", _run.turnOverride);
                },
                delegate(int d)
                {
                    _run.turnOverride = Override(_run.turnOverride, 280f,
                        d * 20f, 30f);
                });
            y -= step;
            Row(root, "噪声覆盖", left, y,
                delegate
                {
                    return _run.noiseOverride < 0f ? "预设"
                        : string.Format("{0:0.00} 度", _run.noiseOverride);
                },
                delegate(int d)
                {
                    _run.noiseOverride = Override(_run.noiseOverride, 1.5f,
                        d * 0.1f, 0f);
                });
            Row(root, "爆头倾向", right, y,
                delegate
                {
                    return _run.headOverride < 0f ? "预设"
                        : string.Format("{0:0}%", _run.headOverride * 100f);
                },
                delegate(int d)
                {
                    _run.headOverride = Override(_run.headOverride, 0.2f,
                        d * 0.05f, 0f);
                });

            _status = MakeText("Status", root, "", 19, TextAnchor.MiddleCenter);
            _status.color = new Color(1f, 0.82f, 0.4f);
            Place(_status.rectTransform, new Vector2(0f, -356f),
                new Vector2(1400f, 32f));

            MakeButton(root, "开始", new Vector2(-620f, -424f),
                new Vector2(200f, 60f), AccentColour, delegate { StartRun(false); });
            MakeButton(root, "全行为测试", new Vector2(-400f, -424f),
                new Vector2(210f, 60f), ButtonColour, delegate { StartRun(true); });
            MakeButton(root, "保存预设", new Vector2(-180f, -424f),
                new Vector2(190f, 60f), ButtonColour, SaveSlot);
            MakeButton(root, "读取预设", new Vector2(20f, -424f),
                new Vector2(190f, 60f), ButtonColour, LoadSlot);
            MakeButton(root, "换种子", new Vector2(220f, -424f),
                new Vector2(170f, 60f), ButtonColour, delegate
                {
                    _run.seed = Environment.TickCount & 0x7FFFFFFF;
                    Changed();
                });
            MakeButton(root, "一键重置", new Vector2(420f, -424f),
                new Vector2(190f, 60f), ButtonColour, delegate
                {
                    _run = new BotRunSettings();
                    Changed();
                    SetStatus("已重置为默认：5 个 Medium 平移 Bot，20 米");
                });
            MakeButton(root, "返回", new Vector2(640f, -424f),
                new Vector2(180f, 60f), ButtonColour, Close);
        }

        // Not Start: Unity reserves that name and logged a script
        // error in the first real launch of this round.
        private void StartRun(bool testAll)
        {
            if (testAll)
                _run.behavior = BotRunSettings.BehaviorTestAll;
            BotSettingsStore.Save(_run);
            _root.SetActive(false);
            if (_modes != null)
                _modes.StartBotRange(_run);
        }

        private void SaveSlot()
        {
            bool ok = BotSettingsStore.SavePreset("预设 " + _slot, _run,
                Capacity);
            SetStatus(ok ? "已保存到预设 " + _slot : "预设保存失败");
        }

        private void LoadSlot()
        {
            BotPresetFile file = BotSettingsStore.LoadPresets(Capacity);
            for (int i = 0; i < file.presets.Count; i++)
            {
                if (file.presets[i].name == "预设 " + _slot)
                {
                    _run = file.presets[i].settings.Clone();
                    Changed();
                    SetStatus("已读取预设 " + _slot);
                    return;
                }
            }
            SetStatus("预设 " + _slot + " 是空的，先保存");
        }

        private float NextDistance(int direction)
        {
            if (direction > 0)
            {
                for (int i = 0; i < Distances.Length; i++)
                    if (Distances[i] > _run.distanceMetres + 0.01f)
                        return Distances[i];
                return Distances[0];
            }
            for (int i = Distances.Length - 1; i >= 0; i--)
                if (Distances[i] < _run.distanceMetres - 0.01f)
                    return Distances[i];
            return Distances[Distances.Length - 1];
        }

        private static int Wrap(int value, int count)
        {
            int wrapped = value % count;
            return wrapped < 0 ? wrapped + count : wrapped;
        }

        /// <summary>An override stepper: -1 is the preset, the first
        /// step lands on a sane value, stepping under the floor goes
        /// back to the preset.</summary>
        private static float Override(float current, float start, float delta,
            float floor)
        {
            if (current < 0f)
                return delta > 0f ? start : -1f;
            float next = current + delta;
            return next < floor - 0.0001f ? -1f : next;
        }

        // ---- widgets --------------------------------------------------------

        private void Row(Transform root, string label, float x, float y,
            Func<string> value, Action<int> step)
        {
            Text name = MakeText(label, root, label, 22, TextAnchor.MiddleRight);
            Place(name.rectTransform, new Vector2(x - 190f, y),
                new Vector2(170f, 40f));
            MakeButton(root, "−", new Vector2(x - 70f, y), new Vector2(56f, 48f),
                ButtonColour, delegate { step(-1); Changed(); });
            Text shown = MakeText(label + "Value", root, "", 22,
                TextAnchor.MiddleCenter);
            Place(shown.rectTransform, new Vector2(x + 70f, y),
                new Vector2(220f, 40f));
            MakeButton(root, "+", new Vector2(x + 210f, y), new Vector2(56f, 48f),
                ButtonColour, delegate { step(1); Changed(); });
            _refreshers.Add(delegate { shown.text = value(); });
        }

        private static void Place(RectTransform rect, Vector2 position,
            Vector2 size)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private Image MakeImage(string name, Transform parent, Color color,
            Vector2 position, Vector2 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.color = color;
            Place(image.rectTransform, position, size);
            return image;
        }

        private Text MakeText(string name, Transform parent, string content,
            int fontSize, TextAnchor anchor)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Text text = go.AddComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = fontSize;
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        private void MakeButton(Transform parent, string label, Vector2 position,
            Vector2 size, Color color, Action onClick)
        {
            Image image = MakeImage(label, parent, color, position, size);
            image.raycastTarget = true;
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(delegate
            {
                AudioBus5.UiClick(); // stage 5D
                onClick();
            });
            Text text = MakeText(label + "Text", image.transform, label, 22,
                TextAnchor.MiddleCenter);
            RectTransform rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
