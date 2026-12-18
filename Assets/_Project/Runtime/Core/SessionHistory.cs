using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// One landed hit as history keeps it: the compact facts of the
    /// weapon's HitEvent, decided in the tick it landed and copied, never
    /// recomputed. Weapon index and name both, so a reordered weapon
    /// array cannot rename an old session's hits; zone is the HitZone
    /// value, and distinctHead says whether there was a body to miss the
    /// head with (a clicking sphere is head zone all over and is not a
    /// head hit). Distance is the real camera-to-surface metres the
    /// damage was read at; rangeIndex is the staircase step, -1 for the
    /// knife, with its bounds beside it so the record still says which
    /// step applied if a table is ever retuned. A struct in a preallocated
    /// list: recording a hit allocates nothing, the name being the asset's
    /// own string by reference.
    /// </summary>
    [Serializable]
    public struct HitRecord
    {
        public int weaponIndex;
        public string weapon;
        public int zone;
        public bool distinctHead;
        public float distance;
        public int rangeIndex;
        public float rangeLowerExclusive;
        public float rangeMaxDistance;
        public int damage;
        public int armorDamage;
        public int healthDamage;
        public bool killed;
        public bool melee;
        public bool heavy;
        /// <summary>Knife from behind, doubled before armour; false
        /// on guns and on records from before backstabs existed.</summary>
        public bool backstab;
        /// <summary>Cone half-angle the shot was drawn from; 0 on records
        /// from before per-shot spread existed (and on the knife).</summary>
        public float spreadDegrees;
        public int burstIndex;
    }

    /// <summary>One gun shot as history keeps it, hit or miss: the cone
    /// taken apart, the burst index, and the zone met (-1 for a wall or
    /// nothing). Appended to version 1 like the hit detail before it.</summary>
    [Serializable]
    public struct ShotRecord
    {
        public int weaponIndex;
        public string weapon;
        public int burstIndex;
        public float baseSpread;
        public float movementSpread;
        public float spraySpread;
        public float spreadDegrees;
        public int zone;
        public float distance;
        public bool aiming;
    }

    /// <summary>One finished session, flat and JsonUtility-friendly.
    /// Fields a mode does not produce keep -1 (or 0 for counts), so old
    /// files stay readable when a mode learns a new number.</summary>
    [Serializable]
    public sealed class SessionRecord
    {
        public string timestampUtc = "";
        public string mode = "";
        public int modeId;
        public int difficulty;
        public string difficultyName = "";
        public int score;
        public float durationSeconds;
        public int shots;
        public int hits;
        public float accuracy = -1f;
        public int kills;
        public int headshotKills;
        public float headshotRate = -1f;
        public int deaths;
        public float averageKillSeconds = -1f;
        /// <summary>Mean time from a target appearing to the first hit on
        /// it, where the mode has a real appearing moment (clicking, peek;
        /// see ModeManager for the exact clocks). -1 where it does not.
        /// Files written before this field existed load it as JsonUtility's
        /// 0, which HistoryStore normalises to -1: a real reaction is
        /// always positive, so 0 can only mean "not recorded then".
        /// Kills per minute is deliberately not stored - StatsMath derives
        /// it from kills and duration, which old records already carry.</summary>
        public float averageReactionSeconds = -1f;
        /// <summary>How many first hits the reaction average is over, so a
        /// cross-session average can weigh sessions honestly. 0 with no
        /// reaction data.</summary>
        public int reactionSamples;
        public float onTargetSeconds = -1f;
        public float onTargetFraction = -1f;
        public int playerRounds;
        public int botRounds;
        public int attempts;
        /// <summary>Per-hit detail, appended to version 1 rather than a
        /// new file version: 1 on records that carry it, 0 on everything
        /// written before it existed. 0 means "not recorded then", never
        /// a session of zeroes - HistoryStore normalises such a record to
        /// an empty list, zero counts and headHitRate -1, and statistics
        /// skip it, so old history is kept whole and never averaged in as
        /// a player who hit nothing.</summary>
        public int hitDetailVersion;
        /// <summary>Every landed hit of the session, guns and knife,
        /// spheres included, in the order they landed.</summary>
        public List<HitRecord> hitDetails = new List<HitRecord>();
        /// <summary>Humanoid hits by zone: distinct-head targets only, so
        /// clicking spheres cannot pose as head hits. Their sum is
        /// humanoidHits.</summary>
        public int headHits;
        public int bodyHits;
        public int legHits;
        public int humanoidHits;
        /// <summary>Whole-number weapon damage and real hit distance over
        /// every recorded hit, spheres included - the per-mode record
        /// already says which mode farmed them.</summary>
        public int totalDamage;
        /// <summary>Knife backstabs landed this session; 0 on old records.</summary>
        public int backstabHits;
        public float totalHitDistance;
        /// <summary>headHits / humanoidHits: how often a hit on a person
        /// was a head hit, kills or not. Deliberately not headshotRate,
        /// which keeps its old meaning (headshot kills over kills). -1
        /// with no humanoid hit, and on old records.</summary>
        public float headHitRate = -1f;
        /// <summary>1 on records that carry per-shot spread detail, 0 on
        /// everything written before it: no data, never a session of
        /// zeroes. Normalised to an empty list when 0.</summary>
        public int shotDetailVersion;
        public List<ShotRecord> shotDetails = new List<ShotRecord>();
        // Bot sessions (the bot range, and peek/1v1 on the new bots).
        // Version 0 in every old file, normalised to no-data below,
        // so history written before bots existed reads exactly as it
        // did. botRun is the panel's run as JSON, empty for the
        // existing modes.
        public int botDetailVersion;
        public string botRun = "";
        public int botCount;
        public int botShots;
        public int botHitsOnPlayer;
        public int damageToPlayer;
        public int botBackstabsOnPlayer;
        public float botAccuracy = -1f;
        public float botHeadRate = -1f;
        public float meanTtkSeconds = -1f;
        public float meanBotReactionSeconds = -1f;
        public int botReactionSamples;
        public List<PeekTryRecord> peekTries = new List<PeekTryRecord>();
    }

    [Serializable]
    public sealed class HistoryFile
    {
        // Still 1: every field since has been appended with a missing-field
        // meaning (see SessionRecord), so an old file reads whole.
        public int version = 1;
        public List<SessionRecord> sessions = new List<SessionRecord>();
    }

    /// <summary>Pure statistics over records, shared by the results screen,
    /// the history page and setup validation.</summary>
    public static class HistoryLogic
    {
        /// <summary>Highest score for a mode; difficulty -1 means any.
        /// Ties keep the earlier record, so "new best" needs a real gain.</summary>
        public static SessionRecord Best(IList<SessionRecord> records, int modeId,
            int difficulty)
        {
            SessionRecord best = null;
            if (records == null)
                return null;
            for (int i = 0; i < records.Count; i++)
            {
                SessionRecord r = records[i];
                if (r == null || r.modeId != modeId ||
                    (difficulty >= 0 && r.difficulty != difficulty))
                    continue;
                if (best == null || r.score > best.score)
                    best = r;
            }
            return best;
        }

        /// <summary>Most recent record for a mode (records are append order).</summary>
        public static SessionRecord Latest(IList<SessionRecord> records, int modeId,
            int difficulty)
        {
            if (records == null)
                return null;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                SessionRecord r = records[i];
                if (r != null && r.modeId == modeId &&
                    (difficulty < 0 || r.difficulty == difficulty))
                    return r;
            }
            return null;
        }

        public static int CountFor(IList<SessionRecord> records, int modeId)
        {
            int count = 0;
            if (records == null)
                return 0;
            for (int i = 0; i < records.Count; i++)
                if (records[i] != null && records[i].modeId == modeId)
                    count++;
            return count;
        }

        /// <summary>Last scores for a mode, oldest first, for a trend line.</summary>
        public static List<int> RecentScores(IList<SessionRecord> records, int modeId,
            int maximum)
        {
            List<int> scores = new List<int>();
            if (records == null || maximum <= 0)
                return scores;
            for (int i = records.Count - 1; i >= 0 && scores.Count < maximum; i--)
                if (records[i] != null && records[i].modeId == modeId)
                    scores.Add(records[i].score);
            scores.Reverse();
            return scores;
        }

        /// <summary>Text bar 0..width blocks; a played session never reads
        /// as nothing, and a zero maximum cannot divide.</summary>
        public static string Bar(int value, int maximum, int width)
        {
            if (width <= 0)
                return "";
            int filled = maximum <= 0 ? 0
                : Mathf.Clamp(Mathf.RoundToInt(value / (float)maximum * width),
                    value > 0 ? 1 : 0, width);
            return new string('■', filled) + new string('·', width - filled);
        }

        /// <summary>Duel / endless scores, defined here so the results
        /// screen, history and validation can never disagree. Endless
        /// modes reward work done; their duration is stored beside the
        /// score because a longer session naturally scores more.</summary>
        public static int DuelScore(int playerRounds, int botRounds, int kills,
            int headshotKills)
        {
            return Mathf.Max(0, playerRounds * 1000 - botRounds * 200 +
                kills * 100 + headshotKills * 50);
        }

        public static int EndlessScore(int kills, int headshotKills)
        {
            return Mathf.Max(0, kills) * 100 + Mathf.Max(0, headshotKills) * 50;
        }

        public static string TimestampUtc(DateTime utc)
        {
            return utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        /// <summary>Stored UTC as local "MM-dd HH:mm"; unparseable text is
        /// shown as-is rather than crashing the history page.</summary>
        public static string DisplayTime(string timestampUtc)
        {
            DateTime parsed;
            if (DateTime.TryParseExact(timestampUtc, "yyyy-MM-ddTHH:mm:ssZ",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out parsed))
                return parsed.ToLocalTime().ToString("MM-dd HH:mm",
                    CultureInfo.InvariantCulture);
            return timestampUtc ?? "";
        }
    }

    /// <summary>
    /// history.json in persistentDataPath. Loaded lazily once, written once
    /// per finished session - never per frame or per tick. A missing file
    /// is a first run; a corrupt one is copied to history.json.corrupt.bak
    /// and replaced with an empty history, so a bad disk day costs the
    /// statistics, never the game. IO failures log a warning and keep the
    /// in-memory records for this run.
    /// </summary>
    public static class HistoryStore
    {
        private static HistoryFile _data;

        public static string DefaultPath
        {
            get { return Path.Combine(Stage5.Stage5App.SaveRoot, "history.json"); }
        }

        /// <summary>Where a one-click export lands, beside the history
        /// itself. Exporting again overwrites the previous export.</summary>
        public static string DefaultExportPath
        {
            get
            {
                return Path.Combine(Stage5.Stage5App.SaveRoot,
                    "history-export.json");
            }
        }

        public static IList<SessionRecord> All()
        {
            EnsureLoaded();
            return _data.sessions;
        }

        public static void Append(SessionRecord record)
        {
            if (record == null)
                return;
            EnsureLoaded();
            _data.sessions.Add(record);
            SaveTo(DefaultPath, _data);
        }

        /// <summary>The whole history as JSON text, exactly as the file
        /// holds it - for a copy-to-clipboard button (the UI owns the
        /// clipboard) or anything else that wants the string.</summary>
        public static string ExportJson()
        {
            EnsureLoaded();
            return Serialize(_data);
        }

        /// <summary>Write the history to a chosen path, through the same
        /// temporary-file swap as a normal save.</summary>
        public static bool ExportTo(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            EnsureLoaded();
            return SaveTo(path, _data);
        }

        /// <summary>Export beside history.json.</summary>
        /// <returns>The written path, or null when the write failed - the
        /// UI shows the path, so a failure must not hand it one.</returns>
        public static string ExportToDefaultFile()
        {
            string path = DefaultExportPath;
            return ExportTo(path) ? path : null;
        }

        /// <summary>Really clear the history, in memory and on disk, after
        /// keeping one backup copy (see ClearFile). Only a successful disk
        /// clear empties memory: if the write fails the records stay, so
        /// the page never shows an empty history that returns next launch.
        /// Confirmation is the UI's job; this is the deed.</summary>
        public static bool ClearAll()
        {
            if (!ClearFile(DefaultPath))
                return false;
            _data = new HistoryFile();
            return true;
        }

        /// <summary>The file half of clearing, path-taking so setup
        /// validation can prove it on a temporary file instead of the
        /// player's history. The old file is copied to "&lt;path&gt;.bak"
        /// first - one generation, overwritten by the next clear, there
        /// for a mistaken click rather than as a feature - and if that
        /// copy fails nothing is cleared. The cleared state is a written
        /// empty history, not a missing file, so what happened is on disk
        /// either way. A missing file simply becomes an empty one.</summary>
        public static bool ClearFile(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            try
            {
                if (File.Exists(path))
                    File.Copy(path, path + ".bak", true);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Stage4] Could not back up history before " +
                    "clearing, so it was left alone: " + exception.Message);
                return false;
            }
            return SaveTo(path, new HistoryFile());
        }

        private static void EnsureLoaded()
        {
            if (_data == null)
                _data = LoadFrom(DefaultPath);
        }

        public static string Serialize(HistoryFile data)
        {
            return JsonUtility.ToJson(data ?? new HistoryFile(), true);
        }

        /// <summary>Strict enough to catch truncation and junk: must parse
        /// and carry a sessions list. JsonUtility throws on malformed JSON
        /// and returns defaults for missing fields.</summary>
        public static bool TryParse(string text, out HistoryFile data)
        {
            data = null;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            try
            {
                HistoryFile parsed = JsonUtility.FromJson<HistoryFile>(text);
                if (parsed == null || parsed.sessions == null || parsed.version <= 0)
                    return false;
                parsed.sessions.RemoveAll(delegate(SessionRecord r) { return r == null; });
                // A file from before reaction time existed has no such
                // field, and JsonUtility leaves the missing float at 0 -
                // which must not read as an instant player. Anything not a
                // real, positive time becomes the -1 "no data" new records
                // write, with no samples behind it.
                for (int i = 0; i < parsed.sessions.Count; i++)
                {
                    SessionRecord r = parsed.sessions[i];
                    if (!StatsMath.IsValidReaction(r.averageReactionSeconds))
                    {
                        r.averageReactionSeconds = StatsMath.NoData;
                        r.reactionSamples = 0;
                    }
                    else if (r.reactionSamples < 0)
                    {
                        r.reactionSamples = 0;
                    }
                    NormaliseHitDetail(r);
                    if (r.shotDetails == null)
                        r.shotDetails = new List<ShotRecord>();
                    if (r.shotDetailVersion <= 0)
                    {
                        r.shotDetailVersion = 0;
                        r.shotDetails.Clear();
                    }
                    if (r.peekTries == null)
                        r.peekTries = new List<PeekTryRecord>();
                    if (r.botDetailVersion <= 0)
                    {
                        r.botDetailVersion = 0;
                        r.botRun = "";
                        r.botCount = 0;
                        r.botShots = 0;
                        r.botHitsOnPlayer = 0;
                        r.damageToPlayer = 0;
                        r.botAccuracy = StatsMath.NoData;
                        r.botHeadRate = StatsMath.NoData;
                        r.meanTtkSeconds = StatsMath.NoData;
                        r.meanBotReactionSeconds = StatsMath.NoData;
                        r.botReactionSamples = 0;
                        r.peekTries.Clear();
                    }
                }
                data = parsed;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>A record from before per-hit detail existed has no
        /// such fields, and JsonUtility may leave the list null and the
        /// numbers 0. That is hitDetailVersion 0 - no data - said out
        /// loud: an empty list, zero counts and headHitRate -1, with every
        /// older field of the record untouched. A record that does carry
        /// detail gets its counts sanity-clamped and its head-hit rate
        /// re-derived from them, so a hand-edited rate cannot disagree
        /// with the hits beside it.</summary>
        private static void NormaliseHitDetail(SessionRecord r)
        {
            if (r.hitDetails == null)
                r.hitDetails = new List<HitRecord>();
            if (r.hitDetailVersion <= 0)
            {
                r.hitDetailVersion = 0;
                r.hitDetails.Clear();
                r.headHits = 0;
                r.bodyHits = 0;
                r.legHits = 0;
                r.humanoidHits = 0;
                r.totalDamage = 0;
                r.totalHitDistance = 0f;
                r.headHitRate = StatsMath.NoData;
                return;
            }
            r.headHits = Mathf.Max(0, r.headHits);
            r.bodyHits = Mathf.Max(0, r.bodyHits);
            r.legHits = Mathf.Max(0, r.legHits);
            r.humanoidHits = Mathf.Max(0, r.humanoidHits);
            r.totalDamage = Mathf.Max(0, r.totalDamage);
            if (!(r.totalHitDistance >= 0f) || float.IsInfinity(r.totalHitDistance))
                r.totalHitDistance = 0f;
            r.headHitRate = StatsMath.HeadHitRate(r.headHits, r.humanoidHits);
        }

        public static HistoryFile LoadFrom(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return new HistoryFile();
                HistoryFile data;
                if (TryParse(File.ReadAllText(path), out data))
                    return data;
                // Keep the evidence, then start clean.
                File.Copy(path, path + ".corrupt.bak", true);
                Debug.LogWarning("[Stage4] History file was corrupt; backed up to " +
                    path + ".corrupt.bak and started a new history.");
                return new HistoryFile();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Stage4] Could not read history: " + exception.Message);
                return new HistoryFile();
            }
        }

        public static bool SaveTo(string path, HistoryFile data)
        {
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);
                // Write beside the target, then swap, so a crash mid-write
                // leaves the old history instead of half a file.
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, Serialize(data));
                // Replace, not delete-then-move: the old history stays on
                // disk until the new file is in its place, so a crash or a
                // failed move between the two steps cannot lose it.
                if (File.Exists(path))
                    File.Replace(temporary, path, null);
                else
                    File.Move(temporary, path);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Stage4] Could not save history: " + exception.Message);
                return false;
            }
        }
    }
}
