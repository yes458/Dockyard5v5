using System.Collections.Generic;
using FpsTraining.Maps;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Verification 11 (wallbang map side): annotation completeness,
    /// design points, forbidden lines, analyzer matrix shape and the
    /// calibration scan. Line evaluation goes through the shipping
    /// solver on a real built Dockyard at a far offset; if EditMode
    /// physics ever stops answering raycasts these tests fail loudly
    /// instead of passing on invented numbers.
    /// </summary>
    public sealed class WallbangMapTests
    {
        private MapInstance _map;

        [SetUp]
        public void BuildMap()
        {
            _map = DockyardBuilder.Build(null,
                new Vector3(3000f, 0f, -3000f),
                new MapBuildOptions
                {
                    DebugMarkers = false,
                    BarriersEnabled = false,
                    InteriorLights = false,
                    StaticGeometry = false,
                    Art = false
                });
            Physics.SyncTransforms();
        }

        [TearDown]
        public void DestroyMap()
        {
            if (_map != null && _map.Root != null)
                Object.DestroyImmediate(_map.Root.gameObject);
            _map = null;
            PenetrationSolver.ClearCache();
        }

        [Test]
        public void EveryEnvironmentColliderIsAnnotated()
        {
            PenetrationAnnotation.AuditResult audit =
                PenetrationAnnotation.Audit(_map.Root);
            Debug.Log("Penetration audit: " + audit.Summary());
            Assert.IsTrue(audit.Passed,
                string.Join("\n", audit.Problems.ToArray()));
            Assert.AreEqual(_map.SurfaceTags.Count,
                _map.PenetrationSurfaces.Count,
                "every tagged solid carries a penetration surface");
            Assert.Greater(audit.Penetrable, 40,
                "49 penetrable solids at b22");
            Assert.Greater(audit.Impenetrable, 50);
        }

        [Test]
        public void AuditFailsUnannotatedAndNonConvexPenetrable()
        {
            GameObject root = new GameObject("AuditProbe");
            try
            {
                GameObject bare = GameObject.CreatePrimitive(
                    PrimitiveType.Cube);
                bare.transform.SetParent(root.transform, false);
                PenetrationAnnotation.AuditResult missing =
                    PenetrationAnnotation.Audit(root.transform);
                Assert.IsFalse(missing.Passed,
                    "unannotated collider must fail the audit");

                PenetrationSurface pen =
                    bare.AddComponent<PenetrationSurface>();
                pen.Configure(PenetrationMaterialClass.Soft,
                    PenetrationThicknessMode.Measured, 0f, true);
                Assert.IsTrue(PenetrationAnnotation
                    .Audit(root.transform).Passed);

                GameObject meshGo = new GameObject("RampLike");
                meshGo.transform.SetParent(root.transform, false);
                MeshCollider mesh =
                    meshGo.AddComponent<MeshCollider>();
                mesh.sharedMesh = bare.GetComponent<MeshFilter>()
                    .sharedMesh;
                mesh.convex = false;
                PenetrationSurface meshPen =
                    meshGo.AddComponent<PenetrationSurface>();
                meshPen.Configure(PenetrationMaterialClass.Metal,
                    PenetrationThicknessMode.Measured, 0f, true);
                PenetrationAnnotation.AuditResult nonConvex =
                    PenetrationAnnotation.Audit(root.transform);
                Assert.IsFalse(nonConvex.Passed,
                    "penetrable non-convex MeshCollider must fail");
                meshPen.Configure(
                    PenetrationMaterialClass.Impenetrable,
                    PenetrationThicknessMode.Measured, 0f, false);
                Assert.IsTrue(PenetrationAnnotation
                    .Audit(root.transform).Passed,
                    "impenetrable non-convex mesh is the ramp rule");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void DesignPointsMeetTheSpecification()
        {
            List<string> problems =
                PenetrationDesignPoints.Problems();
            Assert.IsEmpty(problems,
                string.Join("\n", problems.ToArray()));
            Assert.GreaterOrEqual(PenetrationDesignPoints.All.Length, 6);
            Assert.GreaterOrEqual(
                PenetrationDesignPoints.CountForSite("A"), 2);
            Assert.GreaterOrEqual(
                PenetrationDesignPoints.CountForSite("B"), 2);
        }

        [Test]
        public void DesignPointLinesArriveAtTheStatedTiers()
        {
            // The teaching points arrive at Medium; the metal points
            // are High-only under the shipped ceiling table; nothing
            // arrives at None.
            for (int i = 0; i < PenetrationDesignPoints.All.Length; i++)
            {
                PenetrationDesignPoint p =
                    PenetrationDesignPoints.All[i];
                Vector3 from = _map.ToWorld(p.FromLocal);
                Vector3 to = _map.ToWorld(p.ToLocal);
                WallbangLineResult high = WallbangLines.Evaluate(
                    from, to, PenetrationTier.High);
                Assert.Greater(high.Retention, 0.5f,
                    p.Id + " High retention " + high.Retention);
                Assert.GreaterOrEqual(high.Layers, 1, p.Id);
                WallbangLineResult none = WallbangLines.Evaluate(
                    from, to, PenetrationTier.None);
                Assert.AreEqual(0f, none.Retention, p.Id);
            }
            PenetrationDesignPoint office =
                PenetrationDesignPoints.All[0];
            WallbangLineResult officeMedium = WallbangLines.Evaluate(
                _map.ToWorld(office.FromLocal),
                _map.ToWorld(office.ToLocal),
                PenetrationTier.Medium);
            Assert.Greater(officeMedium.Retention, 0.6f,
                "office Soft panel is the every-tier teaching point");
            PenetrationDesignPoint container =
                PenetrationDesignPoints.All[1];
            WallbangLineResult containerMedium =
                WallbangLines.Evaluate(
                    _map.ToWorld(container.FromLocal),
                    _map.ToWorld(container.ToLocal),
                    PenetrationTier.Medium);
            Assert.AreEqual(0f, containerMedium.Retention,
                "container shell is Metal: Medium tier stops " +
                "(shipped ceiling table)");
        }

        [Test]
        public void ForbiddenLinesAreZeroAtHighTier()
        {
            WallbangLines.ForbiddenReport report =
                WallbangLines.ForbiddenLines(_map, null, 24);
            Debug.Log("Forbidden lines: " + report.Summary());
            Assert.AreEqual(50, report.SpawnPairsChecked);
            Assert.Greater(report.BoundaryRaysChecked, 1000);
            Assert.IsTrue(report.Passed,
                string.Join("\n", report.Violations.ToArray()));
        }

        [Test]
        public void ValidatorPenetrationCheckPasses()
        {
            MapValidationReport data =
                MapValidatorCore.ValidateLayoutData();
            MapCheckResult check = data.Find("PENETRATION");
            Assert.IsNotNull(check);
            Assert.AreEqual(CheckStatus.Pass, check.Status,
                data.ToText());
        }

        [Test]
        public void AnalyzerMatrixMeasuresKeyNodesAndExposure()
        {
            PenetrationAnalysisData data =
                ScriptableObject.CreateInstance<
                    PenetrationAnalysisData>();
            try
            {
                WallbangLines.BuildMatrix(_map, data);
                Assert.IsTrue(data.HasMatrix);
                Assert.AreEqual(WallbangLines.KeyNodes().Count,
                    data.NodeCount);
                Assert.AreEqual(
                    PenetrationDesignPoints.All.Length,
                    data.DesignPoints.Count);
                Assert.Greater(data.Exposures.Count, 0);
                for (int i = 0; i < data.DesignPoints.Count; i++)
                    Assert.Greater(
                        data.DesignPoints[i].RetentionHigh, 0.5f,
                        data.DesignPoints[i].Id);
                string report = data.BuildReport();
                StringAssert.Contains("Design points", report);
                StringAssert.Contains("exposure", report);
                // A plant spot is exposed to at least the High lines
                // the design points create.
                bool anyExposure = false;
                for (int i = 0; i < data.Exposures.Count; i++)
                    anyExposure |= data.Exposures[i].HighLines > 0;
                Assert.IsTrue(anyExposure,
                    "no plant/defuse spot shows High exposure; " +
                    "the matrix is not measuring the design points");
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void MediumAndBelowLinesAreListedAndUsable()
        {
            List<WallbangLines.ListedLine> lines =
                WallbangLines.MediumAndBelowLines(_map, null, 40);
            Debug.Log("Medium-and-below lines: " + lines.Count);
            Assert.Greater(lines.Count, 0,
                "Soft crates/panels must produce Medium lines");
            for (int i = 0; i < lines.Count; i++)
            {
                Assert.LessOrEqual((int)lines[i].Tier,
                    (int)PenetrationTier.Medium);
                Assert.GreaterOrEqual(lines[i].Retention,
                    WallbangLines.UsableRetention);
                Assert.Greater(lines[i].Layers, 0);
            }
        }

        [Test]
        public void CalibrationScanCoversTheWholeMatrix()
        {
            List<WallbangRange.ScanRow> rows =
                WallbangRange.ScanRows(
                    PenetrationConfig.CreateDefault());
            Assert.AreEqual(
                WallbangRange.Materials.Length *
                WallbangRange.Thicknesses.Length * 3 *
                WallbangRange.Angles.Length, rows.Count);
            string csv = WallbangRange.ScanCsv(
                PenetrationConfig.CreateDefault());
            StringAssert.Contains(
                "material,thickness_m,tier,angle_deg", csv);
            // Angle stretches effective thickness, so a cell that
            // passes at 0 degrees never gains retention at 60.
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].AngleDegrees != 60f)
                    continue;
                Assert.Greater(rows[i].EffectiveThicknessMetres,
                    rows[i].ThicknessMetres);
            }
            // Impenetrable never penetrates at any cell.
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Material ==
                        PenetrationMaterialClass.Impenetrable)
                    Assert.IsFalse(rows[i].Penetrates);
        }

        [Test]
        public void WallClassificationClosesSpawnAndBoundsWalls()
        {
            Assert.IsTrue(PenetrationAnnotation.IsForbiddenWallRun(
                -29.5f, 10f, -29f, 20f), "west bounds wall");
            Assert.IsTrue(PenetrationAnnotation.IsForbiddenWallRun(
                -8.5f, -47f, -8f, -39f), "attack spawn side wall");
            Assert.IsFalse(PenetrationAnnotation.IsForbiddenWallRun(
                -23.5f, -10f, -23f, 0f),
                "interior A Long wall stays Hard");
        }
    }
}
