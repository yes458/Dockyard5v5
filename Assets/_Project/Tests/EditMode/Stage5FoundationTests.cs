using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using FpsTraining.Stage5;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Stage-5 foundation, the part EditMode can honestly judge: the two
    /// text tables, original display names, settings on disk in an
    /// ISOLATED directory (never a human save), the minimap fairness
    /// gate, cm/360 and the quality table. Nothing here proves a menu
    /// renders, a font has the glyphs or a frame rate; those belong to
    /// screenshots and the real window.
    /// </summary>
    public sealed class Stage5FoundationTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(),
                "stage5-foundation-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            GameLog.Shutdown();
            try { Directory.Delete(_dir, true); }
            catch (Exception) { /* temp dir; the OS will get it */ }
        }

        private static string TableJson(string language)
        {
            string path = Path.Combine(Application.dataPath,
                "_Project", "Resources", "Localization",
                language + ".json");
            Assert.IsTrue(File.Exists(path), "missing " + path);
            return File.ReadAllText(path);
        }

        private static Dictionary<string, string> Table(string language)
        {
            Dictionary<string, string> table;
            string error;
            Assert.IsTrue(Localization.TryParseTable(
                TableJson(language), out table, out error), error);
            return table;
        }

        // ---- localization ----

        [Test]
        public void TablesHaveIdenticalKeySetsAndPlaceholders()
        {
            Dictionary<string, string> zh = Table("zh-CN");
            Dictionary<string, string> en = Table("en");
            Assert.AreEqual(zh.Count, en.Count);
            Assert.Greater(zh.Count, 300, "stage 5 needs the full UI");
            foreach (KeyValuePair<string, string> pair in zh)
            {
                Assert.IsTrue(en.ContainsKey(pair.Key),
                    "en missing " + pair.Key);
                Assert.IsFalse(string.IsNullOrEmpty(pair.Value), pair.Key);
                Assert.IsFalse(string.IsNullOrEmpty(en[pair.Key]), pair.Key);
                Assert.AreEqual(Placeholders(pair.Value),
                    Placeholders(en[pair.Key]),
                    "placeholder mismatch on " + pair.Key);
            }
            foreach (string key in en.Keys)
                Assert.IsTrue(zh.ContainsKey(key), "zh-CN missing " + key);
        }

        private static string Placeholders(string text)
        {
            List<string> found = new List<string>();
            foreach (System.Text.RegularExpressions.Match m in Regex.Matches(text, @"\{\d+\}"))
                found.Add(m.Value);
            found.Sort(StringComparer.Ordinal);
            return string.Join(",", found.ToArray());
        }

        [Test]
        public void MissingKeysFallBackToChineseThenKeyName()
        {
            string error;
            Assert.IsTrue(Localization.InitializeFromJson("en",
                "{\"language\":\"en\",\"entries\":[" +
                "{\"key\":\"a\",\"value\":\"A\"}]}",
                "{\"language\":\"zh-CN\",\"entries\":[" +
                "{\"key\":\"a\",\"value\":\"甲\"}," +
                "{\"key\":\"b\",\"value\":\"乙\"}]}",
                out error), error);
            Assert.AreEqual("A", Localization.Get("a"));
            Assert.AreEqual("乙", Localization.Get("b"));
            Assert.AreEqual("no.such.key",
                Localization.Get("no.such.key"));
            Assert.AreEqual("", Localization.Get(""));
        }

        [Test]
        public void DuplicateAndBlankTableEntriesAreRejected()
        {
            Dictionary<string, string> table;
            string error;
            Assert.IsFalse(Localization.TryParseTable(
                "{\"entries\":[{\"key\":\"a\",\"value\":\"1\"}," +
                "{\"key\":\"a\",\"value\":\"2\"}]}", out table, out error));
            Assert.IsFalse(Localization.TryParseTable(
                "{\"entries\":[{\"key\":\"a\",\"value\":\"\"}]}",
                out table, out error));
            Assert.IsFalse(Localization.TryParseTable("", out table,
                out error));
        }

        [Test]
        public void LanguageNamesNormalize()
        {
            Assert.AreEqual("zh-CN", Localization.NormalizeLanguage(null));
            Assert.AreEqual("zh-CN", Localization.NormalizeLanguage("zh"));
            Assert.AreEqual("en", Localization.NormalizeLanguage("en-US"));
            Assert.AreEqual("zh-CN", Localization.NormalizeLanguage("fr"));
        }

        [Test]
        public void EveryDisplayNameKeyExistsInBothTables()
        {
            Dictionary<string, string> zh = Table("zh-CN");
            Dictionary<string, string> en = Table("en");
            List<string> keys = DisplayNames.AllKeys();
            for (int i = 0; i < keys.Count; i++)
            {
                Assert.IsTrue(zh.ContainsKey(keys[i]), "zh " + keys[i]);
                Assert.IsTrue(en.ContainsKey(keys[i]), "en " + keys[i]);
            }
            // Every shipped id is mapped.
            string[] weapons =
            {
                WeaponIds.Vandal, WeaponIds.Phantom, WeaponIds.Operator,
                WeaponIds.Ghost, WeaponIds.Sheriff, WeaponIds.Knife,
                WeaponIds.StartingPistol
            };
            for (int i = 0; i < weapons.Length; i++)
                Assert.IsNotNull(DisplayNames.WeaponKey(weapons[i]),
                    weapons[i]);
            Assert.IsNotNull(DisplayNames.ItemKey(ItemIds.LightArmor));
            Assert.IsNotNull(DisplayNames.ItemKey(ItemIds.HeavyArmor));
            Assert.IsNotNull(DisplayNames.MapKey("Dockyard"));
            for (int i = 0; i < KeyBindings.ActionCount; i++)
                Assert.IsNotNull(
                    DisplayNames.ActionKey((BindableAction)i), "action " + i);
            foreach (MapRegion region in Enum.GetValues(typeof(MapRegion)))
                Assert.AreNotEqual("region.unknown",
                    DisplayNames.RegionKey(region), region.ToString());
            foreach (TrainingModeId mode in
                     Enum.GetValues(typeof(TrainingModeId)))
                Assert.IsNotNull(DisplayNames.ModeKey(mode), mode.ToString());
        }

        [Test]
        public void PlayerVisibleNamesAreOriginal()
        {
            // Internal ids and another game's names must never be the
            // text a player reads, in either language.
            string[] banned =
            {
                "Vandal", "Phantom", "Operator", "Ghost", "Sheriff",
                "Stinger", "Spectre", "Ares", "Odin", "Marshal",
                "Outlaw",
                "Valorant", "Riot", "Spike", "狂徒", "幻影", "冥驹",
                "鬼魅", "正义", "爆能器", "无畏契约"
            };
            string[] languages = { "zh-CN", "en" };
            for (int l = 0; l < languages.Length; l++)
            {
                Dictionary<string, string> table = Table(languages[l]);
                foreach (KeyValuePair<string, string> pair in table)
                    for (int i = 0; i < banned.Length; i++)
                        Assert.IsFalse(pair.Value.IndexOf(banned[i],
                                StringComparison.OrdinalIgnoreCase) >= 0,
                            languages[l] + " " + pair.Key + " = " +
                            pair.Value);
            }
        }

        // ---- settings / save store ----

        private string SettingsPath
        {
            get { return Path.Combine(_dir, "stage5-settings.json"); }
        }

        [Test]
        public void NewSettingsAreDefaultsAndRoundTrip()
        {
            Stage5Settings s = Stage5Settings.Load(SettingsPath);
            Assert.IsTrue(s.IsNewFile);
            Assert.AreEqual("zh-CN", s.Language);
            Assert.IsTrue(s.TrainingDamageNumbers);
            Assert.IsFalse(s.MatchDamageNumbers);
            Assert.IsFalse(s.AutoOpenBuyMenu);
            Assert.IsFalse(s.VisualAudioCues);
            Assert.IsFalse(s.FirstRunGuideCompleted);
            Assert.AreEqual(SpectateViewMode.FirstPerson,
                s.DefaultSpectateView, "spectate is first person only");
            Assert.AreEqual(MinimapOrientation.FixedNorth,
                s.MinimapOrientation);

            s.Language = "en";
            s.HudScale = 1.25f;
            s.MinimapOrientation = MinimapOrientation.RotateWithView;
            s.MinimapPosition = ScreenCorner.BottomRight;
            s.OutlineColor = OutlineColorId.Cyan;
            s.ReduceScreenShake = true;
            s.SfxVolume = 0.4f;
            s.FootstepBoost = 0.5f;
            s.FirstRunGuideCompleted = true;
            string error;
            Assert.IsTrue(s.Save(out error), error);
            Assert.IsFalse(File.Exists(SettingsPath + ".tmp"));

            Stage5Settings back = Stage5Settings.Load(SettingsPath);
            Assert.AreEqual(SaveLoadStatus.Loaded, back.LoadStatus);
            Assert.AreEqual("en", back.Language);
            Assert.AreEqual(1.25f, back.HudScale, 0.0001f);
            Assert.AreEqual(MinimapOrientation.RotateWithView,
                back.MinimapOrientation);
            Assert.AreEqual(ScreenCorner.BottomRight, back.MinimapPosition);
            Assert.AreEqual(OutlineColorId.Cyan, back.OutlineColor);
            Assert.IsTrue(back.ReduceScreenShake);
            Assert.AreEqual(0.4f, back.SfxVolume, 0.0001f);
            Assert.IsTrue(back.FirstRunGuideCompleted);
        }

        [Test]
        public void OlderPartialFileMigratesWithDefaultsFilledIn()
        {
            File.WriteAllText(SettingsPath,
                "{\"SchemaVersion\":0,\"Language\":\"en\"," +
                "\"HudScale\":1.2}");
            Stage5Settings s = Stage5Settings.Load(SettingsPath);
            Assert.AreEqual(SaveLoadStatus.Migrated, s.LoadStatus);
            Assert.AreEqual(Stage5Settings.CurrentSchemaVersion,
                s.SchemaVersion);
            Assert.AreEqual("en", s.Language);
            Assert.AreEqual(1.2f, s.HudScale, 0.0001f);
            Assert.AreEqual(6, s.KillFeedEntries);      // today's default
            Assert.IsTrue(s.AudioOcclusion);
            Assert.IsFalse(s.IsNewFile, "an old save is not a first run");
        }

        [Test]
        public void CorruptFileIsBackedUpNotOverwritten()
        {
            File.WriteAllText(SettingsPath, "this is not json at all");
            Stage5Settings s = Stage5Settings.Load(SettingsPath);
            Assert.AreEqual(SaveLoadStatus.CorruptBackedUp, s.LoadStatus);
            Assert.IsFalse(string.IsNullOrEmpty(s.RecoveryNotice));
            Assert.IsTrue(File.Exists(s.BackupPath));
            Assert.AreEqual("this is not json at all",
                File.ReadAllText(SettingsPath),
                "loading must never overwrite the original");
            Assert.AreEqual("zh-CN", s.Language);
        }

        [Test]
        public void NewerFileFallsBackAndKeepsOriginal()
        {
            File.WriteAllText(SettingsPath,
                "{\"SchemaVersion\":99,\"Language\":\"en\"}");
            Stage5Settings s = Stage5Settings.Load(SettingsPath);
            Assert.AreEqual(SaveLoadStatus.NewerVersion, s.LoadStatus);
            Assert.IsTrue(File.Exists(s.BackupPath));
            Assert.AreEqual("zh-CN", s.Language);
        }

        [Test]
        public void HandEditedValuesAreClamped()
        {
            File.WriteAllText(SettingsPath,
                "{\"SchemaVersion\":1,\"HudScale\":99," +
                "\"MasterVolume\":-3,\"KillFeedEntries\":500," +
                "\"OutlineColor\":42,\"Language\":\"xx\"}");
            Stage5Settings s = Stage5Settings.Load(SettingsPath);
            Assert.LessOrEqual(s.HudScale, 1.6f);
            Assert.AreEqual(0f, s.MasterVolume);
            Assert.LessOrEqual(s.KillFeedEntries, 10);
            Assert.AreEqual(OutlineColorId.Cyan, s.OutlineColor);
            Assert.AreEqual("zh-CN", s.Language);
        }

        [Test]
        public void LegacySeedingOnlyTouchesANewFile()
        {
            Stage5Settings fresh = Stage5Settings.Load(SettingsPath);
            fresh.SeedFromLegacy(0.3f, false);
            Assert.AreEqual(0.3f, fresh.MasterVolume, 0.0001f);
            Assert.IsFalse(fresh.TrainingDamageNumbers);
            fresh.Save();
            Stage5Settings back = Stage5Settings.Load(SettingsPath);
            back.SeedFromLegacy(1f, true);
            Assert.AreEqual(0.3f, back.MasterVolume, 0.0001f);
        }

        [Test]
        public void GameLogWritesOnlyWhereTold()
        {
            GameLog.Info("test", "before init is a no-op");
            string logs = Path.Combine(_dir, "Logs");
            GameLog.Initialize(logs);
            GameLog.Warn("test", "hello");
            Assert.IsTrue(File.Exists(Path.Combine(logs, "game.log")));
            Assert.IsTrue(File.ReadAllText(Path.Combine(logs, "game.log"))
                .Contains("hello"));
            GameLog.Shutdown();
            Assert.IsFalse(GameLog.IsInitialized);
        }

        // ---- cm/360 ----

        [Test]
        public void CmPer360FollowsPointZeroSevenDegreesPerCount()
        {
            Assert.AreEqual(0.07f, SensitivityMath.DegreesPerCountAtOne,
                0.000001f);
            Assert.AreEqual(GameSettings.DegreesPerCountAtSensitivityOne,
                SensitivityMath.DegreesPerCountAtOne);
            // 360/0.07 = 5142.857 counts; /800 dpi * 2.54 = 16.329 cm.
            Assert.AreEqual(16.329f, SensitivityMath.CmPer360(1f, 800),
                0.01f);
            // The shipped default feel: 0.35 at 800 dpi.
            Assert.AreEqual(46.65f, SensitivityMath.CmPer360(0.35f, 800),
                0.05f);
            Assert.AreEqual(0.35f,
                SensitivityMath.SensitivityForCmPer360(
                    SensitivityMath.CmPer360(0.35f, 800), 800), 0.0001f);
            Assert.AreEqual(280f, SensitivityMath.Edpi(0.35f, 800), 0.01f);
        }

        // ---- quality ----

        [Test]
        public void QualityTableIsCompleteAndKeepsOutlines()
        {
            QualityPresetId[] ids =
            {
                QualityPresetId.Low, QualityPresetId.Medium,
                QualityPresetId.High, QualityPresetId.Custom
            };
            Dictionary<string, string> zh = Table("zh-CN");
            for (int i = 0; i < ids.Length; i++)
            {
                QualityPreset p = QualityPresets.For(ids[i]);
                Assert.AreEqual(ids[i], p.Id);
                Assert.IsTrue(p.KeepEnemyOutline, ids[i] + " outline");
                Assert.Greater(p.ShadowDistance, 0f);
                Assert.GreaterOrEqual(p.ShadowCascades, 1);
                Assert.LessOrEqual(p.ShadowCascades, 4);
                Assert.Greater(p.DesiredShadowResolution, 0);
                Assert.Greater(p.ParticleBudget, 0);
                Assert.IsTrue(zh.ContainsKey(QualityPresets.NameKey(ids[i])));
                if (p.LegacyTier >= 0)
                {
                    GraphicsTier tier = GraphicsTiers.For(p.LegacyTier);
                    Assert.AreEqual(tier.MsaaSamples, p.MsaaSamples);
                    Assert.AreEqual(tier.ShadowDistance, p.ShadowDistance);
                    Assert.AreEqual(tier.SmaaQuality, p.SmaaQuality);
                    Assert.AreEqual(tier.BloomIntensity, p.BloomIntensity);
                }
            }
            Assert.IsFalse(QualityPresets.For(QualityPresetId.Low)
                .PostProcessing);
            Assert.AreEqual(-1,
                QualityPresets.For(QualityPresetId.Custom).LegacyTier);
            Assert.Less(QualityPresets.For(QualityPresetId.Low).ParticleBudget,
                QualityPresets.For(QualityPresetId.High).ParticleBudget);
        }

        // ---- minimap fairness ----

        private static MapActor Actor(int id, MatchSide side, bool alive,
            float x, float z)
        {
            return new MapActor
            {
                PlayerId = id, Side = side, Alive = alive, X = x, Z = z,
                YawDegrees = 45f   // facing the +X+Z enemy in Round()
            };
        }

        private static List<MapActor> Round()
        {
            return new List<MapActor>
            {
                Actor(0, MatchSide.Attack, true, 0f, 0f),    // viewer
                Actor(1, MatchSide.Attack, true, 5f, 0f),    // teammate
                Actor(5, MatchSide.Defense, true, 20f, 20f), // enemy
                Actor(6, MatchSide.Defense, true, -20f, 20f) // enemy
            };
        }

        private static MapMarker? Find(List<MapMarker> markers,
            MapMarkerKind kind, int id)
        {
            for (int i = 0; i < markers.Count; i++)
                if (markers[i].Kind == kind && markers[i].PlayerId == id)
                    return markers[i];
            return null;
        }

        private static readonly MapDevice NoDevice =
            new MapDevice { Present = false, CarrierId = -1 };

        [Test]
        public void UnseenEnemiesNeverShowTeammatesAlwaysDo()
        {
            MapVisibility gate = new MapVisibility();
            List<MapMarker> output = new List<MapMarker>();
            gate.Update(0f, 0, MatchSide.Attack, Round(),
                new List<MapSightLine>(), NoDevice, output);
            Assert.IsTrue(Find(output, MapMarkerKind.Self, 0).HasValue);
            Assert.IsTrue(Find(output, MapMarkerKind.Teammate, 1).HasValue);
            Assert.IsFalse(Find(output, MapMarkerKind.Enemy, 5).HasValue);
            Assert.IsFalse(Find(output, MapMarkerKind.Enemy, 6).HasValue);
        }

        [Test]
        public void EnemyFadesAtLastSeenSpotThenVanishes()
        {
            MapVisibility gate = new MapVisibility();
            List<MapMarker> output = new List<MapMarker>();
            List<MapActor> actors = Round();
            gate.Update(10f, 0, MatchSide.Attack, actors,
                new List<MapSightLine> { new MapSightLine(1, 5) },
                NoDevice, output);
            MapMarker live = Find(output, MapMarkerKind.Enemy, 5).Value;
            Assert.IsTrue(live.InSightNow);
            Assert.AreEqual(1f, live.Alpha);
            Assert.AreEqual(20f, live.X);

            // Enemy runs behind a wall to somewhere else entirely.
            actors[2] = Actor(5, MatchSide.Defense, true, -30f, -30f);
            gate.Update(10.5f, 0, MatchSide.Attack, actors,
                new List<MapSightLine>(), NoDevice, output);
            MapMarker fading = Find(output, MapMarkerKind.Enemy, 5).Value;
            Assert.IsFalse(fading.InSightNow);
            Assert.AreEqual(20f, fading.X, "fade must not track movement");
            Assert.AreEqual(20f, fading.Z);
            Assert.AreEqual(0.5f, fading.Alpha, 0.001f);

            gate.Update(11.01f, 0, MatchSide.Attack, actors,
                new List<MapSightLine>(), NoDevice, output);
            Assert.IsFalse(Find(output, MapMarkerKind.Enemy, 5).HasValue,
                "gone about a second after sight was lost");
        }

        [Test]
        public void DeadObserversAndEnemyEyesDoNotCount()
        {
            MapVisibility gate = new MapVisibility();
            List<MapMarker> output = new List<MapMarker>();
            List<MapActor> actors = Round();
            actors[1] = Actor(1, MatchSide.Attack, false, 5f, 0f);
            gate.Update(0f, 0, MatchSide.Attack, actors,
                new List<MapSightLine>
                {
                    new MapSightLine(1, 5),  // dead teammate
                    new MapSightLine(6, 5),  // an enemy's eyes
                    new MapSightLine(0, 1)   // teammate is not an enemy
                }, NoDevice, output);
            Assert.IsFalse(Find(output, MapMarkerKind.Enemy, 5).HasValue);
        }

        [Test]
        public void DeviceVisibilityBySideAndPhase()
        {
            SpikePhase[] attackerOnly =
            {
                SpikePhase.Carried, SpikePhase.Dropped, SpikePhase.Planting
            };
            for (int i = 0; i < attackerOnly.Length; i++)
            {
                Assert.IsTrue(MapVisibility.DeviceVisibleTo(
                    MatchSide.Attack, attackerOnly[i]));
                Assert.IsFalse(MapVisibility.DeviceVisibleTo(
                    MatchSide.Defense, attackerOnly[i]));
            }
            Assert.IsTrue(MapVisibility.DeviceVisibleTo(MatchSide.Attack,
                SpikePhase.Planted));
            Assert.IsTrue(MapVisibility.DeviceVisibleTo(MatchSide.Defense,
                SpikePhase.Planted));
            Assert.IsFalse(MapVisibility.DeviceVisibleTo(MatchSide.Attack,
                SpikePhase.Defused));
            Assert.IsFalse(MapVisibility.DeviceVisibleTo(MatchSide.Defense,
                SpikePhase.Exploded));

            // Planted: both sides, with the lethal circle.
            MapVisibility gate = new MapVisibility();
            List<MapMarker> output = new List<MapMarker>();
            MapDevice planted = new MapDevice
            {
                Present = true, Phase = SpikePhase.Planted, CarrierId = -1,
                X = 20f, Z = 20f, LethalRadius = 25f
            };
            gate.Update(0f, 5, MatchSide.Defense, Round(),
                new List<MapSightLine>(), planted, output);
            MapMarker marker = Find(output, MapMarkerKind.Device, -1).Value;
            Assert.AreEqual(25f, marker.LethalRadius);

            // Dropped: invisible to defense even at their feet.
            planted.Phase = SpikePhase.Dropped;
            gate.Update(1f, 5, MatchSide.Defense, Round(),
                new List<MapSightLine>(), planted, output);
            Assert.IsFalse(Find(output, MapMarkerKind.Device, -1).HasValue);
        }

        [Test]
        public void CarriedDeviceFollowsLivingCarrierOnlyForAttackers()
        {
            MapVisibility gate = new MapVisibility();
            List<MapMarker> output = new List<MapMarker>();
            MapDevice carried = new MapDevice
            {
                Present = true, Phase = SpikePhase.Carried, CarrierId = 1,
                X = 999f, Z = 999f
            };
            gate.Update(0f, 0, MatchSide.Attack, Round(),
                new List<MapSightLine>(), carried, output);
            Assert.AreEqual(5f,
                Find(output, MapMarkerKind.Device, -1).Value.X);

            List<MapActor> actors = Round();
            actors[1] = Actor(1, MatchSide.Attack, false, 5f, 0f);
            gate.Update(1f, 0, MatchSide.Attack, actors,
                new List<MapSightLine>(), carried, output);
            Assert.IsFalse(Find(output, MapMarkerKind.Device, -1).HasValue,
                "a dead carrier is a dropped device, not a marker here");
        }

        [Test]
        public void DeathMarkersAreBriefAndEnemyOnesNeedSight()
        {
            MapVisibility gate = new MapVisibility();
            List<MapMarker> output = new List<MapMarker>();
            List<MapActor> actors = Round();
            gate.Update(0f, 0, MatchSide.Attack, actors,
                new List<MapSightLine> { new MapSightLine(0, 5) },
                NoDevice, output);

            actors[1] = Actor(1, MatchSide.Attack, false, 5f, 0f);
            actors[2] = Actor(5, MatchSide.Defense, false, 21f, 20f);
            actors[3] = Actor(6, MatchSide.Defense, false, -20f, 20f);
            gate.Update(0.5f, 0, MatchSide.Attack, actors,
                new List<MapSightLine>(), NoDevice, output);
            Assert.IsTrue(Find(output, MapMarkerKind.Death, 1).HasValue,
                "teammate");
            MapMarker enemy = Find(output, MapMarkerKind.Death, 5).Value;
            Assert.AreEqual(20f, enemy.X, "last seen, not the corpse");
            Assert.IsFalse(Find(output, MapMarkerKind.Death, 6).HasValue,
                "unseen enemy death leaks no location");
            Assert.IsFalse(Find(output, MapMarkerKind.Enemy, 5).HasValue);

            gate.Update(4f, 0, MatchSide.Attack, actors,
                new List<MapSightLine>(), NoDevice, output);
            Assert.IsFalse(Find(output, MapMarkerKind.Death, 1).HasValue,
                "brief");
        }

        [Test]
        public void EnemyBehindATeammateNeverShows()
        {
            // Unoccluded is not seen: the gate checks the cone itself.
            MapVisibility gate = new MapVisibility();
            List<MapMarker> output = new List<MapMarker>();
            List<MapActor> actors = Round();
            MapActor viewer = actors[0];
            viewer.YawDegrees = 225f;   // back to the enemy at +X+Z
            actors[0] = viewer;
            MapActor mate = actors[1];
            mate.YawDegrees = 225f;
            actors[1] = mate;
            gate.Update(0f, 0, MatchSide.Attack, actors,
                new List<MapSightLine>
                {
                    new MapSightLine(0, 5), new MapSightLine(1, 5)
                }, NoDevice, output);
            Assert.IsFalse(Find(output, MapMarkerKind.Enemy, 5).HasValue);

            MapActor far = Actor(0, MatchSide.Attack, true, 0f, 0f);
            far.MaxSightDistance = 10f;
            Assert.IsFalse(MapVisibility.InViewCone(far,
                Actor(5, MatchSide.Defense, true, 20f, 20f)));
        }

        [Test]
        public void NewRoundClearsMemory()
        {
            MapVisibility gate = new MapVisibility();
            List<MapMarker> output = new List<MapMarker>();
            gate.SetRound(1);
            gate.Update(0f, 0, MatchSide.Attack, Round(),
                new List<MapSightLine> { new MapSightLine(0, 5) },
                NoDevice, output);
            Assert.IsTrue(Find(output, MapMarkerKind.Enemy, 5).HasValue);
            gate.SetRound(2);
            gate.Update(0.1f, 0, MatchSide.Attack, Round(),
                new List<MapSightLine>(), NoDevice, output);
            Assert.IsFalse(Find(output, MapMarkerKind.Enemy, 5).HasValue);
        }

        [Test]
        public void SandboxGateRefusesMissingAndHumanPaths()
        {
            string root, error;
            Assert.IsFalse(SaveStore.TryResolveSandboxRoot(null,
                out root, out error));
            Assert.IsFalse(SaveStore.TryResolveSandboxRoot("",
                out root, out error));
            Assert.IsFalse(SaveStore.TryResolveSandboxRoot(
                Application.persistentDataPath, out root, out error));
            Assert.IsFalse(SaveStore.TryResolveSandboxRoot(
                Path.Combine(Application.persistentDataPath, "probe"),
                out root, out error),
                "inside the human root is not isolated");
            Assert.IsTrue(SaveStore.TryResolveSandboxRoot(
                Path.Combine(_dir, "sandbox"), out root, out error), error);
            Assert.IsTrue(Directory.Exists(root));
        }

        [Test]
        public void UnknownFieldsAreBackedUpWholeAndReported()
        {
            File.WriteAllText(SettingsPath,
                "{\"SchemaVersion\":0,\"Language\":\"en\"," +
                "\"FutureThing\":123}");
            Stage5Settings s = Stage5Settings.Load(SettingsPath);
            Assert.AreEqual("en", s.Language);
            string backup = SettingsPath + ".pre-migration.bak";
            Assert.IsTrue(File.Exists(backup));
            Assert.IsTrue(File.ReadAllText(backup)
                .Contains("FutureThing"),
                "JsonUtility drops it; the backup is where it survives");
            Assert.AreEqual("FutureThing",
                Stage5Settings.UnknownFields(File.ReadAllText(backup)));
        }

        [Test]
        public void FrozenFieldTableMatchesSerializedOutput()
        {
            string json = JsonUtility.ToJson(new Stage5Settings(), true);
            Assert.AreEqual("", Stage5Settings.UnknownFields(json));
            for (int i = 0; i < Stage5Settings.KnownFieldsV1.Length; i++)
                Assert.IsTrue(json.Contains(
                        "\"" + Stage5Settings.KnownFieldsV1[i] + "\""),
                    Stage5Settings.KnownFieldsV1[i]);
        }

        [Test]
        public void BackupWithoutMainFileIsNotANewPlayer()
        {
            File.WriteAllText(SettingsPath + ".corrupt.bak", "old wreckage");
            Stage5Settings s = Stage5Settings.Load(SettingsPath);
            Assert.IsFalse(s.IsNewFile);
        }

        [Test]
        public void ResetClearsEveryMemory()
        {
            MapVisibility gate = new MapVisibility();
            List<MapMarker> output = new List<MapMarker>();
            gate.Update(0f, 0, MatchSide.Attack, Round(),
                new List<MapSightLine> { new MapSightLine(0, 5) },
                NoDevice, output);
            Assert.IsTrue(Find(output, MapMarkerKind.Enemy, 5).HasValue);
            gate.Reset();
            gate.Update(0.1f, 0, MatchSide.Attack, Round(),
                new List<MapSightLine>(), NoDevice, output);
            Assert.IsFalse(Find(output, MapMarkerKind.Enemy, 5).HasValue);
        }
    }
}
