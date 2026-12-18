using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FpsTraining.Maps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Measures Dockyard for the tactical AI, from the real map and
    /// nothing else: a fresh unsaved scene, DockyardBuilder at the
    /// origin (art off - it carries no colliders by contract, and the
    /// validator proves the greybox solids are identical), a real
    /// MapNavMesh bake, then
    ///
    ///   - every ordered pair of the 46 tactical nodes through
    ///     NavMesh.CalculatePath (MapNavMesh.TryPathLength): polyline
    ///     metres and ideal seconds at MovementConfig.RunSpeed.
    ///     Only PathComplete counts; PathPartial/invalid is recorded
    ///     -1 (unreachable) and is NEVER an arrival or a travel time
    ///     (plan reviews 2026-12-16).
    ///   - eye-height (1.62 m) raycasts between node eyes against the
    ///     builder's registered occluders only, with sight distance;
    ///   - callout coverage, hold exposure/cover/long-short-line scores,
    ///     named routes (via points honoured) and anchor-to-anchor
    ///     region routes;
    ///   - a validation report: isolated or unreachable nodes,
    ///     uncovered callouts, plant spots without defuse or post-plant
    ///     coverage.
    ///
    /// The asset is exported, read back from disk and checked before
    /// this returns; the tactical catalog is pointed at it when one
    /// exists. Editor bake honesty is the same as the map validator's:
    /// if the bake produces nothing this throws instead of writing a
    /// matrix of guesses, and PlayMode/exe runs remain the runtime
    /// evidence. No number in MapAnalysisData is hand-filled.
    ///
    ///   Unity -batchmode -quit -projectPath . -executeMethod
    ///     FpsTraining.EditorTools.MapAnalyzer.RunBatch
    /// </summary>
    public static class MapAnalyzer
    {
        private const string Root = "Assets/_Project";
        private const float NodeSnapTolerance = 0.35f;
        // Anchors are label points, not authored stand points, so they
        // get a wider (still height-checked) snap; node pairs do not.
        private const float AnchorSnapTolerance = 2.5f;

        [MenuItem("FpsTraining/Analyze Dockyard For Tactical AI")]
        public static void RunFromMenu() { AnalyzeAndExport(); }

        /// <summary>The batchmode door. Throws on a failed bake or hard
        /// validation errors, after writing the report.</summary>
        public static void RunBatch() { AnalyzeAndExport(); }

        public static MapAnalysisData AnalyzeAndExport()
        {
            if (!Application.isBatchMode &&
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException(
                    "[Tactical] analysis cancelled at the save prompt.");
            DockyardSceneBuilder.EnsureConfigs();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            MapInstance map = DockyardBuilder.Build(null, Vector3.zero,
                new MapBuildOptions
                {
                    DebugMarkers = true,
                    BarriersEnabled = false,
                    InteriorLights = false,
                    StaticGeometry = true,
                    Art = false
                });
            MapNavMesh navMesh = MapNavMesh.Bake(map.Root, Vector3.zero);
            try
            {
                if (!navMesh.IsBaked)
                    throw new InvalidOperationException(
                        "[Tactical] Editor NavMesh bake produced no data; " +
                        "refusing to write an invented matrix. Sources=" +
                        navMesh.SourceCount);
                MapAnalysisData data = Measure(map, navMesh);
                Export(data);
                ExportPenetration(map);
                return data;
            }
            finally
            {
                navMesh.Dispose();
            }
        }

        private static float RunSpeed()
        {
            MovementConfig config = AssetDatabase.LoadAssetAtPath<MovementConfig>(
                Root + "/Config/MovementConfig.asset");
            return config != null && config.RunSpeed > 0f
                ? config.RunSpeed : DockyardLayout.RunSpeed;
        }

        private static MapAnalysisData Measure(MapInstance map, MapNavMesh navMesh)
        {
            NodeDef[] nodes = DockyardLayout.Nodes;
            int n = nodes.Length;
            float speed = RunSpeed();
            MapAnalysisData data = ScriptableObject.CreateInstance<MapAnalysisData>();
            data.MapId = "Dockyard";
            data.GeneratedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            data.RunSpeed = speed;
            data.EyeHeight = DockyardLayout.EyeHeight;
            data.SnapTolerance = NodeSnapTolerance;
            data.Method = "DockyardBuilder at origin (art off), MapNavMesh bake (" +
                navMesh.SourceCount + " sources; " + navMesh.SettingsSummary +
                "), NavMesh.CalculatePath polyline per ordered node pair, " +
                "PathComplete only (partial = -1, never arrival), seconds = " +
                "metres / " + speed + " m/s MovementConfig run speed; eye " +
                DockyardLayout.EyeHeight + " m raycasts vs " + map.Occluders.Count +
                " builder occluders. Editor bake; Unity " + Application.unityVersion + ".";

            data.NodeIds = new string[n];
            data.NodeLocalPositions = new Vector3[n];
            data.NodeRegions = new int[n];
            data.NodeTypes = new int[n];
            for (int i = 0; i < n; i++)
            {
                data.NodeIds[i] = nodes[i].Id;
                data.NodeLocalPositions[i] = nodes[i].LocalPosition;
                data.NodeRegions[i] = (int)nodes[i].Region;
                data.NodeTypes[i] = (int)nodes[i].Type;
            }

            // ---- travel matrix: directed, pathfound both ways --------------
            data.TravelMetresMatrix = new float[n * n];
            data.TravelSecondsMatrix = new float[n * n];
            int unreachable = 0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    float metres;
                    bool ok = navMesh.TryPathLength(
                        map.ToWorld(nodes[i].LocalPosition),
                        map.ToWorld(nodes[j].LocalPosition),
                        out metres, NodeSnapTolerance);
                    data.TravelMetresMatrix[i * n + j] = ok ? metres : -1f;
                    data.TravelSecondsMatrix[i * n + j] =
                        ok ? metres / speed : -1f;
                    if (!ok) unreachable++;
                }

            // ---- visibility matrix: eye to eye, occluders only ----------------
            Physics.SyncTransforms();
            HashSet<Collider> occluders = new HashSet<Collider>(map.Occluders);
            RaycastHit[] buffer = new RaycastHit[64];
            data.VisibleMatrix = new bool[n * n];
            data.SightDistanceMatrix = new float[n * n];
            int truncated = 0;
            for (int i = 0; i < n; i++)
            {
                data.VisibleMatrix[i * n + i] = true;
                for (int j = i + 1; j < n; j++)
                {
                    Vector3 a = map.ToWorld(nodes[i].LocalPosition +
                        Vector3.up * DockyardLayout.EyeHeight);
                    Vector3 b = map.ToWorld(nodes[j].LocalPosition +
                        Vector3.up * DockyardLayout.EyeHeight);
                    float distance = Vector3.Distance(a, b);
                    bool visible = LineClear(a, b, occluders, buffer,
                        ref truncated);
                    data.VisibleMatrix[i * n + j] = visible;
                    data.VisibleMatrix[j * n + i] = visible;
                    data.SightDistanceMatrix[i * n + j] = visible ? distance : -1f;
                    data.SightDistanceMatrix[j * n + i] = visible ? distance : -1f;
                }
            }

            MeasureCallouts(data, map, nodes, occluders, buffer, ref truncated);
            MeasureHolds(data, nodes);
            MeasureRoutes(data, map, navMesh, speed);
            Validate(data, nodes, unreachable, truncated);
            data.InvalidateIndex();
            return data;
        }

        private static bool LineClear(Vector3 a, Vector3 b,
            HashSet<Collider> occluders, RaycastHit[] buffer, ref int truncated)
        {
            float distance = Vector3.Distance(a, b);
            if (distance <= 0.1f) return true;
            int hits = Physics.RaycastNonAlloc(a, (b - a).normalized, buffer,
                distance - 0.05f, ~0, QueryTriggerInteraction.Ignore);
            if (hits >= buffer.Length) truncated++;
            for (int h = 0; h < hits; h++)
                if (occluders.Contains(buffer[h].collider)) return false;
            return true;
        }

        private static void MeasureCallouts(MapAnalysisData data, MapInstance map,
            NodeDef[] nodes, HashSet<Collider> occluders, RaycastHit[] buffer,
            ref int truncated)
        {
            for (int c = 0; c < map.Callouts.Count; c++)
            {
                CalloutZone zone = map.Callouts[c];
                MapAnalysisData.CalloutCoverage entry =
                    new MapAnalysisData.CalloutCoverage { Region = zone.Region };
                List<string> ids = new List<string>();
                Vector3 anchorEye = map.ToWorld(zone.LocalAnchor +
                    Vector3.up * (DockyardLayout.FloorHeightAt(
                        zone.LocalAnchor.x, zone.LocalAnchor.z) +
                        DockyardLayout.EyeHeight));
                for (int i = 0; i < nodes.Length; i++)
                {
                    if (!zone.ContainsLocal(nodes[i].LocalPosition)) continue;
                    ids.Add(nodes[i].Id);
                    if (nodes[i].Type == TacticalNodeType.HoldAngle)
                        entry.HoldNodeCount++;
                    if (nodes[i].Type == TacticalNodeType.CoverNode)
                        entry.CoverNodeCount++;
                    Vector3 eye = map.ToWorld(nodes[i].LocalPosition +
                        Vector3.up * DockyardLayout.EyeHeight);
                    if (LineClear(anchorEye, eye, occluders, buffer, ref truncated))
                        entry.AnchorVisibleNodeCount++;
                }
                entry.NodeCount = ids.Count;
                entry.NodeIds = ids.ToArray();
                entry.AnchorCoverageFraction = ids.Count > 0
                    ? entry.AnchorVisibleNodeCount / (float)ids.Count : 0f;
                data.Callouts.Add(entry);
            }
        }

        private static void MeasureHolds(MapAnalysisData data, NodeDef[] nodes)
        {
            int n = nodes.Length;
            for (int i = 0; i < n; i++)
            {
                if (nodes[i].Type != TacticalNodeType.HoldAngle) continue;
                MapAnalysisData.HoldScore score =
                    new MapAnalysisData.HoldScore { NodeId = nodes[i].Id };
                float nearestCover = -1f;
                for (int j = 0; j < n; j++)
                {
                    if (j == i) continue;
                    if (data.VisibleMatrix[i * n + j])
                    {
                        score.ExposureCount++;
                        float d = data.SightDistanceMatrix[i * n + j];
                        if (d > score.LongestSightMetres)
                            score.LongestSightMetres = d;
                        if (d >= 20f) score.LongLineCount++;
                        else if (d < 12f) score.ShortLineCount++;
                    }
                    if (nodes[j].Type == TacticalNodeType.CoverNode)
                    {
                        float travel = data.TravelMetresMatrix[i * n + j];
                        if (travel >= 0f &&
                            (nearestCover < 0f || travel < nearestCover))
                            nearestCover = travel;
                    }
                }
                score.ExposureScore = n > 1
                    ? score.ExposureCount / (float)(n - 1) : 0f;
                score.NearestCoverMetres = nearestCover;
                score.CoverScore = nearestCover < 0f ? 0f
                    : Mathf.Clamp01(1f - nearestCover / 20f);
                // Estimate shape, stated: mostly cover and concealment,
                // a little credit for owning a real long line.
                score.Score = Mathf.Clamp01(
                    0.45f * score.CoverScore +
                    0.40f * (1f - score.ExposureScore) +
                    0.15f * Mathf.Clamp01(score.LongLineCount / 3f));
                data.HoldScores.Add(score);
            }
        }

        private static void MeasureRoutes(MapAnalysisData data, MapInstance map,
            MapNavMesh navMesh, float speed)
        {
            for (int i = 0; i < DockyardLayout.Routes.Length; i++)
            {
                RouteDef route = DockyardLayout.Routes[i];
                float metres;
                bool ok = navMesh.TryRouteLength(map, route, out metres,
                    NodeSnapTolerance);
                data.NamedRoutes.Add(new MapAnalysisData.RouteTiming
                {
                    Id = route.Id, FromId = route.FromId, ToId = route.ToId,
                    Reachable = ok, Metres = ok ? metres : -1f,
                    Seconds = ok ? metres / speed : -1f
                });
            }
            RegionAnchor[] anchors = DockyardLayout.Anchors;
            for (int i = 0; i < anchors.Length; i++)
                for (int j = 0; j < anchors.Length; j++)
                {
                    if (i == j) continue;
                    Vector3 from = new Vector3(anchors[i].X,
                        DockyardLayout.FloorHeightAt(anchors[i].X, anchors[i].Z),
                        anchors[i].Z);
                    Vector3 to = new Vector3(anchors[j].X,
                        DockyardLayout.FloorHeightAt(anchors[j].X, anchors[j].Z),
                        anchors[j].Z);
                    float metres;
                    bool ok = navMesh.TryPathLength(map.ToWorld(from),
                        map.ToWorld(to), out metres, AnchorSnapTolerance);
                    data.RegionRoutes.Add(new MapAnalysisData.RouteTiming
                    {
                        Id = anchors[i].Region + "_TO_" + anchors[j].Region,
                        FromId = anchors[i].Region.ToString(),
                        ToId = anchors[j].Region.ToString(),
                        Reachable = ok, Metres = ok ? metres : -1f,
                        Seconds = ok ? metres / speed : -1f
                    });
                }
        }

        private static void Validate(MapAnalysisData data, NodeDef[] nodes,
            int unreachablePairs, int truncatedRaycasts)
        {
            int n = nodes.Length;
            StringBuilder report = new StringBuilder();
            report.AppendLine("Dockyard tactical analysis " + data.GeneratedUtc);
            report.AppendLine(data.Method);
            report.AppendLine("Nodes " + n + ", ordered pairs " + (n * (n - 1)) +
                ", unreachable (incl. PathPartial) " + unreachablePairs +
                ", truncated raycasts " + truncatedRaycasts + ".");
            if (truncatedRaycasts > 0)
                data.ValidationErrors.Add(truncatedRaycasts +
                    " visibility raycasts filled the 64-hit buffer; " +
                    "visibility cannot be trusted until the buffer grows.");

            for (int i = 0; i < n; i++)
            {
                int outOk = 0, inOk = 0;
                for (int j = 0; j < n; j++)
                {
                    if (j == i) continue;
                    if (data.TravelSecondsMatrix[i * n + j] >= 0f) outOk++;
                    if (data.TravelSecondsMatrix[j * n + i] >= 0f) inOk++;
                }
                if (outOk == 0 || inOk == 0)
                    data.ValidationErrors.Add(nodes[i].Id + " is isolated (out " +
                        outOk + ", in " + inOk + ")");
                else if (outOk < n - 1 || inOk < n - 1)
                    data.ValidationErrors.Add(nodes[i].Id + " cannot reach/be " +
                        "reached from every node (out " + outOk + "/" + (n - 1) +
                        ", in " + inOk + "/" + (n - 1) + ")");
            }

            for (int c = 0; c < data.Callouts.Count; c++)
            {
                MapAnalysisData.CalloutCoverage entry = data.Callouts[c];
                report.AppendLine("Callout " + entry.Region + ": " +
                    entry.NodeCount + " nodes (" + entry.HoldNodeCount +
                    " hold, " + entry.CoverNodeCount + " cover), anchor sees " +
                    entry.AnchorVisibleNodeCount + ".");
                if (entry.NodeCount == 0)
                {
                    bool spawn = entry.Region == MapRegion.AtkSpawn ||
                                 entry.Region == MapRegion.DefSpawn;
                    string line = "callout " + entry.Region + " has no tactical nodes";
                    if (spawn) data.ValidationWarnings.Add(line + " (spawn, expected)");
                    else data.ValidationErrors.Add(line);
                }
            }

            // Every plant spot needs a reachable defuse spot on its site
            // and post-plant coverage: a hold/cover node of the site
            // within 8 s of travel. Line of sight to the plant spot is
            // reported, not required - hidden plants are hidden.
            for (int i = 0; i < n; i++)
            {
                if (nodes[i].Type != TacticalNodeType.PlantSpot) continue;
                bool defuse = false, post = false;
                int los = 0;
                for (int j = 0; j < n; j++)
                {
                    if (nodes[j].Region != nodes[i].Region) continue;
                    float travel = data.TravelSecondsMatrix[j * n + i];
                    if (nodes[j].Type == TacticalNodeType.DefuseSpot &&
                        travel >= 0f) defuse = true;
                    if ((nodes[j].Type == TacticalNodeType.HoldAngle ||
                         nodes[j].Type == TacticalNodeType.CoverNode) &&
                        travel >= 0f && travel <= 8f) post = true;
                    if (j != i && data.VisibleMatrix[j * n + i]) los++;
                }
                report.AppendLine("Plant " + nodes[i].Id + ": defuse " + defuse +
                    ", post-plant within 8 s " + post + ", site nodes with " +
                    "line of sight " + los + ".");
                if (!defuse)
                    data.ValidationErrors.Add(nodes[i].Id +
                        " has no reachable defuse spot on its site");
                if (!post)
                    data.ValidationErrors.Add(nodes[i].Id +
                        " has no hold/cover post-plant node within 8 s");
            }

            for (int i = 0; i < data.NamedRoutes.Count; i++)
            {
                MapAnalysisData.RouteTiming r = data.NamedRoutes[i];
                report.AppendLine("Route " + r.Id + ": " + (r.Reachable
                    ? r.Metres.ToString("0.00") + " m, " +
                      r.Seconds.ToString("0.00") + " s ideal"
                    : "UNREACHABLE"));
                if (!r.Reachable)
                    data.ValidationErrors.Add("named route " + r.Id + " unreachable");
            }
            int badRegions = 0;
            for (int i = 0; i < data.RegionRoutes.Count; i++)
                if (!data.RegionRoutes[i].Reachable) badRegions++;
            if (badRegions > 0)
                data.ValidationWarnings.Add(badRegions +
                    " anchor-to-anchor region routes unreachable at " +
                    AnchorSnapTolerance + " m snap (anchors are label points)");

            // Patch v2: defuse-spot coverage from the measured
            // visibility matrix (never the distance fallback here -
            // the analyzer just measured the real thing).
            {
                BeliefMap belief = BeliefMap.ForDockyard(Vector3.zero, data);
                if (!belief.UsingVisibilityMatrix)
                    data.ValidationWarnings.Add(
                        "defuse coverage skipped: no visibility matrix");
                else
                {
                    List<int> defuseIdx = new List<int>();
                    List<int> coverIdx = new List<int>();
                    for (int i = 0; i < n; i++)
                    {
                        if (nodes[i].Type == TacticalNodeType.DefuseSpot)
                            defuseIdx.Add(i);
                        if (nodes[i].Type == TacticalNodeType.HoldAngle ||
                            nodes[i].Type == TacticalNodeType.CoverNode)
                            coverIdx.Add(i);
                    }
                    DefuseCoverageWarning[] warnings =
                        new DefuseCoverageWarning[defuseIdx.Count];
                    int count = DefuseContestLogic.BuildCoverageWarnings(
                        belief, defuseIdx.ToArray(), defuseIdx.Count,
                        coverIdx.ToArray(), coverIdx.Count, warnings);
                    for (int i = 0; i < count; i++)
                    {
                        DefuseCoverageWarning w = warnings[i];
                        string line = "defuse spot " +
                            nodes[w.DefuseNodeIndex].Id + " covered by " +
                            w.CoverNodesWithSight + "/" +
                            w.CoverNodesChecked + " hold/cover nodes (" +
                            w.CoverageFraction.ToString("0.00") +
                            "), worst uncovered approach yaw " +
                            w.WorstUncoveredYawDegrees.ToString("0") +
                            " deg, severity " + w.Severity;
                        data.ValidationWarnings.Add(line);
                        report.AppendLine("Coverage " + line);
                    }
                    if (count == 0)
                        report.AppendLine(
                            "Coverage: every defuse spot is watched.");
                }
            }

            report.AppendLine("Errors " + data.ValidationErrors.Count +
                ", warnings " + data.ValidationWarnings.Count + ".");
            for (int i = 0; i < data.ValidationErrors.Count; i++)
                report.AppendLine("ERROR " + data.ValidationErrors[i]);
            for (int i = 0; i < data.ValidationWarnings.Count; i++)
                report.AppendLine("WARN " + data.ValidationWarnings[i]);
            data.ValidationReport = report.ToString();
        }

        private static void Export(MapAnalysisData measured)
        {
            TacticalAssetPaths.EnsureFolders(Root);
            string path = TacticalAssetPaths.Analysis(Root);
            MapAnalysisData asset = AssetDatabase.LoadAssetAtPath<MapAnalysisData>(path);
            if (asset == null)
            {
                AssetDatabase.CreateAsset(measured, path);
                asset = measured;
            }
            else
            {
                EditorUtility.CopySerialized(measured, asset);
                UnityEngine.Object.DestroyImmediate(measured);
            }
            asset.InvalidateIndex();
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Read back what actually landed on disk, not what we meant.
            MapAnalysisData readBack =
                AssetDatabase.LoadAssetAtPath<MapAnalysisData>(path);
            if (readBack == null || !readBack.HasMatrix ||
                readBack.NodeCount != DockyardLayout.Nodes.Length)
                throw new InvalidOperationException(
                    "[Tactical] analysis read-back failed at " + path +
                    " (nodes " + (readBack == null ? -1 : readBack.NodeCount) +
                    ", want " + DockyardLayout.Nodes.Length + ")");

            TacticalCatalog catalog = AssetDatabase.LoadAssetAtPath<TacticalCatalog>(
                TacticalAssetPaths.Catalog(Root));
            if (catalog != null)
            {
                catalog.Analysis = readBack;
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssets();
                List<string> problems = catalog.Problems(readBack);
                if (problems.Count > 0)
                    throw new InvalidOperationException(
                        "[Tactical] plans do not fit the measured map:\n" +
                        string.Join("\n", problems.ToArray()));
            }

            string reportPath = Path.Combine(Directory.GetCurrentDirectory(),
                "Tools", "tactical-map-analysis.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(
                Path.GetFullPath(reportPath)));
            File.WriteAllText(reportPath, readBack.ValidationReport);
            Debug.Log("[Tactical] analysis exported and read back: " +
                readBack.NodeCount + " nodes, " + readBack.Callouts.Count +
                " callouts, " + readBack.HoldScores.Count + " hold scores, " +
                readBack.RegionRoutes.Count + " region routes -> " + path +
                "\n" + readBack.ValidationReport);
            if (readBack.ValidationErrors.Count > 0)
                throw new InvalidOperationException(
                    "[Tactical] map analysis validation FAILED; see " + reportPath);
        }

        /// <summary>
        /// Penetration pass over the same built map: key-node pairs
        /// x Low/Medium/High chest-height lines through the shipping
        /// solver (WallbangLines.BuildMatrix), the eight design
        /// points on their stated lines, plant/defuse exposure, and
        /// the forbidden-line tripwire (spawn-to-spawn and
        /// out-of-bounds zero at High). Exported as
        /// Resources/Tactical/PenetrationAnalysisData.asset beside
        /// the tactical analysis, read back and checked, with the
        /// text report in Tools/penetration-map-analysis.txt. A
        /// forbidden-line violation fails the run: that is a map
        /// leak, not a tuning opinion.
        /// </summary>
        private static void ExportPenetration(MapInstance map)
        {
            PenetrationAnalysisData data =
                ScriptableObject.CreateInstance<
                    PenetrationAnalysisData>();
            data.MapId = "Dockyard";
            data.GeneratedUtc =
                DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            data.Method = "DockyardBuilder at origin (art off), " +
                "PenetrationSolver.Trace chest-height (" +
                WallbangLines.ChestHeight + " m) lines between key " +
                "nodes (plant/defuse/hold/peek/cover) at " +
                "Low/Medium/High tiers, PenetrationConfig.Current " +
                "ceilings/retention, usable retention >= " +
                WallbangLines.UsableRetention + ". Editor " +
                "measurement; Unity " + Application.unityVersion + ".";
            WallbangLines.BuildMatrix(map, data);
            WallbangLines.ForbiddenReport forbidden =
                WallbangLines.ForbiddenLines(map);
            List<WallbangLines.ListedLine> mediumBelow =
                WallbangLines.MediumAndBelowLines(map);

            StringBuilder report = new StringBuilder();
            report.Append(data.BuildReport());
            report.AppendLine();
            report.AppendLine("Forbidden lines: " +
                              forbidden.Summary());
            for (int i = 0; i < forbidden.Violations.Count; i++)
                report.AppendLine("  VIOLATION " +
                                  forbidden.Violations[i]);
            report.AppendLine();
            report.AppendLine("Medium-and-below usable lines " +
                              "(top " + mediumBelow.Count + "):");
            for (int i = 0; i < mediumBelow.Count; i++)
                report.AppendLine("  " + mediumBelow[i]);
            data.Report = report.ToString();

            TacticalAssetPaths.EnsureFolders(Root);
            string path = TacticalAssetPaths.Dir(Root) +
                          "/PenetrationAnalysisData.asset";
            PenetrationAnalysisData asset =
                AssetDatabase.LoadAssetAtPath<
                    PenetrationAnalysisData>(path);
            if (asset == null)
            {
                AssetDatabase.CreateAsset(data, path);
                asset = data;
            }
            else
            {
                EditorUtility.CopySerialized(data, asset);
                UnityEngine.Object.DestroyImmediate(data);
            }
            asset.InvalidateIndex();
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            PenetrationAnalysisData readBack =
                AssetDatabase.LoadAssetAtPath<
                    PenetrationAnalysisData>(path);
            if (readBack == null || !readBack.HasMatrix ||
                readBack.DesignPoints.Count !=
                    PenetrationDesignPoints.All.Length)
                throw new InvalidOperationException(
                    "[Penetration] analysis read-back failed at " +
                    path);
            string reportPath = Path.Combine(
                Directory.GetCurrentDirectory(), "Tools",
                "penetration-map-analysis.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(
                Path.GetFullPath(reportPath)));
            File.WriteAllText(reportPath, readBack.Report);
            Debug.Log("[Penetration] analysis exported and read " +
                      "back: " + readBack.NodeCount + " key nodes, " +
                      readBack.DesignPoints.Count +
                      " design points, " + readBack.Exposures.Count +
                      " exposures -> " + path + "\n" +
                      readBack.Report);
            if (!forbidden.Passed)
                throw new InvalidOperationException(
                    "[Penetration] forbidden-line violations; see " +
                    reportPath);
        }
    }
}
