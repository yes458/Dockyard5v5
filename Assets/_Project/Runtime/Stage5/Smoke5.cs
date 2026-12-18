using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.Profiling;

namespace FpsTraining.Stage5
{
    /// <summary>A phase watchdog, pure logic. Honest limit, stated in
    /// every report: a coroutine watchdog catches a stuck phase or a
    /// flow that never advances; it cannot catch a true main-thread
    /// deadlock, because it is frozen with everything else. That case
    /// belongs to the external run timeout, and the report says so
    /// instead of claiming "no deadlock" from inside the process.</summary>
    public sealed class Watchdog5
    {
        public float TimeoutSeconds { get; private set; }
        public string Label { get; private set; }
        private float _armedAt;
        private bool _armed;

        public Watchdog5(float timeoutSeconds)
        {
            TimeoutSeconds = Mathf.Max(0.01f, timeoutSeconds);
            Label = "";
        }

        public void Arm(float now, string label)
        {
            _armed = true;
            _armedAt = now;
            Label = label ?? "";
        }

        /// <summary>Progress happened: the same label gets a fresh
        /// window. Beating an unarmed watchdog does nothing.</summary>
        public void Beat(float now)
        {
            if (_armed) _armedAt = now;
        }

        public void Disarm() { _armed = false; }
        public bool Armed { get { return _armed; } }

        public float Elapsed(float now)
        {
            return _armed ? Mathf.Max(0f, now - _armedAt) : 0f;
        }

        public bool Expired(float now)
        {
            return _armed && now - _armedAt > TimeoutSeconds;
        }
    }

    /// <summary>Memory growth across repeated identical cycles, pure
    /// logic. The first warmup samples are not the baseline: match one
    /// builds the map, the pools and every lazy cache, and judging
    /// match ten against a cold start would call the whole game a leak.
    /// Baseline is the first sample after warmup; growth is last minus
    /// baseline; peak is reported but not judged, because a transient
    /// peak inside a match is work, not retention. The tolerance is a
    /// project estimate, named as one wherever it is used.</summary>
    public static class MemoryGrowth5
    {
        public struct Verdict
        {
            public bool Pass;
            public int Samples;
            public int BaselineIndex;
            public long BaselineBytes, LastBytes, PeakBytes, GrowthBytes;
            public long ToleranceBytes;
            public string Reason;
        }

        public static Verdict Judge(IList<long> perCycleBytes,
            long toleranceBytes, int warmupCycles)
        {
            Verdict verdict = new Verdict
            {
                ToleranceBytes = toleranceBytes,
                Samples = perCycleBytes != null ? perCycleBytes.Count : 0,
                Reason = ""
            };
            if (perCycleBytes == null || perCycleBytes.Count == 0)
            {
                verdict.Reason = "no samples";
                return verdict;
            }
            int baseline = Mathf.Clamp(warmupCycles, 0,
                perCycleBytes.Count - 1);
            verdict.BaselineIndex = baseline;
            verdict.BaselineBytes = perCycleBytes[baseline];
            verdict.LastBytes = perCycleBytes[perCycleBytes.Count - 1];
            verdict.PeakBytes = verdict.BaselineBytes;
            for (int i = baseline; i < perCycleBytes.Count; i++)
                if (perCycleBytes[i] > verdict.PeakBytes)
                    verdict.PeakBytes = perCycleBytes[i];
            verdict.GrowthBytes = verdict.LastBytes - verdict.BaselineBytes;
            if (perCycleBytes.Count - baseline < 2)
            {
                verdict.Reason = "fewer than two samples after warmup; " +
                                 "growth cannot be judged";
                return verdict;
            }
            verdict.Pass = verdict.GrowthBytes <= toleranceBytes;
            verdict.Reason = verdict.Pass
                ? "growth within tolerance"
                : "growth " + verdict.GrowthBytes + " bytes exceeds " +
                  "tolerance " + toleranceBytes;
            return verdict;
        }
    }

