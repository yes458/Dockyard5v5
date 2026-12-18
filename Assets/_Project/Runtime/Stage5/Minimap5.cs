using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// The scene half of minimap fairness. TacticalSensor only ever
    /// publishes the NEAREST visible enemy (audit 3.2), so this supply
    /// builds the whole picture itself, from geometry only: every
    /// living teammate of the viewer, every living opponent, a cone
    /// pre-screen (the human judged by the camera's real current FOV,
    /// ADS included; a bot by its BotConfig cone and 80 m range), then
    /// real world-occlusion rays to head/chest/hips on the same terms
    /// TacticalSensor.Clear uses. Nothing here reads the blackboard,
    /// sound, alerts, orders or last-known positions, and nothing it
    /// produces goes anywhere except MapVisibility - never back into
    /// AI. AI hearing and tactics are untouched.
    ///
    /// Budget: the cone test is cheap and runs for every pair every
    /// frame, so an enemy who leaves the cone stops being reported
    /// that frame. Rays are capped per frame and the starting pair
    /// rotates; a cached clear result older than 0.15 s is refused
    /// rather than reported, so a deferred retest can hide an enemy
    /// briefly but can never track one through a wall. In practice
    /// the cone leaves few pairs and the cap is rarely met; that is an
    /// expectation, not a measurement. Lines exist only while the
    /// round is live.
    /// </summary>
    public sealed class SightSupply5
    {
        public const int RaycastPairsPerFrame = 12;
        public const float MaxCachedAgeSeconds = 0.15f;

        private struct Cached { public bool Clear; public float At; }
        private struct Eye
        {
            public MatchActorRuntime Actor;
            public Vector3 Position;
            public Vector3 EyePosition;
            public float Yaw, Pitch, HalfH, HalfV, MaxDistance;
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[32];
        private static readonly Vector3[] Samples = new Vector3[3];
        private readonly Dictionary<int, Cached> _cache =
            new Dictionary<int, Cached>();
        private readonly List<Eye> _eyes = new List<Eye>();
        private int _cursor;

        public readonly List<MapActor> Actors = new List<MapActor>();
        public readonly List<MapSightLine> Lines = new List<MapSightLine>();
        public int RaysLastFrame { get; private set; }

        public void Reset() { _cache.Clear(); Lines.Clear(); }

        public void Refresh(MatchMode mode, float now)
        {
            Actors.Clear();
            Lines.Clear();
            _eyes.Clear();
            RaysLastFrame = 0;
            if (mode == null || mode.Match == null || mode.Map == null)
                return;
            BotConfig config = mode.BotConfiguration;
            PlayerState human = mode.Human;
            if (human == null) return;

            for (int i = 0; i < mode.Actors.Count; i++)
            {
                MatchActorRuntime actor = mode.Actors[i];
                if (actor.State == null) continue;
                Vector3 at = mode.ActorPosition(actor);
                Eye eye = new Eye { Actor = actor, Position = at };
                if (actor.IsHuman)
                {
                    Camera camera = mode.Look != null ? mode.Look.Camera : null;
                    eye.Yaw = mode.Look != null ? mode.Look.YawDegrees : 0f;
                    // Camera pitch is Unity Euler, up negative; the cone
                    // maths is positive-up. Recoil offset is not counted:
                    // it moves the picture a degree or two for a moment,
                    // and pretending precision there would be worse.
                    eye.Pitch = mode.Look != null
                        ? -mode.Look.PitchDegrees : 0f;
                    float vertical = camera != null ? camera.fieldOfView : 70.53f;
                    float aspect = camera != null ? camera.aspect : 16f / 9f;
                    eye.HalfV = vertical * 0.5f;
                    eye.HalfH = SightCone5.HalfHorizontalFromCamera(
                        vertical, aspect);
                    eye.MaxDistance = 0f;   // the player sees what renders
                    eye.EyePosition = camera != null && actor.State.Alive
                        ? camera.transform.position
                        : at + Vector3.up * EyeHeight(actor, config);
                }
                else
                {
                    eye.Yaw = actor.Combat.AimYaw;
                    eye.Pitch = actor.Combat.AimPitch;
                    eye.HalfH = (config != null
                        ? config.HorizontalFovDegrees : 103f) * 0.5f;
                    eye.HalfV = (config != null
                        ? config.VerticalFovDegrees : 71f) * 0.5f;
                    eye.MaxDistance = config != null
                        ? config.SightRangeMetres : 80f;
                    eye.EyePosition = at +
                        Vector3.up * EyeHeight(actor, config);
                }
                _eyes.Add(eye);
                Vector3 local = mode.Map.ToLocal(at);
                Actors.Add(new MapActor
                {
                    PlayerId = actor.Id,
                    Side = actor.State.Side,
                    Alive = actor.State.Alive,
                    X = local.x, Z = local.z,
                    // Aim yaw, not body yaw: the gate re-checks the cone
                    // from this field, so it must be the yaw the rays
                    // were judged by.
                    YawDegrees = eye.Yaw,
                    ViewHalfAngleDegrees = eye.HalfH,
                    MaxSightDistance = eye.MaxDistance
                });
            }

            if (mode.Match.Phase != MatchPhase.RoundLive)
            {
                _cache.Clear();
                return;
            }

            // Collect cone-passing pairs first (cheap, every pair),
            // then spend the ray budget from a rotating start.
            List<int> pairs = _pairs;
            pairs.Clear();
            for (int o = 0; o < _eyes.Count; o++)
            {
                Eye observer = _eyes[o];
                if (!observer.Actor.State.Alive ||
                    observer.Actor.State.Side != human.Side)
                    continue;
                for (int t = 0; t < _eyes.Count; t++)
                {
                    Eye target = _eyes[t];
                    if (!target.Actor.State.Alive ||
                        target.Actor.State.Side == human.Side)
                        continue;
                    PlayerBody.SamplePoints(target.Position,
                        target.Actor.Crouching, config, Samples);
                    bool inCone = false;
                    for (int s = 0; s < Samples.Length && !inCone; s++)
                        inCone = SightCone5.InCone(observer.EyePosition,
                            observer.Yaw, observer.Pitch, Samples[s],
                            observer.HalfH, observer.HalfV,
                            observer.MaxDistance);
                    int key = observer.Actor.Id * 1000 + target.Actor.Id;
                    if (!inCone)
                    {
                        _cache.Remove(key);
                        continue;
                    }
                    pairs.Add(o * 64 + t);
                }
            }
            if (pairs.Count == 0) return;
            _cursor = ((_cursor % pairs.Count) + pairs.Count) % pairs.Count;
            // Review 2026-12-17: a cached clear result must never be
            // REPORTED. The gate refreshes its memory to the target's
            // current position on any line it is handed, so reusing a
            // clear up to MaxCachedAgeSeconds old tracked an enemy
            // through the wall they just stepped behind and delayed
            // the frozen fade. A line exists only for a pair actually
            // rayed clear THIS frame; pairs the budget defers simply
            // fade from their last real observation, which is the
            // fairness rule working, not a glitch. The cache remains
            // only to skip re-raying a pair tested blocked moments ago
            // when budget is tight - blocked is the safe direction.
            int budget = RaycastPairsPerFrame;
            for (int n = 0; n < pairs.Count && budget > 0; n++)
            {
                int packed = pairs[(_cursor + n) % pairs.Count];
                Eye observer = _eyes[packed / 64];
                Eye target = _eyes[packed % 64];
                int key = observer.Actor.Id * 1000 + target.Actor.Id;
                Cached cached;
                if (_cache.TryGetValue(key, out cached) && !cached.Clear &&
                    now - cached.At <= MaxCachedAgeSeconds &&
                    pairs.Count > RaycastPairsPerFrame)
                    continue;
                budget--;
                RaysLastFrame++;
                bool clear = RayClear(observer, target, config);
                _cache[key] = new Cached { Clear = clear, At = now };
                if (clear)
                    Lines.Add(new MapSightLine(observer.Actor.Id,
                        target.Actor.Id));
            }
            _cursor += RaycastPairsPerFrame;
        }

        private readonly List<int> _pairs = new List<int>();

        private static float EyeHeight(MatchActorRuntime actor,
            BotConfig config)
        {
            if (config == null) return actor.Crouching ? 1.1f : 1.62f;
            return actor.Crouching ? config.CrouchEyeHeight
                : config.EyeHeight;
        }

        private static bool RayClear(Eye observer, Eye target,
            BotConfig config)
        {
            PlayerBody.SamplePoints(target.Position,
                target.Actor.Crouching, config, Samples);
            for (int s = 0; s < Samples.Length; s++)
            {
                if (!SightCone5.InCone(observer.EyePosition, observer.Yaw,
                        observer.Pitch, Samples[s], observer.HalfH,
                        observer.HalfV, observer.MaxDistance))
                    continue;
                Vector3 to = Samples[s] - observer.EyePosition;
                float distance = to.magnitude;
                if (distance < 0.1f) return true;
                int count = Physics.RaycastNonAlloc(observer.EyePosition,
                    to / distance, Hits, distance - 0.22f,
                    GameLayers.WorldMask, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int h = 0; h < count && !blocked; h++)
                {
                    if (Hits[h].distance <= 0.05f) continue;
                    Transform hit = Hits[h].collider.transform;
                    if (observer.Actor.Root != null &&
                        hit.IsChildOf(observer.Actor.Root.transform))
                        continue;
                    if (target.Actor.Root != null && !target.Actor.IsHuman &&
                        hit.IsChildOf(target.Actor.Root.transform))
                        continue;
                    blocked = true;
                }
                if (!blocked) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Minimap and hold-M full map over the stage-1 base image
    /// (Resources/Dockyard/DockyardMinimapBase, 1140x1940; the old
    /// MatchMode fallback "Dockyard/DockyardMinimap" was dead - that
    /// labelled image lives under Maps/, not Resources - and is gone).
    /// The view keeps the map's real 57x97 m aspect instead of the old
    /// 150x220 stretch, so the lethal circle is a circle.
    ///
    /// One MapVisibility gate feeds both views: teammates with facing,
    /// the player with a view cone, enemies only on a real sight line
    /// then about a second of frozen fade, brief death marks, the
    /// device by the gate's own rule (carrier/dropped attackers only,
    /// planted both sides plus lethal circle). The full map adds
    /// region names, sites and spawns - map knowledge, never orders,
    /// tactics or economy.
    ///
    /// M: MapDebugUi toggles its debug map with M while exploring, but
    /// EnterForMatch switches that UI off, so in a match M is free.
    /// M is not a reserved key, though: if the player has bound M to a
    /// rebindable action that action wins and the full map stays shut,
    /// the same contract F already has. Making the map a real bindable
    /// action is on the 5C integration list.
    /// </summary>
    public sealed class Minimap5
    {
        public const string BaseResource = "Dockyard/DockyardMinimapBase";
        private const float BaseHeight = 302f;

        private sealed class Marker
        {
            public RectTransform Root;
            public Image Main;
            public Image Arrow;
            public Image Cone;
        }

        private sealed class View
        {
            public RectTransform Root;
            public RectTransform Viewport;
            public RectTransform Layer;
            public RawImage Image;
            public Image LethalRing;
            public readonly List<Marker> Markers = new List<Marker>();
            public float Width, Height;
        }

        private readonly SightSupply5 _supply = new SightSupply5();
        private readonly MapVisibility _gate = new MapVisibility();
        private readonly List<MapMarker> _markers = new List<MapMarker>();
        private View _mini;
        private View _big;
        private Text _region;
        private Text _north;
        private RectTransform _miniRoot;
        private readonly List<Text> _bigLabels = new List<Text>();
        private readonly List<MapRegion> _bigRegions = new List<MapRegion>();
        private Text _siteA, _siteB;
        private bool _bigBuilt;
        private Texture2D _texture;
        private bool _textureTried;
        // Primitives, not a stamp string: ApplySettings runs every
        // frame and building a string to compare against a cache was
        // exactly the hot-path allocation the plan forbids.
        private float _seenSize = -1f, _seenZoom = -1f;
        private int _seenPosition = -1, _seenOrientation = -1;
        private int _regionId = int.MinValue;
        private bool _textsDirty = true;

        public bool BigMapOpen { get; private set; }
        public bool ForceBigMap;
        public SightSupply5 Supply { get { return _supply; } }

        public void Build(Transform parent)
        {
            _miniRoot = Hud5Ui.Rect("Minimap5", parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(22f, -22f),
                new Vector2(200f, BaseHeight + 34f));
            _mini = MakeView(_miniRoot, true);
            _region = Hud5Ui.Label("Region", _miniRoot,
                new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(2f, 2f), new Vector2(260f, 30f), 22,
                TextAnchor.MiddleLeft, Hud5Ui.Ink, true);
            _north = Hud5Ui.Label("North", _miniRoot,
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-4f, -2f), new Vector2(40f, 26f), 20,
                TextAnchor.MiddleRight, Hud5Ui.Muted, true);

            RectTransform bigRoot = Hud5Ui.Stretch("BigMap5", parent);
            Image dim = bigRoot.gameObject.AddComponent<Image>();
            dim.color = new Color(0.02f, 0.03f, 0.05f, 0.78f);
            dim.raycastTarget = false;
            RectTransform holder = Hud5Ui.Rect("Holder", bigRoot,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(540f, 920f));
            _big = MakeView(holder, false);
            _big.Root = bigRoot;
            bigRoot.gameObject.SetActive(false);
        }

        private View MakeView(RectTransform holder, bool mini)
        {
            View view = new View { Root = holder };
            view.Viewport = Hud5Ui.Rect("Viewport", holder,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero,
                new Vector2(178f, BaseHeight));
            Image back = view.Viewport.gameObject.AddComponent<Image>();
            back.color = Hud5Ui.PanelStrong;
            back.raycastTarget = false;
            view.Viewport.gameObject.AddComponent<RectMask2D>();
            view.Layer = Hud5Ui.Rect("Layer", view.Viewport,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(178f, BaseHeight));
            view.Image = view.Layer.gameObject.AddComponent<RawImage>();
            view.Image.raycastTarget = false;
            view.Image.color = new Color(1f, 1f, 1f, 0.92f);
            view.LethalRing = Hud5Ui.Icon("Lethal", view.Layer,
                new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(100f, 100f), Icons5.Ring,
                Hud5Ui.WithAlpha(Hud5Ui.Bad, 0.85f));
            view.LethalRing.gameObject.SetActive(false);
            for (int i = 0; i < 24; i++)
            {
                Marker marker = new Marker();
                marker.Root = Hud5Ui.Rect("Marker" + i, view.Layer,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(20f, 20f));
                marker.Cone = Hud5Ui.Icon("Cone", marker.Root,
                    new Vector2(0.5f, 0.5f), new Vector2(0f, 34f),
                    new Vector2(72f, 72f), Icons5.Cone,
                    Hud5Ui.WithAlpha(Hud5Ui.Ink, 0.5f));
                marker.Cone.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                marker.Main = Hud5Ui.Icon("Main", marker.Root,
                    new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(16f, 16f), Icons5.Dot, Hud5Ui.Ally);
                marker.Arrow = Hud5Ui.Icon("Arrow", marker.Root,
                    new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(20f, 20f), Icons5.Arrow, Hud5Ui.Ink);
                marker.Root.gameObject.SetActive(false);
                view.Markers.Add(marker);
            }
            return view;
        }

        public void RefreshTexts() { _textsDirty = true; _regionId = int.MinValue; }

        public void Reset()
        {
            _gate.Reset();
            _supply.Reset();
            _markers.Clear();
            BigMapOpen = false;
            if (_big != null) _big.Root.gameObject.SetActive(false);
        }

        public void Tick(MatchMode mode, Stage5Settings settings, float now,
            bool panelsOpen)
        {
            if (mode == null || mode.Match == null || mode.Map == null ||
                mode.Human == null)
                return;
            EnsureTexture();
            ApplySettings(settings, mode.Map);
            if (!_bigBuilt) BuildBigLabels(mode.Map);
            if (_textsDirty)
            {
                _textsDirty = false;
                Hud5Ui.SetText(_north, Localization.Get("hud.north"));
                for (int i = 0; i < _bigLabels.Count; i++)
                    Hud5Ui.SetText(_bigLabels[i],
                        DisplayNames.RegionName(_bigRegions[i]));
                Hud5Ui.SetText(_siteA, Localization.Get("hud.site_a"));
                Hud5Ui.SetText(_siteB, Localization.Get("hud.site_b"));
            }

            _gate.SetRound(mode.Match.RoundNumber * 16 +
                           (mode.Match.IsOvertime ? 8 : 0) +
                           mode.Match.Half * 2 + (int)mode.Human.Side);
            _supply.Refresh(mode, now);
            _gate.Update(now, mode.Human.PlayerId, mode.Human.Side, _supply.Actors,
                _supply.Lines, DeviceOf(mode), _markers);

            Keyboard keyboard = Keyboard.current;
            BigMapOpen = ForceBigMap || (!panelsOpen && keyboard != null &&
                         keyboard.mKey.isPressed &&
                         !KeyBindings.IsBound(Key.M));
            Hud5Ui.SetActive(_big.Root.gameObject, BigMapOpen);
            Hud5Ui.SetActive(_miniRoot.gameObject, settings.ShowMinimap);

            float selfYaw = mode.Look != null ? mode.Look.YawDegrees : 0f;
            if (settings.ShowMinimap)
                Draw(_mini, mode.Map, settings, true, selfYaw, mode.Human.Side);
            if (BigMapOpen)
                Draw(_big, mode.Map, settings, false, selfYaw, mode.Human.Side);

            // Region under the minimap: own feet, or the spectated
            // teammate's - team information either way.
            Vector3 at = mode.Motor != null
                ? mode.Motor.SimulationPosition : Vector3.zero;
            if (!mode.Human.Alive)
            {
                Spectate5 spectate = mode.Presentation5 != null
                    ? mode.Presentation5.Spectate : null;
                MatchActorRuntime target = spectate != null
                    ? mode.ActorById(spectate.CurrentTargetId) : null;
                if (target != null && target.State != null &&
                    target.State.Team == mode.Human.Team)
                    at = mode.ActorPosition(target);
            }
            CalloutZone zone = mode.Map.CalloutAtWorld(at);
            int id = zone != null ? (int)zone.Region : -1;
            if (id != _regionId)
            {
                _regionId = id;
                Hud5Ui.SetText(_region, zone != null
                    ? DisplayNames.RegionName(zone.Region)
                    : Localization.Get("region.unknown"));
            }
        }

        private static MapDevice DeviceOf(MatchMode mode)
        {
            SpikeController s = mode.Spike != null
                ? mode.Spike.Controller : null;
            if (s == null) return new MapDevice { Present = false };
            Vector3 local = s.HasPosition
                ? mode.Map.ToLocal(s.DevicePosition) : Vector3.zero;
            return new MapDevice
            {
                Phase = s.Phase,
                CarrierId = s.CarrierPlayerId,
                X = local.x, Z = local.z,
                LethalRadius = mode.Spike.Config != null
                    ? mode.Spike.Config.CoreRadiusMetres : 25f,
                Present = true
            };
        }

        private void EnsureTexture()
        {
            if (_textureTried) return;
            _textureTried = true;
            _texture = Resources.Load<Texture2D>(BaseResource);
            if (_texture == null)
            {
                Debug.LogWarning("[Stage5] No minimap base at Resources/" +
                    BaseResource + "; markers draw on the dark panel. " +
                    "SetupProject generates it.");
                return;
            }
            _mini.Image.texture = _texture;
            _big.Image.texture = _texture;
        }

        private void ApplySettings(Stage5Settings settings, MapInstance map)
        {
            if (settings.MinimapSize == _seenSize &&
                settings.MinimapZoom == _seenZoom &&
                (int)settings.MinimapPosition == _seenPosition &&
                (int)settings.MinimapOrientation == _seenOrientation)
                return;
            _seenSize = settings.MinimapSize;
            _seenZoom = settings.MinimapZoom;
            _seenPosition = (int)settings.MinimapPosition;
            _seenOrientation = (int)settings.MinimapOrientation;
            Rect bounds = map.MapBounds;
            float aspect = bounds.width / Mathf.Max(1f, bounds.height);
            _mini.Height = BaseHeight * settings.MinimapSize;
            _mini.Width = _mini.Height * aspect;
            _mini.Viewport.sizeDelta = new Vector2(_mini.Width, _mini.Height);
            _miniRoot.sizeDelta =
                new Vector2(_mini.Width + 8f, _mini.Height + 36f);
            Vector2 anchor;
            Vector2 pivot;
            Vector2 position;
            switch (settings.MinimapPosition)
            {
                case ScreenCorner.TopRight:
                    anchor = new Vector2(1f, 1f); pivot = new Vector2(1f, 1f);
                    position = new Vector2(-22f, -22f); break;
                case ScreenCorner.BottomLeft:
                    anchor = new Vector2(0f, 0f); pivot = new Vector2(0f, 0f);
                    position = new Vector2(22f, 22f); break;
                case ScreenCorner.BottomRight:
                    anchor = new Vector2(1f, 0f); pivot = new Vector2(1f, 0f);
                    position = new Vector2(-22f, 22f); break;
                default:
                    anchor = new Vector2(0f, 1f); pivot = new Vector2(0f, 1f);
                    position = new Vector2(22f, -22f); break;
            }
            _miniRoot.anchorMin = anchor;
            _miniRoot.anchorMax = anchor;
            _miniRoot.pivot = pivot;
            _miniRoot.anchoredPosition = position;
            _big.Height = 920f;
            _big.Width = _big.Height * aspect;
            _big.Viewport.sizeDelta = new Vector2(_big.Width, _big.Height);
        }

        private void BuildBigLabels(MapInstance map)
        {
            _bigBuilt = true;
            Rect bounds = map.MapBounds;
            // Spawns first, under the words.
            for (int i = 0; i < map.Spawns.Count; i++)
            {
                Vector3 local = map.ToLocal(map.Spawns[i].transform.position);
                Image dot = Hud5Ui.Icon("Spawn", _big.Layer,
                    new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(10f, 10f), Icons5.Ring,
                    map.Spawns[i].Team == TeamId.Attack
                        ? Hud5Ui.Enemy : Hud5Ui.Ally);
                dot.rectTransform.anchorMin = Normalised(bounds, local.x, local.z);
                dot.rectTransform.anchorMax = dot.rectTransform.anchorMin;
            }
            for (int i = 0; i < map.Callouts.Count; i++)
            {
                CalloutZone zone = map.Callouts[i];
                Text label = Hud5Ui.Label("Callout", _big.Layer,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(190f, 30f), 21,
                    TextAnchor.MiddleCenter,
                    Hud5Ui.WithAlpha(Hud5Ui.Ink, 0.92f), true);
                label.rectTransform.anchorMin = Normalised(bounds,
                    zone.LocalAnchor.x, zone.LocalAnchor.z);
                label.rectTransform.anchorMax = label.rectTransform.anchorMin;
                _bigLabels.Add(label);
                _bigRegions.Add(zone.Region);
            }
            _siteA = SiteLabel(map, SiteId.A);
            _siteB = SiteLabel(map, SiteId.B);
            _textsDirty = true;
        }

        private Text SiteLabel(MapInstance map, SiteId site)
        {
            PlantZone zone = map.PlantZoneFor(site);
            Text label = Hud5Ui.Label("Site" + site, _big.Layer,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 34f), new Vector2(140f, 48f), 38,
                TextAnchor.MiddleCenter, Hud5Ui.Device, true);
            if (zone != null)
            {
                label.rectTransform.anchorMin = Normalised(map.MapBounds,
                    zone.LocalRect.CenterX, zone.LocalRect.CenterZ);
                label.rectTransform.anchorMax = label.rectTransform.anchorMin;
            }
            return label;
        }

        private static Vector2 Normalised(Rect bounds, float x, float z)
        {
            return new Vector2(
                Mathf.Clamp01((x - bounds.x) / bounds.width),
                Mathf.Clamp01((z - bounds.y) / bounds.height));
        }

        private void Draw(View view, MapInstance map,
            Stage5Settings settings, bool mini, float selfYaw, MatchSide viewerSide)
        {
            Rect bounds = map.MapBounds;
            float zoom = mini ? Mathf.Clamp(settings.MinimapZoom, 0.5f, 2.5f)
                : 1f;
            float layerW = view.Width * zoom;
            float layerH = view.Height * zoom;
            view.Layer.sizeDelta = new Vector2(layerW, layerH);

            MapMarker self = new MapMarker();
            bool hasSelf = false;
            for (int i = 0; i < _markers.Count; i++)
                if (_markers[i].Kind == MapMarkerKind.Self)
                {
                    self = _markers[i];
                    hasSelf = true;
                }
            bool rotate = mini && settings.MinimapOrientation ==
                          MinimapOrientation.RotateWithView;
            view.Layer.localRotation = rotate
                ? Quaternion.Euler(0f, 0f, selfYaw) : Quaternion.identity;
            if (hasSelf && (rotate || zoom > 1.01f))
            {
                Vector2 at = Place(bounds, self.X, self.Z, layerW, layerH);
                if (rotate)
                {
                    Vector3 turned = Quaternion.Euler(0f, 0f, selfYaw) *
                                     new Vector3(at.x, at.y, 0f);
                    view.Layer.anchoredPosition =
                        new Vector2(-turned.x, -turned.y);
                }
                else
                {
                    view.Layer.anchoredPosition = new Vector2(
                        Mathf.Clamp(-at.x, -(layerW - view.Width) * 0.5f,
                            (layerW - view.Width) * 0.5f),
                        Mathf.Clamp(-at.y, -(layerH - view.Height) * 0.5f,
                            (layerH - view.Height) * 0.5f));
                }
            }
            else view.Layer.anchoredPosition = Vector2.zero;
            if (mini) Hud5Ui.SetActive(_north, !rotate);

            view.LethalRing.gameObject.SetActive(false);
            int used = 0;
            for (int i = 0; i < _markers.Count && used < view.Markers.Count; i++)
            {
                MapMarker data = _markers[i];
                Marker marker = view.Markers[used++];
                marker.Root.gameObject.SetActive(true);
                marker.Root.anchoredPosition =
                    Place(bounds, data.X, data.Z, layerW, layerH);
                // Facing: yaw 0 north (up), 90 east (right).
                marker.Root.localRotation =
                    Quaternion.Euler(0f, 0f, -data.YawDegrees);
                float size = mini ? 16f : 22f;
                marker.Cone.gameObject.SetActive(
                    data.Kind == MapMarkerKind.Self);
                marker.Arrow.gameObject.SetActive(
                    data.Kind == MapMarkerKind.Self ||
                    data.Kind == MapMarkerKind.Teammate ||
                    data.Kind == MapMarkerKind.Enemy);
                switch (data.Kind)
                {
                    case MapMarkerKind.Self:
                        marker.Main.sprite = Icons5.Dot;
                        marker.Main.color = Hud5Ui.Ink;
                        marker.Arrow.color = Hud5Ui.Ink;
                        break;
                    case MapMarkerKind.Teammate:
                        marker.Main.sprite = Icons5.Dot;
                        marker.Main.color = Hud5Ui.Ally;
                        marker.Arrow.color = Hud5Ui.Ally;
                        break;
                    case MapMarkerKind.Enemy:
                        marker.Main.sprite = data.InSightNow
                            ? Icons5.Dot : Icons5.Ring;
                        marker.Main.color = Hud5Ui.WithAlpha(Hud5Ui.Enemy,
                            data.Alpha);
                        marker.Arrow.color = Hud5Ui.WithAlpha(Hud5Ui.Enemy,
                            data.Alpha);
                        break;
                    case MapMarkerKind.Death:
                        marker.Main.sprite = Icons5.Cross;
                        marker.Main.color = Hud5Ui.WithAlpha(
                            data.Side == viewerSide
                                ? Hud5Ui.Ally : Hud5Ui.Enemy, data.Alpha);
                        break;
                    default:
                        marker.Main.sprite = Icons5.Device;
                        marker.Main.color = Hud5Ui.Device;
                        size = mini ? 22f : 30f;
                        if (data.LethalRadius > 0f)
                        {
                            float metres = layerW / bounds.width;
                            view.LethalRing.gameObject.SetActive(true);
                            view.LethalRing.rectTransform.anchoredPosition =
                                marker.Root.anchoredPosition;
                            float d = data.LethalRadius * 2f * metres;
                            view.LethalRing.rectTransform.sizeDelta =
                                new Vector2(d, d);
                        }
                        break;
                }
                marker.Main.rectTransform.sizeDelta = new Vector2(size, size);
                marker.Arrow.rectTransform.sizeDelta =
                    new Vector2(size + 6f, size + 6f);
            }
            for (int i = used; i < view.Markers.Count; i++)
                view.Markers[i].Root.gameObject.SetActive(false);
        }

        private static Vector2 Place(Rect bounds, float x, float z,
            float width, float height)
        {
            Vector2 n = Normalised(bounds, x, z);
            return new Vector2((n.x - 0.5f) * width, (n.y - 0.5f) * height);
        }
    }
}
