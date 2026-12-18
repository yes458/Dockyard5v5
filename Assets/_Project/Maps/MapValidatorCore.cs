using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace FpsTraining.Maps
{
    public enum CheckStatus
    {
        Pass = 0,
        Fail = 1,
        /// <summary>The check could not run (no bake, no instance).
        /// Never counted as a pass: an unrun check and a green check
        /// must not look alike in a report.</summary>
        NotVerified = 2
    }

    public sealed class MapCheckResult
    {
        public string Id = "";
        public string Name = "";
        public CheckStatus Status = CheckStatus.NotVerified;
        public string Detail = "";
        public readonly List<string> Lines = new List<string>();
    }

    public sealed class MapValidationOptions
    {
        /// <summary>Sightline sample spacing in metres, before choke
        /// centres are added on top.</summary>
        public float SampleStep = 2f;
        /// <summary>Pairs at or under this are not raycast; the limits
        /// are 50 and 55, and a report that says so is worth more than
        /// a slower one that hides its floor.</summary>
        public float SightlinePairFloor = 30f;
        public bool IncludeCrouchSightlines = true;
        public float SnapTolerance = 0.35f;
        /// <summary>Fine grid for the narrow-neck scan. The layout grid
        /// is 0.5 m and cannot judge a 0.7 m capsule, so this is 0.1.</summary>
        public float NarrowGridStep = 0.1f;
        /// <summary>The catalogue asset to judge, or null for the
        /// built-in defaults. The Editor window should pass the real
        /// asset so an edited factor is what gets checked.</summary>
        public SurfaceCatalog Catalog;
    }

    public sealed class MapValidationReport
    {
        public readonly List<MapCheckResult> Checks = new List<MapCheckResult>();
        public string Header = "";

        public bool AllPassed
        {
            get
            {
                for (int i = 0; i < Checks.Count; i++)
                    if (Checks[i].Status != CheckStatus.Pass)
                        return false;
                return Checks.Count > 0;
            }
        }

        public bool HasFailures
        {
            get
            {
                for (int i = 0; i < Checks.Count; i++)
                    if (Checks[i].Status == CheckStatus.Fail)
                        return true;
                return false;
            }
        }

        public MapCheckResult Find(string id)
        {
            for (int i = 0; i < Checks.Count; i++)
                if (Checks[i].Id == id)
                    return Checks[i];
            return null;
        }

        public string ToText()
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Dockyard map validation");
            if (!string.IsNullOrEmpty(Header))
                text.AppendLine(Header);
            text.AppendLine("Overall: " + (AllPassed ? "PASS"
                : HasFailures ? "FAIL" : "NOT FULLY VERIFIED"));
            for (int i = 0; i < Checks.Count; i++)
            {
                MapCheckResult check = Checks[i];
                text.AppendLine();
                text.AppendLine("[" + check.Status + "] " + check.Id +
                                " - " + check.Name);
                if (!string.IsNullOrEmpty(check.Detail))
                    text.AppendLine("  " + check.Detail);
                for (int j = 0; j < check.Lines.Count; j++)
                    text.AppendLine("  " + check.Lines[j]);
            }
            return text.ToString();
        }
    }

    /// <summary>
    /// The eight checks, as plain logic the Editor window, tests and a
    /// build probe all call the same way. Honesty rules, from both plan
    /// reviews: a check that cannot run says NotVerified, a partial
    /// NavMesh path is a failure, a snap beyond tolerance is a failure,
    /// sampling states its density and its floor, and nothing here
    /// claims a sampled sightline is a mathematical proof.
    ///
    /// Where each check can run: layout, plant, choke, narrow-neck and
    /// surface checks are data and run anywhere, EditMode included.
    /// Sightlines need built colliders and Physics. Spawn, node and
    /// route checks need a baked NavMesh, which belongs in PlayMode or
    /// a build probe; in EditMode they report NotVerified unless the
    /// caller really baked one.
    ///
    /// Barriers: routes are measured with barriers open, and opening
    /// them is the caller's job, before the call. Carving is
    /// asynchronous and a synchronous Validate cannot wait it out, so
    /// this never switches barriers itself: closed barriers make the
    /// NavMesh checks NotVerified with the reason stated, instead of
    /// a false red measured against a half-carved mesh or a state
    /// quietly changed under the caller. The caller opens them,
    /// waits MapNavMesh.CarvingSettleFrames frames
    /// (MapNavMesh.SetBarriersAndSettle), validates, then restores
    /// whatever state it found. A map built with barriers open and
    /// baked that way needs no wait: nothing was switched.
    /// </summary>
    public static class MapValidatorCore
    {
        public static MapValidationReport Validate(MapInstance map,
            MapNavMesh navMesh, MapValidationOptions options = null)
        {
            if (options == null)
                options = new MapValidationOptions();
            MapValidationReport report = new MapValidationReport();
            report.Header =
                "Routes are NavMesh metres and ideal seconds at " +
                DockyardLayout.RunSpeed + " m/s rifle speed (knife 6.75, " +
                "humans accelerate and corner). Snap tolerance " +
                options.SnapTolerance + " m. NavMesh: " +
                (navMesh != null && navMesh.IsBaked
                    ? navMesh.SourceCount + " sources; " + navMesh.SettingsSummary
                    : "not baked");

            if (map != null && map.BarriersEnabled)
                report.Header += ". Barriers are CLOSED and were not " +
                    "switched: NavMesh checks are NotVerified until " +
                    "the caller opens them and waits out the carving " +
                    "settle (MapNavMesh.SetBarriersAndSettle).";

            report.Checks.Add(CheckSpawns(map, navMesh, options));
            report.Checks.Add(CheckPlantSpots(map));
            report.Checks.Add(CheckNodes(map, navMesh, options));
            report.Checks.Add(CheckRoutes(map, navMesh, options));
            report.Checks.Add(CheckSightlines(map, options));
            report.Checks.Add(CheckNarrowNecks(options));
            report.Checks.Add(CheckSurfaces(map, options));
            report.Checks.Add(CheckPenetration(map));
            report.Checks.Add(new MapCheckResult
            {
                Id = "REPORT",
                Name = "Text report",
                Status = CheckStatus.Pass,
                Detail = "MapValidationReport.ToText() carries every " +
                         "check above with its method and numbers; the " +
                         "Editor window writes it to a file."
            });
            return report;
        }

        /// <summary>The data-only checks, for EditMode and for a layout
        /// edit that should fail before anybody builds a scene.</summary>
        public static MapValidationReport ValidateLayoutData(
            MapValidationOptions options = null)
        {
            if (options == null)
                options = new MapValidationOptions();
            MapValidationReport report = new MapValidationReport
            {
                Header = "Layout data only: no scene, no Physics, no NavMesh."
            };
            report.Checks.Add(CheckPlantSpots(null));
            report.Checks.Add(CheckNodeData());
            report.Checks.Add(CheckNarrowNecks(options));
            report.Checks.Add(CheckSurfaces(null, options));
            report.Checks.Add(CheckPenetration(null));
            return report;
        }

        private static MapCheckResult Result(string id, string name,
            bool pass, string detail)
        {
            return new MapCheckResult
            {
                Id = id,
                Name = name,
                Status = pass ? CheckStatus.Pass : CheckStatus.Fail,
                Detail = detail
            };
        }

        private static MapCheckResult NotVerified(string id, string name,
            string why)
        {
            return new MapCheckResult
            {
                Id = id,
                Name = name,
                Status = CheckStatus.NotVerified,
                Detail = why
            };
        }

        private const string BarriersClosed =
            "Not run: barriers are closed. Validate does not switch " +
            "them, because carving settles frames later and a " +
            "synchronous check would measure a half-carved mesh. " +
            "Open them with MapNavMesh.SetBarriersAndSettle first.";

        private static string M(float metres)
        {
            return metres.ToString("0.00") + " m";
        }

        // ---- 1 spawns ---------------------------------------------------

        private static MapCheckResult CheckSpawns(MapInstance map,
            MapNavMesh navMesh, MapValidationOptions options)
        {
            List<string> problems = new List<string>();
            int attack = 0, defense = 0;
            for (int i = 0; i < DockyardLayout.Spawns.Length; i++)
            {
                SpawnDef spawn = DockyardLayout.Spawns[i];
                if (spawn.Team == TeamId.Attack) attack++; else defense++;
                if (!DockyardLayout.IsGroundFree(spawn.X, spawn.Z))
                    problems.Add(spawn.Team + " spawn " + spawn.Index +
                                 " is not on free ground");
                float wantYaw = spawn.Team == TeamId.Attack ? 0f : 180f;
                if (Mathf.Abs(Mathf.DeltaAngle(spawn.YawDegrees, wantYaw)) > 45f)
                    problems.Add(spawn.Team + " spawn " + spawn.Index +
                                 " faces the wrong way (" + spawn.YawDegrees + ")");
                for (int j = i + 1; j < DockyardLayout.Spawns.Length; j++)
                {
                    SpawnDef other = DockyardLayout.Spawns[j];
                    float dx = spawn.X - other.X, dz = spawn.Z - other.Z;
                    if (dx * dx + dz * dz < 1f)
                        problems.Add("spawns " + i + " and " + j + " overlap");
                }
            }
            if (attack != 5 || defense != 5)
                problems.Add("spawn counts attack " + attack +
                             " defense " + defense + ", want 5 and 5");

            if (map == null || navMesh == null || !navMesh.IsBaked ||
                map.BarriersEnabled)
            {
                MapCheckResult unverified = NotVerified("SPAWNS",
                    "Spawn points complete and on the NavMesh",
                    "Data checked (" + problems.Count + " problems). " +
                    (map != null && map.BarriersEnabled ? BarriersClosed
                        : "NavMesh part not run because nothing is baked."));
                unverified.Lines.AddRange(problems);
                if (problems.Count > 0)
                    unverified.Status = CheckStatus.Fail;
                return unverified;
            }

            for (int i = 0; i < map.Spawns.Count; i++)
            {
                Vector3 snapped;
                if (!navMesh.TrySnap(map.Spawns[i].transform.position,
                        options.SnapTolerance, out snapped))
                    problems.Add(map.Spawns[i].Team + " spawn " +
                                 map.Spawns[i].Index +
                                 " does not snap to the NavMesh within " +
                                 options.SnapTolerance + " m");
            }
            MapCheckResult result = Result("SPAWNS",
                "Spawn points complete and on the NavMesh",
                problems.Count == 0 && map.Spawns.Count == 10,
                map.Spawns.Count + " spawns, snap tolerance " +
                options.SnapTolerance + " m with height checked.");
            result.Lines.AddRange(problems);
            return result;
        }

        // ---- 2 plant spots ------------------------------------------------

        private static MapCheckResult CheckPlantSpots(MapInstance map)
        {
            List<string> problems = new List<string>();
            List<string> lines = new List<string>();
            SiteId[] sites = { SiteId.A, SiteId.B };
            for (int s = 0; s < sites.Length; s++)
            {
                MapRegion region = sites[s] == SiteId.A
                    ? MapRegion.SiteA : MapRegion.SiteB;
                int count = 0, hidden = 0;
                if (map == null)
                {
                    // Data only, and only here: no scene exists, so the
                    // layout rect and the layout points are the honest
                    // subject.
                    MapRect rect = sites[s] == SiteId.A
                        ? DockyardLayout.PlantZoneA : DockyardLayout.PlantZoneB;
                    for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
                    {
                        NodeDef node = DockyardLayout.Nodes[i];
                        if (node.Type != TacticalNodeType.PlantSpot ||
                            node.Region != region)
                            continue;
                        count++;
                        if (node.Hidden)
                            hidden++;
                        if (!rect.Contains(node.X, node.Z))
                            problems.Add(node.Id +
                                         " is outside its plant zone");
                    }
                }
                else
                {
                    // A real instance is judged as it stands: the zone
                    // must exist with its trigger, and the points are
                    // the scene nodes' own transforms. No layout-rect
                    // fallback - a deleted zone or a spot dragged out
                    // of it is exactly what this check exists to catch,
                    // and a Detail claiming ClosestPoint over a rect
                    // test would be a lie in the report.
                    PlantZone zone = map.PlantZoneFor(sites[s]);
                    if (zone == null)
                        problems.Add("site " + sites[s] +
                                     " has no PlantZone in the scene");
                    else if (zone.GetComponent<Collider>() == null)
                        problems.Add("site " + sites[s] +
                                     " PlantZone has no trigger collider");
                    for (int i = 0; i < map.Nodes.Count; i++)
                    {
                        TacticalNode node = map.Nodes[i];
                        if (node == null ||
                            node.Type != TacticalNodeType.PlantSpot ||
                            node.Region != region)
                            continue;
                        count++;
                        if (node.Hidden)
                            hidden++;
                        if (zone != null &&
                            zone.GetComponent<Collider>() != null &&
                            !zone.ContainsWorld(node.transform.position))
                            problems.Add(node.Id +
                                " scene transform is outside its plant " +
                                "zone trigger");
                    }
                }
                lines.Add("Site " + sites[s] + ": " + count +
                          " plant spots, " + hidden + " hidden");
                if (count < 3)
                    problems.Add("site " + sites[s] + " has under 3 plant spots");
                if (hidden < 1)
                    problems.Add("site " + sites[s] + " has no hidden plant spot");
            }
            MapCheckResult result = Result("PLANT_SPOTS",
                "At least three plant spots per site, inside the zone",
                problems.Count == 0,
                map != null
                    ? "Scene nodes at their own transforms, inside tested " +
                      "through the trigger collider ClosestPoint; a " +
                      "missing zone or trigger fails, with no layout " +
                      "fallback."
                    : "Data only: inside tested against the layout rect.");
            result.Lines.AddRange(lines);
            result.Lines.AddRange(problems);
            return result;
        }

        // ---- 3 nodes --------------------------------------------------------

        /// <summary>Node data against the layout: on a real surface with
        /// half a metre of clearance, peek points included. This is the
        /// check that catches a node typed into a container.</summary>
        public static MapCheckResult CheckNodeData()
        {
            List<string> problems = new List<string>();
            int[] perType = new int[Enum.GetValues(typeof(TacticalNodeType)).Length];
            for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
            {
                NodeDef node = DockyardLayout.Nodes[i];
                perType[(int)node.Type]++;
                if (!ClearAt(node.X, node.Y, node.Z))
                    problems.Add(node.Id + " is not on a surface with 0.5 m clearance");
                if (node.Type == TacticalNodeType.PeekPosition &&
                    !ClearAt(node.PeekX, node.Y, node.PeekZ))
                    problems.Add(node.Id + " peek point has no 0.5 m clearance");
            }
            foreach (TacticalNodeType type in Enum.GetValues(typeof(TacticalNodeType)))
                if (perType[(int)type] == 0)
                    problems.Add("no " + type + " nodes at all");
            MapCheckResult result = Result("NODE_DATA",
                "Tactical node data on surfaces with clearance",
                problems.Count == 0,
                DockyardLayout.Nodes.Length + " nodes, six types, " +
                "0.5 m ring sampled at 16 angles.");
            result.Lines.AddRange(problems);
            return result;
        }

        private static bool ClearAt(float x, float y, float z)
        {
            if (!SurfaceAt(x, y, z))
                return false;
            for (int i = 0; i < 16; i++)
            {
                float angle = i * Mathf.PI / 8f;
                if (!SurfaceAt(x + Mathf.Cos(angle) * 0.5f, y,
                        z + Mathf.Sin(angle) * 0.5f))
                    return false;
            }
            return true;
        }

        private static bool SurfaceAt(float x, float y, float z)
        {
            float floor = DockyardLayout.FloorHeightAt(x, z);
            return floor >= 0f && Mathf.Abs(floor - y) < 0.6f;
        }

        /// <summary>The scene's nodes against the layout's, by count
        /// and ID set. Without this an empty or thinned node list
        /// passes by having nothing to complain about - the validator
        /// green over a scene somebody deleted half the markers from.</summary>
        private static List<string> NodeIdentityProblems(MapInstance map)
        {
            List<string> problems = new List<string>();
            if (map == null)
                return problems;
            if (map.Nodes.Count != DockyardLayout.Nodes.Length)
                problems.Add("scene has " + map.Nodes.Count +
                             " tactical nodes, layout expects " +
                             DockyardLayout.Nodes.Length);
            HashSet<string> expected = new HashSet<string>();
            for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
                expected.Add(DockyardLayout.Nodes[i].Id);
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < map.Nodes.Count; i++)
            {
                TacticalNode node = map.Nodes[i];
                if (node == null || string.IsNullOrEmpty(node.Id))
                {
                    problems.Add("scene node " + i + " is null or has no ID");
                    continue;
                }
                if (!seen.Add(node.Id))
                    problems.Add("duplicate node ID " + node.Id);
                if (!expected.Contains(node.Id))
                    problems.Add("unexpected node ID " + node.Id);
            }
            foreach (string id in expected)
                if (!seen.Contains(id))
                    problems.Add("missing node " + id);
            return problems;
        }

        private static MapCheckResult CheckNodes(MapInstance map,
            MapNavMesh navMesh, MapValidationOptions options)
        {
            MapCheckResult data = CheckNodeData();
            List<string> identity = NodeIdentityProblems(map);
            if (map == null || navMesh == null || !navMesh.IsBaked ||
                map.BarriersEnabled)
            {
                MapCheckResult unverified = NotVerified("NODES",
                    "Nodes on the NavMesh and reachable from both spawns",
                    "Data part: " + data.Status + "; scene identity " +
                    (map == null ? "not checked, no instance"
                        : identity.Count + " problems") + ". " +
                    (map != null && map.BarriersEnabled ? BarriersClosed
                        : "NavMesh part not run because nothing is baked."));
                unverified.Lines.AddRange(data.Lines);
                unverified.Lines.AddRange(identity);
                if (data.Status == CheckStatus.Fail || identity.Count > 0)
                    unverified.Status = CheckStatus.Fail;
                return unverified;
            }

            List<string> problems = new List<string>(data.Lines);
            problems.AddRange(identity);
            Vector3 attack = map.ToWorld(
                DockyardLayout.Point("AtkSpawnCenter").Local);
            Vector3 defense = map.ToWorld(
                DockyardLayout.Point("DefSpawnCenter").Local);
            for (int i = 0; i < map.Nodes.Count; i++)
            {
                TacticalNode node = map.Nodes[i];
                if (node == null)
                    continue; // already a named identity problem
                Vector3 at = node.transform.position;
                Vector3 snapped;
                if (!navMesh.TrySnap(at, options.SnapTolerance, out snapped))
                {
                    problems.Add(node.Id + " does not snap to the NavMesh");
                    continue;
                }
                if (!navMesh.IsReachable(attack, at, options.SnapTolerance))
                    problems.Add(node.Id + " is not reachable from attack spawn");
                if (!navMesh.IsReachable(defense, at, options.SnapTolerance))
                    problems.Add(node.Id + " is not reachable from defense spawn");
            }
            MapCheckResult result = Result("NODES",
                "Nodes on the NavMesh and reachable from both spawns",
                problems.Count == 0,
                map.Nodes.Count + " of " + DockyardLayout.Nodes.Length +
                " expected nodes by ID; complete paths only, snap " +
                options.SnapTolerance + " m, height checked so the " +
                "platform node cannot snap to the ground.");
            result.Lines.AddRange(problems);
            return result;
        }

        // ---- 4 routes -------------------------------------------------------

        private static MapCheckResult CheckRoutes(MapInstance map,
            MapNavMesh navMesh, MapValidationOptions options)
        {
            if (map != null && map.BarriersEnabled)
                return NotVerified("ROUTES", "Route timings",
                    BarriersClosed);
            if (map == null || navMesh == null || !navMesh.IsBaked)
                return NotVerified("ROUTES", "Route timings",
                    "Not run: no baked NavMesh. The cloud Python mirror " +
                    "is an iteration tool and is not accepted here.");

            List<string> lines = new List<string>();
            bool pass = true;
            for (int i = 0; i < DockyardLayout.Routes.Length; i++)
            {
                RouteDef route = DockyardLayout.Routes[i];
                float length;
                if (!navMesh.TryRouteLength(map, route, out length,
                        options.SnapTolerance))
                {
                    pass = false;
                    lines.Add(route.Id + ": NO COMPLETE PATH (" +
                              route.FromId + " to " + route.ToId +
                              (string.IsNullOrEmpty(route.ViaId)
                                  ? "" : " via " + route.ViaId) + ")");
                    continue;
                }
                float seconds = length / DockyardLayout.RunSpeed;
                bool ok = seconds >= route.MinSeconds &&
                          seconds <= route.MaxSeconds;
                pass &= ok;
                lines.Add(route.Id + ": " + M(length) + ", " +
                          seconds.ToString("0.00") + " s ideal, target " +
                          route.MinSeconds + "-" + route.MaxSeconds +
                          " s (" + (route.MinSeconds * DockyardLayout.RunSpeed) +
                          "-" + (route.MaxSeconds * DockyardLayout.RunSpeed) +
                          " m) " + (ok ? "ok" : "OUT"));
            }

            // The representative spawn is the hard gate above; all five
            // per team are reported so a slow corner spawn is visible
            // instead of averaged away.
            lines.Add("All spawns, metres to each site centre:");
            for (int i = 0; i < map.Spawns.Count; i++)
            {
                SpawnPoint spawn = map.Spawns[i];
                float toA, toB;
                bool okA = navMesh.TryPathLength(spawn.transform.position,
                    map.ToWorld(DockyardLayout.Point("SiteACenter").Local),
                    out toA, options.SnapTolerance);
                bool okB = navMesh.TryPathLength(spawn.transform.position,
                    map.ToWorld(DockyardLayout.Point("SiteBCenter").Local),
                    out toB, options.SnapTolerance);
                if (!okA || !okB)
                    pass = false;
                lines.Add("  " + spawn.Team + " " + spawn.Index + ": A " +
                          (okA ? M(toA) : "no path") + ", B " +
                          (okB ? M(toB) : "no path"));
            }

            MapCheckResult result = Result("ROUTES", "Route timings", pass,
                "Eight named routes from fixed representative " +
                "endpoints are the hard gate, seconds included; mid " +
                "routes forced through MidLinkMid. Seconds are metres / " +
                DockyardLayout.RunSpeed + ", an ideal, not a human " +
                "time. The all-spawns metres below are information " +
                "only - no time limit is judged on a corner spawn - " +
                "except that a missing complete path still fails.");
            result.Lines.AddRange(lines);
            return result;
        }

        // ---- 5 sightlines -----------------------------------------------------

        private static MapCheckResult CheckSightlines(MapInstance map,
            MapValidationOptions options)
        {
            if (map == null || map.Occluders.Count == 0)
                return NotVerified("SIGHTLINES", "Longest straight sightline",
                    "Not run: no built instance with registered occluders.");
            Physics.SyncTransforms();

            // Sample points from the raw layout, eroded once by the
            // capsule radius. Points taken from a NavMesh would already
            // be eroded and eroding again would lose the wall-hugging
            // lines that matter most. Floor height is per point, so the
            // platform and ramp are sampled at their real heights, and
            // choke centres are added because doorways are where long
            // lines thread through.
            List<Vector3> local = new List<Vector3>();
            float step = Mathf.Max(0.5f, options.SampleStep);
            for (float x = DockyardLayout.BoundsX0 + 0.5f;
                 x <= DockyardLayout.BoundsX1; x += step)
                for (float z = DockyardLayout.BoundsZ0 + 0.5f;
                     z <= DockyardLayout.BoundsZ1; z += step)
                    AddSample(local, x, z);
            for (int i = 0; i < DockyardLayout.Chokes.Length; i++)
                AddSample(local, DockyardLayout.Chokes[i].X,
                    DockyardLayout.Chokes[i].Z);
            for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
                local.Add(DockyardLayout.Nodes[i].LocalPosition);

            HashSet<Collider> occluders = new HashSet<Collider>(map.Occluders);
            List<string> lines = new List<string>();
            bool pass = true;
            float[] eyeHeights = options.IncludeCrouchSightlines
                ? new[] { DockyardLayout.EyeHeight, 1.12f }
                : new[] { DockyardLayout.EyeHeight };
            string[] eyeNames = { "standing eye 1.62", "crouch eye 1.12" };

            for (int e = 0; e < eyeHeights.Length; e++)
            {
                float best = 0f, bestLong = 0f;
                Vector3 bestA = Vector3.zero, bestB = Vector3.zero;
                Vector3 longA = Vector3.zero, longB = Vector3.zero;
                int pairs = 0, truncated = 0;
                RaycastHit[] buffer = new RaycastHit[64];
                for (int i = 0; i < local.Count; i++)
                    for (int j = i + 1; j < local.Count; j++)
                    {
                        Vector3 a = local[i] + Vector3.up * eyeHeights[e];
                        Vector3 b = local[j] + Vector3.up * eyeHeights[e];
                        float distance = Vector3.Distance(a, b);
                        if (distance <= options.SightlinePairFloor)
                            continue;
                        pairs++;
                        Vector3 worldA = map.ToWorld(a);
                        Vector3 direction = (map.ToWorld(b) - worldA).normalized;
                        int hits = Physics.RaycastNonAlloc(worldA, direction,
                            buffer, distance - 0.05f, ~0,
                            QueryTriggerInteraction.Ignore);
                        if (hits >= buffer.Length)
                            truncated++;
                        bool blocked = false;
                        for (int h = 0; h < hits; h++)
                            if (occluders.Contains(buffer[h].collider))
                            {
                                blocked = true;
                                break;
                            }
                        if (blocked)
                            continue;
                        if (DockyardLayout.IsALongSightline(a, b))
                        {
                            if (distance > bestLong)
                            {
                                bestLong = distance;
                                longA = a;
                                longB = b;
                            }
                        }
                        else if (distance > best)
                        {
                            best = distance;
                            bestA = a;
                            bestB = b;
                        }
                    }
                bool ok = best <= DockyardLayout.MaxSightline &&
                          bestLong <= DockyardLayout.MaxALongSightline &&
                          truncated == 0;
                pass &= ok;
                lines.Add(eyeNames[e] + ": longest general " +
                          (best > 0f ? M(best) + " from " + bestA + " to " + bestB
                                     : "none over the " +
                                       options.SightlinePairFloor + " m floor") +
                          " (limit " + DockyardLayout.MaxSightline + "); " +
                          "longest A Long " +
                          (bestLong > 0f ? M(bestLong) + " from " + longA +
                                           " to " + longB
                                         : "none over the floor") +
                          " (limit " + DockyardLayout.MaxALongSightline +
                          "); pairs raycast " + pairs +
                          (truncated > 0 ? "; TRUNCATED raycasts " + truncated : ""));
            }

            MapCheckResult result = Result("SIGHTLINES",
                "Longest straight sightline", pass,
                (pass ? "Sampling found no over-limit sightline; that " +
                        "is a sampled pass, not a proof: "
                      : "Sampling found an over-limit sightline or a " +
                        "truncated raycast: ") +
                local.Count + " points at " +
                step + " m spacing plus choke centres and nodes, eroded " +
                "once by " + DockyardLayout.AgentRadius + " m, real floor " +
                "heights, pairs over " + options.SightlinePairFloor +
                " m raycast against the builder's " + map.Occluders.Count +
                " registered occluders with triggers ignored. An A Long " +
                "line must pass through the Long lane with both ends west " +
                "of x -18; everything else gets the general limit.");
            result.Lines.AddRange(lines);
            return result;
        }

        private static void AddSample(List<Vector3> local, float x, float z)
        {
            float floor = DockyardLayout.FloorHeightAt(x, z);
            if (floor < 0f)
                return;
            float r = DockyardLayout.AgentRadius;
            float[] dx = { r, -r, 0f, 0f };
            float[] dz = { 0f, 0f, r, -r };
            for (int i = 0; i < 4; i++)
            {
                float near = DockyardLayout.FloorHeightAt(x + dx[i], z + dz[i]);
                if (near < 0f || Mathf.Abs(near - floor) > 0.6f)
                    return;
            }
            local.Add(new Vector3(x, floor, z));
        }

        // ---- 6 narrow necks ---------------------------------------------------

        /// <summary>
        /// Two questions, kept apart. First, every named choke is
        /// re-measured from the data and must keep 2.5 m. Second, the
        /// ground is rasterised fine, eroded by the capsule radius, and
        /// the eroded space must stay one connected piece: if erosion
        /// splits the map, some neck is narrower than the capsule
        /// whatever the named chokes say. What this does not prove is
        /// that nobody can ever feel stuck - a slit under 0.7 m cannot
        /// be entered at all, and corner feel is a playtest question.
        /// The platform is a ground obstacle here; its ramp width is a
        /// named choke above.
        /// </summary>
        private static MapCheckResult CheckNarrowNecks(
            MapValidationOptions options)
        {
            List<string> lines = new List<string>();
            bool pass = true;
            for (int i = 0; i < DockyardLayout.Chokes.Length; i++)
            {
                ChokeDef choke = DockyardLayout.Chokes[i];
                float measured = DockyardLayout.MeasureChoke(choke);
                bool ok = measured >= DockyardLayout.MinLaneWidth - 0.06f;
                pass &= ok;
                lines.Add(choke.Id + ": declared " + choke.DeclaredWidth +
                          " m, measured " + M(measured) +
                          (ok ? "" : "  UNDER " + DockyardLayout.MinLaneWidth));
            }

            float step = Mathf.Clamp(options.NarrowGridStep, 0.05f, 0.25f);
            int nx = Mathf.CeilToInt(
                (DockyardLayout.BoundsX1 - DockyardLayout.BoundsX0) / step);
            int nz = Mathf.CeilToInt(
                (DockyardLayout.BoundsZ1 - DockyardLayout.BoundsZ0) / step);
            bool[,] free = new bool[nx, nz];
            float[,] distance = new float[nx, nz];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float x = DockyardLayout.BoundsX0 + (i + 0.5f) * step;
                    float z = DockyardLayout.BoundsZ0 + (j + 0.5f) * step;
                    free[i, j] = DockyardLayout.IsGroundFree(x, z);
                    distance[i, j] = free[i, j] ? 1e6f : 0f;
                }
            // Two-pass chamfer distance to the nearest blocked cell.
            float diagonal = step * 1.41421f;
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    if (!free[i, j]) continue;
                    float best = distance[i, j];
                    if (i > 0) best = Mathf.Min(best, distance[i - 1, j] + step);
                    if (j > 0) best = Mathf.Min(best, distance[i, j - 1] + step);
                    if (i > 0 && j > 0)
                        best = Mathf.Min(best, distance[i - 1, j - 1] + diagonal);
                    if (i > 0 && j + 1 < nz)
                        best = Mathf.Min(best, distance[i - 1, j + 1] + diagonal);
                    distance[i, j] = best;
                }
            for (int i = nx - 1; i >= 0; i--)
                for (int j = nz - 1; j >= 0; j--)
                {
                    if (!free[i, j]) continue;
                    float best = distance[i, j];
                    if (i + 1 < nx) best = Mathf.Min(best, distance[i + 1, j] + step);
                    if (j + 1 < nz) best = Mathf.Min(best, distance[i, j + 1] + step);
                    if (i + 1 < nx && j + 1 < nz)
                        best = Mathf.Min(best, distance[i + 1, j + 1] + diagonal);
                    if (i + 1 < nx && j > 0)
                        best = Mathf.Min(best, distance[i + 1, j - 1] + diagonal);
                    distance[i, j] = best;
                }

            bool[,] eroded = new bool[nx, nz];
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                    eroded[i, j] = free[i, j] &&
                                   distance[i, j] > DockyardLayout.AgentRadius;

            List<int> components = new List<int>();
            bool[,] seen = new bool[nx, nz];
            Queue<int> queue = new Queue<int>();
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    if (!eroded[i, j] || seen[i, j])
                        continue;
                    int size = 0;
                    queue.Clear();
                    queue.Enqueue(i * nz + j);
                    seen[i, j] = true;
                    while (queue.Count > 0)
                    {
                        int cell = queue.Dequeue();
                        int x = cell / nz, z = cell % nz;
                        size++;
                        int[] dx = { 1, -1, 0, 0 };
                        int[] dz = { 0, 0, 1, -1 };
                        for (int k = 0; k < 4; k++)
                        {
                            int a = x + dx[k], b = z + dz[k];
                            if (a < 0 || b < 0 || a >= nx || b >= nz ||
                                !eroded[a, b] || seen[a, b])
                                continue;
                            seen[a, b] = true;
                            queue.Enqueue(a * nz + b);
                        }
                    }
                    components.Add(size);
                }
            components.Sort();
            components.Reverse();
            bool connected = components.Count == 1;
            pass &= connected;
            lines.Add("Eroded ground at " + step + " m grid, radius " +
                      DockyardLayout.AgentRadius + " m: " +
                      components.Count + " component(s), sizes " +
                      string.Join(", ", components.ConvertAll(
                          c => c.ToString()).ToArray()) + " cells" +
                      (connected ? "" : "  SPLIT - a neck is under capsule width"));

            MapCheckResult result = Result("NARROW_NECKS",
                "Choke widths and capsule-width connectivity", pass,
                "Named chokes re-measured in 0.05 m steps; connectivity " +
                "on a " + step + " m grid eroded by the capsule radius, " +
                "because the 0.5 m layout grid cannot judge a 0.7 m " +
                "capsule. Chamfer distance is approximate to about a " +
                "cell, and this finds accidental necks, not corner feel.");
            result.Lines.AddRange(lines);
            return result;
        }

        // ---- 7 surfaces ---------------------------------------------------------

        private static MapCheckResult CheckSurfaces(MapInstance map,
            MapValidationOptions options)
        {
            List<string> problems = new List<string>();
            SurfaceCatalog catalog = options.Catalog;
            bool ownCatalog = catalog == null;
            if (ownCatalog)
                catalog = ScriptableObject.CreateInstance<SurfaceCatalog>();
            problems.AddRange(catalog.Problems());
            if (ownCatalog)
            {
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(catalog);
                else
                    UnityEngine.Object.DestroyImmediate(catalog);
            }

            if (DockyardLayout.CeilingHeight < 4f)
                problems.Add("ceiling under 4 m");
            float rampRun = DockyardLayout.RampRect.Width;
            float rampDegrees = Mathf.Atan2(DockyardLayout.PlatformHeight,
                rampRun) * Mathf.Rad2Deg;
            if (rampDegrees > 30f)
                problems.Add("ramp is " + rampDegrees.ToString("0.0") +
                             " degrees, over the 30 degree design cap");

            string detail;
            if (map == null)
            {
                HashSet<SurfaceType> present = new HashSet<SurfaceType>
                {
                    SurfaceType.Ground, SurfaceType.Concrete,
                    SurfaceType.Metal, SurfaceType.Glass
                };
                for (int i = 0; i < DockyardLayout.Covers.Length; i++)
                    present.Add(DockyardLayout.Covers[i].Surface);
                foreach (SurfaceType type in Enum.GetValues(typeof(SurfaceType)))
                    if (!present.Contains(type))
                        problems.Add("no " + type + " in the layout data");
                detail = "Data only. Ramp " + rampDegrees.ToString("0.0") +
                         " degrees over " + M(rampRun) + ", ceiling " +
                         M(DockyardLayout.CeilingHeight) + ", no designed steps.";
            }
            else
            {
                HashSet<SurfaceType> present = new HashSet<SurfaceType>();
                HashSet<string> ids = new HashSet<string>();
                for (int i = 0; i < map.SurfaceTags.Count; i++)
                {
                    SurfaceTag tag = map.SurfaceTags[i];
                    if (!Enum.IsDefined(typeof(SurfaceType), tag.Surface))
                        problems.Add(tag.GeometryId + " has an undefined surface");
                    present.Add(tag.Surface);
                    if (string.IsNullOrEmpty(tag.GeometryId) ||
                        !ids.Add(tag.GeometryId))
                        problems.Add("duplicate or empty geometry id: " +
                                     tag.GeometryId);
                }
                foreach (SurfaceType type in Enum.GetValues(typeof(SurfaceType)))
                    if (!present.Contains(type))
                        problems.Add("no " + type + " geometry built");
                Renderer[] renderers =
                    map.GeometryRoot.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i].GetComponent<SurfaceTag>() == null)
                        problems.Add("untagged geometry: " + renderers[i].name);
                Renderer[] roofs =
                    map.RoofsRoot.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < roofs.Length; i++)
                {
                    SurfaceTag tag = roofs[i].GetComponent<SurfaceTag>();
                    if (tag == null || tag.IncludeInNavMesh)
                        problems.Add("roof untagged or in the bake: " +
                                     roofs[i].name);
                }
                detail = map.SurfaceTags.Count + " tagged solids, " +
                         renderers.Length + " geometry renderers, " +
                         roofs.Length + " roofs excluded from the bake. " +
                         "Ramp " + rampDegrees.ToString("0.0") +
                         " degrees, ceiling " +
                         M(DockyardLayout.CeilingHeight) + ".";
            }

            MapCheckResult result = Result("SURFACES",
                "Surface types, catalogue, ceiling and ramp",
                problems.Count == 0, detail);
            result.Lines.AddRange(problems);
            return result;
        }

        // ---- 8 penetration annotation + design points -----------------
        // Data half (design points vs layout/annotation table) runs
        // anywhere; the scene half audits every built collider for a
        // PenetrationSurface. The forbidden-line half (spawn-to-spawn
        // and out-of-bounds zero, Medium-and-below line list) needs
        // the Runtime solver and tiers, so it lives in
        // FpsTraining.WallbangLines and the Editor validator appends
        // it as its own check; Maps must not reference Runtime.
        private static MapCheckResult CheckPenetration(MapInstance map)
        {
            List<string> problems =
                PenetrationDesignPoints.Problems();
            List<string> lines = new List<string>();
            for (int i = 0; i < PenetrationDesignPoints.All.Length; i++)
            {
                PenetrationDesignPoint p =
                    PenetrationDesignPoints.All[i];
                lines.Add(p.Id + " [" + p.SiteLabel + "] " +
                          p.GeometryId + " " + p.MaterialClass + " " +
                          p.ThicknessMode + " " +
                          p.ThicknessMetres.ToString("0.00") + " m");
            }
            string detail = PenetrationDesignPoints.All.Length +
                " design points (A " +
                PenetrationDesignPoints.CountForSite("A") + ", B " +
                PenetrationDesignPoints.CountForSite("B") + ", Mid " +
                PenetrationDesignPoints.CountForSite("Mid") + ").";
            if (map == null)
            {
                detail += " Data only: collider audit not run " +
                          "(no built map).";
            }
            else
            {
                PenetrationAnnotation.AuditResult audit =
                    PenetrationAnnotation.Audit(map.Root);
                detail += " Audit: " + audit.Summary() + ".";
                problems.AddRange(audit.Problems);
                if (map.PenetrationSurfaces.Count !=
                        map.SurfaceTags.Count)
                    problems.Add("penetration surfaces " +
                                 map.PenetrationSurfaces.Count +
                                 " != surface tags " +
                                 map.SurfaceTags.Count);
            }
            MapCheckResult result = Result("PENETRATION",
                "Penetration annotation and wallbang design points",
                problems.Count == 0, detail);
            result.Lines.AddRange(lines);
            result.Lines.AddRange(problems);
            return result;
        }
    }
}
