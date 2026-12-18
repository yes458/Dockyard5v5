using System;
using System.Collections.Generic;
using System.IO;
using FpsTraining.Loadout;
using FpsTraining.Match;
using FpsTraining.Stage5;
using NUnit.Framework;
using UnityEngine;

namespace FpsTraining.Tests
{
    /// <summary>
    /// Stage-5B, the part EditMode can honestly judge: clutch reading
    /// from kill order, headshot rate and ADR, timeline and economy data
    /// with and without a recording, CSV shape, death-recap assembly,
    /// and the spectate filter's refusal to hold enemy data. Nothing
    /// here proves a camera stops at a wall, a panel fits the screen or
    /// a chart looks right; those belong to the real window, which this
    /// round did not have.
    /// </summary>
    public sealed class Stage5ResultsTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(),
                "stage5-results-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); }
            catch (Exception) { /* temp dir; the OS will get it */ }
        }

        // ---- fixtures -------------------------------------------------------

        private static RoundPlayerLine Line(int id, int team, bool aliveAtEnd,
            int kills = 0, int damage = 0, int credits = 0)
        {
            return new RoundPlayerLine
            {
                PlayerId = id, Team = team, AliveAtEnd = aliveAtEnd,
                Kills = kills, Damage = damage,
                CreditsAtRoundStart = credits
            };
        }

        private static KillFeedEntry Kill(long sequence, int killer, int victim,
            long tick = 0, bool headshot = false, string weapon = "Vandal",
            int round = 1)
        {
            return new KillFeedEntry
            {
                Sequence = sequence, Tick = tick, RoundNumber = round,
                KillerId = killer, VictimId = victim, WeaponId = weapon,
                Headshot = headshot
            };
        }

        /// <summary>3v3: Alpha 0/1/2, Bravo 100/101/102.</summary>
        private static RoundRecord Round(int winner,
            MatchRoundEndReason reason, int[] aliveAtEnd,
            params KillFeedEntry[] kills)
        {
            RoundRecord round = new RoundRecord
            {
                RoundNumber = 1, WinnerTeam = winner, Reason = reason,
                ScoreAlphaAfter = winner == 0 ? 1 : 0,
                ScoreBravoAfter = winner == 1 ? 1 : 0,
                LiveTicks = 128 * 60
            };
            int[] ids = { 0, 1, 2, 100, 101, 102 };
            for (int i = 0; i < ids.Length; i++)
                round.Players.Add(Line(ids[i], ids[i] < 100 ? 0 : 1,
                    Array.IndexOf(aliveAtEnd, ids[i]) >= 0));
            round.Kills.AddRange(kills);
            return round;
        }

        private static Clutch5 ClutchOf(List<Clutch5> clutches, int playerId)
        {
            for (int i = 0; i < clutches.Count; i++)
                if (clutches[i].PlayerId == playerId) return clutches[i];
            return null;
        }

        private static MatchSaveData Save(params RoundRecord[] rounds)
        {
            MatchSaveData save = new MatchSaveData
            {
                MapId = "Dockyard", Seed = 4242,
                ScoreAlpha = 1, ScoreBravo = 1, WinnerTeam = 0,
                Finished = true
            };
            save.Players.Add(new PlayerSaveLine
            {
                PlayerId = 0, DisplayName = "You", Team = 0, IsHuman = true,
                Kills = 4, Deaths = 1, Assists = 2, DamageDealt = 250,
                FirstKills = 1, Plants = 1
            });
            save.Players.Add(new PlayerSaveLine
            {
                PlayerId = 100, DisplayName = "Rival", Team = 1,
                Kills = 0, Deaths = 2, DamageDealt = 40
            });
            save.Rounds.AddRange(rounds);
            return save;
        }

        // ---- clutches ---------------------------------------------------------

        [Test]
        public void ClutchFreezesTheXAndCreditsTheSurvivor()
        {
            // 0 trades one, loses both team-mates (1v2), then wins it.
            // 101 also becomes a sole survivor at 1v1 and loses.
            RoundRecord round = Round(0,
                MatchRoundEndReason.DefendersEliminated, new[] { 0 },
                Kill(1, 0, 102), Kill(2, 100, 1), Kill(3, 101, 2),
                Kill(4, 0, 100), Kill(5, 0, 101));
            List<Clutch5> clutches = MatchAnalysis5.Clutches(round);
            Clutch5 human = ClutchOf(clutches, 0);
            Assert.IsNotNull(human);
            Assert.AreEqual(2, human.EnemiesAlive,
                "the X is frozen when the clutch begins, not at the end");
            Assert.IsTrue(human.Won);
            Clutch5 rival = ClutchOf(clutches, 101);
            Assert.IsNotNull(rival);
            Assert.AreEqual(1, rival.EnemiesAlive);
            Assert.IsFalse(rival.Won);
        }

        [Test]
        public void DyingToYourOwnPlantIsNotAClutchWin()
        {
            // 0 is left 1v2, dies, the device still wins the round.
            RoundRecord round = Round(0, MatchRoundEndReason.Detonation,
                new[] { 101 },
                Kill(1, 0, 102), Kill(2, 100, 1), Kill(3, 101, 2),
                Kill(4, 0, 100), Kill(5, -1, 0, 0, false, "Spike"));
            Clutch5 human = ClutchOf(MatchAnalysis5.Clutches(round), 0);
            Assert.IsNotNull(human);
            Assert.AreEqual(2, human.EnemiesAlive);
            Assert.IsFalse(human.Won,
                "a round win while dead is not claimed as a clutch");
        }

        [Test]
        public void ForcedAndUncontestedRoundsCreditNoClutch()
        {
            RoundRecord forced = Round(0, MatchRoundEndReason.Forced,
                new[] { 0 }, Kill(1, 100, 1), Kill(2, 101, 2));
            Assert.AreEqual(0, MatchAnalysis5.Clutches(forced).Count);
            RoundRecord clean = Round(0,
                MatchRoundEndReason.DefendersEliminated, new[] { 0, 1, 2 },
                Kill(1, 0, 100), Kill(2, 1, 101), Kill(3, 2, 102));
            List<Clutch5> clutches = MatchAnalysis5.Clutches(clean);
            Assert.IsNull(ClutchOf(clutches, 0),
                "never the last survivor, never a clutch");
        }

        // ---- headshot rate / ADR ------------------------------------------------

        [Test]
        public void AdrAndHeadshotRateComeFromTheFinishedMatch()
        {
            RoundRecord first = Round(0,
                MatchRoundEndReason.DefendersEliminated, new[] { 0, 1 },
                Kill(1, 0, 100, 0, true), Kill(2, 0, 101));
            RoundRecord second = Round(1,
                MatchRoundEndReason.AttackersEliminated, new[] { 100 },
                Kill(3, 0, 101), Kill(4, 0, 102));
            second.RoundNumber = 2;
            List<PlayerResultLine5> lines =
                MatchAnalysis5.PlayerLines(Save(first, second));
            Assert.AreEqual(125f, lines[0].Adr, 0.001f, "250 over 2 rounds");
            Assert.AreEqual(1, lines[0].HeadshotKills);
            Assert.AreEqual(0.25f, lines[0].HeadshotRate, 0.001f);
            Assert.AreEqual(-1f, lines[1].HeadshotRate,
                "no kills is no rate, not zero percent");
        }

        // ---- timeline / economy ---------------------------------------------------

        [Test]
        public void OldMatchTimelineIsRoundsOnlyWithNoInventedTimes()
        {
            RoundRecord round = Round(0, MatchRoundEndReason.Detonation,
                new[] { 0 }, Kill(1, 0, 100, 99999));
            List<TimelineEntry5> timeline = MatchAnalysis5.Timeline(
                new MatchResultEntry5 { Save = Save(round) });
            Assert.AreEqual(1, timeline.Count);
            Assert.AreEqual(TimelineKind5.RoundResult, timeline[0].Kind);
            Assert.AreEqual(-1f, timeline[0].RoundSeconds);
        }

        [Test]
        public void RecordedTimelineCarriesSecondsIntoTheRound()
        {
            RoundRecord round = Round(0, MatchRoundEndReason.Detonation,
                new[] { 0 }, Kill(1, 0, 100, 1000 + 128 * 10));
            MatchRecording5 recording = new MatchRecording5
            {
                TicksPerSecond = 128
            };
            recording.RoundClocks.Add(new RecordedRoundClock5
            {
                RoundNumber = 1, LiveStartTick = 1000
            });
            recording.Objectives.Add(new RecordedObjective5
            {
                Tick = 1000 + 128 * 20, RoundNumber = 1,
                Kind = (int)RecordedObjectiveKind5.Planted,
                PlayerId = 0, Site = 0
            });
            List<TimelineEntry5> timeline = MatchAnalysis5.Timeline(
                new MatchResultEntry5
                {
                    Save = Save(round), Recording = recording
                });
            Assert.AreEqual(3, timeline.Count);
            Assert.AreEqual(TimelineKind5.Kill, timeline[0].Kind);
            Assert.AreEqual(10f, timeline[0].RoundSeconds, 0.001f);
            Assert.AreEqual(TimelineKind5.Planted, timeline[1].Kind);
            Assert.AreEqual(20f, timeline[1].RoundSeconds, 0.001f);
            Assert.AreEqual(TimelineKind5.RoundResult, timeline[2].Kind);
        }

        [Test]
        public void EconomyCurveIsRoundStartTeamCredits()
        {
            RoundRecord first = new RoundRecord { RoundNumber = 1 };
            first.Players.Add(Line(0, 0, true, 0, 0, 800));
            first.Players.Add(Line(1, 0, true, 0, 0, 800));
            first.Players.Add(Line(100, 1, true, 0, 0, 800));
            RoundRecord second = new RoundRecord { RoundNumber = 2 };
            second.Players.Add(Line(0, 0, true, 0, 0, 3000));
            second.Players.Add(Line(1, 0, true, 0, 0, 2500));
            second.Players.Add(Line(100, 1, true, 0, 0, 1900));
            MatchSaveData save = Save(first, second);
            Assert.AreEqual(new[] { 1600, 5500 },
                MatchAnalysis5.TeamRoundStartCredits(save, 0));
            Assert.AreEqual(new[] { 800, 1900 },
                MatchAnalysis5.TeamRoundStartCredits(save, 1));
        }

        [Test]
        public void RoundSummaryBoardsKillsThenDamage()
        {
            RoundRecord round = new RoundRecord { RoundNumber = 3 };
            round.Players.Add(Line(0, 0, true, 1, 180));
            round.Players.Add(Line(1, 0, false, 2, 90));
            round.Players.Add(Line(100, 1, false, 0, 0));
            RoundSummary5 summary = MatchAnalysis5.Summarize(round);
            Assert.AreEqual(2, summary.Board.Count,
                "a player who did nothing is not on the board");
            Assert.AreEqual(1, summary.Board[0].PlayerId);
            Assert.AreEqual(0, summary.TopDamagePlayerId);
            Assert.AreEqual(180, summary.TopDamage);
        }

        // ---- distribution / export --------------------------------------------------

        [Test]
        public void KillDistributionNeedsARecording()
        {
            Assert.IsFalse(MatchAnalysis5.KillDistribution(null, 0).HasData);
            MatchRecording5 recording = new MatchRecording5();
            float[] distances = { 3f, 7f, 15f, 25f, 40f, 4f };
            int[] zones = { 0, 1, 1, 0, 2, 1 };
            for (int i = 0; i < distances.Length; i++)
                recording.Damages.Add(new RecordedDamage5
                {
                    AttackerId = 0, VictimId = 100, Killed = true,
                    Distance = distances[i], Zone = zones[i]
                });
            recording.Damages.Add(new RecordedDamage5
            {
                AttackerId = 0, VictimId = 100, Killed = false,
                Distance = 3f, Zone = 0
            });
            recording.Damages.Add(new RecordedDamage5
            {
                AttackerId = -1, VictimId = 100, Killed = true,
                Distance = 3f, Zone = 1, WeaponId = "Spike"
            });
            KillDistribution5 d = MatchAnalysis5.KillDistribution(recording, 0);
            Assert.AreEqual(6, d.Total, "fatal hits by this player only");
            Assert.AreEqual(new[] { 2, 1, 1, 1, 1 }, d.Distance);
            Assert.AreEqual(new[] { 2, 3, 1 }, d.Zones);
        }

        [Test]
        public void CsvEscapesTextAndLeavesMissingNumbersEmpty()
        {
            MatchSaveData save = Save(Round(0,
                MatchRoundEndReason.Detonation, new[] { 0 },
                Kill(1, 0, 100, 0, true)));
            save.Players[0].DisplayName = "A,\"B\"";
            string csv = MatchExportLogic5.ToCsv(
                new MatchResultEntry5 { Save = save });
            StringAssert.Contains("player_id,name,team", csv);
            StringAssert.Contains("\"A,\"\"B\"\"\"", csv);
            StringAssert.Contains("round,half,overtime", csv);
            StringAssert.Contains("Detonation", csv);
            Assert.IsFalse(csv.Contains("-1"),
                "missing numbers are empty cells, never -1: " + csv);
            string json = MatchExportLogic5.ToJson(
                new MatchResultEntry5 { Save = save }, "2026-12-17T00:00:00Z");
            StringAssert.Contains("\"Seed\": 4242", json);
        }

        // ---- death recap ---------------------------------------------------------------

        private static RecordedDamage5 Hit(long tick, int attacker, int victim,
            int damage, bool killed = false, int zone = 1, float distance = 12.5f,
            int attackerHealth = -1)
        {
            return new RecordedDamage5
            {
                Tick = tick, RoundNumber = 2, AttackerId = attacker,
                VictimId = victim, WeaponId = "Vandal", Zone = zone,
                Distance = distance, HealthDamage = damage, Killed = killed,
                Headshot = zone == 0 && killed,
                AttackerHealthAfter = attackerHealth
            };
        }

        [Test]
        public void RecapAssemblesTheFinalEngagementOnly()
        {
            MatchRecording5 recording = new MatchRecording5
            {
                TicksPerSecond = 128
            };
            recording.Damages.Add(Hit(0, 100, 0, 10));            // old chip
            recording.Damages.Add(Hit(128 * 5, 0, 100, 45));     // your damage
            recording.Damages.Add(Hit(128 * 10, 100, 0, 30));
            recording.Damages.Add(Hit(128 * 11, 100, 0, 60, true, 0, 12.5f, 37));
            KillFeedEntry death = Kill(9, 100, 0, 128 * 11, true, "Vandal", 2);
            DeathRecapData5 data = DeathRecapLogic5.Build(recording, death, 0);
            Assert.IsTrue(data.HasFatalHit);
            Assert.AreEqual(100, data.KillerId);
            Assert.AreEqual(0, data.Zone);
            Assert.AreEqual(12.5f, data.Distance, 0.001f);
            Assert.AreEqual(100, data.DamageTakenFromKiller,
                "the whole round's damage from the killer");
            Assert.AreEqual(45, data.DamageDealtToKiller);
            Assert.AreEqual(37, data.KillerHealthAfter,
                "frozen at the fatal hit, not read live later");
            Assert.AreEqual(1f, data.ReactionWindowSeconds, 0.001f,
                "chip damage ten seconds earlier is not the engagement");
        }

        [Test]
        public void RecapWithoutAFatalHitInventsNothing()
        {
            MatchRecording5 recording = new MatchRecording5();
            KillFeedEntry fall = Kill(1, -1, 0, 500, false, "", 2);
            DeathRecapData5 data = DeathRecapLogic5.Build(recording, fall, 0);
            Assert.IsFalse(data.HasFatalHit);
            Assert.AreEqual(-1f, data.Distance);
            Assert.AreEqual(-1, data.Zone);
            Assert.AreEqual(-1f, data.ReactionWindowSeconds);
            Assert.AreEqual(-1, data.KillerHealthAfter);
        }

        // ---- spectate filter --------------------------------------------------------------

        private static List<SpectateActorInfo5> Roster()
        {
            List<SpectateActorInfo5> roster = new List<SpectateActorInfo5>();
            int[] ids = { 0, 1, 2, 100, 101 };
            for (int i = 0; i < ids.Length; i++)
                roster.Add(new SpectateActorInfo5
                {
                    Id = ids[i], Team = ids[i] < 100 ? 0 : 1,
                    IsHuman = ids[i] == 0, Alive = ids[i] != 0,
                    DisplayName = "p" + ids[i], Health = 80,
                    WeaponId = "Vandal", Ammo = 20
                });
            return roster;
        }

        [Test]
        public void SpectateCandidatesAndPanelAreTeamMatesOnly()
        {
            // An enemy is explicitly requested; the filter must not care.
            SpectateChoice5 choice = SpectateFilter5.Choose(Roster(), 0, 0,
                101);
            Assert.AreEqual(SpectateMode5.Teammate, choice.Mode);
            Assert.AreEqual(new List<int> { 1, 2 }, choice.Candidates);
            Assert.IsNotNull(choice.Panel);
            Assert.AreEqual(0, choice.Panel.Team);
            Assert.AreEqual(2, SpectateFilter5.Cycle(choice.Candidates, 1, 1));
            Assert.AreEqual(1, SpectateFilter5.Cycle(choice.Candidates, 2, 1),
                "wraps");
            Assert.AreEqual(2, SpectateFilter5.Cycle(choice.Candidates, 1, -1));
        }

        [Test]
        public void WholeTeamDeadHoldsNoEnemyData()
        {
            // First person only, no killer camera: whole team dead
            // hands out nobody, even when an enemy is requested.
            List<SpectateActorInfo5> roster = Roster();
            roster[1].Alive = false;
            roster[2].Alive = false;
            SpectateChoice5 choice = SpectateFilter5.Choose(roster, 0, 0,
                100);
            Assert.AreEqual(SpectateMode5.None, choice.Mode);
            Assert.AreEqual(-1, choice.TargetId,
                "no killer anchor, no corpse anchor");
            Assert.IsNull(choice.Panel, "no enemy name, health or weapon");
            Assert.AreEqual(0, choice.Candidates.Count);
        }

        // ---- store / aggregate ----------------------------------------------------------------

        [Test]
        public void RecordingsJoinTheirOwnMatchAndOldOnesStayBare()
        {
            MatchSaveData old = Save(Round(0,
                MatchRoundEndReason.Detonation, new[] { 0 }));
            old.Seed = 111;
            MatchSaveData fresh = Save(Round(1,
                MatchRoundEndReason.Defused, new[] { 100 }));
            MatchRecording5 recording = new MatchRecording5
            {
                Fingerprint = MatchResultsStore5.Fingerprint(fresh),
                Seed = fresh.Seed, Complete = true
            };
            string error;
            Assert.IsTrue(MatchResultsStore5.AppendRecording(_dir, recording,
                out error), error);
            MatchMode.MatchHistoryFile history = new MatchMode.MatchHistoryFile();
            history.Matches.Add(old);
            history.Matches.Add(fresh);
            Assert.IsTrue(SaveStore.WriteAtomic(
                MatchResultsStore5.HistoryPath(_dir),
                JsonUtility.ToJson(history, true), out error), error);
            List<MatchResultEntry5> entries =
                MatchResultsStore5.LoadAll(_dir, out error);
            Assert.AreEqual(2, entries.Count, error);
            Assert.IsFalse(entries[0].HasRecording, "old match, no invention");
            Assert.IsTrue(entries[1].HasRecording);
            Assert.IsTrue(entries[1].Recording.Complete);
        }

        [Test]
        public void AggregateSkipsMatchesWithoutAHuman()
        {
            MatchSaveData human = Save(Round(0,
                MatchRoundEndReason.Detonation, new[] { 0 },
                Kill(1, 0, 100, 0, true)));
            MatchSaveData bots = Save(Round(1,
                MatchRoundEndReason.Defused, new[] { 100 }));
            bots.Players[0].IsHuman = false;
            MatchStatistics5 stats = MatchAnalysis5.Aggregate(
                new List<MatchResultEntry5>
                {
                    new MatchResultEntry5 { Save = human },
                    new MatchResultEntry5 { Save = bots }
                });
            Assert.AreEqual(1, stats.Matches);
            Assert.AreEqual(1, stats.Wins);
            Assert.AreEqual(1f, stats.WinRate, 0.001f);
            Assert.AreEqual(0, stats.RecordedMatches);
        }

        [Test]
        public void Stage5BKeysExistInBothTables()
        {
            string[] keys =
            {
                "common.no_data", "death.damage_to_killer", "death.hit_zone",
                "death.killer_remaining", "death.reaction_window",
                "results.kill_board", "results.kills_by_distance",
                "results.kills_by_zone", "results.no_recording",
                "results.reason_attackers_out", "results.reason_defenders_out",
                "results.reason_defused", "results.reason_detonation",
                "results.reason_forced", "results.reason_time",
                "results.round_start_credits", "results.top_damage",
                "results.view_statistics", "stats.adr_trend",
                "stats.match_history", "stats.recorded_matches",
                "stats.rounds", "stats.unrecorded_note",
                "spectate.watching", "spectate.no_teammates",
                "results.timeline", "results.economy",
                "results.kill_distribution", "results.export_csv"
            };
            string[] languages = { "zh-CN", "en" };
            for (int l = 0; l < languages.Length; l++)
            {
                string path = Path.Combine(Application.dataPath, "_Project",
                    "Resources", "Localization", languages[l] + ".json");
                Dictionary<string, string> table;
                string error;
                Assert.IsTrue(Localization.TryParseTable(
                    File.ReadAllText(path), out table, out error), error);
                for (int i = 0; i < keys.Length; i++)
                    Assert.IsTrue(table.ContainsKey(keys[i]),
                        languages[l] + " missing " + keys[i]);
            }
        }
    }
}
