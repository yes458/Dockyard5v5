using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The viewmodel viewer: six weapons, every clip each one actually
    /// has, glove colour, socket markers. A plain IMGUI panel on
    /// purpose - it is a workbench, it must work before any canvas is
    /// wired, and it allocates only while it is open.
    ///
    /// Isolated from the 128 Hz game by construction. It opens only from
    /// the menu (the game is paused, combat input is already dead), the
    /// rig runs on unscaled time with its own timers and refuses combat
    /// aim calls, and closing restores the weapon that was out. Nothing
    /// here can reach ammunition, damage, score or the weapon state;
    /// the WeaponData assets are read for names and lengths only.
    /// </summary>
    public sealed class ViewmodelViewer : MonoBehaviour
    {
        [SerializeField] private WeaponViewmodels _viewmodels;
        [SerializeField] private WeaponData[] _weapons;
        [SerializeField] private GameSettings _settings;

        private static readonly string[] FallbackNames =
            { "Vandal", "Phantom", "Operator", "Ghost", "Sheriff", "爪刀" };
        private static readonly ViewmodelAnimationKind[] Kinds =
        {
            ViewmodelAnimationKind.Idle, ViewmodelAnimationKind.Equip,
            ViewmodelAnimationKind.Holster, ViewmodelAnimationKind.Fire,
            ViewmodelAnimationKind.Reload, ViewmodelAnimationKind.ReloadEmpty,
            ViewmodelAnimationKind.Bolt, ViewmodelAnimationKind.Inspect,
            ViewmodelAnimationKind.Ads, ViewmodelAnimationKind.Run,
            ViewmodelAnimationKind.KnifeLight, ViewmodelAnimationKind.KnifeHeavy
        };
        private static readonly string[] KindNames =
        {
            "Idle 呼吸", "Equip 掏出", "Holster 收起", "Fire 开火",
            "Reload 换弹", "ReloadEmpty 空仓", "Bolt 拉栓", "Inspect 检视",
            "ADS 机瞄", "Run 奔跑", "主攻", "重击"
        };
        private static readonly Color[] GloveColours =
        {
            new Color(0.16f, 0.17f, 0.20f), new Color(0.35f, 0.22f, 0.16f),
            new Color(0.14f, 0.25f, 0.30f), new Color(0.38f, 0.20f, 0.42f),
            new Color(0.75f, 0.72f, 0.68f)
        };
        private static readonly string[] GloveNames =
            { "炭黑", "棕", "青灰", "紫", "浅灰" };

        private bool _open;
        private int _weapon;
        private bool _sockets;
        private string _lastClip = "";

        public bool IsOpen { get { return _open; } }

        public void Configure(WeaponViewmodels viewmodels, WeaponData[] weapons,
            GameSettings settings)
        {
            _viewmodels = viewmodels;
            _weapons = weapons;
            _settings = settings;
        }

        public void Open()
        {
            if (_open || _viewmodels == null)
                return;
            _open = true;
            _viewmodels.BeginViewer();
            _weapon = Mathf.Max(0, _viewmodels.ActiveIndex);
            _viewmodels.ShowForViewer(_weapon);
        }

        public void Close()
        {
            if (!_open)
                return;
            _open = false;
            _sockets = false;
            if (_viewmodels != null)
                _viewmodels.EndViewer();
        }

        private WeaponData Data(int index)
        {
            return _weapons != null && index < _weapons.Length
                ? _weapons[index] : null;
        }

        private void OnGUI()
        {
            if (!_open || _viewmodels == null)
                return;
            float width = 330f;
            GUILayout.BeginArea(new Rect(16f, 16f, width, Screen.height - 32f),
                GUI.skin.box);
            GUILayout.Label("武器查看器（与战斗隔离）");
            for (int i = 0; i < 6; i++)
            {
                WeaponData data = Data(i);
                string name = data != null && !string.IsNullOrEmpty(data.DisplayName)
                    ? data.DisplayName : FallbackNames[i];
                if (GUILayout.Button((i == _weapon ? "▶ " : "") + name))
                {
                    _weapon = i;
                    _lastClip = "";
                    _viewmodels.ShowForViewer(i);
                }
            }
            GUILayout.Space(8f);
            WeaponData current = Data(_weapon);
            for (int i = 0; i < Kinds.Length; i++)
            {
                if (!ViewmodelAnimationLogic.Has(_weapon, Kinds[i], current))
                    continue;
                float seconds = ViewmodelAnimationLogic.Duration(Kinds[i],
                    current, _viewmodels.Tuning);
                string label = seconds > 0f
                    ? KindNames[i] + "  " + seconds.ToString("0.00") + "s"
                    : KindNames[i];
                if (GUILayout.Button(label))
                {
                    _lastClip = label;
                    if (Kinds[i] == ViewmodelAnimationKind.Idle)
                        _viewmodels.ShowForViewer(_weapon);
                    else
                        _viewmodels.PlayViewerAnimation(Kinds[i]);
                }
            }
            GUILayout.Space(8f);
            GUILayout.Label("手套颜色");
            GUILayout.BeginHorizontal();
            for (int i = 0; i < GloveColours.Length; i++)
                if (GUILayout.Button(GloveNames[i]))
                    _viewmodels.SetGloveColour(GloveColours[i]);
            GUILayout.EndHorizontal();
            bool sockets = GUILayout.Toggle(_sockets,
                "显示挂点 Muzzle/EjectionPort/MagazineSocket/Grip/Foregrip/ADSPoint");
            if (sockets != _sockets)
            {
                _sockets = sockets;
                _viewmodels.SetSocketsVisible(sockets);
            }
            if (_sockets)
                for (int i = 0; i < WeaponViewmodels.SocketNames.Length; i++)
                    GUILayout.Label("  " + WeaponViewmodels.SocketNames[i] +
                        (_viewmodels.Socket(_weapon, i) != null ? " ✓" : " 缺"));
            if (_settings != null)
            {
                bool emission = GUILayout.Toggle(_settings.ViewmodelEmissionEnabled,
                    "武器发光");
                if (emission != _settings.ViewmodelEmissionEnabled)
                    _settings.SetViewmodelEmission(emission);
                bool theme = GUILayout.Toggle(_settings.ViewmodelThemeEffectsEnabled,
                    "主题特效");
                if (theme != _settings.ViewmodelThemeEffectsEnabled)
                    _settings.SetViewmodelThemeEffects(theme);
            }
            if (_lastClip.Length > 0)
                GUILayout.Label("正在播：" + _lastClip);
            GUILayout.Space(8f);
            if (GUILayout.Button("关闭"))
                Close();
            GUILayout.EndArea();
        }
    }
}
