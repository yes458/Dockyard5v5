using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Stage-5B results arithmetic, all of it pure: a finished match's
    /// save (and its recording, when one exists) in, plain numbers out.
    /// No Unity objects, no disk, no localization - the screens own the
    /// words, EditMode owns the proof.
    ///
    /// The old-data line from the audit runs through every function:
    /// K/D/A, ADR, headshot rate, first kills, clutches, plants, defuses,
    /// the round-by-round timeline and the economy curve are derivable
    /// from match-history.json alone, so old matches show them for real.
    /// Seconds-into-the-round, kill distance and hit zone exist only in
    /// a stage-5 recording; without one these functions return -1 / no
    /// data, and the screens print that instead of a guess.
    /// </summary>
    public sealed class Clutch5
    {
        public int PlayerId = -1;
        public int Team;
        public int RoundNumber;
        /// <summary>Enemies alive the moment this player became their
        /// team's last survivor: the X in 1vX, frozen then, not the
        /// smaller number it may have shrunk to later.</summary>
        public int EnemiesAlive;
        public bool Won;
    }

    public sealed class PlayerResultLine5
    {
        public int PlayerId = -1;
        public string DisplayName = "";
        public int Team;
        public bool IsHuman;
        public int Kills;
        public int Deaths;
        public int Assists;
        public int DamageDealt;
        public float Adr;
        public int HeadshotKills;
        /// <summary>Headshot kills over recorded kill entries, -1 when
        /// the player got no kills. Kill headshots only - the history
        /// never kept non-fatal head hits, and this does not pretend
        /// otherwise.</summary>
        public float HeadshotRate = -1f;
        public int FirstKills;
        public int ClutchAttempts;
        public int ClutchWins;
        /// <summary>Largest X in a won 1vX, 0 when none.</summary>
        public int BestClutch;
        public int Plants;
        public int Defuses;
    }

    public enum TimelineKind5
    {
        RoundResult = 0,
        Kill = 1,
        Planted = 2,
        Defused = 3,
        Detonated = 4
    }

    public sealed class TimelineEntry5
    {
        public int RoundNumber;
        public TimelineKind5 Kind;
        /// <summary>Seconds into the live round, -1 when the match has
        /// no recording or the round's start was never recorded.</summary>
        public float RoundSeconds = -1f;
        public int PlayerId = -1;
        public int OtherId = -1;
        public string WeaponId = "";
        public bool Headshot;
        public int Site = -1;
        // RoundResult only:
        public int WinnerTeam = -1;
        public MatchRoundEndReason Reason;
        public int ScoreAlphaAfter;
        public int ScoreBravoAfter;
        public bool IsOvertime;
    }

    public sealed class KillDistribution5
    {
        /// <summary>Distance bucket edges in metres; the last bucket is
        /// everything beyond the last edge. Project presentation
        /// estimate, not a balance number.</summary>
        public static readonly float[] DistanceEdges = { 5f, 10f, 20f, 30f };
        public readonly int[] Distance = new int[5];
        /// <summary>Indexed by (int)HitZone: head, body, legs.</summary>
        public readonly int[] Zones = new int[3];
        public int Total;
        public bool HasData { get { return Total > 0; } }
    }

    public sealed class RoundSummary5
    {
        public RoundRecord Record;
        /// <summary>Every player who got a kill or dealt damage, kills
        /// first then damage - the round panel's kill board.</summary>
        public readonly List<RoundPlayerLine> Board =
            new List<RoundPlayerLine>();
        public int TopDamagePlayerId = -1;
        public int TopDamage;
    }

    public sealed class MatchStatistics5
    {
        public int Matches;
        public int RecordedMatches;
        public int Wins;
        public int Losses;
        public int Draws;
        public float WinRate = -1f;
        public int RoundsPlayed;
        public int RoundsWon;
        public int Kills;
        public int Deaths;
        public int Assists;
        public int DamageDealt;
        public float Adr;
        public int HeadshotKills;
        public float HeadshotRate = -1f;
        public int FirstKills;
        public int ClutchAttempts;
        public int ClutchWins;
        public int Plants;
        public int Defuses;
    }

    public static class MatchAnalysis5
    {
        // ---- clutches ---------------------------------------------------

        /// <summary>
        /// Clutches in one round, rebuilt from the kill order the history
        /// always kept. A player enters a clutch the moment a death
        /// leaves them their team's only survivor with at least one enemy
        /// alive; the X is the enemy count at that moment. It is won only
        /// when their team wins the round AND they are alive at the end -
        /// dying to your own planted device is a round win, not a clutch
        /// this screen will claim. Both teams can hold one in the same
        /// round (a 1v1 is two attempts, one win). A round that starts
        /// 1vX (a one-player team) credits nothing, because no death put
        /// anyone there, and a debug-forced round credits nothing either.
        /// </summary>
        public static List<Clutch5> Clutches(RoundRecord round)
        {
            List<Clutch5> clutches = new List<Clutch5>();
            if (round == null || round.Players == null ||
                round.Reason == MatchRoundEndReason.Forced)
                return clutches;
            Dictionary<int, int> teamOf = new Dictionary<int, int>();
            Dictionary<int, bool> aliveAtEnd = new Dictionary<int, bool>();
            HashSet<int> alive = new HashSet<int>();
            for (int i = 0; i < round.Players.Count; i++)
            {
                RoundPlayerLine line = round.Players[i];
                if (line == null) continue;
                teamOf[line.PlayerId] = line.Team;
                aliveAtEnd[line.PlayerId] = line.AliveAtEnd;
                alive.Add(line.PlayerId);
            }
            List<KillFeedEntry> kills = SortedKills(round);
            HashSet<int> marked = new HashSet<int>();
            for (int i = 0; i < kills.Count; i++)
            {
                if (!alive.Remove(kills[i].VictimId)) continue;
                for (int team = 0; team < 2; team++)
                {
                    int sole = -1;
                    int own = 0;
                    int enemies = 0;
                    foreach (int id in alive)
                    {
                        int t;
                        if (!teamOf.TryGetValue(id, out t)) continue;
                        if (t == team) { own++; sole = id; }
                        else enemies++;
                    }
                    if (own != 1 || enemies < 1 || marked.Contains(sole))
                        continue;
                    marked.Add(sole);
                    bool survived;
                    clutches.Add(new Clutch5
                    {
                        PlayerId = sole,
                        Team = team,
                        RoundNumber = round.RoundNumber,
                        EnemiesAlive = enemies,
                        Won = round.WinnerTeam == team &&
                              aliveAtEnd.TryGetValue(sole, out survived) &&
                              survived
                    });
                }
            }
            return clutches;
        }

        public static List<Clutch5> Clutches(MatchSaveData save)
        {
            List<Clutch5> all = new List<Clutch5>();
            if (save == null || save.Rounds == null) return all;
            for (int i = 0; i < save.Rounds.Count; i++)
                all.AddRange(Clutches(save.Rounds[i]));
            return all;
        }

        private static List<KillFeedEntry> SortedKills(RoundRecord round)
        {
            List<KillFeedEntry> kills = new List<KillFeedEntry>();
            if (round != null && round.Kills != null)
                for (int i = 0; i < round.Kills.Count; i++)
                    if (round.Kills[i] != null) kills.Add(round.Kills[i]);
            kills.Sort(delegate(KillFeedEntry a, KillFeedEntry b)
            {
                int bySequence = a.Sequence.CompareTo(b.Sequence);
                return bySequence != 0 ? bySequence : a.Tick.CompareTo(b.Tick);
            });
            return kills;
        }

        // ---- per-player lines --------------------------------------------

        public static List<PlayerResultLine5> PlayerLines(MatchSaveData save)
        {
            List<PlayerResultLine5> lines = new List<PlayerResultLine5>();
            if (save == null || save.Players == null) return lines;
            int rounds = save.Rounds != null ? save.Rounds.Count : 0;
            List<Clutch5> clutches = Clutches(save);
            for (int i = 0; i < save.Players.Count; i++)
            {
                PlayerSaveLine p = save.Players[i];
                if (p == null) continue;
                PlayerResultLine5 line = new PlayerResultLine5
                {
                    PlayerId = p.PlayerId,
                    DisplayName = p.DisplayName ?? "",
                    Team = p.Team,
                    IsHuman = p.IsHuman,
                    Kills = p.Kills,
                    Deaths = p.Deaths,
                    Assists = p.Assists,
                    DamageDealt = p.DamageDealt,
                    // Recomputed from the finished round count rather
                    // than trusting the stored float: same definition as
                    // MatchStats.Adr at MatchEnd, and one a test can hold.
                    Adr = rounds > 0 ? p.DamageDealt / (float)rounds : 0f,
                    FirstKills = p.FirstKills,
                    Plants = p.Plants,
                    Defuses = p.Defuses
                };
                int killEntries = 0;
                if (save.Rounds != null)
                    for (int r = 0; r < save.Rounds.Count; r++)
                    {
                        if (save.Rounds[r] == null ||
                            save.Rounds[r].Kills == null)
                            continue;
                        for (int k = 0; k < save.Rounds[r].Kills.Count; k++)
                        {
                            KillFeedEntry kill = save.Rounds[r].Kills[k];
                            if (kill == null || kill.KillerId != p.PlayerId)
                                continue;
                            killEntries++;
                            if (kill.Headshot) line.HeadshotKills++;
                        }
                    }
                line.HeadshotRate = killEntries > 0
                    ? line.HeadshotKills / (float)killEntries : -1f;
                for (int c = 0; c < clutches.Count; c++)
                {
                    if (clutches[c].PlayerId != p.PlayerId) continue;
                    line.ClutchAttempts++;
                    if (!clutches[c].Won) continue;
                    line.ClutchWins++;
                    line.BestClutch = Math.Max(line.BestClutch,
                        clutches[c].EnemiesAlive);
                }
                lines.Add(line);
            }
            return lines;
        }

        public static PlayerResultLine5 HumanLine(MatchSaveData save)
        {
            List<PlayerResultLine5> lines = PlayerLines(save);
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].IsHuman) return lines[i];
            return null;
        }

        // ---- timeline ------------------------------------------------------

        /// <summary>Round results always; kills and device events with
        /// seconds-into-the-round only when a recording supplies the
        /// round clocks and objective ticks. An unrecorded match returns
        /// exactly one entry per round - the screen can still draw the
        /// shape of the match without inventing a single timestamp.</summary>
        public static List<TimelineEntry5> Timeline(MatchResultEntry5 entry)
        {
            List<TimelineEntry5> timeline = new List<TimelineEntry5>();
            if (entry == null || entry.Save == null ||
                entry.Save.Rounds == null)
                return timeline;
            MatchRecording5 recording = entry.Recording;
            for (int r = 0; r < entry.Save.Rounds.Count; r++)
            {
                RoundRecord round = entry.Save.Rounds[r];
                if (round == null) continue;
                if (recording != null)
                {
                    List<TimelineEntry5> events = new List<TimelineEntry5>();
                    List<KillFeedEntry> kills = SortedKills(round);
                    for (int k = 0; k < kills.Count; k++)
                        events.Add(new TimelineEntry5
                        {
                            RoundNumber = round.RoundNumber,
                            Kind = TimelineKind5.Kill,
                            RoundSeconds = recording.RoundSeconds(
                                round.RoundNumber, kills[k].Tick),
                            PlayerId = kills[k].KillerId,
                            OtherId = kills[k].VictimId,
                            WeaponId = kills[k].WeaponId ?? "",
                            Headshot = kills[k].Headshot
                        });
                    for (int o = 0; o < recording.Objectives.Count; o++)
                    {
                        RecordedObjective5 objective = recording.Objectives[o];
                        if (objective == null ||
                            objective.RoundNumber != round.RoundNumber)
                            continue;
                        events.Add(new TimelineEntry5
                        {
                            RoundNumber = round.RoundNumber,
                            Kind = objective.Kind ==
                                       (int)RecordedObjectiveKind5.Planted
                                ? TimelineKind5.Planted
                                : objective.Kind ==
                                      (int)RecordedObjectiveKind5.Defused
                                    ? TimelineKind5.Defused
                                    : TimelineKind5.Detonated,
                            RoundSeconds = recording.RoundSeconds(
                                round.RoundNumber, objective.Tick),
                            PlayerId = objective.PlayerId,
                            Site = objective.Site
                        });
                    }
                    // Known times in order; an unknown time (-1, a round
                    // whose start was missed) keeps its kill-order place
                    // at the front rather than sorting as second zero.
                    events.Sort(delegate(TimelineEntry5 a, TimelineEntry5 b)
                    {
                        return a.RoundSeconds.CompareTo(b.RoundSeconds);
                    });
                    timeline.AddRange(events);
                }
                timeline.Add(new TimelineEntry5
                {
                    RoundNumber = round.RoundNumber,
                    Kind = TimelineKind5.RoundResult,
                    WinnerTeam = round.WinnerTeam,
                    Reason = round.Reason,
                    ScoreAlphaAfter = round.ScoreAlphaAfter,
                    ScoreBravoAfter = round.ScoreBravoAfter,
                    IsOvertime = round.IsOvertime,
                    Site = round.PlantedSite
                });
            }
            return timeline;
        }

        // ---- economy -------------------------------------------------------

        /// <summary>One team's total credits at each round's buy-phase
        /// open, after income and before purchases - the frozen snapshot
        /// the history always kept, so the curve is real for old matches
        /// too. It is a buy-power curve, not spending; the screen labels
        /// it as round-start credits.</summary>
        public static int[] TeamRoundStartCredits(MatchSaveData save, int team)
        {
            if (save == null || save.Rounds == null) return new int[0];
            int[] totals = new int[save.Rounds.Count];
            for (int r = 0; r < save.Rounds.Count; r++)
            {
                RoundRecord round = save.Rounds[r];
                if (round == null || round.Players == null) continue;
                for (int i = 0; i < round.Players.Count; i++)
                    if (round.Players[i] != null &&
                        round.Players[i].Team == team)
                        totals[r] += round.Players[i].CreditsAtRoundStart;
            }
            return totals;
        }

        public static float[] AsFloats(int[] values)
        {
            if (values == null) return new float[0];
            float[] floats = new float[values.Length];
            for (int i = 0; i < values.Length; i++) floats[i] = values[i];
            return floats;
        }

        // ---- kill distribution ----------------------------------------------

        /// <summary>Fatal hits by one player, by distance and zone.
        /// Recording-only by construction: no recording, no data, and a
        /// player with no recorded kills is also no data rather than a
        /// row of zeroes pretending to be a distribution.</summary>
        public static KillDistribution5 KillDistribution(
            MatchRecording5 recording, int playerId)
        {
            KillDistribution5 distribution = new KillDistribution5();
            if (recording == null || recording.Damages == null)
                return distribution;
            for (int i = 0; i < recording.Damages.Count; i++)
            {
                RecordedDamage5 hit = recording.Damages[i];
                if (hit == null || !hit.Killed || hit.AttackerId != playerId)
                    continue;
                int bucket = KillDistribution5.DistanceEdges.Length;
                for (int e = 0; e < KillDistribution5.DistanceEdges.Length; e++)
                    if (hit.Distance < KillDistribution5.DistanceEdges[e])
                    {
                        bucket = e;
                        break;
                    }
                distribution.Distance[bucket]++;
                if (hit.Zone >= 0 && hit.Zone < distribution.Zones.Length)
                    distribution.Zones[hit.Zone]++;
                distribution.Total++;
            }
            return distribution;
        }

        // ---- round panel ------------------------------------------------------

        public static RoundSummary5 Summarize(RoundRecord round)
        {
            RoundSummary5 summary = new RoundSummary5 { Record = round };
            if (round == null || round.Players == null) return summary;
            for (int i = 0; i < round.Players.Count; i++)
            {
                RoundPlayerLine line = round.Players[i];
                if (line == null) continue;
                if (line.Kills > 0 || line.Damage > 0) summary.Board.Add(line);
                if (line.Damage > summary.TopDamage)
                {
                    summary.TopDamage = line.Damage;
                    summary.TopDamagePlayerId = line.PlayerId;
                }
            }
            summary.Board.Sort(delegate(RoundPlayerLine a, RoundPlayerLine b)
            {
                int byKills = b.Kills.CompareTo(a.Kills);
                if (byKills != 0) return byKills;
                int byDamage = b.Damage.CompareTo(a.Damage);
                return byDamage != 0 ? byDamage
                    : a.PlayerId.CompareTo(b.PlayerId);
            });
            return summary;
        }

        // ---- aggregate statistics ----------------------------------------------

        /// <summary>Career numbers over every match that has a human
        /// line. A bot-only or probe match that somehow reached the
        /// history is skipped whole, not counted as a 0-kill loss.</summary>
        public static MatchStatistics5 Aggregate(
            List<MatchResultEntry5> entries)
        {
            MatchStatistics5 stats = new MatchStatistics5();
            if (entries == null) return stats;
            int killEntries = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                MatchResultEntry5 entry = entries[i];
                if (entry == null || entry.Save == null) continue;
                PlayerResultLine5 human = HumanLine(entry.Save);
                if (human == null) continue;
                stats.Matches++;
                if (entry.HasRecording) stats.RecordedMatches++;
                if (entry.Save.IsDraw) stats.Draws++;
                else if (entry.Save.WinnerTeam == human.Team) stats.Wins++;
                else if (entry.Save.WinnerTeam >= 0) stats.Losses++;
                if (entry.Save.Rounds != null)
                {
                    stats.RoundsPlayed += entry.Save.Rounds.Count;
                    for (int r = 0; r < entry.Save.Rounds.Count; r++)
                    {
                        RoundRecord round = entry.Save.Rounds[r];
                        if (round == null) continue;
                        if (round.WinnerTeam == human.Team) stats.RoundsWon++;
                        if (round.Kills == null) continue;
                        for (int k = 0; k < round.Kills.Count; k++)
                            if (round.Kills[k] != null &&
                                round.Kills[k].KillerId == human.PlayerId)
                                killEntries++;
                    }
                }
                stats.Kills += human.Kills;
                stats.Deaths += human.Deaths;
                stats.Assists += human.Assists;
                stats.DamageDealt += human.DamageDealt;
                stats.HeadshotKills += human.HeadshotKills;
                stats.FirstKills += human.FirstKills;
                stats.ClutchAttempts += human.ClutchAttempts;
                stats.ClutchWins += human.ClutchWins;
                stats.Plants += human.Plants;
                stats.Defuses += human.Defuses;
            }
            stats.WinRate = stats.Matches > 0
                ? stats.Wins / (float)stats.Matches : -1f;
            stats.Adr = stats.RoundsPlayed > 0
                ? stats.DamageDealt / (float)stats.RoundsPlayed : 0f;
            stats.HeadshotRate = killEntries > 0
                ? stats.HeadshotKills / (float)killEntries : -1f;
            return stats;
        }
    }

    /// <summary>What the JSON export holds: the history save and the
    /// recording together, so one exported file can rebuild every screen
    /// this match ever showed. Recording is null for an old match, and
    /// JsonUtility writes that honestly.</summary>
    [Serializable]
    public sealed class MatchExport5
    {
        public int SchemaVersion = 1;
        public string ExportedAtIso = "";
        public MatchSaveData Match;
        public MatchRecording5 Recording;
    }

    public static class MatchExportLogic5
    {
        public static string ToJson(MatchResultEntry5 entry, string exportedAtIso)
        {
            if (entry == null || entry.Save == null) return "";
            return JsonUtility.ToJson(new MatchExport5
            {
                ExportedAtIso = exportedAtIso ?? "",
                Match = entry.Save,
                Recording = entry.Recording
            }, true);
        }

        /// <summary>
        /// One CSV file, two plain tables (players, then rounds) with
        /// stable English machine headers - an export is data for a
        /// spreadsheet, not screen text, so headers and internal ids do
        /// not change with the UI language. Missing numbers are empty
        /// cells, never -1 or 0. Numbers are invariant-culture; text is
        /// quoted when it holds a comma, quote or newline.
        /// </summary>
        public static string ToCsv(MatchResultEntry5 entry)
        {
            if (entry == null || entry.Save == null) return "";
            MatchSaveData save = entry.Save;
            StringBuilder csv = new StringBuilder();
            csv.Append("map,seed,score_alpha,score_bravo,winner_team,draw,")
               .Append("rounds,recorded\n");
            csv.Append(Cell(save.MapId)).Append(',')
               .Append(save.Seed).Append(',')
               .Append(save.ScoreAlpha).Append(',')
               .Append(save.ScoreBravo).Append(',')
               .Append(save.WinnerTeam >= 0
                   ? save.WinnerTeam.ToString(CultureInfo.InvariantCulture)
                   : "").Append(',')
               .Append(save.IsDraw ? "1" : "0").Append(',')
               .Append(save.Rounds != null ? save.Rounds.Count : 0).Append(',')
               .Append(entry.HasRecording ? "1" : "0").Append('\n');
            csv.Append('\n');
            csv.Append("player_id,name,team,human,kills,deaths,assists,")
               .Append("damage,adr,headshot_kills,headshot_rate,first_kills,")
               .Append("clutch_attempts,clutch_wins,best_clutch,plants,")
               .Append("defuses\n");
            List<PlayerResultLine5> lines = MatchAnalysis5.PlayerLines(save);
            for (int i = 0; i < lines.Count; i++)
            {
                PlayerResultLine5 p = lines[i];
                csv.Append(p.PlayerId).Append(',')
                   .Append(Cell(p.DisplayName)).Append(',')
                   .Append(p.Team).Append(',')
                   .Append(p.IsHuman ? "1" : "0").Append(',')
                   .Append(p.Kills).Append(',')
                   .Append(p.Deaths).Append(',')
                   .Append(p.Assists).Append(',')
                   .Append(p.DamageDealt).Append(',')
                   .Append(Number(p.Adr)).Append(',')
                   .Append(p.HeadshotKills).Append(',')
                   .Append(p.HeadshotRate >= 0f
                       ? Number(p.HeadshotRate) : "").Append(',')
                   .Append(p.FirstKills).Append(',')
                   .Append(p.ClutchAttempts).Append(',')
                   .Append(p.ClutchWins).Append(',')
                   .Append(p.BestClutch > 0
                       ? p.BestClutch.ToString(CultureInfo.InvariantCulture)
                       : "").Append(',')
                   .Append(p.Plants).Append(',')
                   .Append(p.Defuses).Append('\n');
            }
            csv.Append('\n');
            csv.Append("round,half,overtime,attacking_team,winner_team,")
               .Append("reason,score_alpha,score_bravo,planted,site,")
               .Append("planted_by,defused_by,live_ticks,mvp,kills,")
               .Append("alpha_round_start_credits,bravo_round_start_credits\n");
            int[] alpha = MatchAnalysis5.TeamRoundStartCredits(save,
                (int)MatchTeam.Alpha);
            int[] bravo = MatchAnalysis5.TeamRoundStartCredits(save,
                (int)MatchTeam.Bravo);
            if (save.Rounds != null)
                for (int r = 0; r < save.Rounds.Count; r++)
                {
                    RoundRecord round = save.Rounds[r];
                    if (round == null) continue;
                    csv.Append(round.RoundNumber).Append(',')
                       .Append(round.Half).Append(',')
                       .Append(round.IsOvertime ? "1" : "0").Append(',')
                       .Append(round.AttackingTeam).Append(',')
                       .Append(round.WinnerTeam).Append(',')
                       .Append(Cell(round.Reason.ToString())).Append(',')
                       .Append(round.ScoreAlphaAfter).Append(',')
                       .Append(round.ScoreBravoAfter).Append(',')
                       .Append(round.Planted ? "1" : "0").Append(',')
                       .Append(round.PlantedSite >= 0
                           ? round.PlantedSite.ToString(
                               CultureInfo.InvariantCulture) : "").Append(',')
                       .Append(round.PlantedByPlayerId >= 0
                           ? round.PlantedByPlayerId.ToString(
                               CultureInfo.InvariantCulture) : "").Append(',')
                       .Append(round.DefusedByPlayerId >= 0
                           ? round.DefusedByPlayerId.ToString(
                               CultureInfo.InvariantCulture) : "").Append(',')
                       .Append(round.LiveTicks).Append(',')
                       .Append(round.MvpPlayerId >= 0
                           ? round.MvpPlayerId.ToString(
                               CultureInfo.InvariantCulture) : "").Append(',')
                       .Append(round.Kills != null ? round.Kills.Count : 0)
                       .Append(',')
                       .Append(r < alpha.Length ? alpha[r] : 0).Append(',')
                       .Append(r < bravo.Length ? bravo[r] : 0).Append('\n');
                }
            return csv.ToString();
        }

        public static string Cell(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (text.IndexOf(',') < 0 && text.IndexOf('"') < 0 &&
                text.IndexOf('\n') < 0 && text.IndexOf('\r') < 0)
                return text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        private static string Number(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
