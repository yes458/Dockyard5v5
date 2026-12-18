using System;
using FpsTraining.Maps;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace FpsTraining
{
    /// <summary>
    /// The exe door into the Dockyard greybox: a main-menu button, a map
    /// built lazily on first entry far east of everything else, and a
    /// plain range session underneath it, exactly the terms the
    /// calibration wall already rides on. The range fields eighteen
    /// unarmed targets and no player health, its timer never runs out,
    /// and the six registered modes, difficulty and history are
    /// untouched; there is no match flow here and none is pretended.
    ///
    /// Offset x 800, checked against the project as found 2026-12-16:
    /// the calibration wall is at x 400, the bot arena wall ends at
    /// x 506, the east ridge stands at x 640-725 and the ground plane
    /// ends at x 750, so the map (x 771-828 once placed) touches
    /// nothing and the ridge is a backdrop over the west wall. The main
    /// camera's 450 m far plane is no problem from inside a 57 x 97 m
    /// map. The range fog (75-330 m) is: it was sized so no arena is
    /// ever fogged, but Dockyard is 97 m end to end and the platform
    /// can see further than 75 m, so fog is switched off on entry and
    /// restored exactly as found on the way out. No second sun and no
    /// Volume: the range scene's sun, trilight ambient and skybox light
    /// the greybox, GraphicsApplier's global bloom Volume is the only
    /// post in the scene and applies here as it does everywhere, and
    /// the map adds only its three shadowless interior point lights.
    ///
    /// One owner, one bake: the instance and its NavMesh are cached for
    /// the whole run, built and baked on first entry and never added
    /// twice, so entering three times stacks neither geometry nor
    /// NavMesh data. Barriers start open every entry - this is a
    /// greybox to run, not a round to wait out - and O closes them;
    /// the debug panel says which state they are in.
    ///
    /// UI focus is the delicate part. The panel (F4) asks for focus;
    /// focus means GameState.ControlsLocked (the sampler then reads
    /// movement, look and fire as nothing and clears its queues) plus
    /// a free cursor. ControlsLocked also belongs to the mode
    /// countdown, so focus is re-asserted every frame while it lasts
    /// (a countdown ending under an open panel must not hand the guns
    /// back) and released to whatever the countdown says, never to a
    /// remembered guess. Pause wins over everything: the map UI is
    /// only active while the phase is Playing, so Esc closes the panel
    /// through the ordinary pause and resuming finds a clean map, and
    /// the HUD's click-to-relock is told to stand down while the panel
    /// holds the mouse. Note the project's Input System only setting:
    /// IMGUI buttons may receive no clicks in a player build (see
    /// HudAndPause), which is why the panel is fully keyboard driven -
    /// arrows and Enter - and focus still stops the guns either way.
    /// </summary>
    public sealed class DockyardEntry : MonoBehaviour, IMapDebugHost
    {
        public static readonly Vector3 MapOffset = new Vector3(800f, 0f, 0f);
        internal const string MinimapResource = "Dockyard/DockyardMinimapBase";

        [SerializeField] private ModeManager _modes;
        [SerializeField] private PlayerMotor _motor;
        [SerializeField] private FirstPersonCamera _look;
        [SerializeField] private GameSettings _settings;

        private MapInstance _map;
        private MapNavMesh _navMesh;
        private MapDebugUi _ui;
        private bool _active;
        private bool _uiFocused;
        private bool _matchVisit;
        private bool _fogSaved;
        private bool _fogWasOn;
        private FogMode _fogMode;
        private Color _fogColour;
        private float _fogStart;
        private float _fogEnd;

        public bool IsActive { get { return _active; } }
        public bool UiFocused { get { return _uiFocused; } }
        public MapInstance Map { get { return _map; } }
        public MapNavMesh NavMesh { get { return _navMesh; } }
        public MapDebugUi DebugUi { get { return _ui; } }
        /// <summary>First-entry lazy build plus NavMesh bake, timed
        /// where it happens: the perf probe warms up after entry, so
        /// without this the hitch a player feels is unmeasured.</summary>
        public long BuildMilliseconds { get; private set; }
        public GameSettings Settings { get { return _settings; } }

        public void Configure(ModeManager modes, PlayerMotor motor,
            FirstPersonCamera look, GameSettings settings)
        {
            _modes = modes;
            _motor = motor;
            _look = look;
            _settings = settings;
        }

        private void Start()
        {
            // Not Awake, for the bot probe's measured reason: by Start
            // every Awake has run and a mode can really be started. The
            // bot probe keeps the floor if both flags are passed.
            if (BotPerfProbe.Requested)
                return;
            if (DockyardProbes.PerfRequested || DockyardProbes.CaptureRequested)
                gameObject.AddComponent<DockyardProbes>().Begin(this);
        }

        /// <summary>Menu button: start a range session if none is
        /// running, build and bake on first entry, stand the player on
        /// the middle attacker spawn facing north.</summary>
        public void Enter()
        {
            if (_modes == null || _motor == null || _look == null)
            {
                Debug.LogError("[Dockyard] Entry is not configured; " +
                    "RangeSceneBuilder wires modes, motor and look.");
                return;
            }
            if (_modes.Phase == ModePhase.Menu ||
                _modes.Phase == ModePhase.Results)
                _modes.StartMode(TrainingModeId.Range);
            EnsureBuilt();
            _active = true;
            // Running the greybox is the point: barriers open, markers
            // as the player last left them, fog off for the visit.
            _map.SetBarriersEnabled(false);
            PushFog();
            _ui.SetMapActive(_modes.Phase == ModePhase.Playing);
            SpawnPoint spawn = MiddleSpawn(TeamId.Attack);
            Vector3 local = spawn != null
                ? _map.ToLocal(spawn.transform.position)
                : DockyardLayout.Point("AtkSpawnCenter").Local;
            Teleport(_map.ToWorld(local + Vector3.up * 0.05f), 0f);
            Debug.Log("[Dockyard] Entered Dockyard at offset " + MapOffset +
                "; NavMesh " + (_navMesh != null && _navMesh.IsBaked
                    ? _navMesh.SourceCount + " sources" : "NOT BAKED") +
                "; barriers open (O closes), F4 panel, M map, " +
                "F10 perf, L markers.");
        }

        /// <summary>The match's door: same lazy build, same bake, same
        /// cached instance and fog terms, but the greybox debug UI
        /// stays dead (its F4/M/O keys and hint line are a test rig's,
        /// not a round's) and the bounds auto-leave stands down -
        /// MatchMode decides when a match ends, including a corpse
        /// spectating from wherever it fell.</summary>
        public MapInstance EnterForMatch()
        {
            EnsureBuilt();
            _active = true;
            _matchVisit = true;
            if (_ui != null)
                _ui.SetMapActive(false);
            PushFog();
            return _map;
        }

        public void LeaveMatch()
        {
            _matchVisit = false;
            Leave();
        }

        public bool IsMatchVisit { get { return _matchVisit; } }

        private void EnsureBuilt()
        {
            if (_map != null)
                return;
            System.Diagnostics.Stopwatch clock =
                System.Diagnostics.Stopwatch.StartNew();
            _map = DockyardBuilder.Build(null, MapOffset, new MapBuildOptions
            {
                DebugMarkers = false,
                BarriersEnabled = false,
                InteriorLights = true,
                StaticGeometry = true
            });
            _navMesh = MapNavMesh.Bake(_map.Root, MapOffset);
            if (!_navMesh.IsBaked)
                Debug.LogError("[Dockyard] NavMesh bake produced no data (" +
                    _navMesh.SourceCount + " sources, " +
                    _navMesh.SettingsSummary + "). Routes in the panel " +
                    "will say so; the map itself is still walkable.");
            Texture2D minimap = Resources.Load<Texture2D>(MinimapResource);
            if (minimap == null)
                Debug.LogWarning("[Dockyard] No minimap at Resources/" +
                    MinimapResource + "; the big map draws layout rects. " +
                    "SetupProject generates it.");
            _ui = gameObject.AddComponent<MapDebugUi>();
            _ui.Initialize(_map, _navMesh, this, minimap, UiFont.Load());
            _ui.SetMapActive(false); // Enter decides, by phase
            clock.Stop();
            BuildMilliseconds = clock.ElapsedMilliseconds;
            Debug.Log("[Dockyard] Lazy build + bake " + BuildMilliseconds +
                " ms (geometry, art textures and merged meshes, NavMesh).");
        }

        private SpawnPoint MiddleSpawn(TeamId team)
        {
            SpawnPoint found = null;
            for (int i = 0; i < _map.Spawns.Count; i++)
                if (_map.Spawns[i].Team == team && _map.Spawns[i].Index == 2)
                    found = _map.Spawns[i];
            return found;
        }

        /// <summary>Leave the map without touching the session: UI
        /// dead, focus released, fog back. The geometry and bake stay
        /// cached for the next entry.</summary>
        public void Leave()
        {
            if (!_active)
                return;
            _active = false;
            if (_ui != null)
                _ui.SetMapActive(false); // releases panel focus if held
            if (_uiFocused)
                SetUiFocus(false);
            PopFog();
        }

        private void Update()
        {
            if (!_active || _modes == null || _matchVisit)
                return; // a match owns its own leaving
            // Leaving by any door, as the calibration wall does it:
            // menu, results, or a restart that put the player back in
            // an arena. The bounds test is generous - the walls are
            // 5 m and unclimbable, so outside the footprint plus a
            // margin can only mean a teleport out.
            Vector3 local = _map.ToLocal(_motor.transform.position);
            if (_modes.Phase == ModePhase.Menu ||
                _modes.Phase == ModePhase.Results ||
                local.x < DockyardLayout.BoundsX0 - 12f ||
                local.x > DockyardLayout.BoundsX1 + 12f ||
                local.z < DockyardLayout.BoundsZ0 - 12f ||
                local.z > DockyardLayout.BoundsZ1 + 12f)
            {
                Leave();
                return;
            }
            // The UI lives only in Playing. Pause deactivates it (panel
            // closed, focus released to the countdown's terms, cursor
            // left to ApplyPhase); resume reactivates it clean.
            bool playing = _modes.Phase == ModePhase.Playing;
            if (_ui != null && _ui.MapActive != playing)
                _ui.SetMapActive(playing);
            if (_uiFocused && playing)
                GameState.ControlsLocked = true;
        }

        private void OnDestroy()
        {
            if (_navMesh != null)
                _navMesh.Dispose();
        }

        // ---- IMapDebugHost -------------------------------------------------

        public void Teleport(Vector3 worldPosition, float yawDegrees)
        {
            _motor.Teleport(worldPosition);
            _look.SetView(yawDegrees, 0f);
        }

        public void SetUiFocus(bool focused)
        {
            if (focused && !_uiFocused) GameState.AcquireUiFocus();
            if (!focused && _uiFocused) GameState.ReleaseUiFocus();
            _uiFocused = focused;
            if (focused)
            {
                GameState.ControlsLocked = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }
            // Back to whatever the session says, not to a guess: a
            // countdown still running keeps the controls locked, and
            // only a playing phase takes the mouse back - pause and
            // menus own the cursor through ModeManager.ApplyPhase.
            GameState.ControlsLocked = _modes != null && _modes.IsCountingDown;
            if (_modes != null && _modes.Phase == ModePhase.Playing)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        public bool TryGetPlayerWorld(out Vector3 worldPosition,
            out float yawDegrees)
        {
            worldPosition = _motor != null
                ? _motor.transform.position : Vector3.zero;
            // The motor transform carries the look yaw (FirstPersonCamera
            // writes it every frame, recoil lives on the pivot), so this
            // is the player's own facing, not the recoiled one.
            yawDegrees = _motor != null ? _motor.transform.eulerAngles.y : 0f;
            return _motor != null;
        }

        // ---- fog ------------------------------------------------------------

        private void PushFog()
        {
            if (!_fogSaved)
            {
                _fogSaved = true;
                _fogWasOn = RenderSettings.fog;
                _fogMode = RenderSettings.fogMode;
                _fogColour = RenderSettings.fogColor;
                _fogStart = RenderSettings.fogStartDistance;
                _fogEnd = RenderSettings.fogEndDistance;
            }
            RenderSettings.fog = false;
        }

        private void PopFog()
        {
            if (!_fogSaved)
                return;
            _fogSaved = false;
            RenderSettings.fog = _fogWasOn;
            RenderSettings.fogMode = _fogMode;
            RenderSettings.fogColor = _fogColour;
            RenderSettings.fogStartDistance = _fogStart;
            RenderSettings.fogEndDistance = _fogEnd;
        }
    }

    /// <summary>
    /// Rebuilds a MapInstance handle from a saved Dockyard hierarchy,
    /// for the Editor-generated test scene: the builder's lists are not
    /// serialized, and neither are a barrier's private renderer /
    /// collider / obstacle references, so a reopened scene needs both
    /// gathered and rebound before the debug UI or the O key mean
    /// anything. Components are read where they actually are, sorted
    /// back into layout order, and occluders come from the SurfaceTag
    /// flags - the same whitelist the builder registered.
    /// </summary>
    internal static class DockyardSceneInstance
    {
        public static MapInstance FromHierarchy(Transform root)
        {
            if (root == null)
                throw new ArgumentNullException("root");
            MapInstance map = new MapInstance
            {
                Root = root,
                GeometryRoot = root.Find("Geometry"),
                RoofsRoot = root.Find("Roofs"),
                MarkersRoot = root.Find("Markers"),
                SignsRoot = root.Find("Signs"),
                DebugRoot = root.Find("DebugMarkers"),
                ArtRoot = root.Find("Art"),
                ArtRoofsRoot = root.Find("ArtRoofs"),
                ArtOverheadRoot = root.Find("ArtOverhead"),
                SpikeSpawn = root.GetComponentInChildren<SpikeSpawn>(true)
            };
            map.Spawns.AddRange(root.GetComponentsInChildren<SpawnPoint>(true));
            map.Spawns.Sort(delegate(SpawnPoint a, SpawnPoint b)
            {
                int team = ((int)a.Team).CompareTo((int)b.Team);
                return team != 0 ? team : a.Index.CompareTo(b.Index);
            });
            map.Barriers.AddRange(root.GetComponentsInChildren<BarrierVolume>(true));
            for (int i = 0; i < map.Barriers.Count; i++)
            {
                BarrierVolume barrier = map.Barriers[i];
                barrier.Bind(barrier.GetComponentInChildren<Renderer>(true),
                    barrier.GetComponent<Collider>(),
                    barrier.GetComponent<NavMeshObstacle>());
            }
            map.BuyZones.AddRange(root.GetComponentsInChildren<BuyZone>(true));
            map.PlantZones.AddRange(root.GetComponentsInChildren<PlantZone>(true));
            map.Callouts.AddRange(root.GetComponentsInChildren<CalloutZone>(true));
            map.Callouts.Sort(delegate(CalloutZone a, CalloutZone b)
            {
                return ((int)a.Region).CompareTo((int)b.Region);
            });
            map.Nodes.AddRange(root.GetComponentsInChildren<TacticalNode>(true));
            map.SurfaceTags.AddRange(root.GetComponentsInChildren<SurfaceTag>(true));
            for (int i = 0; i < map.SurfaceTags.Count; i++)
            {
                if (!map.SurfaceTags[i].BlocksSight)
                    continue;
                Collider box = map.SurfaceTags[i].GetComponent<Collider>();
                if (box != null)
                    map.Occluders.Add(box);
            }
            return map;
        }
    }

    /// <summary>
    /// Dockyard_Test's runtime half. The scene file carries the map,
    /// markers and a camera; this gathers the instance back up, bakes
    /// the NavMesh (runtime bake, same as the exe - there is no AI
    /// Navigation package and no baked asset to go stale), and hands
    /// the debug UI a fly camera as its host: F4 panel with arrows and
    /// Enter, M big map, F10 performance, L markers, O barriers, WASD
    /// plus Q/E to fly, right mouse held to look, Shift for speed. It
    /// is a test rig, not the player: no capsule, no weapons, and the
    /// exe's menu button is where the map is judged on foot.
    /// </summary>
    public sealed class DockyardTestBootstrap : MonoBehaviour, IMapDebugHost
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private MapDebugUi _ui;

        private MapInstance _map;
        private MapNavMesh _navMesh;
        private float _yaw;
        private float _pitch;
        private bool _uiFocused;

        public void Configure(Camera testCamera, MapDebugUi ui)
        {
            _camera = testCamera;
            _ui = ui;
        }

        private void Awake()
        {
            GameObject root = GameObject.Find("Dockyard");
            if (root == null || _camera == null || _ui == null)
            {
                Debug.LogError("[Dockyard] Test scene is incomplete " +
                    "(Dockyard root, camera or debug UI missing); " +
                    "regenerate it with SetupProject.");
                enabled = false;
                return;
            }
            _map = DockyardSceneInstance.FromHierarchy(root.transform);
            _map.SetBarriersEnabled(false);
            _navMesh = MapNavMesh.Bake(_map.Root, _map.Offset);
            _yaw = _camera.transform.eulerAngles.y;
            Texture2D minimap =
                Resources.Load<Texture2D>(DockyardEntry.MinimapResource);
            _ui.Initialize(_map, _navMesh, this, minimap, UiFont.Load());
            Debug.Log("[Dockyard] Test scene: NavMesh " +
                (_navMesh.IsBaked ? _navMesh.SourceCount + " sources"
                    : "NOT BAKED") +
                ", barriers open, WASD/QE fly, right mouse look, " +
                "F4/M/F10/L/O as in the exe.");
        }

        private void Update()
        {
            if (_uiFocused || _camera == null)
                return;
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yaw += delta.x * 0.12f;
                _pitch = Mathf.Clamp(_pitch - delta.y * 0.12f, -89f, 89f);
            }
            _camera.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            if (keyboard == null)
                return;
            Vector3 move = Vector3.zero;
            Transform at = _camera.transform;
            if (keyboard.wKey.isPressed) move += at.forward;
            if (keyboard.sKey.isPressed) move -= at.forward;
            if (keyboard.dKey.isPressed) move += at.right;
            if (keyboard.aKey.isPressed) move -= at.right;
            if (keyboard.eKey.isPressed) move += Vector3.up;
            if (keyboard.qKey.isPressed) move -= Vector3.up;
            float speed = keyboard.leftShiftKey.isPressed ? 30f : 9f;
            at.position += move.normalized * speed * Time.unscaledDeltaTime;
        }

        private void OnDestroy()
        {
            if (_navMesh != null)
                _navMesh.Dispose();
        }

        public void Teleport(Vector3 worldPosition, float yawDegrees)
        {
            // The debug UI sends feet plus 0.2 m; a camera wants eyes.
            _camera.transform.position =
                worldPosition + Vector3.up * (DockyardLayout.EyeHeight - 0.2f);
            _yaw = yawDegrees;
            _pitch = 0f;
            _camera.transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        public void SetUiFocus(bool focused)
        {
            _uiFocused = focused;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public bool TryGetPlayerWorld(out Vector3 worldPosition,
            out float yawDegrees)
        {
            worldPosition = _camera != null
                ? _camera.transform.position : Vector3.zero;
            yawDegrees = _yaw;
            return _camera != null;
        }
    }
}
