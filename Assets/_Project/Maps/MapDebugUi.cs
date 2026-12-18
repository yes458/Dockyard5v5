using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FpsTraining.Maps
{
    /// <summary>
    /// What the map debug UI needs from whoever owns the player. Maps
    /// does not know the player type, the pause system or the cursor;
    /// the Runtime glue implements this and decides what UI focus
    /// means (stop looking and firing, unlock the mouse, restore both
    /// after). The panel requests focus because it has buttons; the
    /// big map and performance overlay are keyboard-only and do not.
    /// </summary>
    public interface IMapDebugHost
    {
        void Teleport(Vector3 worldPosition, float yawDegrees);
        void SetUiFocus(bool focused);
        bool TryGetPlayerWorld(out Vector3 worldPosition, out float yawDegrees);
    }

    /// <summary>
    /// Test panel, big map and performance overlay for the greybox,
    /// IMGUI on purpose: it is a tool, not the match HUD, and it must
    /// work in a scene with no canvas set up.
    ///
    /// Keys, read only while the map is active, chosen against the
    /// project as found on 2026-12-16: F3 is frame time, the
    /// calibration wall owns F5-F9 and H/T/Y/J/U/N while it is up, and
    /// the default bindings hold WASD, R, G, Q, E, Z, X, B, V, Y and
    /// the brackets. So: F4 panel, M big map, F10 performance, L debug
    /// markers, O barriers, arrows and Enter inside the panel. A user
    /// who rebinds movement onto M, L or O can still collide, which is
    /// why everything here also has a panel button and why the keys go
    /// dead the moment the glue deactivates the map.
    ///
    /// Mouse buttons work when the host's UI focus unlocks the cursor;
    /// the keyboard path works regardless, because an FPS session
    /// usually has the mouse locked and a panel that only answers to
    /// clicks would be a panel nobody can use.
    /// </summary>
    public sealed class MapDebugUi : MonoBehaviour
    {
        private MapInstance _map;
        private MapNavMesh _navMesh;
        private IMapDebugHost _host;
        private Texture2D _minimap;
        private Font _font;

        private bool _active;
        private bool _panelOpen;
        private bool _bigMapOpen;
        private bool _performanceOpen;
        private int _selected;
        private readonly List<string> _routeLines = new List<string>();

        private readonly float[] _frameTimes = new float[60];
        private int _frameCount;
        private ProfilerRecorder _drawCalls;
        private ProfilerRecorder _setPassCalls;
        private ProfilerRecorder _triangles;
        private GUIStyle _label;
        private GUIStyle _small;
        private GUIStyle _title;
        private GUIStyle _siteLetter;

        public bool MapActive { get { return _active; } }
        public bool PanelOpen { get { return _panelOpen; } }
        public bool BigMapOpen { get { return _bigMapOpen; } }

        /// <summary>Full setup. Activates the map; the glue calls
        /// SetMapActive(false) on the way out. Minimap texture and font
        /// may be null: the big map then draws the layout rects itself,
        /// and text stays English in the built-in font.</summary>
        public void Initialize(MapInstance map, MapNavMesh navMesh,
            IMapDebugHost host, Texture2D minimap = null, Font font = null)
        {
            _map = map;
            _navMesh = navMesh;
            _host = host;
            _minimap = minimap;
            _font = font;
            SetMapActive(true);
        }

        /// <summary>Delegate setup for a caller with only a teleport.
        /// No UI focus and no player dot on the big map, stated rather
        /// than faked.</summary>
        public void Initialize(MapInstance map, MapNavMesh navMesh,
            Action<Vector3, float> teleport, Texture2D minimap = null,
            Font font = null)
        {
            Initialize(map, navMesh, new DelegateHost(teleport), minimap, font);
        }

        public void SetMinimapTexture(Texture2D minimap)
        {
            _minimap = minimap;
        }

        public void SetNavMesh(MapNavMesh navMesh)
        {
            _navMesh = navMesh;
            _routeLines.Clear();
        }

        public void SetMapActive(bool active)
        {
            _active = active;
            if (!active)
            {
                if (_panelOpen && _host != null)
                    _host.SetUiFocus(false);
                _panelOpen = false;
                _bigMapOpen = false;
                _performanceOpen = false;
            }
        }

        private sealed class DelegateHost : IMapDebugHost
        {
            private readonly Action<Vector3, float> _teleport;

            public DelegateHost(Action<Vector3, float> teleport)
            {
                _teleport = teleport;
            }

            public void Teleport(Vector3 worldPosition, float yawDegrees)
            {
                if (_teleport != null)
                    _teleport(worldPosition, yawDegrees);
            }

            public void SetUiFocus(bool focused)
            {
            }

            public bool TryGetPlayerWorld(out Vector3 worldPosition,
                out float yawDegrees)
            {
                worldPosition = Vector3.zero;
                yawDegrees = 0f;
                return false;
            }
        }

        private void OnEnable()
        {
            // Counter names are the documented 2022.3 render counters,
            // but availability depends on build settings, so validity
            // is checked at draw time and an unavailable counter says
            // n/a instead of a confident zero.
            _drawCalls = ProfilerRecorder.StartNew(
                ProfilerCategory.Render, "Draw Calls Count");
            _setPassCalls = ProfilerRecorder.StartNew(
                ProfilerCategory.Render, "SetPass Calls Count");
            _triangles = ProfilerRecorder.StartNew(
                ProfilerCategory.Render, "Triangles Count");
        }

        private void OnDisable()
        {
            _drawCalls.Dispose();
            _setPassCalls.Dispose();
            _triangles.Dispose();
        }

        private void Update()
        {
            _frameTimes[_frameCount % _frameTimes.Length] =
                Time.unscaledDeltaTime;
            _frameCount++;
            if (!_active || _map == null)
                return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            if (keyboard.f4Key.wasPressedThisFrame)
                SetPanel(!_panelOpen);
            if (keyboard.mKey.wasPressedThisFrame)
                _bigMapOpen = !_bigMapOpen;
            if (keyboard.f10Key.wasPressedThisFrame)
                _performanceOpen = !_performanceOpen;
            if (keyboard.lKey.wasPressedThisFrame)
                _map.SetDebugMarkersVisible(!_map.DebugMarkersVisible);
            if (keyboard.oKey.wasPressedThisFrame)
                _map.SetBarriersEnabled(!_map.BarriersEnabled);

            if (!_panelOpen)
                return;
            int count = _map.Callouts.Count;
            if (keyboard.downArrowKey.wasPressedThisFrame && count > 0)
                _selected = (_selected + 1) % count;
            if (keyboard.upArrowKey.wasPressedThisFrame && count > 0)
                _selected = (_selected + count - 1) % count;
            if (keyboard.enterKey.wasPressedThisFrame && count > 0)
                TeleportTo(_map.Callouts[_selected]);
        }

        private void SetPanel(bool open)
        {
            _panelOpen = open;
            if (_host != null)
                _host.SetUiFocus(open);
            if (open)
                RefreshRoutes();
        }

        public void TeleportTo(CalloutZone callout)
        {
            if (_map == null || _host == null || callout == null)
                return;
            // A little above the floor; the host's teleport settles the
            // capsule, and dropping 0.2 m beats starting inside it.
            _host.Teleport(
                _map.ToWorld(callout.LocalAnchor + Vector3.up * 0.2f),
                callout.AnchorYawDegrees);
        }

        private void RefreshRoutes()
        {
            _routeLines.Clear();
            if (_navMesh == null || !_navMesh.IsBaked)
            {
                _routeLines.Add("Routes: NavMesh not baked");
                return;
            }
            for (int i = 0; i < DockyardLayout.Routes.Length; i++)
            {
                RouteDef route = DockyardLayout.Routes[i];
                float length;
                _routeLines.Add(_navMesh.TryRouteLength(_map, route, out length)
                    ? route.Id + "  " + length.ToString("0.0") + " m  " +
                      (length / DockyardLayout.RunSpeed).ToString("0.00") +
                      " s  (" + route.MinSeconds + "-" + route.MaxSeconds + ")"
                    : route.Id + "  no complete path");
            }
        }

        // ---- drawing ---------------------------------------------------

        private void Styles()
        {
            if (_label != null)
                return;
            _label = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
            _title = new GUIStyle(GUI.skin.label)
            {
                fontSize = 19,
                fontStyle = FontStyle.Bold
            };
            if (_font != null)
            {
                _label.font = _font;
                _small.font = _font;
                _title.font = _font;
            }
            _label.normal.textColor = Color.white;
            _small.normal.textColor = new Color(0.88f, 0.90f, 0.94f);
            _title.normal.textColor = Color.white;
        }

        private static void Fill(Rect rect, Color colour)
        {
            Color old = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private void OnGUI()
        {
            if (!_active || _map == null)
                return;
            Styles();
            if (_bigMapOpen)
                DrawBigMap();
            if (_panelOpen)
                DrawPanel();
            if (_performanceOpen)
                DrawPerformance();
            if (!_panelOpen && !_bigMapOpen)
                GUI.Label(new Rect(14f, Screen.height - 30f, 700f, 22f),
                    "Dockyard   F4 panel   M map   F10 perf   " +
                    "L markers   O barriers", _small);
        }

        private void DrawPanel()
        {
            Rect panel = new Rect(16f, 16f, 430f, Screen.height - 32f);
            Fill(panel, new Color(0.07f, 0.09f, 0.12f, 0.92f));
            float x = panel.x + 16f;
            float y = panel.y + 12f;
            GUI.Label(new Rect(x, y, 400f, 26f), "Dockyard test panel", _title);
            y += 30f;
            GUI.Label(new Rect(x, y, 400f, 20f),
                "Arrows + Enter, or click. F4 closes.", _small);
            y += 26f;

            for (int i = 0; i < _map.Callouts.Count; i++)
            {
                CalloutZone callout = _map.Callouts[i];
                string text = (i == _selected ? "> " : "   ") +
                              callout.DisplayName;
                if (GUI.Button(new Rect(x, y, 230f, 24f), text))
                {
                    _selected = i;
                    TeleportTo(callout);
                }
                y += 27f;
            }

            y += 8f;
            if (GUI.Button(new Rect(x, y, 190f, 26f),
                    _map.DebugMarkersVisible ? "Markers: on (L)" : "Markers: off (L)"))
                _map.SetDebugMarkersVisible(!_map.DebugMarkersVisible);
            if (GUI.Button(new Rect(x + 200f, y, 190f, 26f),
                    _map.BarriersEnabled ? "Barriers: closed (O)" : "Barriers: open (O)"))
                _map.SetBarriersEnabled(!_map.BarriersEnabled);
            y += 32f;
            if (GUI.Button(new Rect(x, y, 190f, 26f), "Big map (M)"))
                _bigMapOpen = !_bigMapOpen;
            if (GUI.Button(new Rect(x + 200f, y, 190f, 26f), "Performance (F10)"))
                _performanceOpen = !_performanceOpen;
            y += 38f;

            GUI.Label(new Rect(x, y, 400f, 20f),
                "Routes, NavMesh metres and ideal seconds at 5.4 m/s:", _small);
            y += 22f;
            for (int i = 0; i < _routeLines.Count; i++)
            {
                GUI.Label(new Rect(x, y, 410f, 19f), _routeLines[i], _small);
                y += 19f;
            }
        }

        private void DrawBigMap()
        {
            Rect bounds = _map.MapBounds;
            float height = Screen.height * 0.88f;
            float width = height * bounds.width / bounds.height;
            if (width > Screen.width * 0.7f)
            {
                width = Screen.width * 0.7f;
                height = width * bounds.height / bounds.width;
            }
            Rect area = new Rect((Screen.width - width) * 0.5f,
                (Screen.height - height) * 0.5f, width, height);
            Fill(new Rect(area.x - 10f, area.y - 34f, area.width + 20f,
                    area.height + 48f),
                new Color(0.07f, 0.09f, 0.12f, 0.94f));
            GUI.Label(new Rect(area.x, area.y - 30f, area.width, 24f),
                "Dockyard   (north up, A west, B east)   M closes", _label);

            if (_minimap != null)
            {
                // The injected image must cover MapBounds exactly, north
                // up; that contract is what keeps the labels below on
                // the right rooms.
                GUI.DrawTexture(area, _minimap, ScaleMode.StretchToFill, false);
            }
            else
            {
                Fill(area, new Color(0.16f, 0.18f, 0.21f));
                for (int i = 0; i < DockyardLayout.WalkableRects.Length; i++)
                {
                    MapRect rect = DockyardLayout.WalkableRects[i];
                    Fill(PlanRect(area, rect.X0, rect.Z0, rect.X1, rect.Z1),
                        RegionColour(rect.Region));
                }
                for (int i = 0; i < DockyardLayout.Covers.Length; i++)
                {
                    CoverDef cover = DockyardLayout.Covers[i];
                    if (cover.BaseY > 0f)
                        continue;
                    Fill(PlanRect(area, cover.X0, cover.Z0, cover.X1, cover.Z1),
                        new Color(0.25f, 0.26f, 0.29f));
                }
                MapRect platform = DockyardLayout.PlatformRect;
                Fill(PlanRect(area, platform.X0, platform.Z0,
                        platform.X1, platform.Z1),
                    new Color(0.78f, 0.66f, 0.44f));
            }

            for (int i = 0; i < _map.Callouts.Count; i++)
            {
                CalloutZone callout = _map.Callouts[i];
                Vector2 at = PlanPoint(area, callout.LocalAnchor.x,
                    callout.LocalAnchor.z);
                GUI.Label(new Rect(at.x - 55f, at.y - 9f, 110f, 18f),
                    callout.DisplayName, _small);
            }
            SiteLetter(area, "A", -20f, 17f, new Color(0.90f, 0.45f, 0.16f));
            SiteLetter(area, "B", 20f, 17f, new Color(0.25f, 0.55f, 0.95f));

            Vector3 player;
            float yaw;
            if (_host != null && _host.TryGetPlayerWorld(out player, out yaw))
            {
                Vector3 local = _map.ToLocal(player);
                Vector2 at = PlanPoint(area, local.x, local.z);
                Fill(new Rect(at.x - 4f, at.y - 4f, 8f, 8f), Color.white);
                float radians = yaw * Mathf.Deg2Rad;
                Vector2 nose = at + new Vector2(Mathf.Sin(radians) * 14f,
                    -Mathf.Cos(radians) * 14f);
                Fill(new Rect(nose.x - 2.5f, nose.y - 2.5f, 5f, 5f),
                    new Color(1f, 0.85f, 0.2f));
            }
        }

        private void SiteLetter(Rect area, string letter, float x, float z,
            Color colour)
        {
            Vector2 at = PlanPoint(area, x, z);
            // Cached: OnGUI runs several events a frame and a fresh
            // GUIStyle per letter per event is pure garbage.
            if (_siteLetter == null)
                _siteLetter = new GUIStyle(_title) { fontSize = 34 };
            _siteLetter.normal.textColor = colour;
            GUI.Label(new Rect(at.x - 20f, at.y - 34f, 40f, 40f), letter,
                _siteLetter);
        }

        private Rect PlanRect(Rect area, float x0, float z0, float x1, float z1)
        {
            Vector2 a = PlanPoint(area, x0, z1);
            Vector2 b = PlanPoint(area, x1, z0);
            return new Rect(a.x, a.y, b.x - a.x, b.y - a.y);
        }

        private Vector2 PlanPoint(Rect area, float localX, float localZ)
        {
            Rect bounds = _map.MapBounds;
            float u = (localX - bounds.x) / bounds.width;
            float v = (localZ - bounds.y) / bounds.height;
            // The one flip: map space has north at v 1, screen rows grow
            // downward.
            return new Vector2(area.x + u * area.width,
                area.y + (1f - v) * area.height);
        }

        private static Color RegionColour(MapRegion region)
        {
            switch (region)
            {
                case MapRegion.AtkSpawn: return new Color(0.70f, 0.52f, 0.36f);
                case MapRegion.AtkYard: return new Color(0.62f, 0.55f, 0.45f);
                case MapRegion.SiteA: return new Color(0.74f, 0.62f, 0.42f);
                case MapRegion.SiteB: return new Color(0.38f, 0.50f, 0.66f);
                case MapRegion.DefYard: return new Color(0.46f, 0.54f, 0.62f);
                case MapRegion.DefSpawn: return new Color(0.36f, 0.48f, 0.68f);
                case MapRegion.BTunnel: return new Color(0.34f, 0.38f, 0.46f);
                case MapRegion.Mid:
                case MapRegion.MidLink: return new Color(0.55f, 0.56f, 0.54f);
                default: return new Color(0.60f, 0.59f, 0.55f);
            }
        }

        private void DrawPerformance()
        {
            int samples = Mathf.Min(_frameCount, _frameTimes.Length);
            float total = 0f, worst = 0f;
            for (int i = 0; i < samples; i++)
            {
                total += _frameTimes[i];
                worst = Mathf.Max(worst, _frameTimes[i]);
            }
            float average = samples > 0 ? total / samples : 0f;

            Rect panel = new Rect(Screen.width - 356f, 16f, 340f, 196f);
            Fill(panel, new Color(0.07f, 0.09f, 0.12f, 0.92f));
            float x = panel.x + 14f;
            float y = panel.y + 10f;
            GUI.Label(new Rect(x, y, 320f, 24f), "Dockyard performance", _title);
            y += 30f;
            string[] lines =
            {
                "FPS (60 frame avg): " +
                    (average > 0f ? (1f / average).ToString("0.0") : "n/a"),
                "Frame: " + (average * 1000f).ToString("0.00") +
                    " ms avg, " + (worst * 1000f).ToString("0.00") +
                    " ms worst of 60",
                "Draw Calls Count: " + Counter(_drawCalls),
                "SetPass Calls Count: " + Counter(_setPassCalls),
                "Triangles Count: " + Counter(_triangles),
                "Scene: Dockyard geometry + player, no bots.",
                "Counters via ProfilerRecorder; n/a means the",
                "build does not expose them, not zero."
            };
            for (int i = 0; i < lines.Length; i++)
            {
                GUI.Label(new Rect(x, y, 324f, 19f), lines[i], _small);
                y += 19f;
            }
        }

        private static string Counter(ProfilerRecorder recorder)
        {
            if (!recorder.Valid || recorder.Count == 0 || recorder.LastValue <= 0)
                return "n/a (unavailable)";
            return recorder.LastValue.ToString();
        }
    }
}
