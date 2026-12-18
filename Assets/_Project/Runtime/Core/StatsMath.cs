using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Reaction samples for one session: a float total and a count, nothing
    /// else. The mode manager feeds it from hit callbacks on the 128 Hz
    /// path, so Add must never allocate - no list of samples, no boxing,
    /// no string. A sample is only kept when it is a real, positive time;
    /// zero, negative, NaN and infinity are dropped rather than averaged
    /// in as if the player had reacted instantly.
    /// </summary>
    public struct ReactionAccumulator
    {
        private float _totalSeconds;

        public int Samples { get; private set; }
        public float TotalSeconds { get { return _totalSeconds; } }

        /// <summary>Mean of the kept samples, or -1 when there are none -
        /// the same "no data" a history record stores.</summary>
        public float AverageSeconds
        {
            get { return Samples > 0 ? _totalSeconds / Samples : StatsMath.NoData; }
        }

        /// <returns>True when the sample was kept.</returns>
        public bool Add(float seconds)
        {
            if (!StatsMath.IsValidReaction(seconds))
                return false;
            _totalSeconds += seconds;
            Samples++;
            return true;
        }

        public void Reset()
        {
            _totalSeconds = 0f;
            Samples = 0;
        }
    }

    /// <summary>
    /// Pure statistics over history records, shared by the statistics page,
    /// the results screen and setup validation: kills per minute, reaction
    /// averages and the recent-value arrays the history chart draws.
    ///
    /// "No data" is -1 throughout, never 0. A record written before
    /// reaction time existed comes back from JsonUtility with the missing
    /// float at 0, so 0 must read as missing too - a real reaction is
    /// always a positive number of seconds, which makes that unambiguous.
    /// HistoryStore also normalises such records to -1 on load; the checks
    /// here stay defensive so hand-built or hand-edited records are safe.
    /// </summary>
    public static class StatsMath
    {
        public const float NoData = -1f;

        /// <summary>A real reaction time: positive and finite. 0 is the
        /// missing-field default of an old history file, -1 is "this mode
        /// does not measure it", and neither is a fast player.</summary>
        public static bool IsValidReaction(float seconds)
        {
            return seconds > 0f && !float.IsNaN(seconds) && !float.IsInfinity(seconds);
        }

        public static bool HasReaction(SessionRecord record)
        {
            return record != null && IsValidReaction(record.averageReactionSeconds);
        }

        /// <summary>Kills per minute of session time. Derived, never stored:
        /// kills and duration are already in every record, old ones too, so
        /// history from before this number existed still gets it. A session
        /// with no duration cannot divide and reads as no data; a played
        /// session with no kills is an honest 0. The duration is the mode
        /// clock (countdowns and pauses excluded, waiting between peek
        /// attempts and idling in the range included).</summary>
        public static float KillsPerMinute(int kills, float durationSeconds)
        {
            if (durationSeconds <= 0f || float.IsNaN(durationSeconds))
                return NoData;
            return Mathf.Max(0, kills) * 60f / durationSeconds;
        }

        public static float KillsPerMinute(SessionRecord record)
        {
            return record == null
                ? NoData
                : KillsPerMinute(record.kills, record.durationSeconds);
        }

        /// <summary>Mean reaction over a mode's records that actually have
        /// one, weighted by each session's sample count so a thirty-target
        /// session counts for more than a two-target one. A valid record
        /// with no sample count (hand-edited) weighs as one sample.
        /// Difficulty -1 means any, as in HistoryLogic. -1 when no record
        /// of the mode has reaction data.</summary>
        public static float AverageReactionSeconds(IList<SessionRecord> records,
            int modeId, int difficulty)
        {
            if (records == null)
                return NoData;
            float weightedTotal = 0f;
            int weight = 0;
            for (int i = 0; i < records.Count; i++)
            {
                SessionRecord r = records[i];
                if (!Matches(r, modeId, difficulty) || !HasReaction(r))
                    continue;
                int samples = r.reactionSamples > 0 ? r.reactionSamples : 1;
                weightedTotal += r.averageReactionSeconds * samples;
                weight += samples;
            }
            return weight > 0 ? weightedTotal / weight : NoData;
        }

        public static float AverageReactionSeconds(IList<SessionRecord> records, int modeId)
        {
            return AverageReactionSeconds(records, modeId, -1);
        }

        /// <summary>Kills per minute over all of a mode's time - total kills
        /// over total duration, not the mean of per-session rates, so a
        /// ten-second session cannot outweigh an hour. Records with no
        /// duration contribute neither kills nor time.</summary>
        public static float AverageKillsPerMinute(IList<SessionRecord> records,
            int modeId, int difficulty)
        {
            if (records == null)
                return NoData;
            int kills = 0;
            float duration = 0f;
            for (int i = 0; i < records.Count; i++)
            {
                SessionRecord r = records[i];
                if (!Matches(r, modeId, difficulty) || r.durationSeconds <= 0f)
                    continue;
                kills += Mathf.Max(0, r.kills);
                duration += r.durationSeconds;
            }
            return KillsPerMinute(kills, duration);
        }

        public static float AverageKillsPerMinute(IList<SessionRecord> records, int modeId)
        {
            return AverageKillsPerMinute(records, modeId, -1);
        }

        /// <summary>Does this record carry per-hit detail at all? Old
        /// records (hitDetailVersion 0) do not, and every head-hit number
        /// below skips them rather than reading their zeroes as a session
        /// that hit no heads.</summary>
        public static bool HasHitDetail(SessionRecord record)
        {
            return record != null && record.hitDetailVersion >= 1;
        }

        /// <summary>Head hits over humanoid hits - every hit on a person,
        /// not only the kills, which is what the older headshotRate counts
        /// and still counts. -1 when no person was hit.</summary>
        public static float HeadHitRate(int headHits, int humanoidHits)
        {
            return humanoidHits > 0
                ? Mathf.Clamp01(Mathf.Max(0, headHits) / (float)humanoidHits)
                : NoData;
        }

        public static float HeadHitRate(SessionRecord record)
        {
            return HasHitDetail(record)
                ? HeadHitRate(record.headHits, record.humanoidHits)
                : NoData;
        }

        /// <summary>Head-hit rate over a mode's detailed records, from the
        /// totals rather than the mean of per-session rates, so a
        /// three-hit session cannot outweigh an hour. Mode -1 means every
        /// mode (the overview line); difficulty -1 means any, as in
        /// HistoryLogic. -1 when no detailed record hit a person.</summary>
        public static float AverageHeadHitRate(IList<SessionRecord> records,
            int modeId, int difficulty)
        {
            if (records == null)
                return NoData;
            int head = 0;
            int humanoid = 0;
            for (int i = 0; i < records.Count; i++)
            {
                SessionRecord r = records[i];
                if (!HasHitDetail(r) || (modeId >= 0 && r.modeId != modeId) ||
                    (difficulty >= 0 && r.difficulty != difficulty))
                    continue;
                head += Mathf.Max(0, r.headHits);
                humanoid += Mathf.Max(0, r.humanoidHits);
            }
            return HeadHitRate(head, humanoid);
        }

        public static float AverageHeadHitRate(IList<SessionRecord> records, int modeId)
        {
            return AverageHeadHitRate(records, modeId, -1);
        }

        /// <summary>The last scores of a mode as chart values, oldest first.
        /// Empty (never null) when the mode has not been played.</summary>
        public static float[] RecentScoreValues(IList<SessionRecord> records,
            int modeId, int maximum)
        {
            List<float> values = new List<float>();
            if (records == null || maximum <= 0)
                return values.ToArray();
            for (int i = records.Count - 1; i >= 0 && values.Count < maximum; i--)
                if (records[i] != null && records[i].modeId == modeId)
                    values.Add(records[i].score);
            values.Reverse();
            return values.ToArray();
        }

        /// <summary>The last reaction averages of a mode, oldest first.
        /// Only sessions with real reaction data appear, so an old history
        /// file yields a short or empty line instead of a row of zeroes
        /// pretending the player used to be instant.</summary>
        public static float[] RecentReactionValues(IList<SessionRecord> records,
            int modeId, int maximum)
        {
            List<float> values = new List<float>();
            if (records == null || maximum <= 0)
                return values.ToArray();
            for (int i = records.Count - 1; i >= 0 && values.Count < maximum; i--)
                if (records[i] != null && records[i].modeId == modeId &&
                    HasReaction(records[i]))
                    values.Add(records[i].averageReactionSeconds);
            values.Reverse();
            return values.ToArray();
        }

        private static bool Matches(SessionRecord record, int modeId, int difficulty)
        {
            return record != null && record.modeId == modeId &&
                (difficulty < 0 || record.difficulty == difficulty);
        }
    }
}
