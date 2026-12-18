using System;
using System.Collections.Generic;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    // Own file, class name = file name.
    /// <summary>
    /// Measured Dockyard analysis, written ONLY by Editor/MapAnalyzer
    /// from a real built map: NavMesh.CalculatePath polyline lengths
    /// between every pair of tactical nodes, eye-height (1.62 m)
    /// raycasts against the builder's registered occluders, callout
    /// coverage, hold scores and anchor/route timings. Nothing here is
    /// hand-filled; an empty asset means the analyzer has not run, and
    /// consumers must say so instead of inventing a matrix.
    ///
    /// Matrices are flat row-major [from * NodeCount + to]. Travel is
    /// directed (each direction pathfound separately), -1 = no complete
    /// NavMesh path. Seconds are ideal constant-speed time at RunSpeed
    /// (MovementConfig rifle run speed, 5.4 m/s shipped): no
    /// acceleration, no cornering, exactly like the map validator.
    /// Positions are map-local.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Map Analysis Data",
        fileName = "MapAnalysisData")]
    public sealed class MapAnalysisData : ScriptableObject
    {
        public string MapId = "Dockyard";
        public string GeneratedUtc = "";
        public string Method = "";
        public float RunSpeed = 5.4f;
        public float EyeHeight = 1.62f;
        public float SnapTolerance = 0.35f;

        public string[] NodeIds = new string[0];
        public Vector3[] NodeLocalPositions = new Vector3[0];
        /// <summary>(int)Maps.MapRegion per node.</summary>
        public int[] NodeRegions = new int[0];
        /// <summary>(int)Maps.TacticalNodeType per node.</summary>
        public int[] NodeTypes = new int[0];

        public float[] TravelMetresMatrix = new float[0];
        public float[] TravelSecondsMatrix = new float[0];
        public bool[] VisibleMatrix = new bool[0];
        /// <summary>Eye-to-eye metres when visible, -1 when blocked.</summary>
        public float[] SightDistanceMatrix = new float[0];

        [Serializable]
        public sealed class CalloutCoverage
        {
            public MapRegion Region;
            public int NodeCount;
            public int HoldNodeCount;
            public int CoverNodeCount;
            /// <summary>Nodes of this callout visible from its anchor eye.</summary>
            public int AnchorVisibleNodeCount;
            public float AnchorCoverageFraction;
            public string[] NodeIds = new string[0];
        }

        [Serializable]
        public sealed class HoldScore
        {
            public string NodeId = "";
            /// <summary>Other nodes with eye line of sight to this hold.</summary>
            public int ExposureCount;
            /// <summary>ExposureCount / (nodes-1), 0 hidden .. 1 seen from everywhere.</summary>
            public float ExposureScore;
            /// <summary>1 at a cover node, fading to 0 at 20 m of NavMesh travel. Estimate shape.</summary>
            public float CoverScore;
            public float NearestCoverMetres = -1f;
            public float LongestSightMetres;
            /// <summary>Visible lines at or over 20 m / under 12 m.</summary>
            public int LongLineCount;
            public int ShortLineCount;
            /// <summary>Composite 0..1: cover and low exposure up, some long line up. Estimate.</summary>
            public float Score;
        }

        [Serializable]
        public sealed class RouteTiming
        {
            public string Id = "";
            public string FromId = "";
            public string ToId = "";
            public bool Reachable;
            public float Metres = -1f;
            public float Seconds = -1f;
        }

        public List<CalloutCoverage> Callouts = new List<CalloutCoverage>();
        public List<HoldScore> HoldScores = new List<HoldScore>();
        /// <summary>DockyardLayout.Routes, via points honoured.</summary>
        public List<RouteTiming> NamedRoutes = new List<RouteTiming>();
        /// <summary>Callout anchor to callout anchor, all ordered pairs.</summary>
        public List<RouteTiming> RegionRoutes = new List<RouteTiming>();

        /// <summary>Hard problems: isolated/unreachable nodes, plant
        /// spots without defuse or post-plant coverage.</summary>
        public List<string> ValidationErrors = new List<string>();
        /// <summary>Soft findings, e.g. a spawn callout with no nodes.</summary>
        public List<string> ValidationWarnings = new List<string>();
        [TextArea(6, 20)]
        public string ValidationReport = "";

        [NonSerialized] private Dictionary<string, int> _index;

        public int NodeCount { get { return NodeIds == null ? 0 : NodeIds.Length; } }

        public bool HasMatrix
        {
            get
            {
                int n = NodeCount;
                return n > 0 && TravelSecondsMatrix != null &&
                       TravelSecondsMatrix.Length == n * n &&
                       VisibleMatrix != null && VisibleMatrix.Length == n * n;
            }
        }

        public int IndexOf(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || NodeCount == 0) return -1;
            if (_index == null || _index.Count != NodeCount)
            {
                _index = new Dictionary<string, int>();
                for (int i = 0; i < NodeIds.Length; i++)
                    if (!string.IsNullOrEmpty(NodeIds[i])) _index[NodeIds[i]] = i;
            }
            int found;
            return _index.TryGetValue(nodeId, out found) ? found : -1;
        }

        /// <summary>Call after the analyzer rewrites the arrays in place.</summary>
        public void InvalidateIndex() { _index = null; }

        public float TravelSeconds(int from, int to)
        {
            if (!HasMatrix || from < 0 || to < 0 ||
                from >= NodeCount || to >= NodeCount) return -1f;
            return TravelSecondsMatrix[from * NodeCount + to];
        }

        public float TravelMetres(int from, int to)
        {
            if (!HasMatrix || TravelMetresMatrix == null ||
                TravelMetresMatrix.Length != NodeCount * NodeCount ||
                from < 0 || to < 0 || from >= NodeCount || to >= NodeCount)
                return -1f;
            return TravelMetresMatrix[from * NodeCount + to];
        }

        public bool IsVisible(int from, int to)
        {
            if (!HasMatrix || from < 0 || to < 0 ||
                from >= NodeCount || to >= NodeCount) return false;
            return VisibleMatrix[from * NodeCount + to];
        }

        public float SightDistance(int from, int to)
        {
            if (!HasMatrix || SightDistanceMatrix == null ||
                SightDistanceMatrix.Length != NodeCount * NodeCount ||
                from < 0 || to < 0 || from >= NodeCount || to >= NodeCount)
                return -1f;
            return SightDistanceMatrix[from * NodeCount + to];
        }

        public bool TryTravelSeconds(string fromId, string toId, out float seconds)
        {
            seconds = TravelSeconds(IndexOf(fromId), IndexOf(toId));
            return seconds >= 0f;
        }

        public HoldScore ScoreFor(string nodeId)
        {
            for (int i = 0; i < HoldScores.Count; i++)
                if (HoldScores[i].NodeId == nodeId) return HoldScores[i];
            return null;
        }
    }
}
