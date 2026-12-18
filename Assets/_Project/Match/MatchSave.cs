using System;
using System.Collections.Generic;
using System.IO;
using FpsTraining.Loadout;
using UnityEngine;

namespace FpsTraining.Match
{
    [Serializable]
    public sealed class PlayerSaveLine
    {
        public int PlayerId;
        public string DisplayName = "";
        public int Team;
        public bool IsHuman;
        public int Kills;
        public int Deaths;
        public int Assists;
        public int DamageDealt;
        public float Adr;
        public int FirstKills;
        public int FirstDeaths;
        public int Plants;
        public int Defuses;
        public int Credits;
    }

    /// <summary>
    /// One finished (or in-progress) match as plain DTO: a wrapper root,
    /// a schema version, lists and fixed fields only, because
    /// JsonUtility has no dictionaries or polymorphism and a save that
    /// silently drops a field is worse than no save. The seed and the
    /// full settings ride along so a result can be traced to the exact
    /// setup that produced it.
    /// </summary>
    [Serializable]
    public sealed class MatchSaveData
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion = CurrentSchemaVersion;
        /// <summary>ISO time supplied by the caller; logic never reads
        /// the wall clock, so a seeded replay can stamp what it likes.</summary>
        public string SavedAtIso = "";
        public string MapId = "";
        public long Seed;
        public MatchSettings Settings;
        public int RoundsToWin;
        public int RoundsPerHalf;
        public int ScoreAlpha;
        public int ScoreBravo;
        public int WinnerTeam = -1;
        public bool IsDraw;
        public bool Finished;
        public int MvpPlayerId = -1;
        public List<PlayerSaveLine> Players = new List<PlayerSaveLine>();
        public List<RoundRecord> Rounds = new List<RoundRecord>();
    }

    /// <summary>
    /// Match history on disk, independent file from SessionHistory but
    /// the same discipline the project already uses there: write a
    /// temporary file, then replace, so a crash mid-write leaves the
    /// old history whole; a corrupt file is kept as .corrupt.bak and
    /// reported, never silently overwritten. Runtime chooses the path
    /// (match-history.json beside the session history) and writes once
    /// per finished match - skipping the round-end presentation does
    /// not skip or duplicate the record.
    /// </summary>
    public static class MatchSave
    {
        public static MatchSaveData Capture(MatchStateMachine match,
            string savedAtIso)
        {
            MatchSaveData data = new MatchSaveData
            {
                SavedAtIso = savedAtIso ?? "",
                MapId = match.Settings.MapId,
                Seed = match.Settings.Seed,
                Settings = match.Settings,
                RoundsToWin = match.Format.RoundsToWin,
                RoundsPerHalf = match.Format.RoundsPerHalf,
                ScoreAlpha = match.Score(MatchTeam.Alpha),
                ScoreBravo = match.Score(MatchTeam.Bravo),
                WinnerTeam = match.WinnerTeam,
                IsDraw = match.IsDraw,
                Finished = match.Phase == MatchPhase.MatchEnd,
                Rounds = match.History
            };
            PlayerState mvp = MatchStats.MatchMvp(match.Players);
            data.MvpPlayerId = mvp != null ? mvp.PlayerId : -1;
            for (int i = 0; i < match.Players.Count; i++)
            {
                PlayerState p = match.Players[i];
                data.Players.Add(new PlayerSaveLine
                {
                    PlayerId = p.PlayerId,
                    DisplayName = p.DisplayName,
                    Team = (int)p.Team,
                    IsHuman = p.IsHuman,
                    Kills = p.Kills,
                    Deaths = p.Deaths,
                    Assists = p.Assists,
                    DamageDealt = p.DamageDealt,
                    Adr = match.Adr(p),
                    FirstKills = p.FirstKills,
                    FirstDeaths = p.FirstDeaths,
                    Plants = p.Plants,
                    Defuses = p.Defuses,
                    Credits = p.Credits
                });
            }
            return data;
        }

        public static string ToJson(MatchSaveData data)
        {
            return JsonUtility.ToJson(data, true);
        }

        /// <summary>Null on empty, corrupt or newer-than-understood
        /// input, with the reason in error. Older versions are accepted
        /// as-is until a migration actually exists to run.</summary>
        public static MatchSaveData FromJson(string json, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(json))
            {
                error = "empty match history";
                return null;
            }
            MatchSaveData data;
            try
            {
                data = JsonUtility.FromJson<MatchSaveData>(json);
            }
            catch (Exception e)
            {
                error = e.Message;
                return null;
            }
            if (data == null || data.Rounds == null || data.Players == null)
            {
                error = "match history has no rounds or players";
                return null;
            }
            if (data.SchemaVersion > MatchSaveData.CurrentSchemaVersion)
            {
                error = "match history schema " + data.SchemaVersion +
                        " is newer than " +
                        MatchSaveData.CurrentSchemaVersion;
                return null;
            }
            return data;
        }

        public static void SaveAtomic(string path, MatchSaveData data)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            string temp = path + ".tmp";
            File.WriteAllText(temp, ToJson(data));
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
        }

        public static MatchSaveData Load(string path, out string error)
        {
            error = "";
            if (!File.Exists(path))
            {
                error = "no match history at " + path;
                return null;
            }
            string json = File.ReadAllText(path);
            MatchSaveData data = FromJson(json, out error);
            if (data == null)
            {
                try { File.Copy(path, path + ".corrupt.bak", true); }
                catch (Exception) { /* the error already says enough */ }
            }
            return data;
        }
    }
}
