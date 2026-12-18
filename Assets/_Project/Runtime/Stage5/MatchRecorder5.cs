using System;
using System.Collections.Generic;
using System.IO;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Stage-5B match recording: the data the old history never kept.
    ///
    /// The audit (Tools/stage5-audit-2026-12-17.md 2.5) is the contract:
    /// match-history.json holds K/D/A, ADR, first kills, plants, defuses,
    /// round records and kill order, so headshot rate, the economy curve
    /// and clutches are honestly derivable for OLD matches too. What it
    /// does not hold - per-hit damage, kill distance and hit zone,
    /// plant/defuse ticks, the tick a round went live - cannot be
    /// invented after the fact. This recorder therefore starts keeping
    /// those from stage-5 matches onward, in a separate file
    /// (match-recordings5.json) beside the untouched history, and every
    /// screen that reads it shows "no data" for a match that has no
    /// recording instead of a plausible number.
    ///
    /// One damage door exists (MatchMode.ApplyActorDamage) and stage 5A
    /// put the DamageApplied event on it, so the recorder subscribes to
    /// that and 5B edits MatchMode not at all; everything else is the state
    /// machine's and the device controller's own events, subscribed per
    /// match because both objects are rebuilt every match. Nothing here
    /// writes gameplay state, reads AI knowledge or feeds anything back
    /// into the simulation: it is a notebook, not a participant.
    ///
    /// Disk discipline is SaveStore's (atomic replace, corrupt backup)
    /// and every path is a parameter. The caller decides the root -
    /// human persistentDataPath in production, the probe sandbox when
    /// MatchMode.ProbeSandboxRoot is set, and no write at all for an
    /// unsandboxed batch run (MatchPresentation5 owns that gate).
    /// </summary>
    public enum RecordedObjectiveKind5
    {
        Planted = 0,
        Defused = 1,
        Detonated = 2
    }

    /// <summary>One judged, applied hit. Refused damage (buy phase,
    /// friendly fire off, already dead) is never recorded: it did not
    /// happen. Health/armour are what actually landed after the armour
    /// split and the overkill clamp, so a recap can add them up without
    /// inflating anything.</summary>
    [Serializable]
    public sealed class RecordedDamage5
    {
        public long Tick;
        public int RoundNumber;
        /// <summary>-1 is the world (the device explosion).</summary>
        public int AttackerId = -1;
        public int VictimId = -1;
        /// <summary>Internal weapon id, or "Spike" for the explosion.
        /// Save data, never screen text: DisplayNames / the results
        /// layer translate it.</summary>
        public string WeaponId = "";
        /// <summary>(int)HitZone: 0 head, 1 body, 2 legs.</summary>
        public int Zone = 1;
        public float Distance;
        public int HealthDamage;
        public int ArmorDamage;
        public bool Headshot;
        public bool Melee;
        public bool Backstab;
        public bool Killed;
        public int VictimHealthAfter;
        /// <summary>The attacker's own health/armour the moment the hit
        /// was judged, -1 for the world. This is what lets the death
        /// recap say how much health the killer had left without reading
        /// live enemy state later, when it may already have changed.</summary>
        public int AttackerHealthAfter = -1;
        public int AttackerArmorAfter = -1;

        public int TotalDamage { get { return HealthDamage + ArmorDamage; } }
    }

    [Serializable]
    public sealed class RecordedObjective5
    {
        public long Tick;
        public int RoundNumber;
        /// <summary>(int)RecordedObjectiveKind5.</summary>
        public int Kind;
        public int PlayerId = -1;
        /// <summary>-1 none, else (int)SiteId.</summary>
        public int Site = -1;
    }

    /// <summary>When one round went live and when it settled, in match
    /// ticks. The old history has kill ticks on the whole-match clock
    /// and a round's LiveTicks, but not the absolute start, which is
    /// exactly why an old match gets a round-by-round timeline and a
    /// recorded one gets seconds-into-the-round.</summary>
    [Serializable]
    public sealed class RecordedRoundClock5
    {
        public int RoundNumber;
        public long LiveStartTick = -1;
        public long SettledTick = -1;
    }

    [Serializable]
    public sealed class MatchRecording5
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion = CurrentSchemaVersion;
        /// <summary>Content fingerprint of the MatchSaveData this
        /// recording belongs to (see MatchResultsStore5.Fingerprint).
        /// The history file and this file are written by two owners at
        /// slightly different moments, so a timestamp cannot join them;
        /// the finished match's own numbers can.</summary>
        public string Fingerprint = "";
        public string SavedAtIso = "";
        public long Seed;
        public string MapId = "";
        public int TicksPerSecond = 128;
        public int HumanPlayerId = -1;
        /// <summary>True only when the recorder saw the match from its
        /// first live round to MatchEnd. A recording attached halfway
        /// (integration started late) says so, and the screens treat a
        /// missing round as missing, not as a quiet round.</summary>
        public bool Complete;
        public List<RecordedDamage5> Damages = new List<RecordedDamage5>();
        public List<RecordedObjective5> Objectives =
            new List<RecordedObjective5>();
        public List<RecordedRoundClock5> RoundClocks =
            new List<RecordedRoundClock5>();

        public RecordedRoundClock5 ClockFor(int roundNumber)
        {
            for (int i = RoundClocks.Count - 1; i >= 0; i--)
                if (RoundClocks[i].RoundNumber == roundNumber)
                    return RoundClocks[i];
            return null;
        }

        /// <summary>Seconds into the round for a match tick, or -1 when
        /// the round's start was never recorded. -1 is data, not zero.</summary>
        public float RoundSeconds(int roundNumber, long tick)
        {
            RecordedRoundClock5 clock = ClockFor(roundNumber);
            if (clock == null || clock.LiveStartTick < 0 ||
                TicksPerSecond <= 0)
                return -1f;
            return (tick - clock.LiveStartTick) / (float)TicksPerSecond;
        }
    }

    [Serializable]
    public sealed class MatchRecordingFile5
    {
        public int SchemaVersion = 1;
        public List<MatchRecording5> Recordings =
            new List<MatchRecording5>();
    }

    /// <summary>
    /// Records one match. Constructed per match by MatchPresentation5,
    /// detached when the match object is replaced or cleaned up, so a
    /// stale recorder can never keep writing into a new match through a
    /// forgotten subscription (the resource-ledger rule: every static
    /// or long-lived subscription has a named owner and a teardown).
    /// </summary>
    public sealed class MatchRecorder5
    {
        private readonly MatchStateMachine _match;
        private SpikeController _spike;
        private bool _attached;
        private bool _sawFirstLiveRound;
        private KillFeedEntry _pendingHumanDeath;

        public readonly MatchRecording5 Recording = new MatchRecording5();
        public int HumanPlayerId { get; private set; }

        /// <summary>The human died and the fatal hit (when there was
        /// one) is already in the recording. Raised synchronously from
        /// the damage hook for a normal kill, or from FlushPending for
        /// a death with no damage line (ReportDeath: debug, a fall).</summary>
        public event Action<KillFeedEntry> HumanKilled;

        public MatchRecorder5(MatchStateMachine match, int humanPlayerId)
        {
            _match = match;
            HumanPlayerId = humanPlayerId;
            if (match == null) return;
            Recording.Seed = match.Settings.Seed;
            Recording.MapId = match.Settings.MapId;
            Recording.TicksPerSecond = match.TicksPerSecond;
            Recording.HumanPlayerId = humanPlayerId;
        }

        public MatchStateMachine Match { get { return _match; } }

        public void Attach()
        {
            if (_attached || _match == null) return;
            _attached = true;
            _match.PhaseChanged += OnPhaseChanged;
            _match.PlayerDied += OnPlayerDied;
            _match.RoundEnded += OnRoundEnded;
            // The real controller, when the match has one. A debug swap
            // to the stub mid-match (SpikeRuntime.ReplaceSpike) leaves
            // this subscription on the old controller, which then simply
            // stops firing; the round record still carries planted /
            // defused, only the tick is lost, and the timeline says so
            // by omission rather than by inventing one.
            _spike = _match.Spike as SpikeController;
            if (_spike != null)
            {
                _spike.Planted += OnPlanted;
                _spike.Defused += OnDefused;
                _spike.Detonated += OnDetonated;
            }
            // Attached while a round is already live (late integration):
            // the start tick is genuinely unknown, so no clock is faked.
            _sawFirstLiveRound = _match.History.Count == 0 &&
                _match.Phase != MatchPhase.RoundLive;
        }

        public void Detach()
        {
            if (!_attached) return;
            _attached = false;
            if (_match != null)
            {
                _match.PhaseChanged -= OnPhaseChanged;
                _match.PlayerDied -= OnPlayerDied;
                _match.RoundEnded -= OnRoundEnded;
            }
            if (_spike != null)
            {
                _spike.Planted -= OnPlanted;
                _spike.Defused -= OnDefused;
                _spike.Detonated -= OnDetonated;
                _spike = null;
            }
            _pendingHumanDeath = null;
        }

        private void OnPhaseChanged(MatchPhase before, MatchPhase after)
        {
            if (after != MatchPhase.RoundLive) return;
            RecordedRoundClock5 clock = Recording.ClockFor(_match.RoundNumber);
            if (clock == null)
            {
                clock = new RecordedRoundClock5
                {
                    RoundNumber = _match.RoundNumber
                };
                Recording.RoundClocks.Add(clock);
            }
            clock.LiveStartTick = _match.CurrentTick;
            clock.SettledTick = -1;
        }

        private void OnRoundEnded(RoundRecord record)
        {
            if (record == null) return;
            RecordedRoundClock5 clock = Recording.ClockFor(record.RoundNumber);
            if (clock != null) clock.SettledTick = _match.CurrentTick;
        }

        private void OnPlayerDied(KillFeedEntry entry)
        {
            // PlayerDied fires inside ApplyDamage, BEFORE MatchMode
            // raises DamageApplied, so the fatal hit is not in the recording
            // yet. Hold the entry; the damage hook completes it in the
            // same call stack, and FlushPending covers the deaths that
            // have no damage line at all.
            if (entry != null && entry.VictimId == HumanPlayerId &&
                HumanPlayerId >= 0)
                _pendingHumanDeath = entry;
        }

        private void OnPlanted(int site, int playerId)
        {
            AddObjective(RecordedObjectiveKind5.Planted, playerId, site);
        }

        private void OnDefused(int playerId)
        {
            AddObjective(RecordedObjectiveKind5.Defused, playerId,
                _match.Spike != null ? _match.Spike.PlantedSite : -1);
        }

        private void OnDetonated()
        {
            AddObjective(RecordedObjectiveKind5.Detonated, -1,
                _match.Spike != null ? _match.Spike.PlantedSite : -1);
        }

        private void AddObjective(RecordedObjectiveKind5 kind, int playerId,
            int site)
        {
            Recording.Objectives.Add(new RecordedObjective5
            {
                Tick = _match.CurrentTick,
                RoundNumber = _match.RoundNumber,
                Kind = (int)kind,
                PlayerId = playerId,
                Site = site
            });
        }

        /// <summary>Fed by MatchMode.DamageApplied (stage 5A's event on
        /// the one damage door) through the presentation owner, which
        /// checks the match identity first. The event fires only for
        /// applied hits, after PlayerDied, which is the order the
        /// pending-death handling above is built for.</summary>
        public void OnDamageJudged(ActorDamageRequest request,
            ActorDamageResult result)
        {
            if (_match == null || !result.Applied) return;
            PlayerState attacker = _match.PlayerById(request.AttackerId);
            Recording.Damages.Add(new RecordedDamage5
            {
                // The state machine's clock at judgement, not the
                // request's stamp: one clock for kills, objectives and
                // hits, so the timeline can never disagree with itself.
                Tick = _match.CurrentTick,
                RoundNumber = _match.RoundNumber,
                AttackerId = request.AttackerId,
                VictimId = request.VictimId,
                WeaponId = request.WeaponId ?? "",
                Zone = (int)request.Zone,
                Distance = request.Distance,
                HealthDamage = result.HealthDamage,
                ArmorDamage = result.ArmorDamage,
                Headshot = request.Headshot,
                Melee = request.Melee,
                Backstab = request.Backstab,
                Killed = result.Killed,
                VictimHealthAfter = result.RemainingHealth,
                AttackerHealthAfter = attacker != null ? attacker.Health : -1,
                AttackerArmorAfter = attacker != null
                    ? attacker.ArmorValue : -1
            });
            if (result.Killed && request.VictimId == HumanPlayerId &&
                HumanPlayerId >= 0)
            {
                KillFeedEntry entry = _pendingHumanDeath;
                _pendingHumanDeath = null;
                if (entry == null)
                {
                    // No PlayerDied seen (recorder attached after the
                    // subscription point): build the plain facts from
                    // the judged hit itself, nothing more.
                    entry = new KillFeedEntry
                    {
                        Tick = _match.CurrentTick,
                        RoundNumber = _match.RoundNumber,
                        KillerId = request.AttackerId,
                        VictimId = request.VictimId,
                        WeaponId = request.WeaponId ?? "",
                        Headshot = request.Headshot
                    };
                }
                RaiseHumanKilled(entry);
            }
        }

        /// <summary>Call once per frame from the owner: a human death
        /// still pending here had no fatal damage line, because a judged
        /// kill clears it synchronously. The recap then shows what is
        /// known (who, with what) and no invented distance or zone.</summary>
        public void FlushPending()
        {
            if (_pendingHumanDeath == null) return;
            KillFeedEntry entry = _pendingHumanDeath;
            _pendingHumanDeath = null;
            RaiseHumanKilled(entry);
        }

        private void RaiseHumanKilled(KillFeedEntry entry)
        {
            Action<KillFeedEntry> handler = HumanKilled;
            if (handler != null) handler(entry);
        }

        /// <summary>Stamp the recording against the finished match's
        /// save data. Returns the recording, ready to append.</summary>
        public MatchRecording5 Finish(MatchSaveData save, string savedAtIso)
        {
            Recording.SavedAtIso = savedAtIso ?? "";
            Recording.Complete = _sawFirstLiveRound && _match != null &&
                _match.Phase == MatchPhase.MatchEnd;
            if (save != null)
                Recording.Fingerprint = MatchResultsStore5.Fingerprint(save);
            return Recording;
        }
    }

    /// <summary>One finished match as the results and statistics screens
    /// see it: the history save always, the stage-5 recording only when
    /// one really exists.</summary>
    public sealed class MatchResultEntry5
    {
        public MatchSaveData Save;
        public MatchRecording5 Recording;
        public bool HasRecording { get { return Recording != null; } }
    }

    /// <summary>
    /// Reading and joining the two match files under one root. The
    /// history (match-history.json) stays MatchMode's, byte for byte;
    /// recordings live beside it and are joined by content fingerprint,
    /// each recording consumed once in file order so two identical
    /// seeded replays pair up in the order they were played instead of
    /// both claiming the first recording.
    /// </summary>
    public static class MatchResultsStore5
    {
        public const string HistoryFileName = "match-history.json";
        public const string RecordingsFileName = "match-recordings5.json";

        /// <summary>Seed, score, round count, total live ticks and total
        /// kills. Deterministic replays of one seed can collide; the
        /// join consumes recordings in order, and a collision between
        /// two DIFFERENT matches would need all five to agree.</summary>
        public static string Fingerprint(MatchSaveData save)
        {
            if (save == null) return "";
            long liveTicks = 0;
            int kills = 0;
            if (save.Rounds != null)
                for (int i = 0; i < save.Rounds.Count; i++)
                {
                    if (save.Rounds[i] == null) continue;
                    liveTicks += save.Rounds[i].LiveTicks;
                    if (save.Rounds[i].Kills != null)
                        kills += save.Rounds[i].Kills.Count;
                }
            return save.Seed + "|" + save.ScoreAlpha + "|" + save.ScoreBravo +
                   "|" + (save.Rounds != null ? save.Rounds.Count : 0) +
                   "|" + liveTicks + "|" + kills;
        }

        public static string HistoryPath(string root)
        {
            return Path.Combine(root ?? "", HistoryFileName);
        }

        public static string RecordingsPath(string root)
        {
            return Path.Combine(root ?? "", RecordingsFileName);
        }

        public static List<MatchSaveData> LoadHistory(string root,
            out string error)
        {
            error = "";
            List<MatchSaveData> matches = new List<MatchSaveData>();
            string path = HistoryPath(root);
            if (!File.Exists(path)) return matches;
            string json = SaveStore.ReadText(path, out error);
            if (string.IsNullOrEmpty(json)) return matches;
            try
            {
                MatchMode.MatchHistoryFile file =
                    JsonUtility.FromJson<MatchMode.MatchHistoryFile>(json);
                if (file == null || file.Matches == null)
                {
                    error = "match history has no matches list";
                    SaveStore.BackupCorrupt(path);
                    return matches;
                }
                for (int i = 0; i < file.Matches.Count; i++)
                    if (file.Matches[i] != null) matches.Add(file.Matches[i]);
            }
            catch (Exception e)
            {
                error = e.Message;
                SaveStore.BackupCorrupt(path);
            }
            return matches;
        }

        public static List<MatchRecording5> LoadRecordings(string root,
            out string error)
        {
            error = "";
            List<MatchRecording5> recordings = new List<MatchRecording5>();
            string path = RecordingsPath(root);
            if (!File.Exists(path)) return recordings;
            string json = SaveStore.ReadText(path, out error);
            if (string.IsNullOrEmpty(json)) return recordings;
            try
            {
                MatchRecordingFile5 file =
                    JsonUtility.FromJson<MatchRecordingFile5>(json);
                if (file == null || file.Recordings == null)
                {
                    error = "match recordings have no list";
                    SaveStore.BackupCorrupt(path);
                    return recordings;
                }
                for (int i = 0; i < file.Recordings.Count; i++)
                {
                    MatchRecording5 r = file.Recordings[i];
                    if (r == null ||
                        r.SchemaVersion > MatchRecording5.CurrentSchemaVersion)
                        continue;
                    if (r.Damages == null) r.Damages = new List<RecordedDamage5>();
                    if (r.Objectives == null)
                        r.Objectives = new List<RecordedObjective5>();
                    if (r.RoundClocks == null)
                        r.RoundClocks = new List<RecordedRoundClock5>();
                    recordings.Add(r);
                }
            }
            catch (Exception e)
            {
                error = e.Message;
                SaveStore.BackupCorrupt(path);
            }
            return recordings;
        }

        /// <summary>Append one recording, atomically. A corrupt existing
        /// file is backed up by the load and then replaced by a file
        /// holding only the new recording - the backup keeps the old
        /// bytes, nothing is silently destroyed.</summary>
        public static bool AppendRecording(string root,
            MatchRecording5 recording, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(root) || recording == null)
            {
                error = "no root or no recording";
                return false;
            }
            string loadError;
            List<MatchRecording5> recordings = LoadRecordings(root, out loadError);
            recordings.Add(recording);
            MatchRecordingFile5 file = new MatchRecordingFile5
            {
                Recordings = recordings
            };
            return SaveStore.WriteAtomic(RecordingsPath(root),
                JsonUtility.ToJson(file, true), out error);
        }

        public static List<MatchResultEntry5> LoadAll(string root,
            out string error)
        {
            string historyError, recordingError;
            List<MatchSaveData> history = LoadHistory(root, out historyError);
            List<MatchRecording5> recordings =
                LoadRecordings(root, out recordingError);
            error = historyError.Length > 0 ? historyError : recordingError;
            return Join(history, recordings);
        }

        /// <summary>Pure join, separated so tests can prove the pairing
        /// without a disk.</summary>
        public static List<MatchResultEntry5> Join(List<MatchSaveData> history,
            List<MatchRecording5> recordings)
        {
            List<MatchResultEntry5> entries = new List<MatchResultEntry5>();
            if (history == null) return entries;
            bool[] used = new bool[recordings != null ? recordings.Count : 0];
            for (int i = 0; i < history.Count; i++)
            {
                MatchResultEntry5 entry =
                    new MatchResultEntry5 { Save = history[i] };
                string fingerprint = Fingerprint(history[i]);
                if (recordings != null && fingerprint.Length > 0)
                    for (int j = 0; j < recordings.Count; j++)
                    {
                        if (used[j] || recordings[j] == null) continue;
                        if (recordings[j].Fingerprint != fingerprint) continue;
                        used[j] = true;
                        entry.Recording = recordings[j];
                        break;
                    }
                entries.Add(entry);
            }
            return entries;
        }
    }
}
