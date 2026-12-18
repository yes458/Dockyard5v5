using System.Collections.Generic;
using FpsTraining.Maps;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Dockyard stage 1, the part EditMode can honestly judge: layout
    /// data, configuration tables and one builder smoke test. NavMesh
    /// baking, carving, route timings and sightline raycasts are NOT
    /// here on purpose - both plan reviews said the same thing, that an
    /// editor test cannot stand in for a runtime bake, so those live in
    /// MapValidatorCore and run in PlayMode or a build probe. A green
    /// run of this file means the data is coherent, not that the map
    /// has been walked.
    ///
    /// Needs FpsTraining.Maps added to the EditMode tests asmdef
    /// references; that edit belongs to the integration task.
    /// </summary>
    public sealed class DockyardTests
    {
        [Test]
        public void LayoutDataChecksPass()
        {
            MapValidationReport report = MapValidatorCore.ValidateLayoutData();
            Debug.Log(report.ToText());
            Assert.IsTrue(report.AllPassed, report.ToText());
        }

        [Test]
        public void TwelveRegionsAllHaveGroundAndAnchors()
        {
            foreach (MapRegion region in System.Enum.GetValues(typeof(MapRegion)))
            {
                bool ground = false;
                for (int i = 0; i < DockyardLayout.WalkableRects.Length; i++)
                    ground |= DockyardLayout.WalkableRects[i].Region == region;
                Assert.IsTrue(ground, region + " has no walkable rect");
                RegionAnchor anchor = DockyardLayout.Anchor(region);
                Assert.GreaterOrEqual(
                    DockyardLayout.FloorHeightAt(anchor.X, anchor.Z), 0f,
                    region + " anchor is not on a floor");
            }
        }

        [Test]
        public void LayoutIsOnTheHalfMetreGrid()
        {
            for (int i = 0; i < DockyardLayout.WalkableRects.Length; i++)
            {
                MapRect rect = DockyardLayout.WalkableRects[i];
                float[] edges = { rect.X0, rect.Z0, rect.X1, rect.Z1 };
                for (int j = 0; j < edges.Length; j++)
                    Assert.AreEqual(0f, Mathf.Abs(edges[j] * 2f -
                        Mathf.Round(edges[j] * 2f)), 0.001f,
                        rect.Region + " edge " + edges[j] + " is off grid");
                Assert.Greater(rect.Width, 0f);
                Assert.Greater(rect.Depth, 0f);
            }
        }

        [Test]
        public void LaneWidthsMatchTheSpecification()
        {
            // The named shapes, restated once so a layout edit has to
            // change a test deliberately: A Long 4.5 wide and 35 long,
            // shorts and tunnel 3, mid lanes 6 with 3 m doors, link 3.5,
            // sites 18x16 and 16x16, platform 3 high, ceiling 4.5.
            Assert.AreEqual(4.5f, Choke("ALongLane").DeclaredWidth, 0.001f);
            Assert.AreEqual(3f, Choke("AShortLane").DeclaredWidth, 0.001f);
            Assert.AreEqual(3f, Choke("BShortLane").DeclaredWidth, 0.001f);
            Assert.AreEqual(3f, Choke("BTunnelSouth").DeclaredWidth, 0.001f);
            Assert.AreEqual(3f, Choke("MidDoor1").DeclaredWidth, 0.001f);
            Assert.AreEqual(3f, Choke("MidDoor2").DeclaredWidth, 0.001f);
            Assert.AreEqual(3.5f, Choke("MidLinkLane").DeclaredWidth, 0.001f);
            for (int i = 0; i < DockyardLayout.Chokes.Length; i++)
                Assert.GreaterOrEqual(
                    DockyardLayout.MeasureChoke(DockyardLayout.Chokes[i]),
                    DockyardLayout.MinLaneWidth - 0.06f,
                    DockyardLayout.Chokes[i].Id + " measured under width");

            MapRect siteA = OnlyRect(MapRegion.SiteA);
            MapRect siteB = OnlyRect(MapRegion.SiteB);
            Assert.AreEqual(18f, siteA.Width, 0.001f);
            Assert.AreEqual(16f, siteA.Depth, 0.001f);
            Assert.AreEqual(16f, siteB.Width, 0.001f);
            Assert.AreEqual(16f, siteB.Depth, 0.001f);
            Assert.AreEqual(3f, DockyardLayout.PlatformHeight, 0.001f);
            Assert.GreaterOrEqual(DockyardLayout.CeilingHeight, 4f);

            float longLength = 0f;
            for (int i = 0; i < DockyardLayout.WalkableRects.Length; i++)
                if (DockyardLayout.WalkableRects[i].Region == MapRegion.ALong)
                    longLength = Mathf.Max(longLength,
                        DockyardLayout.WalkableRects[i].Depth);
            Assert.GreaterOrEqual(longLength, 35f);
            Assert.LessOrEqual(longLength, 45f);
        }

        [Test]
        public void CoverHeightsAreCrouchOrStanding()
        {
            for (int i = 0; i < DockyardLayout.Covers.Length; i++)
            {
                CoverDef cover = DockyardLayout.Covers[i];
                bool crouch = cover.Height >= 1.1f && cover.Height <= 1.4f;
                bool standing = cover.Height >= 1.9f && cover.Height <= 2.6f;
                bool pillar = cover.Height >= DockyardLayout.CeilingHeight;
                Assert.IsTrue(crouch || standing || pillar,
                    cover.Id + " is " + cover.Height +
                    " m, neither crouch, standing nor a pillar");
            }
        }

        [Test]
        public void EightRoutesWithFixedEndpoints()
        {
            Assert.AreEqual(8, DockyardLayout.Routes.Length);
            HashSet<string> ids = new HashSet<string>();
            for (int i = 0; i < DockyardLayout.Routes.Length; i++)
            {
                RouteDef route = DockyardLayout.Routes[i];
                Assert.IsTrue(ids.Add(route.Id), "duplicate route " + route.Id);
                // Point() throws on an unknown id, which is the test.
                DockyardLayout.Point(route.FromId);
                DockyardLayout.Point(route.ToId);
                if (!string.IsNullOrEmpty(route.ViaId))
                    Assert.AreEqual("MidLinkMid", route.ViaId);
                Assert.Less(route.MinSeconds, route.MaxSeconds);
            }
            Assert.IsTrue(ids.Contains("A_TO_B") && ids.Contains("B_TO_A"),
                "both rotation directions are listed");
        }

        [Test]
        public void SpawnsAreFivePerTeamFacingInward()
        {
            int attack = 0, defense = 0;
            for (int i = 0; i < DockyardLayout.Spawns.Length; i++)
            {
                SpawnDef spawn = DockyardLayout.Spawns[i];
                if (spawn.Team == TeamId.Attack)
                {
                    attack++;
                    Assert.AreEqual(0f, spawn.YawDegrees, 0.001f);
                    Assert.Less(spawn.Z, 0f, "attackers start south");
                }
                else
                {
                    defense++;
                    Assert.AreEqual(180f, spawn.YawDegrees, 0.001f);
                    Assert.Greater(spawn.Z, 0f, "defenders start north");
                }
                Assert.IsTrue(DockyardLayout.IsGroundFree(spawn.X, spawn.Z));
            }
            Assert.AreEqual(5, attack);
            Assert.AreEqual(5, defense);
        }

        [Test]
        public void MatchConfigTableIsTheSpecification()
        {
            MatchConfig config = ScriptableObject.CreateInstance<MatchConfig>();
            try
            {
                Assert.AreEqual(13, config.RoundsToWin);
                Assert.AreEqual(12, config.RoundsPerHalf);
                Assert.AreEqual(12, config.OvertimeTriggerWins);
                Assert.AreEqual(5000, config.OvertimeStartingCredits);
                Assert.AreEqual(30f, config.BuyPhaseSeconds);
                Assert.AreEqual(100f, config.RoundSeconds);
                Assert.AreEqual(4f, config.PlantSeconds);
                Assert.AreEqual(45f, config.DetonationSeconds);
                Assert.AreEqual(7f, config.DefuseSeconds);
                Assert.AreEqual(3.5f, config.DefuseCheckpointSeconds);
                Assert.IsTrue(config.DefuseKeepsProgress);
                Assert.IsTrue(config.StopClockOnPlant);
                Assert.AreEqual(800, config.StartingCredits);
                Assert.AreEqual(200, config.KillReward);
                Assert.AreEqual(300, config.PlantTeamReward);
                Assert.AreEqual(0, config.DefuseReward);
                Assert.AreEqual(3000, config.WinReward);
                Assert.AreEqual(new[] { 1900, 2400, 2900 },
                    config.LossStreakRewards);
                Assert.AreEqual(2900, config.LossRewardForStreak(9),
                    "long streaks keep the last value");
                Assert.AreEqual(1000, config.LossAliveReward);
                Assert.IsTrue(config.ResetCreditsOnSideSwap);
                Assert.AreEqual(400, config.LightArmorPrice);
                Assert.AreEqual(1000, config.HeavyArmorPrice);
                Assert.AreEqual(2900, config.VandalPrice);
                Assert.AreEqual(2900, config.PhantomPrice);
                Assert.AreEqual(800, config.SheriffPrice);
                Assert.AreEqual(500, config.GhostPrice);
                Assert.AreEqual(4700, config.OperatorPrice);
                Assert.AreEqual(0, config.KnifePrice);
                Assert.AreEqual(0, config.StartingPistolPrice);
                Assert.IsEmpty(config.Problems());
                foreach (RoundEndReason reason in
                         System.Enum.GetValues(typeof(RoundEndReason)))
                    Assert.IsTrue(config.EndsRound(reason), reason.ToString());
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void SurfaceCatalogCoversEveryTypeOnce()
        {
            SurfaceCatalog catalog =
                ScriptableObject.CreateInstance<SurfaceCatalog>();
            try
            {
                Assert.IsEmpty(catalog.Problems());
                foreach (SurfaceType type in System.Enum.GetValues(typeof(SurfaceType)))
                {
                    SurfaceCatalog.Entry entry = catalog.Find(type);
                    Assert.IsNotNull(entry, type.ToString());
                    Assert.GreaterOrEqual(entry.PenetrationFactor, 0f);
                    Assert.LessOrEqual(entry.PenetrationFactor, 1f);
                }
            }
            finally
            {
                Object.DestroyImmediate(catalog);
            }
        }

        [Test]
        public void BuilderMakesTheWholeGreyboxOnce()
        {
            MapInstance map = DockyardBuilder.Build(null,
                new Vector3(1000f, 0f, -1000f), true);
            try
            {
                Assert.AreEqual(10, map.Spawns.Count);
                Assert.AreEqual(2, map.Barriers.Count);
                Assert.AreEqual(2, map.BuyZones.Count);
                Assert.AreEqual(2, map.PlantZones.Count);
                Assert.AreEqual(12, map.Callouts.Count);
                Assert.AreEqual(DockyardLayout.Nodes.Length, map.Nodes.Count);
                Assert.IsNotNull(map.SpikeSpawn);
                Assert.IsFalse(map.BarriersEnabled,
                    "greybox barriers start open");
                Assert.IsTrue(map.DebugMarkersVisible);

                // Local coordinates under one root: the offset moves the
                // map, never the data.
                Assert.AreEqual(new Vector3(1000f, 0f, -1000f), map.Offset);
                Vector3 centre = map.ToWorld(
                    DockyardLayout.Point("SiteACenter").Local);
                Assert.AreEqual(980f, centre.x, 0.001f);
                Assert.AreEqual(-983f, centre.z, 0.001f);
                Vector2 normalised = map.WorldToMapNormalized(centre);
                Assert.Greater(normalised.x, 0f);
                Assert.Less(normalised.x, 0.5f, "A is west");
                Assert.Greater(normalised.y, 0.5f, "sites are north of centre");

                // Roofs are their own group and none is a bake source.
                Assert.AreEqual(DockyardLayout.Roofs.Length,
                    map.RoofsRoot.childCount);
                int bakeSources = 0;
                for (int i = 0; i < map.SurfaceTags.Count; i++)
                {
                    if (map.SurfaceTags[i].IncludeInNavMesh)
                        bakeSources++;
                    Assert.IsFalse(
                        map.SurfaceTags[i].GeometryId.Contains("Roof") &&
                        map.SurfaceTags[i].IncludeInNavMesh,
                        "a roof reached the NavMesh whitelist");
                }
                Assert.Greater(bakeSources, 100,
                    "floors, walls and covers are bake sources");
                Assert.Greater(map.Occluders.Count, 50);
                Assert.Greater(map.GeneratedMaterials.Count, 5);
                Assert.Greater(map.GeneratedMeshes.Count, 1,
                    "the ramp plus the merged art meshes");

                map.SetRoofsVisible(false);
                Assert.IsFalse(map.RoofsRoot.gameObject.activeSelf);
                map.SetRoofsVisible(true);
                map.SetBarriersEnabled(true);
                Assert.IsTrue(map.BarriersEnabled);
                map.SetBarriersEnabled(false);

                CalloutZone at = map.CalloutAtWorld(centre);
                Assert.IsNotNull(at);
                Assert.AreEqual(MapRegion.SiteA, at.Region);
                Debug.Log("Dockyard built: " + map.SurfaceTags.Count +
                          " solids, " + bakeSources + " bake sources, " +
                          map.Occluders.Count + " occluders, " +
                          map.GeneratedMaterials.Count + " materials");
            }
            finally
            {
                Object.DestroyImmediate(map.Root.gameObject);
            }
        }


        [Test]
        public void ArtPassChangesNoTaggedSolid()
        {
            // The freeze, as a test rather than a promise: build the
            // map with and without art and compare every tagged solid
            // - transform, collider, NavMesh and sight flags. The bake
            // reads the tagged MeshFilters, so a swapped mesh would
            // drift routes with the collider untouched; the vertex
            // count and bounds are compared for the same reason. Art
            // roots must carry no collider, tag or obstacle at all,
            // because the validator's sightlines only count registered
            // occluders and would stay green over a decorated lane.
            MapInstance bare = DockyardBuilder.Build(null, Vector3.zero,
                new MapBuildOptions { Art = false });
            MapInstance dressed = DockyardBuilder.Build(null,
                new Vector3(500f, 0f, 0f), new MapBuildOptions());
            try
            {
                // b22: +2 wallbang design panels (A office
                // partition, B warehouse sheet).
                Assert.AreEqual(167, dressed.SurfaceTags.Count,
                    "greybox tagged solids");
                Assert.AreEqual(161, dressed.GeometryRoot
                    .GetComponentsInChildren<Renderer>(true).Length,
                    "greybox geometry renderers");
                Assert.AreEqual(6, dressed.RoofsRoot
                    .GetComponentsInChildren<Renderer>(true).Length);
                Assert.AreEqual(126, dressed.Occluders.Count);
                int sources = 0;
                for (int i = 0; i < dressed.SurfaceTags.Count; i++)
                    if (dressed.SurfaceTags[i].IncludeInNavMesh)
                        sources++;
                Assert.AreEqual(157, sources, "NavMesh bake sources");
                Assert.AreEqual(bare.SurfaceTags.Count,
                    dressed.SurfaceTags.Count);
                for (int i = 0; i < bare.SurfaceTags.Count; i++)
                {
                    SurfaceTag a = bare.SurfaceTags[i];
                    SurfaceTag b = dressed.SurfaceTags[i];
                    Assert.AreEqual(a.GeometryId, b.GeometryId);
                    Assert.AreEqual(a.Surface, b.Surface, a.GeometryId);
                    Assert.AreEqual(a.IncludeInNavMesh, b.IncludeInNavMesh,
                        a.GeometryId);
                    Assert.AreEqual(a.BlocksSight, b.BlocksSight,
                        a.GeometryId);
                    Assert.AreEqual(a.transform.localPosition,
                        b.transform.localPosition, a.GeometryId);
                    Assert.AreEqual(a.transform.localScale,
                        b.transform.localScale, a.GeometryId);
                    Assert.AreEqual(a.transform.localRotation,
                        b.transform.localRotation, a.GeometryId);
                    BoxCollider boxA = a.GetComponent<BoxCollider>();
                    BoxCollider boxB = b.GetComponent<BoxCollider>();
                    Assert.AreEqual(boxA == null, boxB == null, a.GeometryId);
                    if (boxA != null)
                    {
                        Assert.AreEqual(boxA.size, boxB.size, a.GeometryId);
                        Assert.AreEqual(boxA.center, boxB.center,
                            a.GeometryId);
                    }
                    Mesh meshA = a.GetComponent<MeshFilter>().sharedMesh;
                    Mesh meshB = b.GetComponent<MeshFilter>().sharedMesh;
                    Assert.AreEqual(meshA.vertexCount, meshB.vertexCount,
                        a.GeometryId);
                    Assert.AreEqual(meshA.bounds, meshB.bounds, a.GeometryId);
                    // Codex code review: count+bounds cannot see a
                    // same-size vertex edit, the ramp MeshCollider, a
                    // swapped material or which colliders occlude.
                    Assert.AreEqual(meshA.vertices, meshB.vertices,
                        a.GeometryId + " vertices");
                    Assert.AreEqual(meshA.triangles, meshB.triangles,
                        a.GeometryId + " triangles");
                    MeshCollider mcA = a.GetComponent<MeshCollider>();
                    MeshCollider mcB = b.GetComponent<MeshCollider>();
                    Assert.AreEqual(mcA == null, mcB == null, a.GeometryId);
                    if (mcA != null)
                    {
                        Assert.AreEqual(mcA.sharedMesh.vertices,
                            mcB.sharedMesh.vertices, a.GeometryId);
                        Assert.AreEqual(mcA.sharedMesh.triangles,
                            mcB.sharedMesh.triangles, a.GeometryId);
                    }
                    Renderer rA = a.GetComponent<Renderer>();
                    Renderer rB = b.GetComponent<Renderer>();
                    Assert.AreEqual(rA == null, rB == null, a.GeometryId);
                    if (rA != null)
                        Assert.AreEqual(rA.sharedMaterial.name,
                            rB.sharedMaterial.name, a.GeometryId);
                }
                Assert.AreEqual(bare.Occluders.Count, dressed.Occluders.Count);
                for (int i = 0; i < bare.Occluders.Count; i++)
                    Assert.AreEqual(
                        bare.Occluders[i].GetComponent<SurfaceTag>().GeometryId,
                        dressed.Occluders[i].GetComponent<SurfaceTag>().GeometryId,
                        "occluder " + i);
                // Actual bake source count, not just the tag count:
                // MapNavMesh silently skips a missing MeshFilter.
                MapNavMesh nav = MapNavMesh.Bake(dressed.Root,
                    new Vector3(500f, 0f, 0f));
                try { Assert.AreEqual(157, nav.SourceCount, "bake sources"); }
                finally { nav.Remove(); }
                Transform[] roots = { dressed.ArtRoot, dressed.ArtRoofsRoot,
                    dressed.ArtOverheadRoot };
                int artRenderers = 0;
                for (int i = 0; i < roots.Length; i++)
                {
                    Assert.IsNotNull(roots[i]);
                    Assert.AreEqual(0, roots[i]
                        .GetComponentsInChildren<Collider>(true).Length,
                        roots[i].name + " colliders");
                    Assert.AreEqual(0, roots[i]
                        .GetComponentsInChildren<SurfaceTag>(true).Length,
                        roots[i].name + " surface tags");
                    Assert.AreEqual(0, roots[i]
                        .GetComponentsInChildren<NavMeshObstacle>(true).Length,
                        roots[i].name + " obstacles");
                    artRenderers += roots[i]
                        .GetComponentsInChildren<Renderer>(true).Length;
                }
                Assert.Greater(artRenderers, 20, "the art pass built");
                Assert.Less(artRenderers, 130,
                    "merged meshes, not thousands of props");
                // Roofs hidden takes the roof art with it.
                dressed.SetRoofsVisible(false);
                Assert.IsFalse(dressed.ArtRoofsRoot.gameObject.activeSelf);
                dressed.SetRoofsVisible(true);
                Assert.IsTrue(dressed.ArtRoofsRoot.gameObject.activeSelf);
                Debug.Log("Dockyard art: " + artRenderers +
                          " merged renderers, " +
                          dressed.GeneratedMaterials.Count + " materials, " +
                          dressed.GeneratedTextures.Count + " textures, " +
                          dressed.GeneratedMeshes.Count + " meshes");
            }
            finally
            {
                Object.DestroyImmediate(bare.Root.gameObject);
                Object.DestroyImmediate(dressed.Root.gameObject);
            }
        }

        [Test]
        public void ValidatorWithoutABakeSaysNotVerified()
        {
            MapValidationReport report = MapValidatorCore.Validate(null, null);
            Assert.IsFalse(report.AllPassed,
                "an unrun check must not read as green");
            Assert.AreEqual(CheckStatus.NotVerified,
                report.Find("ROUTES").Status);
            Assert.AreEqual(CheckStatus.NotVerified,
                report.Find("SIGHTLINES").Status);
            Assert.AreEqual(9, report.Checks.Count,
                "8 + PENETRATION (b22)");
            StringAssert.Contains("NOT FULLY VERIFIED", report.ToText());
        }

        private static ChokeDef Choke(string id)
        {
            for (int i = 0; i < DockyardLayout.Chokes.Length; i++)
                if (DockyardLayout.Chokes[i].Id == id)
                    return DockyardLayout.Chokes[i];
            Assert.Fail("no choke " + id);
            return new ChokeDef();
        }

        private static MapRect OnlyRect(MapRegion region)
        {
            MapRect found = new MapRect();
            int count = 0;
            for (int i = 0; i < DockyardLayout.WalkableRects.Length; i++)
                if (DockyardLayout.WalkableRects[i].Region == region)
                {
                    found = DockyardLayout.WalkableRects[i];
                    count++;
                }
            Assert.AreEqual(1, count, region + " rect count");
            return found;
        }
    }
}
