using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Wallbang (2026-12-18), the specification's validation list
    /// as EditMode can judge it: 1 tier table, 2 material mapping,
    /// 3 thickness ceilings, 4 retention curve, 5 layers multiply,
    /// 6 max penetrations, 7 stops-at-player, 8 knife excluded,
    /// 9 barrier/ground/untagged and the settlement damage gate,
    /// 10 total-travel falloff with headshot and armour unchanged,
    /// 13 through-wall tagging at 25 percent, 14 decal choice,
    /// wallbang statistics and the kill-feed flag. Solver tests
    /// shoot real BoxColliders in the EditMode scene (physics runs
    /// there; SyncTransforms before each trace) - the same solver
    /// the player and both bot paths call, never a reimplementation.
    /// </summary>
    public sealed class WallbangTests
    {
        private readonly List<Object> _made = new List<Object>();
        private PenetrationConfig _config;
        private PenetrationTrace _trace;

        [SetUp]
        public void SetUp()
        {
            PenetrationSolver.ClearCache();
            _config = PenetrationConfig.CreateDefault();
            _made.Add(_config);
            _trace = new PenetrationTrace();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _made.Count; i++)
                if (_made[i] != null)
                    Object.DestroyImmediate(_made[i]);
            _made.Clear();
            PenetrationSolver.ClearCache();
            Physics.SyncTransforms();
        }

        private WeaponData Weapon(PenetrationTier tier,
            float multiplier = 1f)
        {
            WeaponData weapon =
                ScriptableObject.CreateInstance<WeaponData>();
            weapon.PenetrationTier = tier;
            weapon.PenetrationDamageMultiplier = multiplier;
            weapon.DamageRanges = new[]
            {
                new DamageRange(30f, 105, 30, 26),
                new DamageRange(999f, 88, 25, 21)
            };
            weapon.Range = 150f;
            _made.Add(weapon);
            return weapon;
        }

        private GameObject Wall(Vector3 centre, Vector3 size,
            SurfaceType? surface)
        {
            GameObject go = new GameObject("WallbangTestWall");
            go.transform.position = centre;
            go.AddComponent<BoxCollider>().size = size;
            if (surface.HasValue)
                go.AddComponent<SurfaceTag>().Surface = surface.Value;
            _made.Add(go);
            Physics.SyncTransforms();
            return go;
        }

        private void Trace(WeaponData weapon, float analyticDistance,
            Vector3 origin = default(Vector3))
        {
            Physics.SyncTransforms();
            PenetrationSolver.Trace(_trace, origin, Vector3.forward,
                150f, weapon, _config, null, analyticDistance,
                HitZone.Body);
        }

        // ---- 1: tier table -------------------------------------------

        [TestCase("StartingPistol", PenetrationTier.Low)]
        [TestCase("Ghost", PenetrationTier.Medium)]
        [TestCase("Vandal", PenetrationTier.Medium)]
        [TestCase("Phantom", PenetrationTier.Medium)]
        [TestCase("Sheriff", PenetrationTier.High)]
        [TestCase("Operator", PenetrationTier.High)]
        [TestCase("Knife", PenetrationTier.None)]
        public void WeaponAssets_CarryTheVerifiedTierTable(string name,
            PenetrationTier tier)
        {
            WeaponData weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(
                "Assets/_Project/Config/" + name + ".asset");
            Assert.IsNotNull(weapon, name);
            Assert.AreEqual(tier, weapon.PenetrationTier, name);
            Assert.AreEqual(TuningConfidence.Verified,
                weapon.PenetrationTierConfidence, name);
            Assert.AreEqual(1f, weapon.PenetrationDamageMultiplier,
                0.0001f, name);
            Assert.AreEqual(TuningConfidence.Estimated,
                weapon.PenetrationDamageConfidence, name);
            Assert.AreEqual(tier,
                PenetrationLogic.TierForWeaponId(weapon.WeaponId), name);
        }

        // ---- 2: material mapping -------------------------------------

        [TestCase(SurfaceType.Wood, PenetrationMaterialClass.Soft)]
        [TestCase(SurfaceType.Glass, PenetrationMaterialClass.Soft)]
        [TestCase(SurfaceType.Concrete, PenetrationMaterialClass.Hard)]
        [TestCase(SurfaceType.Metal, PenetrationMaterialClass.Metal)]
        [TestCase(SurfaceType.Container, PenetrationMaterialClass.Metal)]
        [TestCase(SurfaceType.Ground,
            PenetrationMaterialClass.Impenetrable)]
        public void MaterialClassMapping(SurfaceType type,
            PenetrationMaterialClass expected)
        {
            Assert.AreEqual(expected, PenetrationLogic.ClassFor(type));
            SurfaceProfile profile = AssetDatabase.LoadAssetAtPath<
                SurfaceProfile>("Assets/_Project/Resources/" +
                "SurfaceProfiles/" + type + ".asset");
            Assert.IsNotNull(profile, type + " profile asset");
            Assert.AreEqual(type, profile.SurfaceType);
            Assert.AreEqual(expected, profile.MaterialClass);
            Assert.AreEqual(ConfidenceLevel.Verified,
                profile.MaterialClassConfidence);
            Assert.AreEqual(ConfidenceLevel.Estimated,
                profile.FixedThicknessConfidence);
            Assert.AreEqual(type != SurfaceType.Ground,
                profile.Penetrable);
        }

        [Test]
        public void ContainerAndGlassAreFixedThinWalls()
        {
            SurfaceProfile container = _config.ProfileFor(
                SurfaceType.Container);
            Assert.AreEqual(PenetrationThicknessMode.Fixed,
                container.ThicknessMode);
            Assert.AreEqual(0.08f, container.FixedThickness, 0.0001f);
            SurfaceProfile glass = _config.ProfileFor(SurfaceType.Glass);
            Assert.AreEqual(PenetrationThicknessMode.Fixed,
                glass.ThicknessMode);
            Assert.AreEqual(0.02f, glass.FixedThickness, 0.0001f);
            Object.DestroyImmediate(container);
            Object.DestroyImmediate(glass);
        }

        // ---- 3: thickness ceilings -----------------------------------

        [Test]
        public void ThicknessCeilingTable_Estimated()
        {
            PenetrationConfig asset = AssetDatabase.LoadAssetAtPath<
                PenetrationConfig>(
                "Assets/_Project/Resources/PenetrationConfig.asset");
            Assert.IsNotNull(asset, "Resources config asset");
            Assert.AreEqual(0, asset.Problems().Count,
                string.Join("; ", asset.Problems().ToArray()));
            Assert.AreEqual(TuningConfidence.Estimated,
                asset.ThicknessConfidence);
            Assert.AreEqual(TuningConfidence.Estimated,
                asset.RetentionConfidence);
            Assert.AreEqual(3, asset.MaxPenetrations);
            Assert.IsTrue(asset.StopsAtPlayer);
            Assert.AreEqual(0.01f, asset.ExitOffset, 0.0001f);
            Assert.AreEqual(6, asset.Profiles.Length);
            for (int i = 0; i < 6; i++)
            {
                Assert.IsNotNull(asset.Profiles[i], "profile " + i);
                Assert.AreEqual((SurfaceType)i,
                    asset.Profiles[i].SurfaceType);
            }
            float[,] expected =
            {
                { 0.30f, 0.60f, 1.00f },  // Soft
                { 0f, 0.40f, 0.90f },     // Hard
                { 0f, 0f, 0.30f },        // Metal
                { 0f, 0f, 0f }            // Impenetrable
            };
            for (int m = 0; m < 4; m++)
                for (int t = 0; t < 3; t++)
                {
                    PenetrationMaterialClass material =
                        (PenetrationMaterialClass)m;
                    PenetrationTier tier = (PenetrationTier)(t + 1);
                    Assert.AreEqual(expected[m, t],
                        asset.MaxThickness(material, tier), 0.0001f,
                        material + " " + tier);
                    Assert.AreEqual(expected[m, t],
                        _config.MaxThickness(material, tier), 0.0001f,
                        "default " + material + " " + tier);
                }
            Assert.AreEqual(0f, asset.MaxThickness(
                PenetrationMaterialClass.Soft, PenetrationTier.None));
        }

        [Test]
        public void CanPass_ExactlyTheCeilingPasses_ZeroNever()
        {
            Assert.IsTrue(PenetrationLogic.CanPass(_config,
                PenetrationTier.Medium, PenetrationMaterialClass.Hard,
                0.40f));
            Assert.IsFalse(PenetrationLogic.CanPass(_config,
                PenetrationTier.Medium, PenetrationMaterialClass.Hard,
                0.41f));
            Assert.IsFalse(PenetrationLogic.CanPass(_config,
                PenetrationTier.Low, PenetrationMaterialClass.Hard,
                0.01f));
            Assert.IsFalse(PenetrationLogic.CanPass(_config,
                PenetrationTier.Medium, PenetrationMaterialClass.Metal,
                0.01f));
            Assert.IsTrue(PenetrationLogic.CanPass(_config,
                PenetrationTier.High, PenetrationMaterialClass.Metal,
                0.30f));
        }

        // ---- 4: retention ---------------------------------------------

        [Test]
        public void RetentionCurve()
        {
            Assert.AreEqual(0.90f, PenetrationLogic.Retention(
                _config, 0f, 0.6f), 0.0001f);
            Assert.AreEqual(0.70f, PenetrationLogic.Retention(
                _config, 0.3f, 0.6f), 0.0001f);
            Assert.AreEqual(0.50f, PenetrationLogic.Retention(
                _config, 0.6f, 0.6f), 0.0001f);
            Assert.AreEqual(0.50f, PenetrationLogic.Retention(
                _config, 2f, 0.6f), 0.0001f, "ratio clamps");
            Assert.AreEqual(0f, PenetrationLogic.Retention(
                _config, 0.1f, 0f));
        }

        // ---- solver: measured wall ------------------------------------

        [Test]
        public void MeasuredWall_EntryExitThicknessAndActor()
        {
            Wall(new Vector3(0f, 1f, 5f), new Vector3(4f, 3f, 0.3f),
                SurfaceType.Wood);
            Trace(Weapon(PenetrationTier.Medium), 8f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(1, _trace.SegmentCount);
            PenetrationSegment segment = _trace.Segments[0];
            Assert.IsTrue(segment.Penetrated);
            Assert.AreEqual(0.3f, segment.Thickness, 0.01f);
            Assert.AreEqual(4.85f, segment.EntryPoint.z, 0.01f);
            Assert.AreEqual(5.15f, segment.ExitPoint.z, 0.01f);
            Assert.IsTrue(segment.HasExit);
            Assert.AreEqual(PenetrationDecalKind.BulletHole,
                segment.DecalKind);
            Assert.AreEqual(1, _trace.PenetrationCount);
            Assert.AreEqual(1, _trace.ActorHitCount);
            Assert.IsTrue(_trace.ActorHits[0].ThroughWall);
            Assert.AreEqual(8f, _trace.ActorHits[0].Distance, 0.01f,
                "total travel");
            Assert.AreEqual(0.70f,
                _trace.ActorHits[0].DamageMultiplier, 0.01f);
            Assert.AreEqual(8f, _trace.EndPoint.z, 0.01f);
        }

        [Test]
        public void DirectShot_NoLayersNoScale()
        {
            Trace(Weapon(PenetrationTier.Medium), 8f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(0, _trace.SegmentCount);
            Assert.AreEqual(1, _trace.ActorHitCount);
            Assert.IsFalse(_trace.ActorHits[0].ThroughWall);
            Assert.AreEqual(1f, _trace.ActorHits[0].DamageMultiplier);
        }

        [Test]
        public void AngledWall_MeasuresTheLongerSpan()
        {
            GameObject wall = Wall(new Vector3(0f, 1f, 5f),
                new Vector3(4f, 3f, 0.3f), SurfaceType.Concrete);
            wall.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
            // 0.3 / cos45 = 0.424 > Medium Hard ceiling 0.40: stops.
            Trace(Weapon(PenetrationTier.Medium), 9f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(1, _trace.SegmentCount);
            Assert.AreEqual(0.424f, _trace.Segments[0].Thickness,
                0.02f);
            Assert.IsFalse(_trace.Segments[0].Penetrated);
            Assert.AreEqual(0, _trace.ActorHitCount);
            Assert.IsTrue(_trace.StoppedBySurface);
        }

        // ---- 5: layers multiply ---------------------------------------

        [Test]
        public void TwoLayers_RetentionAndWeaponFactorMultiply()
        {
            Wall(new Vector3(0f, 1f, 4f), new Vector3(4f, 3f, 0.3f),
                SurfaceType.Wood);
            Wall(new Vector3(0f, 1f, 6f), new Vector3(4f, 3f, 0.3f),
                SurfaceType.Wood);
            // Each layer retention 0.70; weapon factor 0.9 per layer.
            Trace(Weapon(PenetrationTier.Medium, 0.9f), 9f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(2, _trace.PenetrationCount);
            Assert.AreEqual(1, _trace.ActorHitCount);
            Assert.AreEqual(0.70f * 0.70f * 0.9f * 0.9f,
                _trace.ActorHits[0].DamageMultiplier, 0.01f);
            Assert.AreEqual(2, _trace.ActorHits[0].Penetrations);
        }

        // ---- 6: max penetrations --------------------------------------

        [Test]
        public void FourthLayerStopsAtMaxPenetrations()
        {
            for (int i = 0; i < 4; i++)
                Wall(new Vector3(0f, 1f, 3f + i * 2f),
                    new Vector3(4f, 3f, 0.1f), SurfaceType.Wood);
            Trace(Weapon(PenetrationTier.High), 14f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(3, _trace.PenetrationCount);
            Assert.AreEqual(4, _trace.SegmentCount);
            Assert.IsFalse(_trace.Segments[3].Penetrated);
            Assert.AreEqual(0, _trace.ActorHitCount);
            Assert.IsTrue(_trace.StoppedBySurface);
        }

        // ---- 7: stops at player ---------------------------------------

        [Test]
        public void StopsAtPlayer_OnAndOff()
        {
            GameObject body = new GameObject("WallbangTestBody");
            body.transform.position = new Vector3(0f, 1f, 5f);
            TargetHealth health = body.AddComponent<TargetHealth>();
            GameObject hitGo = new GameObject("Hitbox");
            hitGo.transform.SetParent(body.transform, false);
            hitGo.AddComponent<BoxCollider>().size =
                new Vector3(0.5f, 1.8f, 0.4f);
            hitGo.AddComponent<Hitbox>().Configure(health,
                HitZone.Body);
            _made.Add(body);
            WeaponData weapon = Weapon(PenetrationTier.Medium);

            _config.StopsAtPlayer = true;
            Trace(weapon, 8f, new Vector3(0f, 1f, 0f));
            Assert.AreEqual(1, _trace.ActorHitCount);
            Assert.IsFalse(_trace.ActorHits[0].Analytic);
            Assert.AreEqual(5f, _trace.EndPoint.z, 0.25f);

            _config.StopsAtPlayer = false;
            Trace(weapon, 8f, new Vector3(0f, 1f, 0f));
            Assert.AreEqual(2, _trace.ActorHitCount,
                "through the first body to the second");
            Assert.IsTrue(_trace.ActorHits[1].Analytic);
            Assert.AreEqual(1f,
                _trace.ActorHits[1].DamageMultiplier, 0.0001f,
                "a body charges no retention");
        }

        // ---- 8: knife --------------------------------------------------

        [Test]
        public void KnifeTierNeverPasses()
        {
            Wall(new Vector3(0f, 1f, 1f), new Vector3(4f, 3f, 0.05f),
                SurfaceType.Wood);
            Trace(Weapon(PenetrationTier.None), 1.4f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(0, _trace.PenetrationCount);
            Assert.AreEqual(0, _trace.ActorHitCount);
            Assert.IsFalse(PenetrationLogic.CanPass(_config,
                PenetrationTier.None, PenetrationMaterialClass.Soft,
                0.01f));
        }

        // ---- 9: barrier / ground / untagged / gate ---------------------

        [Test]
        public void BarrierGroundAndUntaggedAllStop()
        {
            GameObject barrier = Wall(new Vector3(-6f, 1f, 5f),
                new Vector3(4f, 3f, 0.1f), null);
            barrier.AddComponent<BarrierVolume>();
            // Even annotated penetrable, a barrier never passes.
            barrier.AddComponent<PenetrationSurface>().Configure(
                PenetrationMaterialClass.Soft,
                PenetrationThicknessMode.Measured, 0f, true);
            Wall(new Vector3(0f, 1f, 5f), new Vector3(4f, 3f, 0.1f),
                SurfaceType.Ground);
            Wall(new Vector3(6f, 1f, 5f), new Vector3(4f, 3f, 0.1f),
                null);
            WeaponData weapon = Weapon(PenetrationTier.High);
            float[] lanes = { -6f, 0f, 6f };
            for (int i = 0; i < lanes.Length; i++)
            {
                Trace(weapon, 8f, new Vector3(lanes[i], 1f, 0f));
                Assert.AreEqual(0, _trace.PenetrationCount,
                    "lane " + lanes[i]);
                Assert.AreEqual(0, _trace.ActorHitCount,
                    "lane " + lanes[i]);
                Assert.IsTrue(_trace.StoppedBySurface);
                Assert.AreEqual(PenetrationMaterialClass.Impenetrable,
                    _trace.Segments[0].MaterialClass);
            }
        }

        [Test]
        public void PenetrationSurfaceComponentOverridesTag()
        {
            GameObject wall = Wall(new Vector3(0f, 1f, 5f),
                new Vector3(4f, 3f, 2.4f), SurfaceType.Container);
            PenetrationSurface surface =
                wall.AddComponent<PenetrationSurface>();
            surface.Configure(PenetrationMaterialClass.Metal,
                PenetrationThicknessMode.Fixed, 0.08f, true);
            // Medium never passes Metal, fixed or not.
            Trace(Weapon(PenetrationTier.Medium), 9f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(0, _trace.ActorHitCount);
            Assert.AreEqual(PenetrationDecalKind.Crater,
                _trace.Segments[0].DecalKind);
            // High passes the fixed skin; the real exit face is
            // found for feedback, the actor behind is reached.
            Trace(Weapon(PenetrationTier.High), 9f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(1, _trace.PenetrationCount);
            Assert.AreEqual(0.08f, _trace.Segments[0].Thickness,
                0.0001f);
            Assert.IsTrue(_trace.Segments[0].HasExit);
            Assert.AreEqual(6.2f, _trace.Segments[0].ExitPoint.z,
                0.01f);
            Assert.AreEqual(1, _trace.ActorHitCount);
            Assert.IsTrue(_trace.ActorHits[0].ThroughWall);
        }

        [Test]
        public void SettlementAndBuyPhaseGateRefusesThroughWallToo()
        {
            MatchStateMachine match = NewMatch();
            // Buy phase: no damage, wallbang or not.
            Assert.IsFalse(match.ApplyDamage(0, 100, 50, 0, "Vandal",
                false, Vector3.zero, true).Applied);
            Assert.AreEqual(100, match.PlayerById(100).Health);
            GoLive(match);
            DamageOutcome outcome = match.ApplyDamage(0, 100, 100, 0,
                "Vandal", false, Vector3.zero, true);
            Assert.IsTrue(outcome.Applied);
            Assert.IsTrue(outcome.Died);
            Assert.IsNotNull(outcome.Kill);
            Assert.IsTrue(outcome.Kill.ThroughWall);
            PlayerState human = match.PlayerById(0);
            Assert.AreEqual(1, human.WallbangHits);
            Assert.AreEqual(1, human.WallbangKills);
            Assert.AreEqual(100, human.WallbangDamage);
            Assert.AreEqual(1, human.RoundWallbangKills);
        }

        // ---- 10: total travel, headshot, armour ------------------------

        [Test]
        public void TotalTravelReadsStaircase_HeadAndArmourUnchanged()
        {
            // Ghost table on the helper weapon: head 105 to 30 m,
            // 88 past it. A target at 31 m total travel - wall
            // included - reads the far step, then retention scales.
            Wall(new Vector3(0f, 1f, 10f), new Vector3(4f, 3f, 0.3f),
                SurfaceType.Wood);
            Trace(Weapon(PenetrationTier.Medium), 31f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(1, _trace.ActorHitCount);
            float multiplier = _trace.ActorHits[0].DamageMultiplier;
            Assert.AreEqual(0.70f, multiplier, 0.01f);
            int baseDamage = DamageCalculator.GetDamage(
                Weapon(PenetrationTier.Medium), HitZone.Head,
                _trace.ActorHits[0].Distance);
            Assert.AreEqual(88, baseDamage, "far step at 31 m total");
            int scaled = PenetrationLogic.ScaledDamage(baseDamage,
                multiplier);
            Assert.AreEqual(62, scaled, "round(88 * 0.70)");
            int healthDamage;
            int armorDamage;
            DamageCalculator.SplitArmor(scaled, 50, out healthDamage,
                out armorDamage);
            Assert.AreEqual(41, armorDamage, "66 percent, rounded");
            Assert.AreEqual(21, healthDamage);
            Assert.AreEqual(1, PenetrationLogic.ScaledDamage(18, 0.01f),
                "an arrived bullet never rounds to a miss");
            Assert.AreEqual(0, PenetrationLogic.ScaledDamage(0, 0.5f));
        }

        // ---- 13: tagging 25 percent ------------------------------------

        [Test]
        public void ThroughWallTaggingSlowsBy25Percent()
        {
            MovementConfig movement =
                ScriptableObject.CreateInstance<MovementConfig>();
            movement.EnsureDefaults();
            _made.Add(movement);
            Assert.AreEqual(0.75f,
                movement.TaggingThroughWallRemainingSpeedMultiplier,
                0.0001f, "75 percent remains = 25 percent slow");
            TaggingState tagging = new TaggingState();
            tagging.Clear();
            Vector3 velocity = new Vector3(5.4f, 0f, 0f);
            tagging.Apply(movement, true);
            for (int tick = 0; tick < 10; tick++)
                tagging.Tick(1f / 128f, movement, ref velocity);
            Assert.AreEqual(0.75f, tagging.Multiplier, 0.0001f);
            Assert.AreEqual(5.4f * 0.75f, velocity.x, 0.001f);
        }

        // ---- 14: decals, statistics, kill flag --------------------------

        [Test]
        public void DecalChoiceByTierAndThickness()
        {
            float scale;
            Assert.AreEqual(PenetrationDecalKind.BulletHole,
                PenetrationLogic.DecalFor(_config,
                    PenetrationTier.Medium,
                    PenetrationMaterialClass.Soft, 0.3f, true,
                    out scale));
            Assert.AreEqual(1f, scale);
            // Nearly through: 0.5 m concrete vs Medium ceiling 0.4,
            // within the 1.5 crater ratio - large crater.
            Assert.AreEqual(PenetrationDecalKind.Crater,
                PenetrationLogic.DecalFor(_config,
                    PenetrationTier.Medium,
                    PenetrationMaterialClass.Hard, 0.5f, false,
                    out scale));
            Assert.AreEqual(1f, scale);
            // Never stood a chance: Low vs concrete - small crater.
            PenetrationLogic.DecalFor(_config, PenetrationTier.Low,
                PenetrationMaterialClass.Hard, 0.2f, false, out scale);
            Assert.AreEqual(0.55f, scale, 0.0001f);
            float size;
            float alpha;
            PenetrationLogic.DecalPresentation(_config,
                PenetrationDecalKind.BulletHole, 1f, 1f,
                out size, out alpha);
            Assert.AreEqual(_config.BulletHoleDecalSize, size, 0.0001f);
            Assert.AreEqual(_config.BulletHoleDecalAlpha, alpha,
                0.0001f);
            PenetrationLogic.DecalPresentation(_config,
                PenetrationDecalKind.Crater, 1f, 1f,
                out size, out alpha);
            Assert.Greater(size, _config.BulletHoleDecalSize);
            Assert.AreEqual(_config.CraterDecalAlpha, alpha, 0.0001f);
        }

        [Test]
        public void WallbangStatisticsCountHitsKillsDamageOnly()
        {
            MatchStats stats = new MatchStats();
            PlayerState attacker = new PlayerState(0, "A",
                MatchTeam.Alpha, MatchSide.Attack, true, 0);
            PlayerState victim = new PlayerState(100, "V",
                MatchTeam.Bravo, MatchSide.Defense, false, 0);
            List<PlayerState> players = new List<PlayerState>
            {
                attacker, victim
            };
            stats.RecordDamage(attacker, victim, 30, 10, false);
            stats.RecordDamage(attacker, victim, 21, 20, true);
            Assert.AreEqual(51, attacker.DamageDealt);
            Assert.AreEqual(1, attacker.WallbangHits);
            Assert.AreEqual(21, attacker.WallbangDamage);
            Assert.AreEqual(1, attacker.RoundWallbangHits);
            KillFeedEntry entry = stats.RecordKill(players, attacker,
                victim, "Vandal", false, 30, 1, 1, 640, true);
            Assert.IsTrue(entry.ThroughWall);
            Assert.AreEqual(1, attacker.WallbangKills);
            Assert.AreEqual(1, attacker.RoundWallbangKills);
            attacker.ResetRoundStatistics();
            Assert.AreEqual(0, attacker.RoundWallbangHits);
            Assert.AreEqual(1, attacker.WallbangHits,
                "match line survives the round reset");
            attacker.ResetMatchStatistics();
            Assert.AreEqual(0, attacker.WallbangKills);
        }

        [Test]
        public void ColliderCacheResolvesOnce()
        {
            Wall(new Vector3(0f, 1f, 5f), new Vector3(4f, 3f, 0.3f),
                SurfaceType.Wood);
            WeaponData weapon = Weapon(PenetrationTier.Medium);
            Trace(weapon, 8f, new Vector3(0f, 1f, 0f));
            int cached = PenetrationSolver.CachedColliderCount;
            Assert.Greater(cached, 0);
            Trace(weapon, 8f, new Vector3(0f, 1f, 0f));
            Assert.AreEqual(cached,
                PenetrationSolver.CachedColliderCount,
                "second shot over the same wall adds no resolution");
            Assert.AreEqual(1, _trace.ActorHitCount);
        }

        // ---- review P0 (2026-12-18 integration) ----------------------

        private void TraceSkip(WeaponData weapon, float analyticDistance,
            Vector3 origin, int skipTeam)
        {
            Physics.SyncTransforms();
            PenetrationSolver.Trace(_trace, origin, Vector3.forward,
                150f, weapon, _config, null, analyticDistance,
                HitZone.Body, skipTeam);
        }

        [Test]
        public void ClutterBeyondOldBuffer_NearestWallNotDropped()
        {
            // 40 thin panels in a line: the old RaycastNonAlloc[32]
            // could truncate the NEAREST panel out of the buffer
            // (BVH order, not distance order). One closest-hit
            // Raycast per layer cannot. Medium passes 3, stops at
            // the 4th, first segment is the first panel.
            for (int i = 0; i < 40; i++)
                Wall(new Vector3(0f, 1f, 3f + i * 0.5f),
                    new Vector3(4f, 3f, 0.05f), SurfaceType.Wood);
            Trace(Weapon(PenetrationTier.Medium), 30f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(3, _trace.PenetrationCount);
            Assert.AreEqual(4, _trace.SegmentCount);
            Assert.AreEqual(2.975f, _trace.Segments[0].EntryPoint.z,
                0.01f, "nearest panel is the first segment");
            Assert.AreEqual(0, _trace.ActorHitCount);
            Assert.IsTrue(_trace.StoppedBySurface);
            Assert.IsFalse(_trace.OverflowStopped);
        }

        [Test]
        public void SeamedBoxesSameMaterial_OneLayerCombinedSpan()
        {
            // One 0.4 m concrete wall authored as two 0.2 boxes
            // seam-to-seam (resume point lands inside box two) and
            // as two boxes with a 2 cm air seam: both are ONE Hard
            // layer at the combined span. Medium ceiling 0.40,
            // retention at the ceiling is 0.50.
            Wall(new Vector3(-6f, 1f, 5f), new Vector3(4f, 3f, 0.2f),
                SurfaceType.Concrete);
            Wall(new Vector3(-6f, 1f, 5.2f), new Vector3(4f, 3f, 0.2f),
                SurfaceType.Concrete);
            Wall(new Vector3(6f, 1f, 5f), new Vector3(4f, 3f, 0.2f),
                SurfaceType.Concrete);
            Wall(new Vector3(6f, 1f, 5.22f), new Vector3(4f, 3f, 0.2f),
                SurfaceType.Concrete);
            WeaponData weapon = Weapon(PenetrationTier.Medium);
            float[] lanes = { -6f, 6f };
            for (int i = 0; i < lanes.Length; i++)
            {
                Trace(weapon, 9f, new Vector3(lanes[i], 1f, 0f));
                Assert.AreEqual(1, _trace.PenetrationCount,
                    "lane " + lanes[i] + " one layer, not two");
                Assert.AreEqual(1, _trace.SegmentCount,
                    "lane " + lanes[i]);
                Assert.AreEqual(0.4f, _trace.Segments[0].Thickness,
                    0.02f, "lane " + lanes[i] + " combined span");
                Assert.AreEqual(1, _trace.ActorHitCount,
                    "lane " + lanes[i]);
                Assert.AreEqual(0.50f,
                    _trace.ActorHits[0].DamageMultiplier, 0.03f,
                    "lane " + lanes[i] + " retention at ceiling");
                Assert.IsTrue(_trace.ActorHits[0].ThroughWall);
            }
        }

        [Test]
        public void OverlappingBoxesOverCeiling_StopAtFirstEntry()
        {
            // Offset overlap: box A [4.8,5.2] passes alone at the
            // Medium Hard ceiling, box B [5.0,5.4] makes the real
            // span 0.6 - over. The bullet must stop, not leak the
            // overlap span free.
            Wall(new Vector3(0f, 1f, 5f), new Vector3(4f, 3f, 0.4f),
                SurfaceType.Concrete);
            Wall(new Vector3(0f, 1f, 5.2f), new Vector3(4f, 3f, 0.4f),
                SurfaceType.Concrete);
            Trace(Weapon(PenetrationTier.Medium), 9f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(0, _trace.PenetrationCount);
            Assert.AreEqual(0, _trace.ActorHitCount);
            Assert.IsTrue(_trace.StoppedBySurface);
            Assert.AreEqual(1, _trace.SegmentCount);
            Assert.IsFalse(_trace.Segments[0].Penetrated);
            Assert.AreEqual(PenetrationDecalKind.Crater,
                _trace.Segments[0].DecalKind);
            Assert.AreEqual(4.8f, _trace.EndPoint.z, 0.01f,
                "tracer stops at the first entry face");
        }

        [Test]
        public void TeammateHitboxSkipped_NoLayerNoStop()
        {
            // Friendly fire off: a team-mate body in front of a
            // wall neither stops the bullet nor eats a layer; the
            // enemy behind the wall is hit through exactly one
            // layer. Without the skip the body stops it cold.
            GameObject body = new GameObject("WallbangTestTeammate");
            body.transform.position = new Vector3(0f, 1f, 3f);
            TargetHealth health = body.AddComponent<TargetHealth>();
            MatchActorTag tag = body.AddComponent<MatchActorTag>();
            tag.ActorId = 1;
            tag.Team = MatchTeam.Alpha;
            GameObject hitGo = new GameObject("Hitbox");
            hitGo.transform.SetParent(body.transform, false);
            hitGo.AddComponent<BoxCollider>().size =
                new Vector3(0.5f, 1.8f, 0.4f);
            hitGo.AddComponent<Hitbox>().Configure(health,
                HitZone.Body);
            _made.Add(body);
            Wall(new Vector3(0f, 1f, 5f), new Vector3(4f, 3f, 0.3f),
                SurfaceType.Wood);
            WeaponData weapon = Weapon(PenetrationTier.Medium);

            TraceSkip(weapon, 8f, new Vector3(0f, 1f, 0f),
                (int)MatchTeam.Alpha);
            Assert.AreEqual(1, _trace.PenetrationCount,
                "only the wall counts as a layer");
            Assert.AreEqual(1, _trace.ActorHitCount,
                "only the enemy behind the wall");
            Assert.IsTrue(_trace.ActorHits[0].Analytic);
            Assert.IsTrue(_trace.ActorHits[0].ThroughWall);
            Assert.AreEqual(0.70f,
                _trace.ActorHits[0].DamageMultiplier, 0.01f);

            TraceSkip(weapon, 8f, new Vector3(0f, 1f, 0f),
                PenetrationSolver.SkipTeamNone);
            Assert.AreEqual(0, _trace.PenetrationCount);
            Assert.AreEqual(1, _trace.ActorHitCount);
            Assert.IsFalse(_trace.ActorHits[0].Analytic,
                "friendly fire on: the body stops the bullet");

            TraceSkip(weapon, 8f, new Vector3(0f, 1f, 0f),
                PenetrationSolver.SkipTeamAll);
            Assert.AreEqual(1, _trace.PenetrationCount,
                "map-line evaluation skips every body");
        }

        // ---- Opus 5.5 Medium review P1 (2026-12-18) ----------------

        [Test]
        public void AnalyticBodyHuggingFarSide_StillHit()
        {
            // Enemy entry 5 mm past the exit face: inside the
            // 1 cm exit offset the resume ray starts beyond them.
            Wall(new Vector3(0f, 1f, 5f), new Vector3(4f, 3f, 0.2f),
                SurfaceType.Concrete);
            Trace(Weapon(PenetrationTier.Medium), 5.105f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(1, _trace.PenetrationCount);
            Assert.AreEqual(1, _trace.ActorHitCount,
                "hugging analytic body must not be flown through");
            Assert.IsTrue(_trace.ActorHits[0].ThroughWall);
            Assert.Less(_trace.ActorHits[0].DamageMultiplier, 1f);
        }

        [Test]
        public void ColliderBodyHuggingFarSide_StillHit()
        {
            // Capsule front inside the wall span: resume point is
            // inside the hitbox, a fresh ray cannot re-hit it.
            Wall(new Vector3(0f, 1f, 5f), new Vector3(4f, 3f, 0.2f),
                SurfaceType.Concrete);
            GameObject body = new GameObject("WallbangTestHugger");
            body.transform.position = new Vector3(0f, 1f, 5.25f);
            TargetHealth health = body.AddComponent<TargetHealth>();
            GameObject hitGo = new GameObject("Hitbox");
            hitGo.transform.SetParent(body.transform, false);
            hitGo.AddComponent<BoxCollider>().size =
                new Vector3(0.5f, 1.8f, 0.4f);
            hitGo.AddComponent<Hitbox>().Configure(health,
                HitZone.Body);
            _made.Add(body);
            Trace(Weapon(PenetrationTier.Medium), -1f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(1, _trace.PenetrationCount);
            Assert.AreEqual(1, _trace.ActorHitCount,
                "hugging collider body settled at the exit");
            Assert.IsFalse(_trace.ActorHits[0].Analytic);
            Assert.IsTrue(_trace.ActorHits[0].ThroughWall);
        }

        [Test]
        public void PointBlankWall_NotSkippedFree()
        {
            // Muzzle 5 mm from a concrete wall: the old 1 cm
            // first-iteration exemption skipped it entirely.
            Wall(new Vector3(0f, 1f, 0.105f),
                new Vector3(4f, 3f, 0.2f), SurfaceType.Concrete);
            Trace(Weapon(PenetrationTier.Low), 8f,
                new Vector3(0f, 1f, 0f));
            Assert.AreEqual(0, _trace.PenetrationCount,
                "Low cannot pass Hard at any range");
            Assert.AreEqual(1, _trace.SegmentCount,
                "the point-blank wall is a real segment");
            Assert.AreEqual(0, _trace.ActorHitCount);
            Assert.IsTrue(_trace.StoppedBySurface);
            Assert.AreEqual(0.005f, _trace.EndPoint.z, 0.01f);
        }

        // ---- match helpers (MatchStage2Tests' shape) -------------------

        private MatchStateMachine NewMatch()
        {
            MatchConfig config =
                ScriptableObject.CreateInstance<MatchConfig>();
            EconomyConfig economy = EconomyConfig.CreateDefault();
            BuyCatalog catalog = BuyCatalog.CreateDefault();
            _made.Add(config);
            _made.Add(economy);
            _made.Add(catalog);
            MatchSettings settings = new MatchSettings
            {
                AutoBotPurchases = false, Seed = 424242L
            };
            MatchStateMachine match = new MatchStateMachine(config,
                economy, catalog, settings);
            match.StartMatch();
            return match;
        }

        private static void GoLive(MatchStateMachine match)
        {
            Assert.AreEqual(MatchPhase.BuyPhase, match.Phase);
            Assert.IsTrue(match.EndPhaseNow());
            Assert.AreEqual(MatchPhase.RoundLive, match.Phase);
        }
    }
}
