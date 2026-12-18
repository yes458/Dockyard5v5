using System;
using System.Collections.Generic;
using System.Text;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    // Own file, class name = file name.
    /// <summary>
    /// Measured wallbang reachability, written ONLY by the Editor
    /// analyzer (MapAnalyzer penetration pass, measuring through
    /// WallbangLines.BuildMatrix on a real built Dockyard with the
    /// shipping solver): key tactical nodes (plant/defuse/hold/peek/
    /// cover) as ordered pairs x Low/Medium/High weapon tiers,
    /// chest-height lines, retention 0 when blocked. Nothing here is
    /// hand-filled; an empty asset means the analyzer has not run,
    /// and consumers must say so instead of inventing a matrix -
    /// the MapAnalysisData contract, same words on purpose.
    ///
    /// Matrices are flat [ (from * NodeCount + to) * 3 + tierIndex ]
    /// with tierIndex 0/1/2 = Low/Medium/High. Layers -1 = blocked,
    /// 0 = clear sightline, &gt;0 = surfaces passed. Positions are
    /// not stored: node ids resolve through DockyardLayout.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Penetration Analysis Data",
        fileName = "PenetrationAnalysisData")]
    public sealed class PenetrationAnalysisData : ScriptableObject
    {
        public string MapId = "Dockyard";
        public string GeneratedUtc = "";
        public string Method = "";
        public float ChestHeight = WallbangLines.ChestHeight;
        public float UsableRetention = WallbangLines.UsableRetention;

        public string[] NodeIds = new string[0];
        /// <summary>(int)Maps.TacticalNodeType per node.</summary>
        public int[] NodeTypes = new int[0];
        /// <summary>(int)Maps.MapRegion per node.</summary>
        public int[] NodeRegions = new int[0];

        public float[] RetentionMatrix = new float[0];
        public int[] LayersMatrix = new int[0];

        [Serializable]
        public sealed class DesignPointResult
        {
            public string Id = "";
            public string SiteLabel = "";
            public string GeometryId = "";
            public PenetrationMaterialClass MaterialClass;
            public float ThicknessMetres;
            public float RetentionLow;
            public float RetentionMedium;
            public float RetentionHigh;

            public float Retention(PenetrationTier tier)
            {
                return tier == PenetrationTier.Low ? RetentionLow
                    : tier == PenetrationTier.Medium ? RetentionMedium
                    : tier == PenetrationTier.High ? RetentionHigh
                    : 0f;
            }
        }

        /// <summary>How exposed one plant/defuse spot is to wallbang
        /// lines from key nodes: usable lines per tier and the worst
        /// (strongest) one. Clear sightlines never count here.</summary>
        [Serializable]
        public sealed class SpotExposure
        {
            public string NodeId = "";
            public TacticalNodeType NodeType;
            public int LowLines;
            public int MediumLines;
            public int HighLines;
            public float WorstRetention;
            public string WorstFromId = "";
            public PenetrationTier WorstTier;
        }

        public List<DesignPointResult> DesignPoints =
            new List<DesignPointResult>();
        public List<SpotExposure> Exposures = new List<SpotExposure>();

        [TextArea(6, 20)]
        public string Report = "";

        [NonSerialized] private Dictionary<string, int> _index;

        public int NodeCount
        {
            get { return NodeIds == null ? 0 : NodeIds.Length; }
        }

        public bool HasMatrix
        {
            get
            {
                int n = NodeCount;
                return n > 0 && RetentionMatrix != null &&
                       RetentionMatrix.Length == n * n * 3 &&
                       LayersMatrix != null &&
                       LayersMatrix.Length == n * n * 3;
            }
        }

        public int IndexOf(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || NodeCount == 0)
                return -1;
            if (_index == null || _index.Count != NodeCount)
            {
                _index = new Dictionary<string, int>();
                for (int i = 0; i < NodeIds.Length; i++)
                    if (!string.IsNullOrEmpty(NodeIds[i]))
                        _index[NodeIds[i]] = i;
            }
            int found;
            return _index.TryGetValue(nodeId, out found) ? found : -1;
        }

        public void InvalidateIndex() { _index = null; }

        private int At(int from, int to, PenetrationTier tier)
        {
            if (!HasMatrix || from < 0 || to < 0 ||
                from >= NodeCount || to >= NodeCount ||
                tier == PenetrationTier.None)
                return -1;
            return (from * NodeCount + to) * 3 + ((int)tier - 1);
        }

        /// <summary>Retention arriving at `to` from `from` at a tier,
        /// 0 blocked, 1 clear. -1 when unmeasured.</summary>
        public float Retention(int from, int to, PenetrationTier tier)
        {
            int at = At(from, to, tier);
            return at < 0 ? -1f : RetentionMatrix[at];
        }

        public float Retention(string fromId, string toId,
            PenetrationTier tier)
        {
            return Retention(IndexOf(fromId), IndexOf(toId), tier);
        }

        /// <summary>Surfaces passed, -1 blocked/unmeasured, 0 clear.</summary>
        public int Layers(int from, int to, PenetrationTier tier)
        {
            int at = At(from, to, tier);
            return at < 0 ? -1 : LayersMatrix[at];
        }

        /// <summary>A usable wallbang (not a sightline, not a graze):
        /// at least one layer passed and retention at/above the
        /// usable threshold the matrix was measured with.</summary>
        public bool IsUsableWallbang(int from, int to,
            PenetrationTier tier)
        {
            return Layers(from, to, tier) > 0 &&
                   Retention(from, to, tier) >= UsableRetention;
        }

        /// <summary>High-value lines for the report: usable wallbangs
        /// at Medium or High with retention at/above 0.50, strongest
        /// first. Derived from the matrix, never stored separately,
        /// so it cannot drift from the measurement.</summary>
        public List<string> HighValueLines(int cap = 20)
        {
            List<string> lines = new List<string>();
            if (!HasMatrix)
                return lines;
            List<KeyValuePair<float, string>> scored =
                new List<KeyValuePair<float, string>>();
            PenetrationTier[] tiers =
            {
                PenetrationTier.Medium, PenetrationTier.High
            };
            for (int i = 0; i < NodeCount; i++)
                for (int j = 0; j < NodeCount; j++)
                {
                    if (i == j)
                        continue;
                    for (int t = 0; t < tiers.Length; t++)
                    {
                        float retention = Retention(i, j, tiers[t]);
                        if (Layers(i, j, tiers[t]) <= 0 ||
                            retention < 0.50f)
                            continue;
                        scored.Add(new KeyValuePair<float, string>(
                            retention,
                            NodeIds[i] + " -> " + NodeIds[j] + " " +
                            tiers[t] + " retention " +
                            retention.ToString("0.00") + " through " +
                            Layers(i, j, tiers[t]) + " layer(s)"));
                    }
                }
            scored.Sort((a, b) => b.Key.CompareTo(a.Key));
            for (int i = 0; i < scored.Count && i < cap; i++)
                lines.Add(scored[i].Value);
            return lines;
        }

        /// <summary>The text report the analyzer writes beside the
        /// asset: method, design points per tier, high-value lines,
        /// plant/defuse exposure. Built from the stored numbers only.</summary>
        public string BuildReport()
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Dockyard penetration analysis " +
                            GeneratedUtc);
            text.AppendLine(Method);
            text.AppendLine("Key nodes " + NodeCount +
                            ", chest height " + ChestHeight +
                            " m, usable retention >= " + UsableRetention);
            text.AppendLine();
            text.AppendLine("Design points (retention Low/Medium/High):");
            for (int i = 0; i < DesignPoints.Count; i++)
            {
                DesignPointResult p = DesignPoints[i];
                text.AppendLine("  " + p.Id + " [" + p.SiteLabel +
                    "] " + p.GeometryId + " " + p.MaterialClass + " " +
                    p.ThicknessMetres.ToString("0.00") + " m: " +
                    p.RetentionLow.ToString("0.00") + " / " +
                    p.RetentionMedium.ToString("0.00") + " / " +
                    p.RetentionHigh.ToString("0.00"));
            }
            text.AppendLine();
            text.AppendLine("High-value wallbang lines " +
                            "(Medium/High, retention >= 0.50):");
            List<string> high = HighValueLines();
            if (high.Count == 0)
                text.AppendLine("  none measured");
            for (int i = 0; i < high.Count; i++)
                text.AppendLine("  " + high[i]);
            text.AppendLine();
            text.AppendLine("Plant/defuse wallbang exposure " +
                            "(usable lines Low/Medium/High, worst):");
            for (int i = 0; i < Exposures.Count; i++)
            {
                SpotExposure e = Exposures[i];
                text.AppendLine("  " + e.NodeId + " (" + e.NodeType +
                    "): " + e.LowLines + "/" + e.MediumLines + "/" +
                    e.HighLines + ", worst " +
                    e.WorstRetention.ToString("0.00") +
                    (string.IsNullOrEmpty(e.WorstFromId)
                        ? ""
                        : " from " + e.WorstFromId + " " + e.WorstTier));
            }
            return text.ToString();
        }
    }
}