    /// <summary>
    /// One resource-ledger line, taken at the same checkpoint every
    /// cycle (back in the menu, match cleaned up). What can be counted
    /// is counted; what Unity does not expose is named n/a in the
    /// report, never approximated:
    /// - C# event subscriptions: not enumerable from outside. The
    ///   review said it plainly - a real count needs an own registry,
    ///   which the existing systems do not have. n/a.
    /// - Running coroutines: no public enumeration. n/a (the probe's
    ///   own single coroutine is known and stated).
    /// - Pool internals (bot pool, drop pool, effects pool): private.
    ///   Their objects still show up in the GameObject / component
    ///   counts, which is where a pool leak would surface anyway.
    /// FindObjectsOfTypeAll includes inactive objects, so a pool that
    /// grows by hiding things still counts.
    /// </summary>
    public struct ResourceLedger5
    {
        public int GameObjects, MonoBehaviours, Colliders, Renderers;
        public int AudioSources, ParticleSystems, Canvases, ActorTags;
        public int Textures, Meshes, Materials, AudioClips;
        public long GcHeapBytes, MonoUsedBytes, TotalAllocatedBytes;
        public long WorkingSetBytes; // -1 when the platform refuses

        public static ResourceLedger5 Capture()
        {
            ResourceLedger5 ledger = new ResourceLedger5();
            ledger.GameObjects =
                Resources.FindObjectsOfTypeAll<GameObject>().Length;
            ledger.MonoBehaviours =
                Resources.FindObjectsOfTypeAll<MonoBehaviour>().Length;
            ledger.Colliders =
                Resources.FindObjectsOfTypeAll<Collider>().Length;
            ledger.Renderers =
                Resources.FindObjectsOfTypeAll<Renderer>().Length;
            ledger.AudioSources =
                Resources.FindObjectsOfTypeAll<AudioSource>().Length;
            ledger.ParticleSystems =
                Resources.FindObjectsOfTypeAll<ParticleSystem>().Length;
            ledger.Canvases =
                Resources.FindObjectsOfTypeAll<Canvas>().Length;
            ledger.ActorTags =
                Resources.FindObjectsOfTypeAll<MatchActorTag>().Length;
            ledger.Textures =
                Resources.FindObjectsOfTypeAll<Texture>().Length;
            ledger.Meshes =
                Resources.FindObjectsOfTypeAll<Mesh>().Length;
            ledger.Materials =
                Resources.FindObjectsOfTypeAll<Material>().Length;
            ledger.AudioClips =
                Resources.FindObjectsOfTypeAll<AudioClip>().Length;
            ledger.GcHeapBytes = GC.GetTotalMemory(false);
            ledger.MonoUsedBytes = Profiler.GetMonoUsedSizeLong();
            ledger.TotalAllocatedBytes =
                Profiler.GetTotalAllocatedMemoryLong();
            try
            {
                ledger.WorkingSetBytes = System.Diagnostics.Process
                    .GetCurrentProcess().WorkingSet64;
            }
            catch (Exception) { ledger.WorkingSetBytes = -1; }
            return ledger;
        }

        public string ToJson()
        {
            return "{\"gameObjects\": " + GameObjects +
                ", \"monoBehaviours\": " + MonoBehaviours +
                ", \"colliders\": " + Colliders +
                ", \"renderers\": " + Renderers +
                ", \"audioSources\": " + AudioSources +
                ", \"particleSystems\": " + ParticleSystems +
                ", \"canvases\": " + Canvases +
                ", \"actorTags\": " + ActorTags +
                ", \"textures\": " + Textures +
                ", \"meshes\": " + Meshes +
                ", \"materials\": " + Materials +
                ", \"audioClips\": " + AudioClips +
                ", \"gcHeapBytes\": " + GcHeapBytes +
                ", \"monoUsedBytes\": " + MonoUsedBytes +
                ", \"totalAllocatedBytes\": " + TotalAllocatedBytes +
                ", \"workingSetBytes\": " + (WorkingSetBytes < 0
                    ? "\"n/a\"" : WorkingSetBytes.ToString(
                        CultureInfo.InvariantCulture)) + "}";
        }
    }

