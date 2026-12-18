using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Maps
{
    /// <summary>
    /// One designed wallbang: a named solid, the shot line it exists
    /// for, and the annotation it must carry. Positions are map-local
    /// chest-height points (1.2 m; the A back wall is a 1.3 m low
    /// wall, so its line is 1.0 m, crouch-defuse height). The points
    /// are data the validator, analyzer and tests all read, so a
    /// design point cannot quietly rot when a cover moves: Problems()
    /// re-checks the geometry id, the annotation table and that both
    /// ends still stand on free ground.
    /// </summary>
    [Serializable]
    public struct PenetrationDesignPoint
    {
        public string Id;
        /// <summary>"A", "B" or "Mid".</summary>
        public string SiteLabel;
        public string GeometryId;
        public PenetrationMaterialClass MaterialClass;
        public PenetrationThicknessMode ThicknessMode;
        /// <summary>Charged thickness: the fixed value, or the panel
        /// depth a measured shot pays at normal incidence.</summary>
        public float ThicknessMetres;
        public Vector3 FromLocal;
        public Vector3 ToLocal;
        public string FromNodeId;
        public string ToNodeId;
        public string Note;

        public PenetrationDesignPoint(string id, string siteLabel,
            string geometryId, PenetrationMaterialClass materialClass,
            PenetrationThicknessMode thicknessMode, float thicknessMetres,
            Vector3 fromLocal, Vector3 toLocal, string fromNodeId,
            string toNodeId, string note)
        {
            Id = id;
            SiteLabel = siteLabel;
            GeometryId = geometryId;
            MaterialClass = materialClass;
            ThicknessMode = thicknessMode;
            ThicknessMetres = thicknessMetres;
            FromLocal = fromLocal;
            ToLocal = toLocal;
            FromNodeId = fromNodeId;
            ToNodeId = toNodeId;
            Note = note;
        }
    }

    /// <summary>
    /// The eight designed wallbang points (A x3, B x4, Mid x1).
    /// Retention under the shipped config (near 0.90, far 0.50 at the
    /// ceiling; ceilings Soft 0.30/0.60/1.00, Hard 0/0.40/0.90,
    /// Metal 0/0/0.30 for Low/Medium/High):
    ///
    ///   A1 office partition  Soft  0.15 measured  Low .70 Med .80 High .84
    ///   A2 container long    Metal 0.08 fixed     High .79 only
    ///   A3 back wall panel   Hard  0.20 fixed     Med .70 High .81
    ///   B1 warehouse sheet   Metal 0.12 measured  High .74 only
    ///   B2 container back    Metal 0.08 fixed     High .79 only
    ///   B3 tall metal crate  Metal 0.10 fixed     High .77 only
    ///   B4 warehouse crates  Soft  0.25 fixed     Low .57 Med .73 High .80
    ///   M1 mid container     Metal 0.08 fixed     High .79 only
    ///
    /// Metal being High-only is the config's stated table, so B's
    /// metal points are Sheriff/Operator lines and B4 is B's
    /// every-tier line; A gets one of each kind. If playtests want
    /// rifles through containers, that is a config ceiling change
    /// (Metal Medium above 0), not a map change - the analyzer
    /// matrix will show the new lines immediately.
    /// </summary>
    public static class PenetrationDesignPoints
    {
        public static readonly PenetrationDesignPoint[] All =
        {
            new PenetrationDesignPoint(
                "A1_OfficePartition", "A", "SiteAOfficePartition",
                PenetrationMaterialClass.Soft,
                PenetrationThicknessMode.Measured, 0.15f,
                new Vector3(-12.2f, 1.2f, 13.5f),
                new Vector3(-14.5f, 1.2f, 12f),
                "", "Plant_AEast",
                "A Short exit corridor shoots the east plant through " +
                "the office partition; every tier, the teaching point."),
            new PenetrationDesignPoint(
                "A2_ContainerLong", "A", "SiteAContainerLong",
                PenetrationMaterialClass.Metal,
                PenetrationThicknessMode.Fixed, 0.08f,
                new Vector3(-24.5f, 1.2f, 11f),
                new Vector3(-24.5f, 1.2f, 16.5f),
                "Hold_ALongExit", "Plant_AHidden",
                "Long exit taps the hidden plant through the container " +
                "shell; Sheriff/Operator only."),
            new PenetrationDesignPoint(
                "A3_BackWallPanel", "A", "SiteABackWall",
                PenetrationMaterialClass.Hard,
                PenetrationThicknessMode.Fixed, 0.20f,
                new Vector3(-15f, 1.0f, 26.5f),
                new Vector3(-19f, 1.0f, 17.5f),
                "Peek_ABackDoor", "Plant_ACenter",
                "Back-door retake shoots centre plant through the thin " +
                "concrete panel; rifles and up, crouch height."),
            new PenetrationDesignPoint(
                "B1_WarehouseSheet", "B", "SiteBWarehouseSheet",
                PenetrationMaterialClass.Metal,
                PenetrationThicknessMode.Measured, 0.12f,
                new Vector3(14.5f, 1.2f, 10f),
                new Vector3(14f, 1.2f, 12f),
                "Peek_BShortTop", "Plant_BWest",
                "B Short entry shoots the west plant through the " +
                "warehouse sheet; Sheriff/Operator only."),
            new PenetrationDesignPoint(
                "B2_ContainerBack", "B", "SiteBContainerBack",
                PenetrationMaterialClass.Metal,
                PenetrationThicknessMode.Fixed, 0.08f,
                new Vector3(19.5f, 1.2f, 17.5f),
                new Vector3(18f, 1.2f, 23.5f),
                "Plant_BCenter", "Plant_BHidden",
                "Centre plant taps the hidden plant / defuse behind " +
                "the back container; Sheriff/Operator only."),
            new PenetrationDesignPoint(
                "B3_TallMetalCrate", "B", "SiteBCrateTall",
                PenetrationMaterialClass.Metal,
                PenetrationThicknessMode.Fixed, 0.10f,
                new Vector3(18.5f, 1.2f, 12f),
                new Vector3(26f, 1.2f, 18.5f),
                "Cover_SiteBCenter", "Defuse_BEast",
                "Site centre shoots the east defuse through the tall " +
                "metal crate; Sheriff/Operator only."),
            new PenetrationDesignPoint(
                "B4_WarehouseCrates", "B", "SiteBCratesW",
                PenetrationMaterialClass.Soft,
                PenetrationThicknessMode.Fixed, 0.25f,
                new Vector3(13f, 1.2f, 20.5f),
                new Vector3(13f, 1.2f, 14f),
                "Defuse_BWest", "Plant_BWest",
                "West defuse/plant line through the wood crates; " +
                "every tier, B's teaching point."),
            new PenetrationDesignPoint(
                "M1_MidContainer", "Mid", "MidUpperContainer",
                PenetrationMaterialClass.Metal,
                PenetrationThicknessMode.Fixed, 0.08f,
                new Vector3(-1.5f, 1.2f, 17.5f),
                new Vector3(4f, 1.2f, 26f),
                "Cover_MidNorth", "",
                "Mid north cover shoots the upper-mid rotation " +
                "through the container shell; Sheriff/Operator only."),
        };

        public static int CountForSite(string siteLabel)
        {
            int count = 0;
            for (int i = 0; i < All.Length; i++)
                if (All[i].SiteLabel == siteLabel)
                    count++;
            return count;
        }

        /// <summary>Data problems, no scene needed: at least six
        /// points with A and B each at least two, all four design
        /// kinds present (Soft office, Metal warehouse, Hard thin
        /// concrete, Fixed container shell), geometry ids real covers,
        /// annotation table agreeing with the stated class/mode/
        /// thickness, node ids real, both ends on free ground.</summary>
        public static List<string> Problems()
        {
            List<string> problems = new List<string>();
            if (All.Length < 6)
                problems.Add("only " + All.Length +
                             " design points, want at least 6");
            if (CountForSite("A") < 2)
                problems.Add("site A has fewer than 2 design points");
            if (CountForSite("B") < 2)
                problems.Add("site B has fewer than 2 design points");

            bool soft = false, metal = false, hard = false;
            bool fixedShell = false;
            HashSet<string> ids = new HashSet<string>();
            for (int i = 0; i < All.Length; i++)
            {
                PenetrationDesignPoint p = All[i];
                if (!ids.Add(p.Id))
                    problems.Add("duplicate design point id " + p.Id);
                soft |= p.MaterialClass ==
                        PenetrationMaterialClass.Soft;
                metal |= p.MaterialClass ==
                         PenetrationMaterialClass.Metal;
                hard |= p.MaterialClass ==
                        PenetrationMaterialClass.Hard;
                fixedShell |= p.ThicknessMode ==
                              PenetrationThicknessMode.Fixed &&
                              p.MaterialClass ==
                              PenetrationMaterialClass.Metal;

                CoverDef? cover = FindCover(p.GeometryId);
                if (cover == null)
                {
                    problems.Add(p.Id + ": geometry " + p.GeometryId +
                                 " is not a layout cover");
                    continue;
                }
                PenetrationAnnotation.Resolved resolved =
                    PenetrationAnnotation.Resolve(p.GeometryId,
                        cover.Value.Surface, false);
                if (!resolved.Penetrable)
                    problems.Add(p.Id + ": annotation resolves " +
                                 "impenetrable");
                if (resolved.MaterialClass != p.MaterialClass)
                    problems.Add(p.Id + ": class " + p.MaterialClass +
                                 " but annotation table says " +
                                 resolved.MaterialClass);
                if (resolved.ThicknessMode != p.ThicknessMode)
                    problems.Add(p.Id + ": mode " + p.ThicknessMode +
                                 " but annotation table says " +
                                 resolved.ThicknessMode);
                float charged = p.ThicknessMode ==
                        PenetrationThicknessMode.Fixed
                    ? resolved.FixedThickness
                    : Mathf.Min(cover.Value.X1 - cover.Value.X0,
                                cover.Value.Z1 - cover.Value.Z0);
                if (Mathf.Abs(charged - p.ThicknessMetres) > 0.011f)
                    problems.Add(p.Id + ": thickness " +
                                 p.ThicknessMetres + " but geometry/" +
                                 "table charges " + charged);
                if (cover.Value.BaseY + cover.Value.Height <=
                        Mathf.Min(p.FromLocal.y, p.ToLocal.y))
                    problems.Add(p.Id + ": shot line flies over the " +
                                 "cover (top " +
                                 (cover.Value.BaseY +
                                  cover.Value.Height) + " m)");
                CheckEnd(problems, p, "from", p.FromLocal, p.FromNodeId);
                CheckEnd(problems, p, "to", p.ToLocal, p.ToNodeId);
            }
            if (!soft) problems.Add("no Soft design point");
            if (!metal) problems.Add("no Metal design point");
            if (!hard) problems.Add("no Hard design point");
            if (!fixedShell)
                problems.Add("no Fixed thin-shell design point");
            return problems;
        }

        private static void CheckEnd(List<string> problems,
            PenetrationDesignPoint p, string which, Vector3 at,
            string nodeId)
        {
            if (!DockyardLayout.IsGroundFree(at.x, at.z) &&
                DockyardLayout.FloorHeightAt(at.x, at.z) < 0f)
                problems.Add(p.Id + " " + which + " end (" + at.x +
                             ", " + at.z + ") is not on free ground");
            if (!string.IsNullOrEmpty(nodeId) && FindNode(nodeId) == null)
                problems.Add(p.Id + " " + which + " node " + nodeId +
                             " does not exist");
        }

        private static CoverDef? FindCover(string id)
        {
            for (int i = 0; i < DockyardLayout.Covers.Length; i++)
                if (DockyardLayout.Covers[i].Id == id)
                    return DockyardLayout.Covers[i];
            return null;
        }

        private static NodeDef? FindNode(string id)
        {
            for (int i = 0; i < DockyardLayout.Nodes.Length; i++)
                if (DockyardLayout.Nodes[i].Id == id)
                    return DockyardLayout.Nodes[i];
            return null;
        }
    }
}
