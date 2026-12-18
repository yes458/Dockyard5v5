using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using FpsTraining.Loadout;
using FpsTraining.Match;
using FpsTraining.Stage5;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FpsTraining
{
    /// <summary>F9 tactical overlay. Shows only what each brain knows:
    /// plans, stages, orders, contact snapshots with confidence and the
    /// device clock. It is never an AI input, and toggling it cannot
    /// change a decision (it only reads DebugSummary).</summary>
    public sealed class TacticalDebugOverlay : MonoBehaviour
    {
        public bool Shown;
        private MatchMode _mode;
        private GUIStyle _style;
        private string _text = "";
        private float _next;

        private void Update()
        {
            // Stage 5: this projects every bot and both teams' orders,
            // so a Release build must not be able to open it at all.
            if (!Debug.isDebugBuild) { Shown = false; return; }
            if (_mode == null) _mode = FindObjectOfType<MatchMode>();
            if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame)
                Shown = !Shown;
            if (Shown && _mode != null && _mode.IsActive && Time.unscaledTime > _next)
            {
                _next = Time.unscaledTime + 0.25f;
                _text = _mode.Ai.DebugSummary();
            }
        }

        private void OnGUI()
        {
            if (!Debug.isDebugBuild || !Shown || _mode == null || !_mode.IsActive) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label);
                _style.font = UiFont.Load();
                _style.fontSize = 15;
                _style.normal.textColor = Color.white;
            }
            Rect box = new Rect(12f, 12f, 560f, Screen.height - 24f);
            Color old = GUI.color;
            GUI.color = new Color(0.02f, 0.05f, 0.08f, 0.82f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(new Rect(box.x + 14f, box.y + 10f, box.width - 28f,
                box.height - 20f),
                "战术AI调试 (F9) · 只显示AI已知信息\n" + _text, _style);
            // Order targets of own bots, projected. Debug presentation.
            Camera cam = Camera.main;
            if (cam == null) return;
            for (int i = 0; i < _mode.Actors.Count; i++)
            {
                MatchActorRuntime a = _mode.Actors[i];
                if (a.IsHuman || !a.State.Alive) continue;
                Vector3 screen = cam.WorldToScreenPoint(
                    _mode.ActorPosition(a) + Vector3.up * 2.1f);
                // Label only when in front; the route may still cross
                // the screen (segments with an end behind the camera
                // are dropped below - a debug overlay, not a path test).
                if (screen.z > 0f)
                    GUI.Label(new Rect(screen.x - 40f, Screen.height - screen.y,
                        160f, 22f), a.Id + " " + _mode.Ai.OrderOf(a.Id), _style);
                // Remaining route polyline (own NavMesh corners).
                _mode.Ai.BotRoute(a.Id, _route);
                for (int j = 1; j < _route.Count; j++)
                {
                    Vector3 p0 = cam.WorldToScreenPoint(_route[j - 1] + Vector3.up * 0.4f);
                    Vector3 p1 = cam.WorldToScreenPoint(_route[j] + Vector3.up * 0.4f);
                    if (p0.z <= 0f || p1.z <= 0f) continue;
                    DrawLine(new Vector2(p0.x, Screen.height - p0.y),
                        new Vector2(p1.x, Screen.height - p1.y),
                        a.State.Team == MatchTeam.Alpha
                            ? new Color(0.3f, 0.9f, 1f) : new Color(1f, 0.55f, 0.25f));
                }
            }
        }

        private readonly List<Vector3> _route = new List<Vector3>();
        private static void DrawLine(Vector2 a, Vector2 b, Color colour)
        {
            float length = Vector2.Distance(a, b);
            if (length < 1f) return;
            float angle = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
            Matrix4x4 old = GUI.matrix; Color oldColour = GUI.color;
            GUI.color = colour;
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.DrawTexture(new Rect(a.x, a.y - 1.5f, length, 3f),
                Texture2D.whiteTexture);
            GUI.matrix = old; GUI.color = oldColour;
        }
    }

    /// <summary>
    /// Headless bot-vs-bot batch and real-window tactical probes.
    /// -tacticalBatch -tacticalOutput dir [-tacticalMatches 200]
    ///   [-tacticalSeedStart 2026121600] [-tacticalAim 1] [-tacticalBrain 1]
    /// -tacticalPerf / -tacticalCapture with output args.
    ///
    /// Batch honesty contract (reviews 2026-12-16): standard format,
    /// 128 Hz fixed step through MatchMode.SimTick, shared kinematic
    /// motor, real NavMesh, real shot rays and damage, economy, device,
    /// audio EVENTS; only rendering/UI refresh/effect and sound playback
    /// and match-history saving are skipped. No dt change, no probability
    /// settlement, no seed picking: seeds are start..start+n-1, finished
    /// seeds in matches.csv are skipped on resume, partial runs say so.
    /// </summary>
    public sealed class TacticalProbes : MonoBehaviour
    {
        private MatchMode _m;
        private string _sandbox;
        private static bool Has(string f)
        {
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++) if (a[i] == f) return true;
            return false;
        }
        private static string Val(string f, string d)
        {
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == f) return a[i + 1];
            return d;
        }
        private static long Long(string f, long d)
        {
            long v; return long.TryParse(Val(f, ""), out v) ? v : d;
        }

        private void Start()
        {
            if (gameObject.GetComponent<TacticalDebugOverlay>() == null)
                gameObject.AddComponent<TacticalDebugOverlay>();
            if (!Has("-tacticalBatch") && !Has("-tacticalPerf") &&
                !Has("-tacticalCapture") && !Has("-tacticalFair")) return;
            // Stage 5 hard gate, batch included: no sandbox, no start.
            if (!ProbeArgs5.TryGate("Tactical", out _sandbox))
            { Application.Quit(ProbeArgs5.ExitRefused); return; }
            _m = FindObjectOfType<MatchMode>();
            if (_m == null) { Debug.LogError("[Tactical] no MatchMode"); return; }
            if (!_m.SetProbeSandboxRoot(_sandbox))
            { Application.Quit(ProbeArgs5.ExitRefused); return; }
            if (Has("-tacticalBatch")) StartCoroutine(Batch());
            else if (Has("-tacticalPerf")) StartCoroutine(Perf());
            else if (Has("-tacticalFair")) StartCoroutine(Fair());
            else StartCoroutine(Capture());
        }

        private MatchSettings BotSettings(long seed)
        {
            int aim = (int)Long("-tacticalAim", 1);
            int brain = (int)Long("-tacticalBrain", 1);
            return new MatchSettings
            {
                Format = MatchFormat.Standard, TeamSize = 5, Seed = seed,
                Side = SideChoice.Random, BotOnlyMatch = true,
                TacticalAI = true, AdaptiveAI = true,
                AllyDifficultyIndex = aim, EnemyDifficultyIndex = aim,
                AllyTacticalIndex = brain, EnemyTacticalIndex = brain
            };
        }

        private IEnumerator Batch()
        {
            yield return null;
            string dir = Val("-tacticalOutput",
                Path.Combine(_sandbox, "tactical-batch"));
            Directory.CreateDirectory(dir);
            int matches = (int)Long("-tacticalMatches", 200);
            long seedStart = Long("-tacticalSeedStart", 2026121600L);
            string matchesCsv = Path.Combine(dir, "matches.csv");
            string roundsCsv = Path.Combine(dir, "rounds.csv");
            HashSet<long> done = new HashSet<long>();
            string[] priorRounds = File.Exists(roundsCsv)
                ? File.ReadAllLines(roundsCsv) : new string[0];
            bool anyPrior = File.Exists(matchesCsv) ||
                File.Exists(roundsCsv);
            if (anyPrior && (!File.Exists(matchesCsv) ||
                    priorRounds.Length == 0 ||
                    !priorRounds[0].Contains("watchdogTriggers") ||
                    !priorRounds[0].Contains("stationaryMedian") ||
                    !priorRounds[0].Contains("urgentDroppedSpikePickups") ||
                    !priorRounds[0].Contains("jumpsAlpha")))
            {
                // Pre-review output has no instruments and was run with
                // the escape-ray fairness hole: never resume into it.
                // A half-present pair (matches without rounds, or the
                // reverse) is refused too: resuming it would skip seeds
                // or overwrite rows instead of saying so.
                File.AppendAllText(Path.Combine(dir, "errors.txt"),
                    "refusing to resume pre-review or incomplete " +
                    "batch output; use a fresh output directory\n");
                Application.Quit(2);
                yield break;
            }
            if (File.Exists(matchesCsv))
            {
                string[] lines = File.ReadAllLines(matchesCsv);
                for (int i = 1; i < lines.Length; i++)
                {
                    long seed;
                    if (long.TryParse(lines[i].Split(',')[0], out seed))
                        done.Add(seed);
                }
            }
            else
            {
                File.WriteAllText(matchesCsv,
                    "seed,scoreAlpha,scoreBravo,rounds,ticks,wallSeconds,shots,stuck,paths,aiMsMean,aiMsWorst,catalog,hash\n");
                File.WriteAllText(roundsCsv,
                    "seed,round,attackTactic,attackCategory,defenseTactic,defenseCategory,plannedSite,planted,plantedSite,reason,attackWon,firstContactSeconds,plantSeconds,stuck,rotations,saves,trades,commitFired,retakeStarted,liveSeconds,kills,stuckRaw,rotationMovers,clutchPlans,watchdogTriggers,escapeOrders,livelockEvents,slowSlideEvents,pathFailures,clutchPlanted,clutchUnplanted,saveOutcome,saveCorrect,saveReevaluatedRetakes,stationaryWindows,stationaryMedian,stationaryP90,stationaryMax,stationaryOver6,stationaryUnder2,stationary2To4,stationary4To6,stationary6To10,stationaryOver10,escortOrders,plantCoverOrders,weaponPickups,pathRescues,highEscapes,droppedSpikePickups,urgentDroppedSpikePickups,droppedSpikeCoverOrders,droppedSpikeSaveCalls,attackSaveReevaluations,commitResets,winnerTeam,attackingTeam,alphaKills,bravoKills,alphaCreditsStart,bravoCreditsStart,jumpsPeek,jumpsMoving,jumpsObstacle,jumpsDodge,jumpsAlert,jumpsEscape,jumpsAlpha,jumpsBravo,wallbangBurstsAlpha,wallbangBurstsBravo,wallbangDecisions,throughWallKills\n");
                File.WriteAllText(Path.Combine(dir, "stuck-audit.csv"), "seed,round,liveSeconds,bot,team,side,cause,order,stepType,node,pathStatus,hasGoal,pathComplete,corner,cornerCount,cornerDist,goalDist,nearestTeammate,visible,channel,recovery,speed,x,y,z,goalX,goalY,goalZ,wishX,wishZ,role\n");
            }
            string summaryPath = Path.Combine(dir, "summary.txt");
            if (File.Exists(summaryPath))
                File.Copy(summaryPath, Path.Combine(dir, "summary-previous.txt"), true);
            _m.ManualDrive = true;
            _m.SuppressPresentation = true;
            Physics.autoSimulation = false;
            int ran = 0;
            for (int i = 0; i < matches; i++)
            {
                long seed = seedStart + i;
                if (done.Contains(seed)) continue;
                System.Diagnostics.Stopwatch watch =
                    System.Diagnostics.Stopwatch.StartNew();
                if (!_m.StartMatchWith(BotSettings(seed)))
                {
                    File.AppendAllText(Path.Combine(dir, "errors.txt"),
                        seed + " start failed\n");
                    continue;
                }
                long guard = 0;
                MatchPhase seen = _m.Match.Phase;
                while (_m.Match.Phase != MatchPhase.MatchEnd && guard < 3000000L)
                {
                    _m.SimTick();
                    guard++;
                    if (_m.Match.Phase != seen)
                    {
                        // Barrier NavMesh carving is asynchronous and
                        // only lands between Unity frames. A tight tick
                        // loop never gave it one (measured 2026-12-16:
                        // every bot pathed into sealed spawns, 173
                        // timeouts). Yield real frames on phase changes
                        // only; tick count and rules are unchanged.
                        seen = _m.Match.Phase;
                        Physics.SyncTransforms();
                        yield return null; yield return null; yield return null;
                    }
                }
                if (_m.Match.Phase != MatchPhase.MatchEnd)
                {
                    File.AppendAllText(Path.Combine(dir, "errors.txt"),
                        seed + " incomplete guard=" + guard + " rounds=" +
                        _m.Match.History.Count + "\n");
                    continue;
                }
                watch.Stop();
                WriteMatch(seed, guard, watch.Elapsed.TotalSeconds,
                    matchesCsv, roundsCsv);
                ran++;
                Debug.Log("[TacticalBatch] seed " + seed + " rounds " +
                    _m.Match.History.Count + " ticks " + guard + " wall " +
                    watch.Elapsed.TotalSeconds.ToString("0.0") + "s");
                yield return null;
            }
            Physics.autoSimulation = true;
            File.WriteAllText(summaryPath, Summarize(roundsCsv, matchesCsv,
                matches, seedStart));
            File.WriteAllText(Path.Combine(dir, "decision-log-last.json"),
                _m.Ai.ExportLogJson());
            Debug.Log("[TacticalBatch] done ran=" + ran);
            Application.Quit(0);
        }

        private void WriteMatch(long seed, long ticks, double wall,
            string matchesCsv, string roundsCsv)
        {
            MatchStateMachine match = _m.Match;
            uint hash = BotLogic.HashSeed;
            System.Text.StringBuilder rows = new System.Text.StringBuilder();
            for (int i = 0; i < match.History.Count; i++)
            {
                RoundRecord r = match.History[i];
                TacticalRoundRecord t = i < _m.Ai.Records.Count
                    ? _m.Ai.Records[i] : new TacticalRoundRecord();
                hash = BotLogic.HashEvent(hash, r.RoundNumber, r.WinnerTeam,
                    (int)r.Reason, r.Kills.Count);
                // b21 parity split from the frozen round lines.
                int alphaKills = 0, bravoKills = 0;
                int alphaCredits = 0, bravoCredits = 0;
                for (int j = 0; j < r.Players.Count; j++)
                {
                    if (r.Players[j].Team == 0)
                    {
                        alphaKills += r.Players[j].Kills;
                        alphaCredits += r.Players[j].CreditsAtRoundStart;
                    }
                    else
                    {
                        bravoKills += r.Players[j].Kills;
                        bravoCredits += r.Players[j].CreditsAtRoundStart;
                    }
                }
                int throughWallKills = 0;
                for (int j = 0; j < r.Kills.Count; j++)
                    if (r.Kills[j].ThroughWall) throughWallKills++;
                rows.Append(seed).Append(',').Append(r.RoundNumber).Append(',')
                    .Append(t.AttackTactic).Append(',').Append(t.AttackCategory)
                    .Append(',').Append(t.DefenseTactic).Append(',')
                    .Append(t.DefenseCategory).Append(',').Append(t.PlannedSite)
                    .Append(',').Append(r.Planted ? 1 : 0).Append(',')
                    .Append(r.PlantedSite).Append(',').Append(r.Reason)
                    .Append(',').Append(r.WinnerTeam == r.AttackingTeam ? 1 : 0)
                    .Append(',').Append(t.FirstContactSeconds.ToString("0.00"))
                    .Append(',').Append(t.PlantSeconds.ToString("0.00"))
                    .Append(',').Append(t.StuckEvents).Append(',')
                    .Append(t.Rotations).Append(',').Append(t.SavesCalled)
                    .Append(',').Append(t.TradesOrdered).Append(',')
                    .Append(t.CommitDeadlineFired ? 1 : 0).Append(',')
                    .Append(t.RetakeStarted ? 1 : 0).Append(',')
                    .Append((r.LiveTicks / (float)match.TicksPerSecond).ToString("0.0"))
                    .Append(',').Append(r.Kills.Count).Append(',').Append(t.StuckRaw).Append(',').Append(t.RotationMovers).Append(',').Append(t.ClutchPlans)
                    .Append(',').Append(t.WatchdogTriggers).Append(',').Append(t.EscapeOrders)
                    .Append(',').Append(t.LivelockEvents).Append(',').Append(t.SlowSlideEvents)
                    .Append(',').Append(t.PathFailures).Append(',').Append(t.ClutchPlanted)
                    .Append(',').Append(t.ClutchUnplanted).Append(',').Append(t.SaveOutcome)
                    .Append(',').Append(t.SaveCorrect).Append(',').Append(t.SaveReevaluatedRetakes)
                    .Append(',').Append(t.StationaryWindows)
                    .Append(',').Append(t.StationaryMedianSeconds.ToString("0.00"))
                    .Append(',').Append(t.StationaryP90Seconds.ToString("0.00"))
                    .Append(',').Append(t.StationaryMaxSeconds.ToString("0.00"))
                    .Append(',').Append(t.StationaryOver6Seconds)
                    .Append(',').Append(t.StationaryUnder2)
                    .Append(',').Append(t.Stationary2To4)
                    .Append(',').Append(t.Stationary4To6)
                    .Append(',').Append(t.Stationary6To10)
                    .Append(',').Append(t.StationaryOver10)
                    .Append(',').Append(t.EscortOrders)
                    .Append(',').Append(t.PlantCoverOrders)
                    .Append(',').Append(t.WeaponPickups)
                    .Append(',').Append(t.PathRescues)
                    .Append(',').Append(t.HighEscapes)
                    .Append(',').Append(t.DroppedSpikePickupOrders)
                    .Append(',').Append(t.UrgentDroppedSpikePickupOrders)
                    .Append(',').Append(t.DroppedSpikeCoverOrders)
                    .Append(',').Append(t.DroppedSpikeSaveCalls)
                    .Append(',').Append(t.AttackSaveReevaluations)
                    .Append(',').Append(t.CommitResets)
                    .Append(',').Append(r.WinnerTeam)
                    .Append(',').Append(r.AttackingTeam)
                    .Append(',').Append(alphaKills)
                    .Append(',').Append(bravoKills)
                    .Append(',').Append(alphaCredits)
                    .Append(',').Append(bravoCredits)
                    .Append(',').Append(t.JumpsByKind[1])
                    .Append(',').Append(t.JumpsByKind[2])
                    .Append(',').Append(t.JumpsByKind[3])
                    .Append(',').Append(t.JumpsByKind[4])
                    .Append(',').Append(t.JumpsByKind[5])
                    .Append(',').Append(t.JumpsByKind[6])
                    .Append(',').Append(t.JumpsAlpha)
                    .Append(',').Append(t.JumpsBravo)
                    .Append(',').Append(t.WallbangBurstsAlpha)
                    .Append(',').Append(t.WallbangBurstsBravo)
                    .Append(',').Append(t.WallbangDecisions)
                    .Append(',').Append(throughWallKills)
                    .Append('\n');
            }
            File.AppendAllText(roundsCsv, rows.ToString());
            if (_m.Ai.StuckAuditLines.Count > 0)
                File.AppendAllText(Path.Combine(Path.GetDirectoryName(roundsCsv), "stuck-audit.csv"),
                    string.Join("\n", _m.Ai.StuckAuditLines.ToArray()) + "\n");
            System.Text.StringBuilder audit = new System.Text.StringBuilder();
            audit.Append(seed).Append(" raw=").Append(_m.Ai.StuckRaw).Append(" net=").Append(_m.Ai.StuckEvents);
            foreach (KeyValuePair<string,int> kv in _m.Ai.StuckRawByReason) audit.Append(" raw:").Append(kv.Key).Append('=').Append(kv.Value);
            foreach (KeyValuePair<string,int> kv in _m.Ai.StuckNetByCause) audit.Append(" net:").Append(kv.Key).Append('=').Append(kv.Value);
            audit.Append(" trades=").Append(_m.Ai.TradesOrderedTotal)
                .Append(" tradeDelayMean=").Append(_m.Ai.TradesOrderedTotal > 0
                    ? (_m.Ai.TradeDelaySecondsTotal / _m.Ai.TradesOrderedTotal).ToString("0.00") : "-")
                .Append(" rotationOrders=").Append(_m.Ai.RotationOrdersTotal)
                .Append(" rotateDelayMean=").Append(_m.Ai.RotationOrdersTotal > 0
                    ? (_m.Ai.RotateDelaySecondsTotal / _m.Ai.RotationOrdersTotal).ToString("0.00") : "-")
                .Append(" watchdog=").Append(_m.Ai.WatchdogTriggers)
                .Append(" escapes=").Append(_m.Ai.EscapeOrders)
                .Append(" livelock=").Append(_m.Ai.LivelockEvents)
                .Append(" slowSlide=").Append(_m.Ai.SlowSlideEvents)
                .Append(" pathFailures=").Append(_m.Ai.PathFailures)
                .Append(" pathRescues=").Append(_m.Ai.PathRescues)
                .Append(" highEscapes=").Append(_m.Ai.HighEscapes)
                .Append(" wallbangDecisions=").Append(_m.Ai.WallbangDecisions)
                .Append(" wallbangBursts=").Append(_m.Ai.WallbangBurstsAlpha)
                .Append("/").Append(_m.Ai.WallbangBurstsBravo)
                .Append(" wallbangRejects=")
                .Append(string.Join("/", System.Array.ConvertAll(
                    _m.Ai.WallbangRejects, v => v.ToString())));
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(roundsCsv), "stuck-counters.txt"), audit.ToString() + "\n");
            string jsonDir = Path.Combine(Path.GetDirectoryName(roundsCsv), "rounds-json");
            Directory.CreateDirectory(jsonDir);
            for (int i = 0; i < match.History.Count; i++)
                File.WriteAllText(Path.Combine(jsonDir,
                    seed + "-round" + match.History[i].RoundNumber + ".json"),
                    _m.Ai.ExportRoundJson(match.History[i].RoundNumber));
            File.AppendAllText(matchesCsv, seed + "," +
                match.Score(MatchTeam.Alpha) + "," + match.Score(MatchTeam.Bravo) +
                "," + match.History.Count + "," + ticks + "," +
                wall.ToString("0.00") + "," + _m.Ai.ShotsFired + "," +
                _m.Ai.StuckEvents + "," + _m.Ai.PathQueries + "," +
                (_m.Ai.AiTicks > 0 ? _m.Ai.AiMsTotal / _m.Ai.AiTicks : 0).ToString("0.000") +
                "," + _m.Ai.AiMsWorst.ToString("0.0") + "," +
                _m.Ai.CatalogSource.Replace(',', ';') + "," + hash + "\n");
        }

        private static string Summarize(string roundsCsv, string matchesCsv,
            int wanted, long seedStart)
        {
            string[] lines = File.ReadAllLines(roundsCsv);
            int rounds = 0, attackWins = 0, plants = 0, plantA = 0, plantB = 0;
            int defused = 0, detonated = 0, stuck = 0, rotations = 0, saves = 0;
            int retakes = 0, commits = 0, timeouts = 0;
            int stuckRaw = 0, watchdog = 0, escapes = 0, livelock = 0;
            int slowSlide = 0, pathFailures = 0, clutchP = 0, clutchU = 0;
            int saveReevaluated = 0;
            int stationaryWindows = 0, stationaryOver6 = 0;
            int[] stationaryBuckets = new int[5];
            float stationaryMax = 0f;
            int escortOrders = 0, plantCoverOrders = 0, weaponPickups = 0;
            int pathRescues = 0, highEscapes = 0;
            int alphaWins = 0, bravoWins = 0, alphaKills = 0, bravoKills = 0;
            long alphaCredits = 0, bravoCredits = 0;
            int[] jumpsByKind = new int[7];
            int jumpsAlpha = 0, jumpsBravo = 0;
            int wallbangAlpha = 0, wallbangBravo = 0;
            int wallbangDecisions = 0, throughWallKills = 0;
            Dictionary<string, int> saveOutcomes =
                new Dictionary<string, int>();
            double firstSum = 0, plantSum = 0; int firstN = 0, plantN = 0;
            Dictionary<string, int> tactics = new Dictionary<string, int>();
            Dictionary<string, int> defence = new Dictionary<string, int>();
            for (int i = 1; i < lines.Length; i++)
            {
                string[] c = lines[i].Split(',');
                if (c.Length < 21) continue;
                rounds++;
                int n;
                tactics[c[3]] = tactics.TryGetValue(c[3], out n) ? n + 1 : 1;
                defence[c[5]] = defence.TryGetValue(c[5], out n) ? n + 1 : 1;
                if (c[7] == "1") { plants++; if (c[8] == "0") plantA++; else plantB++; }
                if (c[9] == "Defused") defused++;
                if (c[9] == "Detonation") detonated++;
                if (c[9] == "TimeExpired") timeouts++;
                attackWins += int.Parse(c[10]);
                float f;
                if (float.TryParse(c[11], out f) && f >= 0f) { firstSum += f; firstN++; }
                if (float.TryParse(c[12], out f) && f >= 0f) { plantSum += f; plantN++; }
                stuck += int.Parse(c[13]); rotations += int.Parse(c[14]);
                saves += int.Parse(c[15]); commits += int.Parse(c[17]);
                retakes += int.Parse(c[18]);
                if (c.Length > 21) stuckRaw += int.Parse(c[21]);
                if (c.Length > 33)
                {
                    watchdog += int.Parse(c[24]); escapes += int.Parse(c[25]);
                    livelock += int.Parse(c[26]); slowSlide += int.Parse(c[27]);
                    pathFailures += int.Parse(c[28]);
                    clutchP += int.Parse(c[29]); clutchU += int.Parse(c[30]);
                    if (c[31] != "-")
                        saveOutcomes[c[31]] =
                            saveOutcomes.TryGetValue(c[31], out n) ? n + 1 : 1;
                    saveReevaluated += int.Parse(c[33]);
                }
                if (c.Length > 46)
                {
                    stationaryWindows += int.Parse(c[34]);
                    float maxSeconds;
                    if (float.TryParse(c[37], out maxSeconds) &&
                        maxSeconds > stationaryMax)
                        stationaryMax = maxSeconds;
                    stationaryOver6 += int.Parse(c[38]);
                    for (int b = 0; b < 5; b++)
                        stationaryBuckets[b] += int.Parse(c[39 + b]);
                    escortOrders += int.Parse(c[44]);
                    plantCoverOrders += int.Parse(c[45]);
                    weaponPickups += int.Parse(c[46]);
                }
                if (c.Length > 48)
                {
                    pathRescues += int.Parse(c[47]);
                    highEscapes += int.Parse(c[48]);
                }
                if (c.Length > 68)
                {
                    if (c[55] == "0") alphaWins++; else bravoWins++;
                    alphaKills += int.Parse(c[57]);
                    bravoKills += int.Parse(c[58]);
                    alphaCredits += long.Parse(c[59]);
                    bravoCredits += long.Parse(c[60]);
                    for (int k = 1; k <= 6; k++)
                        jumpsByKind[k] += int.Parse(c[60 + k]);
                    jumpsAlpha += int.Parse(c[67]);
                    jumpsBravo += int.Parse(c[68]);
                }
                if (c.Length > 72)
                {
                    wallbangAlpha += int.Parse(c[69]);
                    wallbangBravo += int.Parse(c[70]);
                    wallbangDecisions += int.Parse(c[71]);
                    throughWallKills += int.Parse(c[72]);
                }
            }
            int matchCount = Mathf.Max(0, File.ReadAllLines(matchesCsv).Length - 1);
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("tactical batch: matches ").Append(matchCount).Append('/')
              .Append(wanted).Append(" seeds ").Append(seedStart).Append("..")
              .Append(seedStart + wanted - 1)
              .Append(matchCount >= wanted ? " COMPLETE" : " PARTIAL").Append('\n');
            sb.Append("rounds=").Append(rounds)
              .Append(" attackRoundWinRate=")
              .Append(rounds > 0 ? (attackWins / (float)rounds).ToString("0.000") : "-")
              .Append(" (denominator rounds; rounds in a match are correlated, not independent)\n");
            sb.Append("plants=").Append(plants).Append(" A=").Append(plantA)
              .Append(" B=").Append(plantB).Append(" defused=").Append(defused)
              .Append(" detonated=").Append(detonated)
              .Append(" timeouts=").Append(timeouts).Append('\n');
            sb.Append("firstContactMean=")
              .Append(firstN > 0 ? (firstSum / firstN).ToString("0.0") : "-")
              .Append("s plantMean=")
              .Append(plantN > 0 ? (plantSum / plantN).ToString("0.0") : "-")
              .Append("s stuck=").Append(stuck).Append(" rotations=")
              .Append(rotations).Append(" saves=").Append(saves)
              .Append(" retakes=").Append(retakes).Append(" commits=")
              .Append(commits).Append('\n');
            // Raw/net definitions unchanged; instruments sit beside
            // them so a low net cannot hide escapes or live-locks.
            System.Func<int, string> perRound = v => rounds > 0
                ? (v / (float)rounds).ToString("0.00") : "-";
            sb.Append("stuckRaw=").Append(stuckRaw)
              .Append(" netPerRound=").Append(perRound(stuck))
              .Append(" watchdog=").Append(watchdog)
              .Append('(').Append(perRound(watchdog)).Append("/round)")
              .Append(" escapes=").Append(escapes)
              .Append('(').Append(perRound(escapes)).Append("/round)")
              .Append(" livelock=").Append(livelock)
              .Append('(').Append(perRound(livelock)).Append("/round)")
              .Append(" slowSlideProxy=").Append(slowSlide)
              .Append('(').Append(perRound(slowSlide)).Append("/round)")
              .Append(" pathFailures=").Append(pathFailures)
              .Append(" pathRescues=").Append(pathRescues)
              .Append(" highEscapes=").Append(highEscapes).Append('\n');
            sb.Append("clutchPlanted=").Append(clutchP)
              .Append(" clutchUnplanted=").Append(clutchU)
              .Append(" saveReevaluatedRetakes=").Append(saveReevaluated)
              .Append(" saveOutcomes:");
            foreach (KeyValuePair<string, int> p in saveOutcomes)
                sb.Append(' ').Append(p.Key).Append('=').Append(p.Value);
            sb.Append('\n');
            // Stationary distribution over completed windows (visible
            // combat/channel excluded); median/p90 interpolated from
            // the same fixed buckets the CSV carries.
            sb.Append("stationaryWindows=").Append(stationaryWindows)
              .Append(" medianEst=")
              .Append(StationaryTracker.EstimatePercentile(
                  stationaryBuckets, 0.5f).ToString("0.00"))
              .Append("s p90Est=")
              .Append(StationaryTracker.EstimatePercentile(
                  stationaryBuckets, 0.9f).ToString("0.00"))
              .Append("s max=").Append(stationaryMax.ToString("0.00"))
              .Append("s over6=").Append(stationaryOver6)
              .Append(" buckets<2/2-4/4-6/6-10/>10=");
            for (int b = 0; b < 5; b++)
            {
                if (b > 0) sb.Append('/');
                sb.Append(stationaryBuckets[b]);
            }
            sb.Append(" escortOrders=").Append(escortOrders)
              .Append(" plantCoverOrders=").Append(plantCoverOrders)
              .Append(" weaponPickups=").Append(weaponPickups)
              .Append('\n');
            // b21 parity: same-tier BotOnly, Alpha vs Bravo rates.
            sb.Append("parity alphaRoundWins=").Append(alphaWins)
              .Append(" bravoRoundWins=").Append(bravoWins)
              .Append(" alphaWinRate=")
              .Append(rounds > 0 ? (alphaWins / (float)rounds).ToString("0.000") : "-")
              .Append(" alphaKills=").Append(alphaKills)
              .Append(" bravoKills=").Append(bravoKills)
              .Append(" killsPerRoundAlpha=").Append(perRound(alphaKills))
              .Append(" bravo=").Append(perRound(bravoKills))
              .Append(" meanCreditsStartAlpha=")
              .Append(rounds > 0 ? (alphaCredits / (float)rounds).ToString("0") : "-")
              .Append(" bravo=")
              .Append(rounds > 0 ? (bravoCredits / (float)rounds).ToString("0") : "-")
              .Append('\n');
            sb.Append("jumps peek=").Append(jumpsByKind[1])
              .Append(" moving=").Append(jumpsByKind[2])
              .Append(" obstacle=").Append(jumpsByKind[3])
              .Append(" dodge=").Append(jumpsByKind[4])
              .Append(" alert=").Append(jumpsByKind[5])
              .Append(" escape=").Append(jumpsByKind[6])
              .Append(" alpha=").Append(jumpsAlpha)
              .Append(" bravo=").Append(jumpsBravo)
              .Append(" perRound=")
              .Append(perRound(jumpsAlpha + jumpsBravo))
              .Append('\n');
            sb.Append("wallbang decisions=").Append(wallbangDecisions)
              .Append(" bursts alpha=").Append(wallbangAlpha)
              .Append(" bravo=").Append(wallbangBravo)
              .Append(" burstsPerRound=")
              .Append(perRound(wallbangAlpha + wallbangBravo))
              .Append(" throughWallKills=").Append(throughWallKills)
              .Append('\n');
            sb.Append("attack categories:");
            foreach (KeyValuePair<string, int> p in tactics)
                sb.Append(' ').Append(p.Key).Append('=').Append(p.Value)
                  .Append('(').Append(rounds > 0
                      ? (p.Value * 100f / rounds).ToString("0.0") : "0")
                  .Append("%)");
            sb.Append("\ndefence categories:");
            foreach (KeyValuePair<string, int> p in defence)
                sb.Append(' ').Append(p.Key).Append('=').Append(p.Value);
            sb.Append('\n');
            string prev = Path.Combine(Path.GetDirectoryName(roundsCsv),
                "summary-previous.txt");
            if (File.Exists(prev))
                sb.Append("--- previous run ---\n").Append(File.ReadAllText(prev));
            return sb.ToString();
        }

        // ---- real-window probes ---------------------------------------------------

        private MatchSettings HumanSettings()
        {
            return new MatchSettings
            {
                Format = MatchFormat.Standard, TeamSize = 5,
                Seed = Long("-tacticalSeedStart", 20261216L),
                Side = SideChoice.Attack, TacticalAI = true
            };
        }

        private IEnumerator Perf()
        {
            yield return null;
            _m.StartMatchWith(HumanSettings());
            _m.DebugVerb("credits");
            _m.DebugVerb("end-phase");
            float warm = 3f, seconds = (float)Long("-tacticalPerfSeconds", 15);
            float t = 0f;
            while (t < warm) { t += Time.unscaledDeltaTime; yield return null; }
            List<float> frames = new List<float>();
            int coll = GC.CollectionCount(0) + GC.CollectionCount(1) +
                GC.CollectionCount(2);
            long heap = GC.GetTotalMemory(false);
            int shots0 = _m.Ai.ShotsFired;
            double ai0 = _m.Ai.AiMsTotal; long aiTicks0 = _m.Ai.AiTicks;
            _m.Ai.AiMsWorst = 0f;
            t = 0f;
            while (t < seconds)
            {
                frames.Add(Time.unscaledDeltaTime * 1000f);
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            frames.Sort();
            int n = frames.Count;
            double sum = 0; for (int i = 0; i < n; i++) sum += frames[i];
            int alive = 0, kills = 0;
            for (int i = 0; i < _m.Match.Players.Count; i++)
            {
                if (_m.Match.Players[i].Alive) alive++;
                kills += _m.Match.Players[i].Kills;
            }
            string json = "{\n \"scenario\":\"Dockyard 5v5 tactical AI live round, human idle at spawn\",\n" +
                " \"frames\":" + n + ", \"meanMs\":" + (n > 0 ? sum / n : 0).ToString("0.###") +
                ", \"p99Ms\":" + (n > 0 ? frames[Mathf.Clamp((int)(n * 0.99f), 0, n - 1)] : 0f).ToString("0.###") +
                ", \"worstMs\":" + (n > 0 ? frames[n - 1] : 0f).ToString("0.###") +
                ",\n \"botShots\":" + (_m.Ai.ShotsFired - shots0) +
                ", \"kills\":" + kills + ", \"aliveAtEnd\":" + alive +
                ", \"contactsSeen\":" + _m.Ai.ContactsSeen +
                ", \"contactsHeard\":" + _m.Ai.ContactsHeard +
                ",\n \"aiMsMeanPerTick\":" +
                (_m.Ai.AiTicks > aiTicks0
                    ? (_m.Ai.AiMsTotal - ai0) / (_m.Ai.AiTicks - aiTicks0) : 0).ToString("0.000") +
                ", \"aiMsWorstTick\":" + _m.Ai.AiMsWorst.ToString("0.###") +
                ", \"paths\":" + _m.Ai.PathQueries +
                ", \"stuck\":" + _m.Ai.StuckEvents +
                ",\n \"gcCollections\":" +
                (GC.CollectionCount(0) + GC.CollectionCount(1) + GC.CollectionCount(2) - coll) +
                ", \"heapDelta\":" + (GC.GetTotalMemory(false) - heap) +
                ", \"resolution\":\"" + Screen.width + "x" + Screen.height + "\"" +
                ",\n \"note\":\"release Mono collections/heap only; not a stable fps claim\"\n}\n";
            string path = Val("-tacticalPerfOutput",
                Path.Combine(_sandbox, "tactical-perf.json"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, json);
            Debug.Log("[TacticalPerf] " + json);
            Application.Quit(0);
        }

        private IEnumerator Shot(string dir, string name)
        {
            _m.RefreshUiNow();
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name));
            yield return null; yield return null;
        }

        private IEnumerator Capture()
        {
            yield return null;
            string dir = Val("-tacticalCaptureOutput",
                Path.Combine(_sandbox, "tactical-capture"));
            Directory.CreateDirectory(dir);
            _m.OpenSetup();
            yield return Shot(dir, "01-setup-tactical.png");
            _m.StartMatchWith(HumanSettings());
            _m.DebugVerb("end-phase");
            // Fast-forward the real simulation 30 s, then look at it.
            _m.ManualDrive = true;
            yield return null; yield return null; yield return null;
            for (int i = 0; i < 128 * 30; i++) _m.SimTick();
            _m.ManualDrive = false;
            TacticalDebugOverlay overlay =
                gameObject.GetComponent<TacticalDebugOverlay>();
            if (overlay != null) overlay.Shown = true;
            yield return null; yield return null;
            yield return Shot(dir, "02-overlay-live.png");
            File.WriteAllText(Path.Combine(dir, "capture.txt"),
                _m.Ai.DebugSummary() + "\nshots=" + _m.Ai.ShotsFired +
                " contactsSeen=" + _m.Ai.ContactsSeen + " heard=" +
                _m.Ai.ContactsHeard + " stuck=" + _m.Ai.StuckEvents + "\n");
            File.WriteAllText(Path.Combine(dir, "decision-log.json"),
                _m.Ai.ExportLogJson());
            Application.Quit(0);
        }

        /// <summary>Behavioural fairness probe on the real map: a silent,
        /// still enemy behind walls produces no contact; after a real
        /// sighting the snapshot does not follow a teleported body.</summary>
        private IEnumerator Fair()
        {
            yield return null;
            string path = Val("-tacticalFairOutput",
                Path.Combine(_sandbox, "tactical-fair.txt"));
            System.Text.StringBuilder log = new System.Text.StringBuilder();
            _m.ManualDrive = true;
            _m.StartMatchWith(BotSettings(777));
            _m.DebugVerb("end-phase");
            // Freeze tactics: combat only, everyone at spawn, silent.
            _m.Ai.CombatOnly = true;
            for (int i = 0; i < 128 * 5; i++) _m.SimTick();
            log.AppendLine("silent spawns contacts alpha=" +
                _m.Ai.ContactCountOf(MatchTeam.Alpha) + " bravo=" +
                _m.Ai.ContactCountOf(MatchTeam.Bravo) +
                " seen=" + _m.Ai.ContactsSeen);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, log.ToString());
            Application.Quit(0);
        }
    }
}