    /// <summary>
    /// The stage-5 smoke: ten isolated shortened matches through the
    /// full lifecycle, one complete halftime-plus-overtime flow, and
    /// one real-time soak round, all in a sandbox, all in a real window.
    ///
    ///   -stage5Smoke -stage5Sandbox &lt;dir&gt;
    ///       [-stage5SmokeMatches 10] [-stage5SoakSeconds 20]
    ///       [-stage5SmokeLiveSeconds 0.35]
    ///
    /// No sandbox, no start (ProbeArgs5), and MatchMode's own sandbox
    /// gate is set before the first match, so history lands in the
    /// sandbox and PlayerPrefs is never written even though the roster
    /// holds a human slot.
    ///
    /// Shortened, not faked (plan review, 2026-12-17): a Custom format
    /// (first to 3, halves of 2 - an isolated probe configuration, the
    /// default formats and every gameplay number untouched), timed
    /// phases ended with the existing debug verb, live rounds given a
    /// short real window of 128 Hz simulation with the tactical AI
    /// running, then settled through ForceRoundWin, which is the real
    /// settlement path (score, income, history, device bookkeeping).
    /// Ten real-time standard matches would be hours and one exec is
    /// capped at 300 s; this is the honest substitute and the report
    /// names every shortcut.
    ///
    /// Menu equivalence, stated plainly: matches start through
    /// MatchMode.StartMatchWith and leave through the real ExitToMenu,
    /// results are the real ShowMatchEnd plus the real sandboxed
    /// SaveOnce read back from disk. The uGUI clicks a person makes are
    /// NOT re-proven here - that is -humanEntryProbe's job, and this
    /// probe does not borrow its result.
    ///
    /// Ledger: every cycle is measured at the same menu checkpoint,
    /// before AND after a forced GC + UnloadUnusedAssets, because
    /// forcing first would hide exactly the production cleanup failure
    /// the probe exists to catch. Errors and exceptions logged during
    /// the run fail it; warnings are counted and listed, not hidden.
    /// </summary>
    public sealed class Smoke5 : MonoBehaviour
    {
        public const string Flag = "-stage5Smoke";
        /// <summary>Estimates, not measurements: managed-heap growth
        /// allowed from the post-warmup baseline to the last cycle, and
        /// GameObject growth over the same span.</summary>
        public const long HeapToleranceBytes = 32L * 1024L * 1024L;
        public const int GameObjectTolerance = 32;

        private string _root = "";
        private readonly List<string> _errors = new List<string>();
        private int _warnings;
        private readonly StringBuilder _cycles = new StringBuilder();
        private readonly List<long> _heapPerCycle = new List<long>();
        private readonly List<int> _objectsPerCycle = new List<int>();
        private bool _pass = true;
        private string _flowLine = "not run";
        private string _soakLine = "not run";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            ProbeArgs5.Bootstrap<Smoke5>(Flag, null);
        }

