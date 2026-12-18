using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>
    /// The spread/recoil calibration wall: a plain gridded wall far east
    /// of every arena, entered from the mode menu's calibration button.
    /// It rides on a range session (no armed bots, no player health, the
    /// targets all 400 m away) rather than a seventh scored mode, so
    /// history, difficulty and the mode registry keep their six modes and
    /// nothing here can be shot back by.
    ///
    /// Fixed firing points at 5 / 10 / 20 m from the wall face, every gun
    /// shot recorded from the weapon's shot ring for as many magazines as
    /// the player cares to spray, and one key exports the lot as CSV plus
    /// a scatter PNG under persistentDataPath/Calibration. The same panel
    /// carries the pull-down assist switch, the yaw flip, pattern JSON
    /// export/import and a reseed, because calibration is one loop:
    /// spray, look, edit the asset or the JSON, spray again. The firing
    /// path reads the asset's arrays on every shot, so an Inspector edit
    /// in Play mode or a JSON import lands on the next shot.
    ///
    /// Tool keys are fixed (F5-F9, H, Y, J, U, N, T) and only read while
    /// the wall is active and play is running; none of them is a default
    /// binding, but a player who rebinds a game action onto one will do
    /// both things at the wall.
    /// </summary>
    public sealed class CalibrationWall : MonoBehaviour
    {
        public static readonly Vector3 WallCentre = new Vector3(400f, 1.62f, 20f);
        public const float WallHalfWidth = 7f;
        public const float WallTop = 7.5f;

        [SerializeField] private ModeManager _modes;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private FirstPersonCamera _look;
        [SerializeField] private WeaponController _weapons;
        [SerializeField] private GameSettings _settings;

        private struct Entry
        {
            public ShotEvent Shot;
            public float NominalDistance;
            public bool OnWall;
        }

        private readonly List<Entry> _entries = new List<Entry>(256);
        private bool _active;
        private float _distance = 10f;
        private long _cursor;
        private string _status = "";
        private GameObject _panelRoot;
        private Text _panelText;
        private float _panelTimer;

        public bool IsActive { get { return _active; } }
        public float Distance { get { return _distance; } }
        public int RecordedShots { get { return _entries.Count; } }

        public static string ExportDirectory
        {
            get { return Path.Combine(Application.persistentDataPath, "Calibration"); }
        }

        public void Configure(ModeManager modes, PlayerMotor motor,
            FirstPersonCamera look, WeaponController weapons, GameSettings settings)
        {
            _modes = modes;
            _motor = motor;
            _look = look;
            _weapons = weapons;
            _settings = settings;
        }

        private void Awake()
        {
            BuildWall();
            BuildPanel();
            _panelRoot.SetActive(false);
        }

        /// <summary>Menu button: start a range session and stand the
        /// player at the 10 m point, facing the wall centre.</summary>
        public void Enter()
        {
            if (_modes.Phase == ModePhase.Menu || _modes.Phase == ModePhase.Results)
                _modes.StartMode(TrainingModeId.Range);
            _active = true;
            _entries.Clear();
            _cursor = _weapons.ShotEvents.LatestSequence;
            _status = "已记录 0 发";
            GoTo(10f, false);
        }

        private void GoTo(float distance, bool clear)
        {
            _distance = distance;
            if (clear)
            {
                _entries.Clear();
                _status = "距离已换，旧记录清空";
            }
            _motor.Teleport(new Vector3(WallCentre.x, 0.05f, WallCentre.z - distance));
            _look.SetView(0f, 0f);
            _cursor = _weapons.ShotEvents.LatestSequence;
        }

        private void Update()
        {
            if (!_active)
                return;
            // Leaving by any door - menu, results, a restart that put the
            // player back in the range - ends the wall without a flag for
            // every button to remember.
            if (_modes.Phase == ModePhase.Menu || _modes.Phase == ModePhase.Results ||
                _motor.transform.position.x < WallCentre.x - 50f)
            {
                _active = false;
                _panelRoot.SetActive(false);
                return;
            }
            bool playing = _modes.Phase == ModePhase.Playing;
            if (_panelRoot.activeSelf != playing)
                _panelRoot.SetActive(playing);
            if (!playing)
                return;

            DrainShots();
            ReadKeys();

            _panelTimer -= Time.unscaledDeltaTime;
            if (_panelTimer <= 0f)
            {
                _panelTimer = 0.1f; // 10 Hz text, like the rest of the HUD
                _panelText.text = PanelLines();
            }
        }

        private void DrainShots()
        {
            ShotEventBuffer shots = _weapons.ShotEvents;
            while (_cursor < shots.LatestSequence)
            {
                _cursor++;
                ShotEvent shot;
                if (!shots.TryGet(_cursor, out shot))
                    continue;
                bool onWall = shot.HasHit &&
                    Mathf.Abs(shot.Point.z - WallCentre.z) < 0.05f &&
                    Mathf.Abs(shot.Point.x - WallCentre.x) <= WallHalfWidth &&
                    shot.Point.y <= WallTop;
                _entries.Add(new Entry
                {
                    Shot = shot,
                    NominalDistance = _distance,
                    OnWall = onWall
                });
            }
        }

        private void ReadKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || GameState.ControlsLocked)
                return;
            if (keyboard.f5Key.wasPressedThisFrame) GoTo(5f, true);
            else if (keyboard.f6Key.wasPressedThisFrame) GoTo(10f, true);
            else if (keyboard.f7Key.wasPressedThisFrame) GoTo(20f, true);
            else if (keyboard.f8Key.wasPressedThisFrame) ExportSpray();
            else if (keyboard.f9Key.wasPressedThisFrame)
            {
                _entries.Clear();
                _status = "记录已清空";
            }
            else if (keyboard.hKey.wasPressedThisFrame)
            {
                _settings.SetRecoilAssist(!_settings.RecoilAssistEnabled);
                _settings.Save();
                _status = _settings.RecoilAssistEnabled ? "压枪辅助：开" : "压枪辅助：关";
            }
            else if (keyboard.tKey.wasPressedThisFrame)
            {
                _settings.SetSpreadDebugPanel(!_settings.SpreadDebugPanelEnabled);
                _settings.Save();
                _status = _settings.SpreadDebugPanelEnabled ? "散布调试面板：开" : "散布调试面板：关";
            }
            else if (keyboard.yKey.wasPressedThisFrame)
            {
                WeaponData weapon = _weapons.Current;
                weapon.FlipRecoilYaw = !weapon.FlipRecoilYaw;
                _status = weapon.DisplayName + " yaw 翻转：" +
                    (weapon.FlipRecoilYaw ? "开" : "关") + "（下一发生效）";
            }
            else if (keyboard.jKey.wasPressedThisFrame) ExportPattern();
            else if (keyboard.uKey.wasPressedThisFrame) ImportPattern();
            else if (keyboard.nKey.wasPressedThisFrame)
            {
                _weapons.ReseedSpread(_settings.SpreadSeed);
                _status = "散布种子已重置为 " + _settings.SpreadSeed;
            }
        }

        private string PanelLines()
        {
            int onWall = 0;
            for (int i = 0; i < _entries.Count; i++)
                if (_entries[i].OnWall) onWall++;
            return string.Format(
                "校准靶墙 · {0:0} 米 · {1}\n已记录 {2} 发（上墙 {3}）· 种子 {4}\n" +
                "F5/F6/F7  5/10/20 米（换距离清空）\n" +
                "F8 导出 CSV+散点图 · F9 清空\n" +
                "H 压枪辅助 · T 散布面板 · Y yaw 翻转\n" +
                "J 导出 pattern JSON · U 导入 · N 重置种子\n{5}",
                _distance, _weapons.Current.DisplayName, _entries.Count, onWall,
                _settings.SpreadSeed, _status);
        }

        // ---- Export / import ------------------------------------------------

        private void ExportSpray()
        {
            if (_entries.Count == 0)
            {
                _status = "还没开枪，没有可导出的记录";
                return;
            }
            try
            {
                Directory.CreateDirectory(ExportDirectory);
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss",
                    CultureInfo.InvariantCulture);
                string baseName = string.Format("spray-{0}-{1:0}m-{2}",
                    _weapons.Current.DisplayName, _distance, stamp);
                string csvPath = Path.Combine(ExportDirectory, baseName + ".csv");
                string pngPath = Path.Combine(ExportDirectory, baseName + ".png");
                File.WriteAllText(csvPath, BuildCsv());
                File.WriteAllBytes(pngPath, BuildScatterPng());
                _status = "已导出 " + _entries.Count + " 发：\n" + csvPath +
                    "\n" + pngPath;
            }
            catch (Exception exception)
            {
                _status = "导出失败：" + exception.Message;
            }
        }

        private string BuildCsv()
        {
            StringBuilder text = new StringBuilder();
            text.Append("index,weapon,nominalDistanceM,burstIndex,baseDeg," +
                "movementDeg,sprayDeg,totalDeg,offsetXDeg,offsetYDeg," +
                "recoilYawDeg,recoilPitchDeg,onWall,xFromCentreM," +
                "yFromCentreM,zone,aiming,time\n");
            CultureInfo inv = CultureInfo.InvariantCulture;
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                ShotEvent s = e.Shot;
                text.Append(string.Format(inv,
                    "{0},{1},{2:0.##},{3},{4:0.####},{5:0.####},{6:0.####}," +
                    "{7:0.####},{8:0.####},{9:0.####},{10:0.####},{11:0.####}," +
                    "{12},{13:0.####},{14:0.####},{15},{16},{17:0.###}\n",
                    i + 1, s.WeaponName, e.NominalDistance, s.BurstIndex,
                    s.BaseSpread, s.MovementSpread, s.SpraySpread,
                    s.SpreadDegrees, s.SpreadOffset.x, s.SpreadOffset.y,
                    s.RecoilOffset.x, s.RecoilOffset.y, e.OnWall ? 1 : 0,
                    s.Point.x - WallCentre.x, s.Point.y - WallCentre.y,
                    s.Zone, s.Aiming ? 1 : 0, s.Time));
            }
            return text.ToString();
        }

        /// <summary>Wall hits as a scatter: half-metre grid, centre cross,
        /// the training head's 0.34 x 0.36 m box, one dot per hole,
        /// coloured from green (first shot of a burst) to red (deep in a
        /// spray). Extent grows to hold the holes, never crops them.</summary>
        private byte[] BuildScatterPng()
        {
            const int width = 1024;
            const int height = 768;
            float halfX = 2f;
            float minY = -1.5f;
            float maxY = 2.5f;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (!_entries[i].OnWall) continue;
                Vector3 p = _entries[i].Shot.Point;
                halfX = Mathf.Max(halfX, Mathf.Abs(p.x - WallCentre.x) * 1.15f);
                minY = Mathf.Min(minY, (p.y - WallCentre.y) * 1.15f);
                maxY = Mathf.Max(maxY, (p.y - WallCentre.y) * 1.15f);
            }
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            Color background = new Color(0.92f, 0.92f, 0.90f);
            Color grid = new Color(0.75f, 0.75f, 0.73f);
            Color axis = new Color(0.25f, 0.25f, 0.28f);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    texture.SetPixel(x, y, background);

            Func<float, int> px = delegate(float metres)
            {
                return Mathf.RoundToInt((metres + halfX) / (2f * halfX) * (width - 1));
            };
            Func<float, int> py = delegate(float metres)
            {
                return Mathf.RoundToInt((metres - minY) / (maxY - minY) * (height - 1));
            };
            for (float m = -Mathf.Floor(halfX * 2f) * 0.5f; m <= halfX; m += 0.5f)
                DrawLine(texture, px(m), 0, px(m), height - 1, Mathf.Abs(m) < 0.01f ? axis : grid);
            for (float m = Mathf.Ceil(minY * 2f) * 0.5f; m <= maxY; m += 0.5f)
                DrawLine(texture, 0, py(m), width - 1, py(m), Mathf.Abs(m) < 0.01f ? axis : grid);
            // Head box, the hitbox the game actually wears.
            Color head = new Color(0.75f, 0.15f, 0.15f);
            int hx0 = px(-HumanoidHitboxes.HeadSize.x * 0.5f);
            int hx1 = px(HumanoidHitboxes.HeadSize.x * 0.5f);
            int hy0 = py(-HumanoidHitboxes.HeadSize.y * 0.5f);
            int hy1 = py(HumanoidHitboxes.HeadSize.y * 0.5f);
            DrawLine(texture, hx0, hy0, hx1, hy0, head);
            DrawLine(texture, hx0, hy1, hx1, hy1, head);
            DrawLine(texture, hx0, hy0, hx0, hy1, head);
            DrawLine(texture, hx1, hy0, hx1, hy1, head);

            for (int i = 0; i < _entries.Count; i++)
            {
                if (!_entries[i].OnWall) continue;
                ShotEvent s = _entries[i].Shot;
                float t = Mathf.Clamp01(s.BurstIndex / 15f);
                Color dot = Color.Lerp(new Color(0.05f, 0.55f, 0.20f),
                    new Color(0.85f, 0.10f, 0.10f), t);
                int cx = px(s.Point.x - WallCentre.x);
                int cy = py(s.Point.y - WallCentre.y);
                for (int y = -4; y <= 4; y++)
                    for (int x = -4; x <= 4; x++)
                        if (x * x + y * y <= 16)
                            Set(texture, cx + x, cy + y, dot);
            }
            texture.Apply();
            byte[] png = texture.EncodeToPNG();
            Destroy(texture);
            return png;
        }

        private static void Set(Texture2D texture, int x, int y, Color colour)
        {
            if (x >= 0 && y >= 0 && x < texture.width && y < texture.height)
                texture.SetPixel(x, y, colour);
        }

        private static void DrawLine(Texture2D texture, int x0, int y0,
            int x1, int y1, Color colour)
        {
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
            for (int i = 0; i <= steps; i++)
            {
                float t = steps == 0 ? 0f : i / (float)steps;
                Set(texture, Mathf.RoundToInt(Mathf.Lerp(x0, x1, t)),
                    Mathf.RoundToInt(Mathf.Lerp(y0, y1, t)), colour);
            }
        }

        private string PatternPath
        {
            get
            {
                return Path.Combine(ExportDirectory,
                    _weapons.Current.DisplayName + "-pattern.json");
            }
        }

        private void ExportPattern()
        {
            try
            {
                Directory.CreateDirectory(ExportDirectory);
                File.WriteAllText(PatternPath, RecoilPatternJson.Export(_weapons.Current));
                _status = "pattern 已导出：\n" + PatternPath;
            }
            catch (Exception exception)
            {
                _status = "pattern 导出失败：" + exception.Message;
            }
        }

        private void ImportPattern()
        {
            try
            {
                if (!File.Exists(PatternPath))
                {
                    _status = "没有可导入的文件（先按 J 导出）：\n" + PatternPath;
                    return;
                }
                bool ok = RecoilPatternJson.Import(_weapons.Current,
                    File.ReadAllText(PatternPath));
                _status = ok
                    ? _weapons.Current.DisplayName + " pattern 已导入，下一发生效"
                    : "导入被拒：武器不符、为空或数字不合法，pattern 未改";
            }
            catch (Exception exception)
            {
                _status = "pattern 导入失败：" + exception.Message;
            }
        }

        // ---- Geometry and panel ----------------------------------------------

        private static Material Unlit(Color colour)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            Material material = new Material(shader);
            material.SetColor("_BaseColor", colour);
            return material;
        }

        private GameObject Box(string name, Vector3 centre, Vector3 size,
            Material material, bool collider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.position = centre;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            if (!collider)
                Destroy(go.GetComponent<Collider>());
            return go;
        }

        private void BuildWall()
        {
            Material floor = Unlit(new Color(0.45f, 0.46f, 0.44f));
            Material wall = Unlit(new Color(0.88f, 0.88f, 0.85f));
            Material line = Unlit(new Color(0.55f, 0.56f, 0.58f));
            Material axis = Unlit(new Color(0.15f, 0.16f, 0.20f));
            Material red = Unlit(new Color(0.75f, 0.15f, 0.15f));
            Material pad = Unlit(new Color(0.05f, 0.45f, 0.42f));

            Box("CalibrationFloor",
                new Vector3(WallCentre.x, -0.25f, WallCentre.z - 14f),
                new Vector3(24f, 0.5f, 36f), floor, true);
            // The face the shots are judged against is z = WallCentre.z.
            Box("CalibrationWallFace",
                new Vector3(WallCentre.x, WallTop * 0.5f - 0.25f, WallCentre.z + 0.15f),
                new Vector3(WallHalfWidth * 2f, WallTop + 0.5f, 0.3f), wall, true);
            // Half-metre grid and axes, visual only: a collider on a line
            // would put the hole a centimetre in front of the wall.
            for (float x = -WallHalfWidth; x <= WallHalfWidth + 0.01f; x += 0.5f)
                Box("GridV", new Vector3(WallCentre.x + x, WallTop * 0.5f,
                        WallCentre.z - 0.01f),
                    new Vector3(Mathf.Abs(x) < 0.01f ? 0.03f : 0.012f, WallTop, 0.01f),
                    Mathf.Abs(x) < 0.01f ? axis : line, false);
            for (float y = 0f; y <= WallTop + 0.01f; y += 0.5f)
                Box("GridH", new Vector3(WallCentre.x, y, WallCentre.z - 0.01f),
                    new Vector3(WallHalfWidth * 2f, 0.012f, 0.01f), line, false);
            Box("CentreLine", new Vector3(WallCentre.x, WallCentre.y, WallCentre.z - 0.012f),
                new Vector3(WallHalfWidth * 2f, 0.03f, 0.01f), axis, false);
            // The training head, true size, at eye height.
            float hw = HumanoidHitboxes.HeadSize.x;
            float hh = HumanoidHitboxes.HeadSize.y;
            Box("HeadTop", new Vector3(WallCentre.x, WallCentre.y + hh * 0.5f, WallCentre.z - 0.015f),
                new Vector3(hw, 0.02f, 0.01f), red, false);
            Box("HeadBottom", new Vector3(WallCentre.x, WallCentre.y - hh * 0.5f, WallCentre.z - 0.015f),
                new Vector3(hw, 0.02f, 0.01f), red, false);
            Box("HeadLeft", new Vector3(WallCentre.x - hw * 0.5f, WallCentre.y, WallCentre.z - 0.015f),
                new Vector3(0.02f, hh, 0.01f), red, false);
            Box("HeadRight", new Vector3(WallCentre.x + hw * 0.5f, WallCentre.y, WallCentre.z - 0.015f),
                new Vector3(0.02f, hh, 0.01f), red, false);
            // Plain bounds, so nobody walks off the slab and falls.
            Box("CalibrationSideL", new Vector3(WallCentre.x - 11.5f, 1.5f, WallCentre.z - 14f),
                new Vector3(0.5f, 3f, 36f), floor, true);
            Box("CalibrationSideR", new Vector3(WallCentre.x + 11.5f, 1.5f, WallCentre.z - 14f),
                new Vector3(0.5f, 3f, 36f), floor, true);
            Box("CalibrationBack", new Vector3(WallCentre.x, 1.5f, WallCentre.z - 31.5f),
                new Vector3(24f, 3f, 0.5f), floor, true);
            float[] distances = { 5f, 10f, 20f };
            for (int i = 0; i < distances.Length; i++)
                Box("FiringPad", new Vector3(WallCentre.x, 0.012f,
                        WallCentre.z - distances[i]),
                    new Vector3(1.4f, 0.024f, 1.4f), pad, false);
        }

        private void BuildPanel()
        {
            GameObject canvasGo = new GameObject("Calibration Canvas");
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            Stage5.Ui5.RegisterScaler(scaler); // stage 5: one scaler rule

            GameObject panel = new GameObject("CalibrationPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            Image image = panel.AddComponent<Image>();
            image.color = new Color(0.04f, 0.05f, 0.08f, 0.82f);
            image.raycastTarget = false;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-16f, -16f);
            rect.sizeDelta = new Vector2(520f, 300f);
            _panelRoot = panel;

            GameObject textGo = new GameObject("CalibrationLines");
            textGo.transform.SetParent(panel.transform, false);
            _panelText = textGo.AddComponent<Text>();
            _panelText.font = UiFont.Load();
            _panelText.fontSize = 19;
            _panelText.color = Color.white;
            _panelText.alignment = TextAnchor.UpperLeft;
            _panelText.lineSpacing = 1.35f;
            _panelText.raycastTarget = false;
            RectTransform textRect = _panelText.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(16f, 12f);
            textRect.offsetMax = new Vector2(-12f, -12f);
        }
    }
}
