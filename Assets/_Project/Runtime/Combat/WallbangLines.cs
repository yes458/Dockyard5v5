using System.Collections.Generic;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>One evaluated shot line between two points at one
    /// weapon tier, through the real solver: retention is the damage
    /// fraction that arrives (0 = stopped), Layers the surfaces
    /// passed, HardestClass the toughest material crossed.</summary>
    public struct WallbangLineResult
    {
        public float Retention;
        public int Layers;
        public int SegmentsMet;
        public PenetrationMaterialClass HardestClass;
        public bool Blocked;
        public float DistanceMetres;

        public bool Usable(float threshold)
        {
            return !Blocked && Layers > 0 && Retention >= threshold;
        }
    }

    /// <summary>
    /// Line-level wallbang questions over a built map, answered with
    /// the shipping solver (PenetrationSolver.Trace) and nothing
    /// else, so the validator, the analyzer, the bot gate and the
    /// calibration range can never disagree with the gun:
    ///
    /// - Evaluate: chest-height line A to B at a tier.
    /// - ForbiddenLines: spawn-to-spawn pairs and out-of-bounds rays
    ///   must arrive with zero retention at High tier (the strongest
    ///   case; weaker tiers are then zero by the ceiling table).
    /// - MediumAndBelowLines: key-node lines a Low/Medium weapon can
    ///   actually use, listed for the map report.
    /// - BuildMatrix: key-node pairs x tiers for the analyzer asset.
    ///
    /// Tier is carried by a throwaway WeaponData because the solver
    /// reads the tier off the weapon; the multiplier is 1 so the
    /// retention is the material's alone. Lines are horizontal at a
    /// stated height (chest 1.2 m default): a wallbang is aimed at a
    /// body behind cover, not at an eye over it.
    /// </summary>
    public static class WallbangLines
    {
        public const float ChestHeight = 1.2f;
        public const float CrouchHeight = 0.75f;
        /// <summary>Retention at/above which a line counts as usable
        /// in reports and the bot gate (estimate).</summary>
        public const float UsableRetention = 0.15f;

        private static readonly WeaponData[] TierWeapons =
            new WeaponData[4];
        private static readonly PenetrationTrace Trace =
            new PenetrationTrace();

        private static WeaponData WeaponFor(PenetrationTier tier)
        {
            int i = (int)tier;
            if (TierWeapons[i] == null)
            {
                WeaponData weapon =
                    ScriptableObject.CreateInstance<WeaponData>();
                weapon.name = "WallbangLineProbe " + tier;
                weapon.hideFlags = HideFlags.DontSave;
                weapon.PenetrationTier = tier;
                weapon.PenetrationDamageMultiplier = 1f;
                TierWeapons[i] = weapon;
            }
            return TierWeapons[i];
        }

        /// <summary>Evaluate one line in world space. The bullet is
        /// given exactly the A-B distance; arriving means it was not
        /// stopped by a surface before B.</summary>
        public static WallbangLineResult Evaluate(Vector3 fromWorld,
            Vector3 toWorld, PenetrationTier tier,
            PenetrationConfig config = null)
        {
            Vector3 delta = toWorld - fromWorld;
            float distance = delta.magnitude;
            WallbangLineResult result = new WallbangLineResult
            {
                DistanceMetres = distance,
                HardestClass = PenetrationMaterialClass.Impenetrable
            };
            if (distance <= 0.01f || tier == PenetrationTier.None)
            {
                result.Blocked = tier == PenetrationTier.None;
                result.Retention = result.Blocked ? 0f : 1f;
                return result;
            }
            Physics.SyncTransforms();
            // SkipTeamAll: bodies are not map geometry - a bot
            // standing on the line must neither block the measured
            // retention nor leak its presence into a bot decision
            // that reads it (fairness, 2026-12-18 integration).
            PenetrationSolver.Trace(Trace, fromWorld,
                delta / distance, distance, WeaponFor(tier),
                config ?? PenetrationConfig.Current, null,
                float.MaxValue, HitZone.Body,
                PenetrationSolver.SkipTeamAll);
            result.SegmentsMet = Trace.SegmentCount;
            result.Layers = Trace.PenetrationCount;
            float stoppedAt = Vector3.Distance(fromWorld,
                Trace.EndPoint);
            result.Blocked = Trace.StoppedBySurface &&
                             stoppedAt < distance - 0.05f;
            result.Retention = result.Blocked
                ? 0f : Trace.FinalMultiplier;
            bool any = false;
            for (int i = 0; i < Trace.SegmentCount; i++)
            {
                PenetrationSegment segment = Trace.Segments[i];
                if (!segment.Penetrated)
                    continue;
                if (!any || segment.MaterialClass >
                        result.HardestClass)
                    result.HardestClass = segment.MaterialClass;
                any = true;
            }
            if (!any)
                result.HardestClass =
                    PenetrationMaterialClass.Impenetrable;
            return result;
        }

        public sealed class ForbiddenReport
        {
            public int SpawnPairsChecked;
            public int BoundaryRaysChecked;
            public readonly List<string> Violations =
                new List<string>();
            public bool Passed { get { return Violations.Count == 0; } }
            public string Summary()
            {
                return SpawnPairsChecked + " spawn pairs, " +
                       BoundaryRaysChecked + " boundary rays at " +
                       "High tier, " + Violations.Count +
                       " violations";
            }
        }

        /// <summary>The two forbidden families, sampled and stated:
        /// every attack spawn to every defence spawn (25 lines,
        /// chest height), and horizontal rays from every tactical
        /// node, both spawn centres and both site centres in
        /// directionsPerPoint compass directions, each traced to
        /// 2 m past the map bounds - arriving outside with any
        /// retention is a violation. Sampling is not proof; the
        /// annotation table (spawn/bounds walls impenetrable) is
        /// the construction, this is the tripwire.</summary>
        public static ForbiddenReport ForbiddenLines(MapInstance map,
            PenetrationConfig config = null,
            int directionsPerPoint = 36)
        {
            ForbiddenReport report = new ForbiddenReport();
            if (map == null)
            {
                report.Violations.Add("no built map");
                return report;
            }
            for (int i = 0; i < DockyardLayout.Spawns.Length; i++)
                for (int j = 0; j < DockyardLayout.Spawns.Length; j++)
                {
                    SpawnDef a = DockyardLayout.Spawns[i];
                    SpawnDef b = DockyardLayout.Spawns[j];
                    if (a.Team == b.Team)
                        continue;
                    Vector3 from = map.ToWorld(new Vector3(a.X,
                        ChestHeight, a.Z));
                    Vector3 to = map.ToWorld(new Vector3(b.X,
                        ChestHeight, b.Z));
                    WallbangLineResult line = Evaluate(from, to,
                        PenetrationTier.High, config);
                    report.SpawnPairsChecked++;
                    if (line.Retention > 0f)
                        report.Violations.Add("spawn " + a.Team + a.Index +
                            " -> " + b.Team + b.Index + " arrives " +
                            "with retention " +
                            line.Retention.ToString("0.00") + " through " +
                            line.Layers + " layers");
                }

            List<Vector3> origins = new List<Vector3>();
            List<string> names = new List<string>();
            for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
            {
                NodeDef node = DockyardLayout.Nodes[i];
                origins.Add(node.LocalPosition +
                            Vector3.up * ChestHeight);
                names.Add(node.Id);
            }
            origins.Add(new Vector3(0f, ChestHeight, -43f));
            names.Add("AtkSpawnCenter");
            origins.Add(new Vector3(0f, ChestHeight, 46f));
            names.Add("DefSpawnCenter");
            origins.Add(new Vector3(-20f, ChestHeight, 17f));
            names.Add("SiteACenter");
            origins.Add(new Vector3(20f, ChestHeight, 17f));
            names.Add("SiteBCenter");

            for (int p = 0; p < origins.Count; p++)
            {
                Vector3 local = origins[p];
                for (int d = 0; d < directionsPerPoint; d++)
                {
                    float yaw = d * 360f / directionsPerPoint *
                                Mathf.Deg2Rad;
                    Vector3 dir = new Vector3(Mathf.Sin(yaw), 0f,
                        Mathf.Cos(yaw));
                    float exit = BoundsExitDistance(local, dir);
                    if (exit <= 0f)
                        continue;
                    Vector3 from = map.ToWorld(local);
                    Vector3 to = map.ToWorld(local +
                        dir * (exit + 2f));
                    WallbangLineResult line = Evaluate(from, to,
                        PenetrationTier.High, config);
                    report.BoundaryRaysChecked++;
                    if (line.Retention > 0f)
                        report.Violations.Add("boundary ray from " +
                            names[p] + " yaw " +
                            (d * 360f / directionsPerPoint)
                                .ToString("0") + " exits with " +
                            "retention " +
                            line.Retention.ToString("0.00") +
                            " through " + line.Layers + " layers");
                }
            }
            return report;
        }

        /// <summary>Distance from a local point to the layout bounds
        /// rectangle along a horizontal direction, or -1 when the
        /// point is already outside.</summary>
        public static float BoundsExitDistance(Vector3 local,
            Vector3 dir)
        {
            float tMin = 0f;
            float tMax = float.MaxValue;
            if (!Slab(local.x, dir.x, DockyardLayout.BoundsX0,
                    DockyardLayout.BoundsX1, ref tMin, ref tMax) ||
                !Slab(local.z, dir.z, DockyardLayout.BoundsZ0,
                    DockyardLayout.BoundsZ1, ref tMin, ref tMax))
                return -1f;
            return tMax == float.MaxValue ? -1f : tMax;
        }

        private static bool Slab(float origin, float dir, float lo,
            float hi, ref float tMin, ref float tMax)
        {
            if (Mathf.Abs(dir) < 0.000001f)
                return origin >= lo && origin <= hi;
            float a = (lo - origin) / dir;
            float b = (hi - origin) / dir;
            if (a > b)
            {
                float swap = a; a = b; b = swap;
            }
            if (a > tMin) tMin = a;
            if (b < tMax) tMax = b;
            return tMax >= tMin;
        }

        /// <summary>Key nodes for wallbang purposes: plant, defuse,
        /// hold, peek and cover. Rotate nodes are routes, not
        /// fighting spots, and stay out of the matrix.</summary>
        public static bool IsKeyNode(NodeDef node)
        {
            return node.Type == TacticalNodeType.PlantSpot ||
                   node.Type == TacticalNodeType.DefuseSpot ||
                   node.Type == TacticalNodeType.HoldAngle ||
                   node.Type == TacticalNodeType.PeekPosition ||
                   node.Type == TacticalNodeType.CoverNode;
        }

        public static List<NodeDef> KeyNodes()
        {
            List<NodeDef> key = new List<NodeDef>();
            for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
                if (IsKeyNode(DockyardLayout.Nodes[i]))
                    key.Add(DockyardLayout.Nodes[i]);
            return key;
        }

        public sealed class ListedLine
        {
            public string FromId = "";
            public string ToId = "";
            public PenetrationTier Tier;
            public float Retention;
            public int Layers;
            public PenetrationMaterialClass HardestClass;
            public float DistanceMetres;

            public override string ToString()
            {
                return FromId + " -> " + ToId + " " + Tier +
                       " retention " + Retention.ToString("0.00") +
                       " through " + Layers + " layer(s), hardest " +
                       HardestClass + ", " +
                       DistanceMetres.ToString("0.0") + " m";
            }
        }

        /// <summary>Every usable key-node line at Low or Medium tier
        /// (the tiers a rifle/pistol player actually carries),
        /// strongest first, capped for the report. Clear lines
        /// (0 layers) are sightlines, not wallbangs, and excluded.</summary>
        public static List<ListedLine> MediumAndBelowLines(
            MapInstance map, PenetrationConfig config = null,
            int cap = 40)
        {
            List<ListedLine> lines = new List<ListedLine>();
            if (map == null)
                return lines;
            List<NodeDef> key = KeyNodes();
            PenetrationTier[] tiers =
            {
                PenetrationTier.Low, PenetrationTier.Medium
            };
            for (int i = 0; i < key.Count; i++)
                for (int j = 0; j < key.Count; j++)
                {
                    if (i == j)
                        continue;
                    Vector3 from = map.ToWorld(key[i].LocalPosition +
                        Vector3.up * ChestHeight);
                    Vector3 to = map.ToWorld(key[j].LocalPosition +
                        Vector3.up * ChestHeight);
                    for (int t = 0; t < tiers.Length; t++)
                    {
                        WallbangLineResult line = Evaluate(from, to,
                            tiers[t], config);
                        if (!line.Usable(UsableRetention))
                            continue;
                        lines.Add(new ListedLine
                        {
                            FromId = key[i].Id,
                            ToId = key[j].Id,
                            Tier = tiers[t],
                            Retention = line.Retention,
                            Layers = line.Layers,
                            HardestClass = line.HardestClass,
                            DistanceMetres = line.DistanceMetres
                        });
                    }
                }
            lines.Sort((a, b) => b.Retention.CompareTo(a.Retention));
            if (lines.Count > cap)
                lines.RemoveRange(cap, lines.Count - cap);
            return lines;
        }

        /// <summary>Fill a PenetrationAnalysisData matrix from a
        /// built map: key-node ordered pairs x Low/Medium/High,
        /// chest height, retention 0 when blocked, plus the design
        /// points evaluated on their stated lines and the
        /// plant/defuse exposure summary. The Editor analyzer owns
        /// exporting; this owns measuring, so tests can measure a
        /// synthetic map the same way.</summary>
        public static void BuildMatrix(MapInstance map,
            PenetrationAnalysisData data,
            PenetrationConfig config = null)
        {
            List<NodeDef> key = KeyNodes();
            int n = key.Count;
            data.NodeIds = new string[n];
            data.NodeTypes = new int[n];
            data.NodeRegions = new int[n];
            for (int i = 0; i < n; i++)
            {
                data.NodeIds[i] = key[i].Id;
                data.NodeTypes[i] = (int)key[i].Type;
                data.NodeRegions[i] = (int)key[i].Region;
            }
            PenetrationTier[] tiers =
            {
                PenetrationTier.Low, PenetrationTier.Medium,
                PenetrationTier.High
            };
            data.RetentionMatrix = new float[n * n * 3];
            data.LayersMatrix = new int[n * n * 3];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    if (i == j)
                        continue;
                    Vector3 from = map.ToWorld(key[i].LocalPosition +
                        Vector3.up * ChestHeight);
                    Vector3 to = map.ToWorld(key[j].LocalPosition +
                        Vector3.up * ChestHeight);
                    for (int t = 0; t < 3; t++)
                    {
                        WallbangLineResult line = Evaluate(from, to,
                            tiers[t], config);
                        int at = (i * n + j) * 3 + t;
                        data.RetentionMatrix[at] = line.Retention;
                        data.LayersMatrix[at] = line.Blocked
                            ? -1 : line.Layers;
                    }
                }

            data.DesignPoints.Clear();
            for (int i = 0; i < PenetrationDesignPoints.All.Length; i++)
            {
                PenetrationDesignPoint p =
                    PenetrationDesignPoints.All[i];
                PenetrationAnalysisData.DesignPointResult entry =
                    new PenetrationAnalysisData.DesignPointResult
                    {
                        Id = p.Id,
                        SiteLabel = p.SiteLabel,
                        GeometryId = p.GeometryId,
                        MaterialClass = p.MaterialClass,
                        ThicknessMetres = p.ThicknessMetres
                    };
                Vector3 from = map.ToWorld(p.FromLocal);
                Vector3 to = map.ToWorld(p.ToLocal);
                entry.RetentionLow = Evaluate(from, to,
                    PenetrationTier.Low, config).Retention;
                entry.RetentionMedium = Evaluate(from, to,
                    PenetrationTier.Medium, config).Retention;
                entry.RetentionHigh = Evaluate(from, to,
                    PenetrationTier.High, config).Retention;
                data.DesignPoints.Add(entry);
            }

            data.Exposures.Clear();
            for (int j = 0; j < n; j++)
            {
                if (key[j].Type != TacticalNodeType.PlantSpot &&
                    key[j].Type != TacticalNodeType.DefuseSpot)
                    continue;
                PenetrationAnalysisData.SpotExposure exposure =
                    new PenetrationAnalysisData.SpotExposure
                    {
                        NodeId = key[j].Id,
                        NodeType = key[j].Type
                    };
                for (int i = 0; i < n; i++)
                {
                    if (i == j)
                        continue;
                    for (int t = 0; t < 3; t++)
                    {
                        int at = (i * n + j) * 3 + t;
                        float retention = data.RetentionMatrix[at];
                        int layers = data.LayersMatrix[at];
                        if (layers <= 0 ||
                            retention < UsableRetention)
                            continue;
                        if (t == 0) exposure.LowLines++;
                        else if (t == 1) exposure.MediumLines++;
                        else exposure.HighLines++;
                        if (retention > exposure.WorstRetention)
                        {
                            exposure.WorstRetention = retention;
                            exposure.WorstFromId = key[i].Id;
                            exposure.WorstTier = tiers[t];
                        }
                    }
                }
                data.Exposures.Add(exposure);
            }
            data.InvalidateIndex();
        }
    }
}