        private void Start()
        {
            if (!ProbeArgs5.TryGate("Stage5Smoke", out _root))
            {
                Application.Quit(ProbeArgs5.ExitRefused);
                return;
            }
            Application.logMessageReceived += OnLog;
            StartCoroutine(Run());
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
        }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Warning) { _warnings++; return; }
            if (type != LogType.Error && type != LogType.Exception &&
                type != LogType.Assert) return;
            if (_errors.Count < 40)
                _errors.Add(type + ": " + message);
        }

        private static MatchSettings Shortened(long seed, bool defense)
        {
            return new MatchSettings
            {
                Format = MatchFormat.Custom,
                CustomRoundsToWin = 3,
                CustomRoundsPerHalf = 2,
                OvertimeEnabled = true,
                TeamSize = 5,
                Seed = seed,
                Side = defense ? SideChoice.Defense : SideChoice.Attack,
                BuyPhaseSecondsOverride = 2f,
                FirstRoundBuyPhaseSecondsOverride = 2f,
                RoundSecondsOverride = 30f
            };
        }

        private IEnumerator Run()
        {
            ProbeArgs5.Systems systems = new ProbeArgs5.Systems();
            yield return ProbeArgs5.WaitForSystems(systems, 20f);
            if (!systems.Ready || !systems.Match.SetProbeSandboxRoot(_root))
            {
                ProbeArgs5.WriteReport(_root, "smoke5.json",
                    "{\"error\": \"systems missing or sandbox refused " +
                    "by MatchMode\"}\n");
                Application.Quit(ProbeArgs5.ExitFailed);
                yield break;
            }
            int matches = Mathf.Clamp(
                ProbeArgs5.Int("-stage5SmokeMatches", 10), 1, 50);
            float liveSeconds = Mathf.Max(0f, ProbeArgs5.Float(
                "-stage5SmokeLiveSeconds", 0.35f));
            // A, B (halftime), A, A: 3-1 with the swap really walked.
            MatchTeam[] smokeWinners = { MatchTeam.Alpha, MatchTeam.Bravo,
                MatchTeam.Alpha, MatchTeam.Alpha };
            for (int i = 0; i < matches; i++)
                yield return OneMatch(systems, i, Shortened(
                    2026121700L + i, i % 2 == 1), smokeWinners,
                    liveSeconds, true);

            // Complete flow: A, B (halftime), B, A is 2-2, overtime
            // needs a lead of two, A, A ends it. Debug force-win only;
            // every phase change is the state machine's own.
            MatchTeam[] flowWinners = { MatchTeam.Alpha, MatchTeam.Bravo,
                MatchTeam.Bravo, MatchTeam.Alpha, MatchTeam.Alpha,
                MatchTeam.Alpha };
            yield return OneMatch(systems, matches, Shortened(
                2026121799L, false), flowWinners, liveSeconds, false);
            yield return Soak(systems);

            Finish(systems, matches);
        }

        private IEnumerator OneMatch(ProbeArgs5.Systems systems, int index,
            MatchSettings settings, MatchTeam[] winners, float liveSeconds,
            bool ledgerCycle)
        {
            MatchMode match = systems.Match;
            Watchdog5 watchdog = new Watchdog5(60f);
            watchdog.Arm(Time.realtimeSinceStartup, "match " + index);
            HashSet<string> phases = new HashSet<string>();
            bool sawOvertime = false;
            bool ok = match.StartMatchWith(settings);
            int wins = 0, guard = 0;
            while (ok && match.Match != null &&
                   match.Match.Phase != MatchPhase.MatchEnd && guard++ < 200)
            {
                if (watchdog.Expired(Time.realtimeSinceStartup))
                {
                    _errors.Add("watchdog: match " + index + " stuck in " +
                                match.Match.Phase + " for over 60 s");
                    ok = false;
                    break;
                }
                phases.Add(match.Match.Phase.ToString());
                sawOvertime |= match.Match.IsOvertime;
                MatchPhase before = match.Match.Phase;
                if (before == MatchPhase.RoundLive)
                {
                    if (liveSeconds > 0f)
                        yield return new WaitForSecondsRealtime(liveSeconds);
                    // The round may have ended for real in the window.
                    if (match.Match != null &&
                        match.Match.Phase == MatchPhase.RoundLive)
                    {
                        MatchTeam winner = winners[Mathf.Min(wins,
                            winners.Length - 1)];
                        match.DebugVerb(winner == MatchTeam.Alpha
                            ? "win-alpha" : "win-bravo");
                    }
                    wins++;
                }
                else if (!match.Match.EndPhaseNow())
                {
                    _errors.Add("match " + index + ": EndPhaseNow " +
                                "refused in " + before);
                    ok = false;
                    break;
                }
                yield return null;
                if (match.Match == null || match.Match.Phase != before)
                    watchdog.Beat(Time.realtimeSinceStartup);
            }
            bool ended = ok && match.Match != null &&
                         match.Match.Phase == MatchPhase.MatchEnd;
            phases.Add(ended ? "MatchEnd" : "NOT-ENDED");
            // MatchPresentation5 hides the stage-2 end panel in the
            // same dispatch and shows Results5, so Ui.EndOpen alone
            // failed every cycle (review 2026-12-17).
            bool resultsOpen = ended && (match.Ui.EndOpen ||
                (match.Presentation5 != null &&
                 match.Presentation5.ResultsOpen));
            int rounds = ended ? match.Match.History.Count : -1;
            string score = ended
                ? match.Match.Score(MatchTeam.Alpha) + ":" +
                  match.Match.Score(MatchTeam.Bravo) : "?";
            string saveLine = match.SaveLine;
            yield return null;
            match.ExitToMenu();
            yield return null;
            yield return null;
            bool menu = systems.Modes.Phase == ModePhase.Menu &&
                        !match.IsActive;
            int historyOnDisk = HistoryCount(match);
            bool cycleOk = ended && resultsOpen && menu;
            _pass &= cycleOk;

            ResourceLedger5 beforeForced = ResourceLedger5.Capture();
            GC.Collect();
            yield return Resources.UnloadUnusedAssets();
            yield return null;
            ResourceLedger5 afterForced = ResourceLedger5.Capture();
            if (ledgerCycle)
            {
                _heapPerCycle.Add(afterForced.GcHeapBytes);
                _objectsPerCycle.Add(afterForced.GameObjects);
                if (_cycles.Length > 0) _cycles.Append(",\n  ");
                _cycles.Append("{\"cycle\": ").Append(index)
                    .Append(", \"ok\": ").Append(cycleOk ? "true" : "false")
                    .Append(", \"score\": \"").Append(score)
                    .Append("\", \"rounds\": ").Append(rounds)
                    .Append(", \"phases\": \"")
                    .Append(string.Join("/", new List<string>(phases)
                        .ToArray()))
                    .Append("\", \"resultsOpen\": ")
                    .Append(resultsOpen ? "true" : "false")
                    .Append(", \"backInMenu\": ")
                    .Append(menu ? "true" : "false")
                    .Append(", \"historyOnDisk\": ").Append(historyOnDisk)
                    .Append(", \"saveLine\": \"")
                    .Append(ProbeArgs5.JsonEscape(saveLine))
                    .Append("\", \"ledgerBeforeForcedGc\": ")
                    .Append(beforeForced.ToJson())
                    .Append(", \"ledgerAfterForcedGc\": ")
                    .Append(afterForced.ToJson()).Append("}");
            }
            else
            {
                bool flowOk = cycleOk && phases.Contains("Halftime") &&
                              sawOvertime && rounds >= 6;
                _pass &= flowOk;
                _flowLine = "ok=" + flowOk + " score=" + score +
                    " rounds=" + rounds + " phases=" +
                    string.Join("/", new List<string>(phases).ToArray()) +
                    " overtime=" + sawOvertime + " resultsOpen=" +
                    resultsOpen + " backInMenu=" + menu +
                    " historyOnDisk=" + historyOnDisk +
                    " (debug force-win per round; halftime, overtime, " +
                    "settlement, save and results are the real paths)";
            }
        }

        private IEnumerator Soak(ProbeArgs5.Systems systems)
        {
            MatchMode match = systems.Match;
            float seconds = Mathf.Max(0f, ProbeArgs5.Float(
                "-stage5SoakSeconds", 20f));
            if (seconds <= 0f)
            {
                _soakLine = "skipped by -stage5SoakSeconds 0";
                yield break;
            }
            Watchdog5 watchdog = new Watchdog5(seconds + 60f);
            watchdog.Arm(Time.realtimeSinceStartup, "soak");
            if (!match.StartMatchWith(new MatchSettings
                {
                    Format = MatchFormat.Short, TeamSize = 5,
                    Seed = 2026121788L, Side = SideChoice.Attack
                }))
            {
                _pass = false;
                _soakLine = "StartMatchWith refused";
                yield break;
            }
            match.DebugVerb("end-phase");
            Vector3[] before = new Vector3[match.Actors.Count];
            for (int i = 0; i < match.Actors.Count; i++)
                before[i] = match.ActorPosition(match.Actors[i]);
            int shots = match.Ai.ShotsFired;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds &&
                   match.Match != null &&
                   match.Match.Phase == MatchPhase.RoundLive)
            {
                if (watchdog.Expired(Time.realtimeSinceStartup)) break;
                yield return null;
            }
            int moved = 0;
            float maxMove = 0f;
            for (int i = 0; i < match.Actors.Count &&
                 i < before.Length; i++)
            {
                if (match.Actors[i].IsHuman) continue;
                float d = Vector3.Distance(before[i],
                    match.ActorPosition(match.Actors[i]));
                maxMove = Mathf.Max(maxMove, d);
                if (d > 0.5f) moved++;
            }
            _soakLine = "realSeconds=" +
                (Time.realtimeSinceStartup - start).ToString("0.0",
                    CultureInfo.InvariantCulture) +
                " phaseAtEnd=" + (match.Match != null
                    ? match.Match.Phase.ToString() : "null") +
                " botsMovedOver0.5m=" + moved + " maxMove=" +
                maxMove.ToString("0.0", CultureInfo.InvariantCulture) +
                " botShots=" + (match.Ai.ShotsFired - shots) +
                " (one unshortened live round, idle human, no debug " +
                "settlement; the round ending early for real is a " +
                "result, not a failure)";
            _pass &= moved > 0;
            match.ExitToMenu();
            yield return null;
        }

        private static int HistoryCount(MatchMode match)
        {
            try
            {
                return File.Exists(match.HistoryPath)
                    ? match.LoadHistory(false).Matches.Count : 0;
            }
            catch (Exception) { return -1; }
        }

        private void Finish(ProbeArgs5.Systems systems, int matches)
        {
            MemoryGrowth5.Verdict heap = MemoryGrowth5.Judge(
                _heapPerCycle, HeapToleranceBytes, 1);
            int objectGrowth = _objectsPerCycle.Count >= 3
                ? _objectsPerCycle[_objectsPerCycle.Count - 1] -
                  _objectsPerCycle[1] : 0;
            bool objectsOk = _objectsPerCycle.Count < 3 ||
                             objectGrowth <= GameObjectTolerance;
            _pass &= heap.Pass && objectsOk && _errors.Count == 0;
            StringBuilder json = new StringBuilder();
            json.Append("{\n \"scenario\": \"stage-5 smoke: ").Append(matches)
                .Append(" isolated shortened matches + halftime/overtime " +
                        "flow + real-time soak\",\n ");
            json.Append(ProbeArgs5.MachineJson()).Append(",\n");
            json.Append(" \"sandbox\": \"")
                .Append(ProbeArgs5.JsonEscape(_root))
                .Append("\", \"historyPath\": \"")
                .Append(ProbeArgs5.JsonEscape(systems.Match.HistoryPath))
                .Append("\",\n");
            json.Append(" \"shortcuts\": \"Custom first-to-3 halves-of-2 " +
                "probe configuration (defaults untouched), timed phases " +
                "ended by debug verb, short real live window per round, " +
                "ForceRoundWin settlement, StartMatchWith instead of " +
                "uGUI clicks (-humanEntryProbe owns the clicks); " +
                "WaitForSecondsRealtime and the 128 Hz simulation are " +
                "not accelerated, no timeScale change\",\n");
            json.Append(" \"ledgerLimits\": \"C# subscriptions n/a (not " +
                "enumerable, no own registry), running coroutines n/a " +
                "(no public enumeration; the probe owns one), pool " +
                "internals private (their objects are in the counts), " +
                "NavMesh built once and cached by DockyardEntry\",\n");
            json.Append(" \"watchdogLimit\": \"catches stuck phases; a " +
                "true main-thread deadlock freezes the watchdog too and " +
                "belongs to the external run timeout\",\n");
            json.Append(" \"cycles\": [\n  ").Append(_cycles)
                .Append("\n ],\n");
            json.Append(" \"heapGrowth\": {\"pass\": ")
                .Append(heap.Pass ? "true" : "false")
                .Append(", \"baselineCycle\": ").Append(heap.BaselineIndex)
                .Append(", \"baselineBytes\": ").Append(heap.BaselineBytes)
                .Append(", \"lastBytes\": ").Append(heap.LastBytes)
                .Append(", \"peakBytes\": ").Append(heap.PeakBytes)
                .Append(", \"growthBytes\": ").Append(heap.GrowthBytes)
                .Append(", \"toleranceBytesEstimate\": ")
                .Append(heap.ToleranceBytes)
                .Append(", \"reason\": \"")
                .Append(ProbeArgs5.JsonEscape(heap.Reason))
                .Append("\"},\n");
            json.Append(" \"gameObjectGrowth\": {\"growth\": ")
                .Append(objectGrowth)
                .Append(", \"toleranceEstimate\": ")
                .Append(GameObjectTolerance)
                .Append(", \"pass\": ").Append(objectsOk ? "true" : "false")
                .Append("},\n");
            json.Append(" \"flow\": \"").Append(ProbeArgs5.JsonEscape(_flowLine))
                .Append("\",\n \"soak\": \"")
                .Append(ProbeArgs5.JsonEscape(_soakLine)).Append("\",\n");
            json.Append(" \"warnings\": ").Append(_warnings)
                .Append(", \"errors\": [");
            for (int i = 0; i < _errors.Count; i++)
            {
                if (i > 0) json.Append(", ");
                json.Append("\"").Append(ProbeArgs5.JsonEscape(_errors[i]))
                    .Append("\"");
            }
            json.Append("],\n \"PASS\": ").Append(_pass ? "true" : "false")
                .Append("\n}\n");
            string written = ProbeArgs5.WriteReport(_root, "smoke5.json",
                json.ToString());
            Debug.Log("[Stage5Smoke] PASS=" + _pass + " errors=" +
                      _errors.Count + " heapGrowth=" + heap.GrowthBytes);
            Application.Quit(written.Length > 0 && _pass
                ? ProbeArgs5.ExitPass : ProbeArgs5.ExitFailed);
        }
    }
}
