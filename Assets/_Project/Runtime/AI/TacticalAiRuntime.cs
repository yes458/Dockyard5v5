using System;
using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using FpsTraining.Stage5;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>Per-round facts the batch simulator and probes read.
    /// Written by the runtime as the round happens, never reconstructed
    /// from hidden state afterwards.</summary>
    [Serializable]
    public sealed class TacticalRoundRecord
    {
        public int Round;
        public string AttackTactic = "";
        public string DefenseTactic = "";
        public string AttackCategory = "";
        public string DefenseCategory = "";
        public int PlannedSite = -1;
        public float FirstContactSeconds = -1f;
        public float PlantSeconds = -1f;
        public int StuckEvents;
        /// <summary>All 3s/0.35m immobile windows, reasonable or not.
        /// StuckEvents (net) is only wants-to-move windows.</summary>
        public int StuckRaw;
        public int Rotations;
        public int RotationMovers;
        public int ClutchPlans;
        public int SavesCalled;
        public int TradesOrdered;
        public bool CommitDeadlineFired;
        public bool RetakeStarted;
        public float RetakeDeviceRemaining = -1f;
        /// <summary>Stuck instruments (review 2026-12-16), beside the
        /// unchanged raw/net definitions: watchdog stalls, escape
        /// orders, live-locks, slow slides, failed path queries.</summary>
        public int WatchdogTriggers;
        public int EscapeOrders;
        public int LivelockEvents;
        public int SlowSlideEvents;
        public int PathFailures;
        /// <summary>Downward-rescue paths and high escapes actually
        /// issued: a bot that needed rescuing is visible in the data,
        /// so a clean stuck count cannot hide routine strandings.</summary>
        public int PathRescues;
        public int HighEscapes;
        /// <summary>Clutch isolations split by phase, so coverage is
        /// read from data instead of claimed.</summary>
        public int ClutchPlanted;
        public int ClutchUnplanted;
        /// <summary>SaveOutcome name, "-" when no plant call happened;
        /// SaveCorrect 1/0 is CorrectSaveCall, -1 = no call.</summary>
        public string SaveOutcome = "-";
        public int SaveCorrect = -1;
        public int SaveReevaluatedRetakes;
        /// <summary>Stationary windows (StationaryTracker: &gt;=0.5 s
        /// inside 0.35 m, visible-combat and channel stillness
        /// excluded). Median/p90 are bucket-interpolated estimates;
        /// buckets are &lt;2 / 2-4 / 4-6 / 6-10 / &gt;10 seconds.</summary>
        public int StationaryWindows;
        public float StationaryMedianSeconds = -1f;
        public float StationaryP90Seconds = -1f;
        public float StationaryMaxSeconds;
        public int StationaryOver6Seconds;
        public int StationaryUnder2;
        public int Stationary2To4;
        public int Stationary4To6;
        public int Stationary6To10;
        public int StationaryOver10;
        /// <summary>Human-carrier support actually issued this round.</summary>
        public int EscortOrders;
        public int PlantCoverOrders;
        public int WeaponPickups;
        /// <summary>b19 dropped-device probe counters: pickup orders
        /// issued (urgent subset), urgent cover orders, unreachable
        /// save calls, attack-save re-evaluations that released the
        /// save, and commit resets from carrier/drop changes.</summary>
        public int DroppedSpikePickupOrders;
        public int UrgentDroppedSpikePickupOrders;
        public int DroppedSpikeCoverOrders;
        public int DroppedSpikeSaveCalls;
        public int AttackSaveReevaluations;
        public int CommitResets;
        /// <summary>b21 bot jumps executed this round by kind
        /// (TacticalLogic.BotJumpKind index 1..6) and by team, so
        /// "bots jump" and team parity are measured, not claimed.</summary>
        public readonly int[] JumpsByKind = new int[7];
        public int JumpsAlpha;
        public int JumpsBravo;
        /// <summary>b22 wallbang bursts the gate approved this
        /// round, by team (decisions audited in the runtime ring).</summary>
        public int WallbangBurstsAlpha;
        public int WallbangBurstsBravo;
        public int WallbangDecisions;
    }

    [Serializable]
    public sealed class TacticalLogEntry
    {
        public long Tick;
        public int Round;
        public string Team = "";
        public string Kind = "";
        public string Detail = "";
    }

    /// <summary>
    /// Stage-4 team brain, three layers. TEAM: one plan per side per
    /// round from the editable catalog (utility + seeded weighted pick,
    /// anti-repeat), commit deadline, rotation confirmation, post-plant
    /// / retake / save calls. SQUAD: slot assignment by carrier, weapon
    /// and personality, synchronised execute offsets, regroup-before-
    /// retake, trade pairing. INDIVIDUAL: IBotOrder execution in
    /// TacticalOrders.cs - NavMesh into the shared KinematicMotor,
    /// pre-aim, reload discipline, snapshot-only combat.
    ///
    /// Information diet (reviews 2026-12-16): own team fully, public
    /// match state (alive counts, score, planted device, own economy,
    /// dropped device for attackers only), and EnemyContacts from
    /// TacticalPerception. Nothing in this file or TacticalOrders.cs
    /// reads an enemy body; a static audit test enforces the symbol
    /// list. Decisions run 9 Hz staggered by slot, movement and aim
    /// 128 Hz, all timing in match ticks (no wall clock), random streams
    /// split per team/bot/purpose from the match seed.
    ///
    /// Role names: the catalog's Carrier is the spec's Planter, Trade
    /// is the second entry; Operator and Aggressor are weapon/plan
    /// driven behaviours layered on Support/Flex seats, not extra seats.
    /// All probabilities and deadlines are design estimates in the
    /// catalog assets.
    /// </summary>
    public sealed partial class TacticalAiRuntime
    {
        public enum TeamStage { Plan, Committed, PostPlant, Retake, Save }

        private sealed class TeamState
        {
            public MatchTeam Team;
            public TeamBlackboard Board;
            public readonly TacticHistory History = new TacticHistory();
            public AIDifficultyPreset Preset;
            public TacticPlan Plan;
            public TacticPlan PhasePlan;
            public TeamStage Stage = TeamStage.Plan;
            public TacticalSite Site = TacticalSite.None;
            public TacticalRandom Rng;
            public int DeathsThisRound;
            public readonly Vector3[] DeathAt = new Vector3[5];
            public readonly long[] DeathTick = new long[5];
            public bool RotatedToA, RotatedToB;
            public int RotateStageA, RotateStageB;
            /// <summary>Rotation orders still owed for the pending
            /// stage: a stage commits only when its orders were
            /// actually accepted, refused bots stay due.</summary>
            public int RotatePendingA, RotatePendingB;
            public int RotatePendingStageA, RotatePendingStageB;
            public long SaveNextCheckTick;
            /// <summary>Bot kept back by RetakeOneSaves, -1 = none.</summary>
            public int SaveBotId = -1;
            public long RotateReadyTick;
            public int RotateSite = -1;
            public bool SaveDecided, SaveCall;
            public bool RetakeSync;
            public long RetakeGoTick = -1;
            public bool PlantedHandled;
            public bool CommitFired;
            /// <summary>b19 carrier/drop tracking: -2 = not seen yet
            /// this round (first sighting is not a change).</summary>
            public int LastCarrierId = -2;
            public bool LastDeviceDropped;
            public long DefuseHeardTick = -100000;
            /// <summary>b22: tick a team bot last HEARD the plant
            /// channel sound (TryHear passed while the channel was
            /// planting - the sound's identity, like a human
            /// recognising it; position still comes from the
            /// listener's error-bearing alert, never the planter).</summary>
            public long PlantHeardTick = -100000;
            public readonly Dictionary<string, float> HumanNodes =
                new Dictionary<string, float>();
            public float LastEvidenceA, LastEvidenceB;
            /// <summary>One execute offset for the whole plan (the
            /// preset sync error), rolled in AssignSlots; bots add
            /// only the small catalog individual spread.</summary>
            public float PlanSyncOffset;
            public string StageNote = "";
            /// <summary>Human-carrier adaptation (2026-12-17): the bot
            /// escorting the human, the second bot sent to plant cover,
            /// and whether execute-phase steps wait for the carrier.</summary>
            public int EscortBotId = -1;
            public int PlantCoverBotId = -1;
            public bool HoldExecuteForHumanCarrier;
            /// <summary>Patch v2: belief map, habit prior, callouts,
            /// adaptive difficulty. Belief eats only delivered
            /// blackboard contacts, own negative evidence and public
            /// state (BeliefMap fairness contract).</summary>
            public BeliefMap Belief;
            public PlayerHabitPrior Habit;
            public readonly CalloutQueue Callouts = new CalloutQueue();
            public readonly AdaptiveDifficultyState Adaptive =
                new AdaptiveDifficultyState();
            public AIDifficultyPreset AuthoredPreset;
            public readonly long[] SeenContactKeys = new long[128];
            public int SeenContactHead;
            public bool PlantedObserved;
            public readonly float[] PriorWeights = new float[64];
        }

        private MatchMode _mode;
        private TacticalCatalog _catalog;
        private readonly TeamState[] _teams = new TeamState[2];
        private readonly List<BotState> _bots = new List<BotState>();
        private readonly TacticalSelector _selector = new TacticalSelector();
        private readonly Dictionary<string, TacticalNode> _nodes =
            new Dictionary<string, TacticalNode>();
        private Func<MatchActorRuntime, Vector3> _positionOf;
        private Func<MatchActorRuntime, float> _yawOf;
        private long _liveStartTick;
        private int _humanShots;
        private bool _humanReloading;
        private bool _footstepHooked;
        private TacticalRoundRecord _record;
        private int _pathBudgetTick = -1;
        private int _pathsThisTick;

        public bool Enabled = true;
        public bool CombatOnly;
        public string CatalogSource = "";
        public readonly List<TacticalRoundRecord> Records =
            new List<TacticalRoundRecord>();
        public readonly List<TacticalLogEntry> Log =
            new List<TacticalLogEntry>();
        public int ShotsFired, SoundsEmitted, PathQueries, StuckEvents;
        public int StuckRaw;
        public readonly Dictionary<string,int> StuckNetByCause=new Dictionary<string,int>();
        public readonly Dictionary<string,int> StuckRawByReason=new Dictionary<string,int>();
        public readonly List<string> StuckAuditLines=new List<string>();
        public int Decisions, ContactsHeard, ContactsSeen;
        public int TradesOrderedTotal; public double TradeDelaySecondsTotal;
        public int RotationOrdersTotal; public double RotateDelaySecondsTotal;
        public int WatchdogTriggers, EscapeOrders, LivelockEvents;
        public int SlowSlideEvents, PathFailures;
        public int PathRescues, HighEscapes;
        /// <summary>b21 executed bot jumps by kind/team (match totals).</summary>
        public readonly int[] JumpsByKind = new int[7];
        public int JumpsAlpha, JumpsBravo;
        /// <summary>b22 wallbang gate totals (match): audited
        /// decisions, approved bursts by team, reject histogram by
        /// WallbangRejectReason. The audit ring is the fairness
        /// record a probe reads; these are the batch instruments.</summary>
        public int WallbangDecisions;
        public int WallbangBurstsAlpha, WallbangBurstsBravo;
        public readonly int[] WallbangRejects = new int[11];
        public readonly WallbangAudit WallbangAuditLog =
            new WallbangAudit();
        public bool LogTruncated;
        public double AiMsTotal;
        public long AiTicks;
        public float AiMsWorst;
        public TacticalCatalog Catalog { get { return _catalog; } }

        /// <summary>Patch v2 player callouts: text events for the
        /// human's own team only, same comm delay/error as the
        /// blackboard. Presentation (HUD feed) subscribes here or
        /// polls PollCallout; rendering is not the brain's job.</summary>
        public event Action<CalloutEvent> CalloutReceived;
        private bool _calloutsEnabled = true;
        public bool CalloutsEnabled
        {
            get { return _calloutsEnabled; }
            set
            {
                _calloutsEnabled = value;
                for (int t = 0; t < 2; t++)
                    if (_teams[t] != null)
                        _teams[t].Callouts.Enabled = value;
            }
        }
        public int CalloutsDelivered { get; private set; }

        public bool PollCallout(out CalloutEvent callout)
        {
            callout = new CalloutEvent();
            if (_teams[0] == null || Match == null ||
                Match.Settings.BotOnlyMatch) return false;
            // Human team is Alpha (MatchMode.HumanTeam).
            return _teams[0].Callouts.Poll(TickNow,
                (int)MatchTeam.Alpha, out callout);
        }

        /// <summary>Debug/probe access to a team's belief (known
        /// information only, by construction).</summary>
        public BeliefMap BeliefOf(MatchTeam team)
        {
            TeamState state = _teams[(int)team];
            return state != null ? state.Belief : null;
        }
        public TacticalRoundRecord CurrentRecord { get { return _record; } }

        /// <summary>b21: one executed bot jump press, counted once at
        /// the motor input so attempts/cooldown suppressions never
        /// inflate the evidence.</summary>
        public void RecordBotJump(TacticalLogic.BotJumpKind kind,
            MatchTeam team)
        {
            int k = (int)kind;
            if (k <= 0 || k >= JumpsByKind.Length) return;
            JumpsByKind[k]++;
            if (team == MatchTeam.Alpha) JumpsAlpha++; else JumpsBravo++;
            if (_record != null)
            {
                _record.JumpsByKind[k]++;
                if (team == MatchTeam.Alpha) _record.JumpsAlpha++;
                else _record.JumpsBravo++;
            }
        }

        /// <summary>b22: one audited wallbang decision, counted for
        /// the batch instruments. The audit ring entry itself is
        /// written by BotWallbangLogic.DecideAudited.</summary>
        public void RecordWallbang(MatchTeam team,
            WallbangDecision decision)
        {
            WallbangDecisions++;
            if (_record != null) _record.WallbangDecisions++;
            if (decision.Fire)
            {
                if (team == MatchTeam.Alpha)
                {
                    WallbangBurstsAlpha++;
                    if (_record != null) _record.WallbangBurstsAlpha++;
                }
                else
                {
                    WallbangBurstsBravo++;
                    if (_record != null) _record.WallbangBurstsBravo++;
                }
            }
            else
            {
                int r = (int)decision.RejectReason;
                if (r >= 0 && r < WallbangRejects.Length)
                    WallbangRejects[r]++;
            }
        }

        private MatchStateMachine Match { get { return _mode.Match; } }
        private int Tps { get { return Match.TicksPerSecond; } }
        private long TickNow { get { return Match.CurrentTick; } }
        private float LiveSeconds
        {
            get { return (TickNow - _liveStartTick) / (float)Tps; }
        }

        public void Bind(MatchMode mode)
        {
            _mode = mode;
            _positionOf = mode.ActorPosition;
            _yawOf = mode.ActorYaw;
            if (_catalog == null)
            {
                _catalog = Resources.Load<TacticalCatalog>(
                    TacticalCatalog.ResourcePath);
                CatalogSource = _catalog != null
                    ? "Resources/" + TacticalCatalog.ResourcePath
                    : "runtime default content (no asset)";
                if (_catalog == null)
                    _catalog = TacticalDefaultContent.CreateRuntimeCatalog();
            }
            if (!_footstepHooked && mode.Motor != null)
            {
                mode.Motor.Footstep += OnHumanFootstep;
                _footstepHooked = true;
            }
        }

        public void OnMatchStart()
        {
            Records.Clear();
            Log.Clear();
            ShotsFired = SoundsEmitted = PathQueries = StuckEvents = 0;
            StuckRaw=0; StuckNetByCause.Clear(); StuckRawByReason.Clear(); StuckAuditLines.Clear();
            Decisions = ContactsHeard = ContactsSeen = 0;
            TradesOrderedTotal = 0; TradeDelaySecondsTotal = 0;
            RotationOrdersTotal = 0; RotateDelaySecondsTotal = 0;
            WatchdogTriggers = EscapeOrders = LivelockEvents = 0;
            SlowSlideEvents = PathFailures = 0;
            PathRescues = HighEscapes = 0; LogTruncated = false;
            for (int i = 0; i < JumpsByKind.Length; i++) JumpsByKind[i] = 0;
            JumpsAlpha = JumpsBravo = 0;
            WallbangDecisions = 0;
            WallbangBurstsAlpha = WallbangBurstsBravo = 0;
            for (int i = 0; i < WallbangRejects.Length; i++)
                WallbangRejects[i] = 0;
            WallbangAuditLog.Clear();
            AiMsTotal = 0; AiTicks = 0; AiMsWorst = 0f;
            _record = null;
            _humanShots = _mode.Weapons != null
                ? _mode.Weapons.ShotSequence : 0;
            _nodes.Clear();
            if (_mode.Map != null)
                for (int i = 0; i < _mode.Map.Nodes.Count; i++)
                    _nodes[_mode.Map.Nodes[i].Id] = _mode.Map.Nodes[i];
            CalloutsDelivered = 0;
            for (int t = 0; t < 2; t++)
            {
                int index = t == 0 ? Match.Settings.AllyTacticalIndex
                    : Match.Settings.EnemyTacticalIndex;
                // Tactical index 0..5 (Master/Apex = 4/5); settings
                // clamp widening is a wiring item, lookup is ready.
                AIDifficultyPreset authored =
                    _catalog.PresetForTacticalIndex(index);
                if (_teams[t] != null && _teams[t].Preset != null &&
                    _teams[t].Preset != _teams[t].AuthoredPreset)
                    UnityEngine.Object.Destroy(_teams[t].Preset);
                TeamState state = new TeamState
                {
                    Team = (MatchTeam)t,
                    Board = new TeamBlackboard(Tps,
                        _catalog.ContactHalfLifeSeconds,
                        _catalog.ContactMinConfidence),
                    // Clone so adaptive difficulty can nudge this
                    // team without mutating the catalog asset.
                    Preset = authored != null
                        ? authored.CloneRuntime() : null,
                    AuthoredPreset = authored,
                    Rng = new TacticalRandom(Match.Settings.Seed)
                        .Fork(1000 + t)
                };
                Vector3 offset = _mode.Map != null
                    ? _mode.Map.Offset : Vector3.zero;
                state.Belief = BeliefMap.ForDockyard(offset,
                    _catalog.Analysis);
                state.Belief.DiffusionPerSecond =
                    _catalog.BeliefDiffusionPerSecond;
                state.Belief.PriorRegrowthPerSecond =
                    _catalog.BeliefPriorRegrowthPerSecond;
                state.Habit = new PlayerHabitPrior(
                    DockyardLayout.Nodes.Length);
                state.Habit.Enabled = Match.Settings.AdaptiveAI;
                state.Callouts.Enabled = _calloutsEnabled &&
                    _catalog.CalloutsEnabledByDefault;
                state.Callouts.CooldownTicks = (long)Mathf.Round(
                    _catalog.CalloutCooldownSeconds * Tps);
                // Adaptive difficulty opt-in, default off (catalog).
                state.Adaptive.Reset(_catalog.AdaptiveDifficultyEnabled);
                _teams[t] = state;
            }
            _bots.Clear();
        }

        public void OnRoundSetup()
        {
            for (int t = 0; t < 2; t++)
            {
                if (_teams[t] == null) continue;
                _teams[t].Board.Clear();
                _teams[t].Plan = null;
                _teams[t].PhasePlan = null;
                _teams[t].Stage = TeamStage.Plan;
                _teams[t].Site = TacticalSite.None;
                _teams[t].DeathsThisRound = 0;
                _teams[t].RotatedToA = _teams[t].RotatedToB = false;
                _teams[t].RotateStageA = _teams[t].RotateStageB = 0;
                _teams[t].RotatePendingA = _teams[t].RotatePendingB = 0;
                _teams[t].RotatePendingStageA =
                    _teams[t].RotatePendingStageB = 0;
                _teams[t].SaveNextCheckTick = 0;
                _teams[t].SaveBotId = -1;
                _teams[t].RotateSite = -1;
                _teams[t].SaveDecided = _teams[t].SaveCall = false;
                _teams[t].PlantedHandled = false;
                _teams[t].CommitFired = false;
                _teams[t].LastCarrierId = -2;
                _teams[t].LastDeviceDropped = false;
                _teams[t].RetakeGoTick = -1;
                _teams[t].DefuseHeardTick = -100000;
                _teams[t].PlantHeardTick = -100000;
                _teams[t].StageNote = "";
                _teams[t].EscortBotId = -1;
                _teams[t].PlantCoverBotId = -1;
                _teams[t].HoldExecuteForHumanCarrier = false;
                TeamState state = _teams[t];
                state.Callouts.Clear();
                state.PlantedObserved = false;
                state.SeenContactHead = 0;
                for (int i = 0; i < state.SeenContactKeys.Length; i++)
                    state.SeenContactKeys[i] = 0;
                if (state.Habit != null)
                {
                    state.Habit.Enabled = Match.Settings.AdaptiveAI;
                    state.Habit.WriteWeights(state.PriorWeights);
                }
                if (state.Belief != null)
                    state.Belief.ResetRound(Match.Settings.TeamSize,
                        state.PriorWeights, TickNow);
            }
            SyncBotStates(true);
        }

        public void OnLive()
        {
            _liveStartTick = TickNow;
            SyncBotStates(false);
            _record = new TacticalRoundRecord { Round = Match.RoundNumber };
            Records.Add(_record);
            if (CombatOnly) return;
            for (int t = 0; t < 2; t++) PickRoundPlan(_teams[t]);
        }

        public void OnRoundEnded(RoundRecord round)
        {
            if (round == null) return;
            for (int i = 0; i < _bots.Count; i++)
                FlushStationary(_bots[i]);
            for (int t = 0; t < 2; t++)
            {
                TeamState team = _teams[t];
                if (team == null) continue;
                bool won = round.WinnerTeam == t;
                if (team.Habit != null) team.Habit.DecayRound();
                if (team.Adaptive.Enabled)
                {
                    int margin = AliveOf(team.Team) -
                        AliveOf(MatchSides.Other(team.Team));
                    team.Adaptive.ObserveRound(won, margin);
                    team.Adaptive.ApplyTo(team.AuthoredPreset, team.Preset);
                }
                if (team.Plan == null) continue;
                team.History.MarkResult(team.Plan.Side, TacticPhase.Round, won);
                if (team.PhasePlan != null)
                    team.History.MarkResult(team.PhasePlan.Side,
                        team.PhasePlan.Phase, won);
            }
        }

        // ---- belief map / callouts (patch v2) --------------------------

        private static long ContactKey(EnemyContact c)
        {
            // Dedup delivered contacts across decision ticks without
            // allocating: quantised position + tick + source + reporter.
            long x = (long)Mathf.Round(c.Position.x * 2f) + 512;
            long z = (long)Mathf.Round(c.Position.z * 2f) + 512;
            return (c.Tick << 24) ^ (x << 12) ^ z ^
                   ((long)(int)c.Source << 4) ^
                   (long)(c.ReporterSlot + 16);
        }

        private bool SeenContact(TeamState team, long key)
        {
            for (int i = 0; i < team.SeenContactKeys.Length; i++)
                if (team.SeenContactKeys[i] == key) return true;
            team.SeenContactKeys[team.SeenContactHead] = key;
            team.SeenContactHead =
                (team.SeenContactHead + 1) % team.SeenContactKeys.Length;
            return false;
        }

        /// <summary>Decision-rate (8-10 Hz) belief step for one team:
        /// ingest newly DELIVERED blackboard contacts (comm delay
        /// already paid), own-bot negative evidence, public planted/
        /// alive state, then diffuse. Callouts are enqueued with
        /// deliver tick = observed + comm delay, identical to the
        /// blackboard, and only ever released to the human's team.</summary>
        private void BeliefTick(TeamState team)
        {
            if (team == null || team.Belief == null) return;
            float dt = 1f / Mathf.Max(1f, _catalog.DecisionHz);
            float comm = team.Preset != null
                ? team.Preset.CommDelaySeconds : 0.9f;
            for (int i = 0; i < team.Board.ContactCount; i++)
            {
                EnemyContact contact = team.Board.GetContact(i);
                if (SeenContact(team, ContactKey(contact))) continue;
                float confidence =
                    team.Board.ConfidenceAt(contact, TickNow);
                team.Belief.ObserveDelivered(contact, confidence,
                    TickNow);
                int node = team.Belief.NearestNode(contact.Position);
                MapRegion region = node >= 0
                    ? (MapRegion)team.Belief.NodeRegion(node)
                    : MapRegion.Mid;
                int count = team.Board.CountNear(contact.Position,
                    _catalog.IndependentContactRadiusMetres * 2f, TickNow);
                team.Callouts.Enqueue((int)team.Team, region,
                    CalloutQueue.KindFor(contact.Source), count,
                    contact.Tick,
                    contact.Tick + (long)Mathf.Round(comm * Tps),
                    contact.ReporterSlot, confidence);
            }
            // Negative evidence: own bots' look cones, only when the
            // sensor sees nobody. Strength is a per-second rate so
            // decision-rate repetition cannot zero a node in a frame.
            float clearP = team.Preset != null
                ? team.Preset.ClearCheckProbability : 0.7f;
            float strength = 1f - Mathf.Exp(
                -_catalog.BeliefNegativeStrength * clearP * dt * 4f);
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState bot = _bots[i];
                if (!bot.Actor.State.Alive ||
                    bot.Actor.State.Team != team.Team ||
                    bot.Sensor.Current.Visible) continue;
                team.Belief.ObserveNegative(_positionOf(bot.Actor),
                    _yawOf(bot.Actor), 100f, 20f, strength, TickNow,
                    bot.SlotIndex);
            }
            SpikeController spike = _mode.Spike.Controller;
            if (spike != null && spike.Phase == SpikePhase.Planted &&
                !team.PlantedObserved)
            {
                team.PlantedObserved = true;
                team.Belief.ObservePublicPlanted(spike.DevicePosition,
                    TickNow);
                int node = team.Belief.NearestNode(spike.DevicePosition);
                team.Callouts.Enqueue((int)team.Team,
                    node >= 0 ? (MapRegion)team.Belief.NodeRegion(node)
                        : MapRegion.Mid,
                    CalloutKind.Planted, 1, TickNow, TickNow, -1, 1f);
            }
            team.Belief.SetAliveEnemies(
                AliveOf(MatchSides.Other(team.Team)), TickNow);
            team.Belief.Tick(dt, TickNow);
            // Release due callouts to the human's team only.
            if (team.Team == MatchTeam.Alpha &&
                !Match.Settings.BotOnlyMatch && CalloutReceived != null)
            {
                CalloutEvent callout;
                while (team.Callouts.Poll(TickNow, (int)MatchTeam.Alpha,
                           out callout))
                {
                    CalloutsDelivered++;
                    CalloutReceived(callout);
                }
            }
        }

        // ---- team planning ------------------------------------------------

        private MatchSide SideOf(TeamState team)
        {
            for (int i = 0; i < Match.Players.Count; i++)
                if (Match.Players[i].Team == team.Team)
                    return Match.Players[i].Side;
            return MatchSide.Attack;
        }

        private BuyStrategy EconomyOf(TeamState team)
        {
            for (int i = 0; i < Match.LastBuyPlans.Count; i++)
                if (Match.LastBuyPlans[i].Team == team.Team)
                    return Match.LastBuyPlans[i].Strategy;
            return BuyStrategy.FullBuy;
        }

        private int AliveOf(MatchTeam team)
        {
            int n = 0;
            for (int i = 0; i < Match.Players.Count; i++)
                if (Match.Players[i].Team == team && Match.Players[i].Alive) n++;
            return n;
        }

        private void PickRoundPlan(TeamState team)
        {
            MatchSide side = SideOf(team);
            TacticSelectionContext c = TacticSelectionContext.RoundStart(
                side, EconomyOf(team), Match.RoundNumber);
            c.RoundsPerHalf = Match.Format.RoundsPerHalf;
            c.ScoreDifference = Match.Score(team.Team) -
                Match.Score(MatchSides.Other(team.Team));
            c.LossStreak = Match.LossStreak(team.Team);
            c.AvailablePlayers = AliveOf(team.Team);
            c.EnemyAlive = AliveOf(MatchSides.Other(team.Team));
            c.TeamSize = Match.Settings.TeamSize;
            c.IsPistolRound = Match.IsPistolRound;
            c.IsLastRoundOfHalf = IsLastRoundOfHalf();
            float agg = 0f, pat = 0f, ind = 0f; int n = 0;
            for (int i = 0; i < _bots.Count; i++)
                if (_bots[i].Actor.State.Team == team.Team &&
                    _bots[i].Personality != null)
                {
                    agg += _bots[i].Personality.Aggression;
                    pat += _bots[i].Personality.Patience;
                    ind += _bots[i].Personality.Independence;
                    n++;
                }
            if (n > 0)
            {
                c.TeamAggression = agg / n;
                c.TeamPatience = pat / n;
                c.TeamIndependence = ind / n;
            }
            if (Match.Settings.AdaptiveAI)
            {
                // Human seen anchoring a site pushes attackers away from
                // it and pulls defenders toward it. Seen nodes only.
                float a = HumanWeight(team, MapRegion.SiteA);
                float b = HumanWeight(team, MapRegion.SiteB);
                float sign = side == MatchSide.Attack ? -1f : 1f;
                c.SiteABias = Mathf.Clamp(sign * a * 0.25f, -1f, 1f);
                c.SiteBBias = Mathf.Clamp(sign * b * 0.25f, -1f, 1f);
            }
            TacticalRandom rng = team.Rng.Fork(Match.RoundNumber * 31L +
                (side == MatchSide.Attack ? 1 : 2));
            team.Plan = _selector.Select(_catalog.Plans, c, team.History, rng);
            if (team.Plan == null) return;
            team.History.Record(team.Plan);
            team.Site = team.Plan.Site;
            AssignSlots(team, team.Plan);
            if (_record != null)
            {
                if (side == MatchSide.Attack)
                {
                    _record.AttackTactic = team.Plan.Id;
                    _record.AttackCategory = team.Plan.Category.ToString();
                    _record.PlannedSite = (int)team.Plan.Site;
                }
                else
                {
                    _record.DefenseTactic = team.Plan.Id;
                    _record.DefenseCategory = team.Plan.Category.ToString();
                }
            }
            AddLog(team, "plan", team.Plan.Id + " site=" + team.Plan.Site +
                " eco=" + c.Economy + " alive=" + c.AvailablePlayers);
        }

        private float HumanWeight(TeamState team, MapRegion region)
        {
            float total = 0f;
            foreach (KeyValuePair<string, float> pair in team.HumanNodes)
            {
                TacticalNode node;
                if (_nodes.TryGetValue(pair.Key, out node) &&
                    node.Region == region) total += pair.Value;
            }
            return total;
        }

        private bool IsLastRoundOfHalf()
        {
            int per = Match.Format.RoundsPerHalf;
            return !Match.IsOvertime &&
                (Match.RoundNumber == per || Match.RoundNumber == per * 2);
        }

        /// <summary>Squad layer: carrier to the carrier seat, then
        /// greedy by role preference, weapon and temperament. The human
        /// takes no seat; bots fill the rest, low slots first.</summary>
        private void AssignSlots(TeamState team, TacticPlan plan)
        {
            // Team-shared execute timing: the preset sync error moves
            // the whole execute, it does not string five bots out
            // over twice that error. Forked, so no other roll moves.
            team.PlanSyncOffset = TacticalLogic.SyncOffsetSeconds(
                team.Preset, team.Rng.Fork(Match.RoundNumber * 131L +
                    (int)plan.Phase * 1009L + (int)team.Team));
            List<BotState> mine = new List<BotState>();
            for (int i = 0; i < _bots.Count; i++)
                if (_bots[i].Actor.State.Team == team.Team &&
                    _bots[i].Actor.State.Alive) mine.Add(_bots[i]);
            List<TacticalRoleSlot> slots =
                new List<TacticalRoleSlot>(plan.Roles);
            slots.Sort((x, y) => x.SlotIndex.CompareTo(y.SlotIndex));
            int carrierId = _mode.Spike.Controller != null
                ? _mode.Spike.Controller.CarrierPlayerId : -1;
            BotState carrier = null;
            TacticalRoleSlot carrierSlot = null;
            for (int i = 0; i < mine.Count; i++)
                if (mine[i].Actor.Id == carrierId) carrier = mine[i];
            for (int i = 0; i < slots.Count; i++)
                if (slots[i].CarriesSpike || slots[i].Role == BotRole.Carrier)
                    carrierSlot = slots[i];
            if (carrier != null && carrierSlot != null)
            {
                Seat(carrier, carrierSlot, plan);
                mine.Remove(carrier);
                slots.Remove(carrierSlot);
            }
            else if (carrierSlot != null && plan.Side == MatchSide.Attack &&
                     carrierId >= 0)
                slots.Remove(carrierSlot); // the human carries; no fake planter
            while (mine.Count > 0 && slots.Count > 0)
            {
                TacticalRoleSlot slot = slots[0];
                BotState best = mine[0];
                float bestScore = float.MinValue;
                for (int i = 0; i < mine.Count; i++)
                {
                    float score = SeatScore(mine[i], slot);
                    if (score > bestScore) { bestScore = score; best = mine[i]; }
                }
                Seat(best, slot, plan);
                mine.Remove(best);
                slots.RemoveAt(0);
            }
            for (int i = 0; i < mine.Count; i++)
                Seat(mine[i], null, plan);
        }

        private float SeatScore(BotState bot, TacticalRoleSlot slot)
        {
            BotPersonality p = bot.Personality;
            float score = bot.Rng.NextFloat() * 0.3f;
            if (p == null) return score;
            if (p.PreferredRole == slot.Role) score += 1f;
            string weapon = bot.Actor.State.BestWeaponId;
            bool operatorGun = weapon == ItemIds.Operator;
            switch (slot.Role)
            {
                case BotRole.Entry:
                case BotRole.Trade:
                    score += p.Aggression - (operatorGun ? 1.5f : 0f); break;
                case BotRole.Lurker:
                    score += p.Independence + p.Patience * 0.5f; break;
                case BotRole.Anchor:
                    score += p.Patience + (operatorGun ? 0.8f : 0f); break;
                case BotRole.Support:
                case BotRole.Mid:
                    score += operatorGun ? 0.8f : 0f; break;
                case BotRole.Rotator:
                    score += p.Alertness; break;
            }
            return score;
        }

        private void Seat(BotState bot, TacticalRoleSlot slot, TacticPlan plan)
        {
            bot.Slot = slot;
            bot.Plan = plan;
            bot.StepIndex = 0;
            bot.StepStartedTick = TickNow;
            bot.ArrivedTick = -1;
            bot.ResetMicro();
            bot.Stationary.Reset();
            bot.Reactive = null;
            bot.Order.Clear();
            bot.HasGoal = false;
            TeamState ownTeam = _teams[(int)bot.Actor.State.Team];
            float spread = Mathf.Min(
                Mathf.Max(0f, _catalog.ExecuteIndividualSyncSeconds),
                ownTeam.Preset != null ? ownTeam.Preset.SyncErrorSeconds : 3f);
            bot.SyncOffset = ownTeam.PlanSyncOffset +
                bot.Rng.Range(-spread, spread);
            bot.Role = slot != null ? slot.Role : BotRole.Flex;
            bot.Specialist = bot.Actor.State.BestWeaponId == ItemIds.Operator
                ? BotSpecialist.Operator
                : bot.Personality != null && bot.Personality.Aggression >= 0.75f &&
                  (bot.Role == BotRole.Entry || bot.Role == BotRole.Mid ||
                   bot.Role == BotRole.Flex)
                    ? BotSpecialist.Aggressor : BotSpecialist.None;
            if (bot.Specialist == BotSpecialist.Aggressor)
                bot.SyncOffset -= 1.5f; // first through, by temperament
        }

        // ---- sounds and reports ---------------------------------------------

        public void EmitSound(Vector3 at, float radius, ContactSource source,
            int originTeam, bool enemyContact)
        {
            if (!Enabled || Match == null ||
                Match.Phase != MatchPhase.RoundLive) return;
            SoundsEmitted++;
            // Stage 5D: one event layer. The bot dispatch below is the
            // authoritative handler - same code, same numbers, run
            // first and synchronously - and presentation subscribers
            // only ever see the event afterwards. Voice stealing,
            // volume and occlusion presentation cannot reach hearing:
            // they do not exist on AudioGameEvent5.
            if (_dispatchSound == null) _dispatchSound = DispatchSound;
            AudioEventBus5.Publish(new AudioGameEvent5
            {
                Position = at, RadiusMetres = radius, Source = source,
                OriginTeam = originTeam, EnemyContact = enemyContact
            }, _dispatchSound);
        }

        private Action<AudioGameEvent5> _dispatchSound;

        private void DispatchSound(AudioGameEvent5 e)
        {
            ContactSource source = e.Source;
            int originTeam = e.OriginTeam;
            bool enemyContact = e.EnemyContact;
            TacticalSound sound = new TacticalSound
            {
                Position = e.Position, RadiusMetres = e.RadiusMetres,
                Source = source, OriginTeam = originTeam,
                EnemyContact = enemyContact
            };
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState bot = _bots[i];
                if (!bot.Actor.State.Alive) continue;
                int team = (int)bot.Actor.State.Team;
                if (originTeam >= 0 && team == originTeam) continue;
                EnemyContact contact;
                if (!bot.Sensor.TryHear(_positionOf(bot.Actor), sound,
                        TickNow, Tps, _catalog.SoundPositionErrorFraction,
                        _catalog.ConfidenceFor(source), bot.SlotIndex,
                        bot.PerceptionRng, out contact))
                    continue;
                bot.AlertAt = contact.Position;
                bot.AlertTick = TickNow;
                bot.AlertSource = source;
                if (source == ContactSource.AudioDefuse)
                    _teams[team].DefuseHeardTick = TickNow;
                if (source == ContactSource.AudioSpike &&
                    _mode.Spike.Controller != null &&
                    _mode.Spike.Controller.ActiveChannel ==
                        SpikeChannel.Plant)
                    _teams[team].PlantHeardTick = TickNow;
                if (!enemyContact) continue;
                ContactsHeard++;
                _teams[team].Board.Report(contact,
                    _teams[team].Preset != null
                        ? _teams[team].Preset.CommDelaySeconds : 0.9f);
                // Patch v2 reload punish: the reload arrived through
                // this same EmitSound -> TryHear chain; high tiers
                // swing on it, low tiers hold. Own alert position
                // only (error already inside the contact).
                if (source == ContactSource.AudioReload && !CombatOnly)
                {
                    TeamState own = _teams[team];
                    float dist = Vector3.Distance(
                        _positionOf(bot.Actor), contact.Position);
                    float delay = PreAimLogic.ReloadPunishDelay(
                        own.Preset, dist, bot.Rng.NextFloat());
                    bool busy = bot.Reactive != null &&
                        (bot.Reactive.Kind == BotOrderKind.Defuse ||
                         bot.Reactive.Kind == BotOrderKind.Plant ||
                         bot.Reactive.Kind == BotOrderKind.Save ||
                         bot.Reactive.Kind ==
                             BotOrderKind.ClutchIsolate ||
                         bot.Reactive.Priority >= 62);
                    if (delay >= 0f && !busy &&
                        !bot.Sensor.Current.Visible)
                        SetReactive(bot, BotOrderKind.Investigate,
                            contact.Position, TacticalMovementMode.Run,
                            62, TickNow + Tps * 6, "",
                            (long)(delay * Tps));
                }
            }
        }

        private void OnHumanFootstep(FootstepEvent step)
        {
            if (_mode == null || !_mode.IsActive || Match == null ||
                Match.Settings.BotOnlyMatch) return;
            // The motor only raises this for running steps and audible
            // landings: quiet movement is silent by construction.
            EmitSound(step.Position, 20f, ContactSource.AudioFootstep,
                (int)MatchTeam.Alpha, true);
        }

        /// <summary>Victim-side only: bullet direction with error, an
        /// estimated distance, never the shooter's position.</summary>
        public void OnDamage(ActorDamageRequest r)
        {
            BotState bot = BotById(r.VictimId);
            if (bot == null || r.Direction.sqrMagnitude < 0.001f ||
                r.AttackerId < 0) return;
            Vector3 own = _positionOf(bot.Actor);
            Vector3 back = -r.Direction; back.y = 0f;
            if (back.sqrMagnitude < 0.001f) return;
            back.Normalize();
            float yaw = Mathf.Atan2(back.x, back.z) * Mathf.Rad2Deg +
                bot.PerceptionRng.Range(-12f, 12f);
            // Generic guessed range only: the bullet's true travel
            // distance is settlement knowledge and must not leak.
            float distance = bot.PerceptionRng.Range(8f, 24f);
            Vector3 at = own + new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad), 0f,
                Mathf.Cos(yaw * Mathf.Deg2Rad)) * distance;
            bot.AlertAt = at;
            bot.AlertTick = TickNow;
            bot.AlertSource = ContactSource.DamageDirection;
            TeamState team = _teams[(int)bot.Actor.State.Team];
            team.Board.Report(new EnemyContact(at, Vector3.zero, TickNow,
                _catalog.DamageDirectionConfidence,
                ContactSource.DamageDirection, bot.SlotIndex),
                team.Preset != null ? team.Preset.CommDelaySeconds : 0.9f);
        }

        public void OnDeath(KillFeedEntry kill)
        {
            PlayerState victim = Match.PlayerById(kill.VictimId);
            if (victim == null) return;
            MatchActorRuntime actor = _mode.ActorById(kill.VictimId);
            if (actor == null) return;
            TeamState team = _teams[(int)victim.Team];
            if (team == null) return;
            Vector3 at = _positionOf(actor);
            if (team.DeathsThisRound < 5)
            {
                team.DeathAt[team.DeathsThisRound] = at;
                team.DeathTick[team.DeathsThisRound] = TickNow;
            }
            team.DeathsThisRound++;
            // Own team's death point, comm-delayed like any callout.
            team.Board.Report(new EnemyContact(at, Vector3.zero, TickNow,
                _catalog.TeammateDeathConfidence,
                ContactSource.TeammateDeath, -1),
                team.Preset != null ? team.Preset.CommDelaySeconds : 0.9f);
            BotState dead = BotById(kill.VictimId);
            if (dead != null) { dead.Order.Clear(); dead.Reactive = null; }
            // Patch v2: killer changes position after revealing the
            // angle (probability by brain; own bot, public kill).
            BotState killer = BotById(kill.KillerId);
            if (killer != null && killer.Actor.State.Alive &&
                !CombatOnly && killer.Reactive == null &&
                !killer.Sensor.Current.Visible)
            {
                TeamState killerTeam =
                    _teams[(int)killer.Actor.State.Team];
                if (killerTeam != null &&
                    HumanlikeLogic.ShouldRepositionAfterKill(
                        killerTeam.Preset, killer.Rng.NextFloat()))
                {
                    TacticalNode alt = NearestNodeOfType(
                        _positionOf(killer.Actor),
                        TacticalNodeType.HoldAngle, killer.CurrentNodeId);
                    if (alt != null)
                    {
                        float hesitate = HumanlikeLogic.HesitationSeconds(
                            killerTeam.Preset, killer.Rng.NextFloat());
                        SetReactive(killer, BotOrderKind.Hold,
                            alt.transform.position,
                            TacticalMovementMode.RunThenQuiet, 45,
                            TickNow + Tps * 20, alt.Id,
                            (long)(hesitate * Tps),
                            killer.Personality != null &&
                            killer.Personality.Patience >=
                                _catalog.OrderCrouchPatienceThreshold);
                    }
                }
            }
            // Trade: nearest living team-mate bot, probability by brain.
            BotState best = null; float bestD = 20f;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState b = _bots[i];
                if (!b.Actor.State.Alive || b.Actor.State.Team != victim.Team)
                    continue;
                float d = Vector3.Distance(_positionOf(b.Actor), at);
                if (d < bestD) { bestD = d; best = b; }
            }
            if (best != null && !CombatOnly &&
                TacticalLogic.ShouldTrade(team.Preset, best.Rng, best.Personality))
            {
                float tradeDelay = team.Preset != null
                    ? team.Preset.CommDelaySeconds : 0.9f;
                // A refused order (live higher priority) is not an
                // order: no counter, no log, no delay mean.
                if (SetReactive(best, BotOrderKind.Trade, at,
                        TacticalMovementMode.Run, 60,
                        TickNow + (long)((_catalog.TradeWindowSeconds + tradeDelay) * Tps),
                        "", (long)(tradeDelay * Tps)))
                {
                    TradesOrderedTotal++; TradeDelaySecondsTotal += tradeDelay;
                    if (_record != null) _record.TradesOrdered++;
                    AddLog(team, "trade", "bot " + best.Actor.Id +
                        " to death point, " + bestD.ToString("0.0") + "m");
                }
            }
        }

        private void AddLog(TeamState team, string kind, string detail)
        {
            if (Log.Count >= 4000) { LogTruncated = true; return; }
            Log.Add(new TacticalLogEntry
            {
                Tick = TickNow, Round = Match.RoundNumber,
                Team = team.Team.ToString(), Kind = kind, Detail = detail
            });
        }

        public string ExportLogJson()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("{\"seed\":").Append(Match.Settings.Seed)
              .Append(",\"catalog\":\"")
              .Append(CatalogSource.Replace("\\", "\\\\")
                  .Replace("\"", "\\\""))
              .Append("\",\"logTruncated\":")
              .Append(LogTruncated ? "true" : "false")
              .Append(",\"entries\":[");
            for (int i = 0; i < Log.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(JsonUtility.ToJson(Log[i]));
            }
            sb.Append("]}");
            return sb.ToString();
        }

        /// <summary>One round's decision log as its own JSON document
        /// (record + that round's entries only).</summary>
        public string ExportRoundJson(int round)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            TacticalRoundRecord rec = null;
            for (int i = 0; i < Records.Count; i++)
                if (Records[i].Round == round) rec = Records[i];
            sb.Append("{\"seed\":").Append(Match.Settings.Seed)
              .Append(",\"logTruncated\":")
              .Append(LogTruncated ? "true" : "false")
              .Append(",\"round\":").Append(round)
              .Append(",\"record\":")
              .Append(rec != null ? JsonUtility.ToJson(rec) : "null")
              .Append(",\"entries\":[");
            bool first = true;
            for (int i = 0; i < Log.Count; i++)
            {
                if (Log[i].Round != round) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append(JsonUtility.ToJson(Log[i]));
            }
            sb.Append("]}");
            return sb.ToString();
        }

        // ---- places -----------------------------------------------------------

        private TacticalNode Node(string id)
        {
            TacticalNode node;
            return id != null && _nodes.TryGetValue(id, out node) ? node : null;
        }

        private Vector3 SiteCentre(int site)
        {
            TacticalNode node = Node(site == 0 ? "Plant_ACenter" : "Plant_BCenter");
            return node != null ? node.transform.position : Vector3.zero;
        }

        /// <summary>Analysis-matrix travel time when the baked data
        /// exists, honest distance estimate otherwise.</summary>
        private float TravelSeconds(Vector3 from, string toNodeId, Vector3 to)
        {
            if (_catalog.Analysis != null && _catalog.Analysis.HasMatrix &&
                !string.IsNullOrEmpty(toNodeId))
            {
                string near = null; float best = float.MaxValue;
                foreach (KeyValuePair<string, TacticalNode> pair in _nodes)
                {
                    float d = Vector3.Distance(from, pair.Value.transform.position);
                    if (d < best) { best = d; near = pair.Key; }
                }
                float seconds;
                if (near != null && _catalog.Analysis.TryTravelSeconds(
                        near, toNodeId, out seconds) && seconds >= 0f)
                    return seconds + best / 5.4f;
            }
            return Vector3.Distance(from, to) * 1.35f / 5.4f;
        }

        private int IndependentNear(TeamState team, Vector3 at, float radius,
            out float bestConfidence, out bool spikeHeard)
        {
            bestConfidence = 0f; spikeHeard = false;
            int clusters = 0;
            Vector3[] centres = new Vector3[8];
            for (int i = 0; i < team.Board.ContactCount; i++)
            {
                EnemyContact c = team.Board.GetContact(i);
                float conf = team.Board.ConfidenceAt(c, TickNow);
                if (conf < _catalog.ContactMinConfidence) continue;
                Vector3 d = c.Position - at; d.y = 0f;
                if (d.sqrMagnitude > radius * radius) continue;
                if (conf > bestConfidence) bestConfidence = conf;
                if (c.Source == ContactSource.AudioSpike) spikeHeard = true;
                bool claimed = false;
                for (int j = 0; j < clusters; j++)
                {
                    Vector3 e = c.Position - centres[j]; e.y = 0f;
                    if (e.sqrMagnitude <= _catalog.IndependentContactRadiusMetres *
                            _catalog.IndependentContactRadiusMetres)
                        claimed = true;
                }
                if (!claimed && clusters < centres.Length)
                    centres[clusters++] = c.Position;
            }
            return clusters;
        }

        // ---- team decisions (9 Hz, staggered) --------------------------------

        private void TeamDecision(TeamState team)
        {
            Decisions++;
            MatchSide side = SideOf(team);
            SpikeController spike = _mode.Spike.Controller;
            if (spike == null) return;
            if (spike.Phase == SpikePhase.Planted && !team.PlantedHandled)
            {
                team.PlantedHandled = true;
                OnPlanted(team, side, spike);
            }
            if (side == MatchSide.Attack)
                TrackDeviceChange(team, spike);
            if (team.Stage == TeamStage.Save)
            {
                // Save is re-read against the real device clock every
                // SaveReevaluateSeconds (enemies dying can turn it
                // back into a retake; a dropped device becoming
                // reachable turns an attack save back into a pickup).
                if (side == MatchSide.Defense &&
                    spike.Phase == SpikePhase.Planted)
                    ReevaluateSave(team, spike);
                else if (side == MatchSide.Attack)
                    ReevaluateAttackSave(team, spike);
                if (team.Stage == TeamStage.Save) return;
            }
            if (side == MatchSide.Attack) AttackDecision(team, spike);
            else DefenseDecision(team, spike);
        }

        private void OnPlanted(TeamState team, MatchSide side, SpikeController spike)
        {
            int site = spike.PlantedSite;
            if (_record != null && _record.PlantSeconds < 0f)
                _record.PlantSeconds = LiveSeconds;
            TacticSelectionContext c = TacticSelectionContext.RoundStart(
                side, EconomyOf(team), Match.RoundNumber);
            c.Phase = side == MatchSide.Attack
                ? TacticPhase.PostPlant : TacticPhase.Retake;
            c.RequiredSite = site == 0 ? TacticalSite.A : TacticalSite.B;
            c.AvailablePlayers = AliveOf(team.Team);
            c.EnemyAlive = AliveOf(MatchSides.Other(team.Team));
            c.TeamSize = Match.Settings.TeamSize;
            team.PhasePlan = _selector.Select(_catalog.Plans, c, team.History,
                team.Rng.Fork(Match.RoundNumber * 77L + (int)side));
            if (team.PhasePlan != null) team.History.Record(team.PhasePlan);
            team.Site = c.RequiredSite;
            if (side == MatchSide.Attack)
            {
                team.Stage = TeamStage.PostPlant;
                if (team.PhasePlan != null) AssignSlots(team, team.PhasePlan);
                AddLog(team, "postplant",
                    team.PhasePlan != null ? team.PhasePlan.Id : "cover device");
                return;
            }
            // Defence: retake or save. Hard constraints cannot be
            // flipped by brain accuracy (TacticalLogic.DecideSaveCall):
            // pistol / last round / worthless guns / a man beside the
            // device always go, unreachable or down 3+ always saves,
            // and a grey-zone mistake is a delayed retake or one
            // valuable gun kept back - never the whole team giving up
            // a must-retake (diagnosis + review 2026-12-16).
            float deviceLeft = spike.TicksRemaining / (float)Tps;
            float nearest = float.MaxValue; int weaponValue = 0;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState b = _bots[i];
                if (b.Actor.State.Team != team.Team || !b.Actor.State.Alive)
                    continue;
                float t = TravelSeconds(_positionOf(b.Actor), null,
                    spike.DevicePosition);
                if (t < nearest) nearest = t;
                weaponValue = Mathf.Max(weaponValue, WeaponValue(b));
            }
            float defuseLeft = DefuseSecondsLeft(spike);
            bool canReach = nearest < float.MaxValue &&
                TacticalLogic.CanRetakeInTime(deviceLeft, nearest, defuseLeft,
                    _catalog.DeadlineBufferSeconds);
            float slack = nearest < float.MaxValue
                ? deviceLeft - nearest - defuseLeft -
                    _catalog.DeadlineBufferSeconds
                : -1f;
            SaveCall call = TacticalLogic.DecideSaveCall(team.Preset,
                team.Rng, AliveOf(team.Team),
                AliveOf(MatchSides.Other(team.Team)), weaponValue, canReach,
                deviceLeft, IsLastRoundOfHalf(), Match.IsPistolRound,
                nearest, slack);
            team.SaveCall = call.Outcome == SaveOutcome.SaveTeam;
            team.SaveDecided = true;
            if (_record != null)
            {
                _record.SaveOutcome = call.Outcome.ToString();
                _record.SaveCorrect = call.CorrectSave ? 1 : 0;
            }
            if (team.SaveCall)
            {
                team.Stage = TeamStage.Save;
                team.SaveNextCheckTick = TickNow +
                    (long)(Tps * _catalog.SaveReevaluateSeconds);
                if (_record != null) _record.SavesCalled++;
                OrderSave(team);
                AddLog(team, "save", "correct=" + call.CorrectSave +
                    " hard=" + call.HardConstraint + " device=" +
                    deviceLeft.ToString("0.0") + " travel=" +
                    nearest.ToString("0.0"));
                return;
            }
            if (call.Outcome == SaveOutcome.RetakeOneSaves)
            {
                // The most valuable gun (farther one on a tie) stays;
                // everyone else still retakes. Own team only.
                BotState keeper = null; int bestValue = 999;
                float bestTravel = -1f;
                for (int i = 0; i < _bots.Count; i++)
                {
                    BotState b = _bots[i];
                    if (b.Actor.State.Team != team.Team ||
                        !b.Actor.State.Alive) continue;
                    float t = TravelSeconds(_positionOf(b.Actor), null,
                        spike.DevicePosition);
                    if (WeaponValue(b) > bestValue ||
                        (WeaponValue(b) == bestValue && t > bestTravel))
                    {
                        keeper = b; bestValue = WeaponValue(b);
                        bestTravel = t;
                    }
                }
                if (keeper != null && AliveOf(team.Team) > 1)
                {
                    team.SaveBotId = keeper.Actor.Id;
                    OrderSave(team, keeper);
                }
            }
            AddLog(team, "save-call", call.Outcome + " correct=" +
                call.CorrectSave + " hard=" + call.HardConstraint +
                " delay=" + call.DelaySeconds.ToString("0.0") +
                " slack=" + slack.ToString("0.0"));
            StartRetake(team, spike, nearest, call.DelaySeconds, true);
        }

        private void StartRetake(TeamState team, SpikeController spike,
            float nearest, float mistakeDelaySeconds, bool allowSync)
        {
            float deviceLeft = spike.TicksRemaining / (float)Tps;
            float defuseLeft = DefuseSecondsLeft(spike);
            team.Stage = TeamStage.Retake;
            team.RetakeSync = allowSync &&
                TacticalLogic.ShouldSyncRetake(team.Preset, team.Rng);
            // Latest start = device - (defuse left incl. checkpoint +
            // travel + margin). Regrouping may never eat past it; a
            // grey-zone mistake delay is added on top (that is the
            // mistake), but never so far that no attempt remains.
            float latest = TacticalLogic.LatestRetakeStart(nearest, defuseLeft,
                _catalog.DeadlineBufferSeconds);
            float wait = Mathf.Max(0f, Mathf.Min(
                team.RetakeSync ? 3.5f : 0f, deviceLeft - latest)) +
                Mathf.Max(0f, mistakeDelaySeconds);
            wait = Mathf.Min(wait,
                Mathf.Max(0f, deviceLeft - defuseLeft - 1f));
            team.RetakeGoTick = TickNow + (long)(wait * Tps);
            if (_record != null)
            {
                _record.RetakeStarted = true;
                _record.RetakeDeviceRemaining = deviceLeft;
            }
            AddLog(team, "retake", (team.PhasePlan != null
                ? team.PhasePlan.Id : "direct") + " sync=" + team.RetakeSync +
                " wait=" + wait.ToString("0.0") +
                " latestStartRemaining=" + latest.ToString("0.0"));
        }

        /// <summary>Save-stage re-evaluation on the live clock: if the
        /// numbers came back (down under 2, or a man beside the device)
        /// and the defuse still fits, the save turns into a retake.
        /// One-way on purpose - no save/retake oscillation.</summary>
        private void ReevaluateSave(TeamState team, SpikeController spike)
        {
            if (TickNow < team.SaveNextCheckTick) return;
            team.SaveNextCheckTick = TickNow +
                    (long)(Tps * _catalog.SaveReevaluateSeconds);
            float deviceLeft = spike.TicksRemaining / (float)Tps;
            float nearest = float.MaxValue;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState b = _bots[i];
                if (b.Actor.State.Team != team.Team || !b.Actor.State.Alive)
                    continue;
                nearest = Mathf.Min(nearest, TravelSeconds(
                    _positionOf(b.Actor), null, spike.DevicePosition));
            }
            int diff = AliveOf(MatchSides.Other(team.Team)) -
                AliveOf(team.Team);
            bool canReach = nearest < float.MaxValue &&
                TacticalLogic.CanRetakeInTime(deviceLeft, nearest,
                    DefuseSecondsLeft(spike), _catalog.DeadlineBufferSeconds);
            if (!canReach || (diff >= 2 && nearest > 3f)) return;
            for (int i = 0; i < _bots.Count; i++)
                if (_bots[i].Actor.State.Team == team.Team &&
                    _bots[i].Reactive != null &&
                    _bots[i].Reactive.Kind == BotOrderKind.Save)
                    _bots[i].Reactive = null;
            team.SaveBotId = -1;
            team.SaveCall = false;
            if (_record != null) _record.SaveReevaluatedRetakes++;
            AddLog(team, "save-reevaluated", "device=" +
                deviceLeft.ToString("0.0") + " diff=" + diff +
                " travel=" + nearest.ToString("0.0"));
            StartRetake(team, spike, nearest, 0f, false);
        }

        private float DefuseSecondsLeft(SpikeController spike)
        {
            float full = spike.Config.DefuseSeconds;
            float saved = spike.DefuseSavedTicks / (float)Tps;
            return Mathf.Max(0.5f, full - saved);
        }

        private int WeaponValue(BotState bot)
        {
            string id = bot.Actor.State.BestWeaponId;
            if (id == ItemIds.Operator) return 4700;
            if (id == ItemIds.Vandal || id == ItemIds.Phantom) return 2900;
            if (id == ItemIds.Sheriff) return 800;
            if (id == ItemIds.Ghost) return 500;
            return 0;
        }

        private void OrderSave(TeamState team, BotState only = null)
        {
            bool attack = SideOf(team) == MatchSide.Attack;
            string[] spots = attack
                ? new[] { "Cover_AtkYard", "Rotate_AtkYard", "Cover_ALongW" }
                : new[] { "Cover_DefYard", "Rotate_DefYardC", "Cover_MidNorth" };
            int n = 0;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState b = _bots[i];
                if (b.Actor.State.Team != team.Team || !b.Actor.State.Alive ||
                    (only != null && b != only))
                    continue;
                TacticalNode node = Node(spots[n++ % spots.Length]);
                if (node != null &&
                    !SetReactive(b, BotOrderKind.Save,
                        SlotPoint(node.transform.position, TeamBotIndex(b)),
                        TacticalMovementMode.RunThenQuiet, 80, -1, node.Id))
                    AddLog(team, "save-refused", "bot " + b.Actor.Id);
            }
        }

        // ---- human carrier adaptation ----------------------------------
        // The carrier draw includes the human. When it lands there,
        // bots must visibly play around the human instead of running
        // a plan whose planter seat was simply removed: one escort
        // follows beside/behind, execute steps wait while the carrier
        // is far from the site, and entering the plant zone (or
        // channelling) sends the escort plus a second bot to cover
        // angles. Nobody takes the device from a living carrier; the
        // dropped-device pickup below only runs once it is dropped.
        // Human position is own-team information.

        private bool HumanCarrier(TeamState team, SpikeController spike)
        {
            return spike != null && spike.CarrierPlayerId == 0 &&
                   _mode.Human != null && _mode.Human.IsHuman &&
                   _mode.Human.Alive && _mode.Human.Team == team.Team &&
                   !spike.IsPlanted && !spike.DeviceDropped;
        }

        private void ClearHumanCarrierSupport(TeamState team)
        {
            team.HoldExecuteForHumanCarrier = false;
            for (int i = 0; i < _bots.Count; i++)
                if (_bots[i].Actor.State.Team == team.Team &&
                    _bots[i].Reactive != null &&
                    _bots[i].Reactive.Kind == BotOrderKind.Escort)
                    _bots[i].Reactive = null;
            team.EscortBotId = -1;
            team.PlantCoverBotId = -1;
        }

        private BotState SelectEscort(TeamState team, Vector3 carrierAt)
        {
            BotState existing = BotById(team.EscortBotId);
            if (existing != null && existing.Actor.State.Alive &&
                existing.Actor.State.Team == team.Team)
                return existing;
            BotState best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState b = _bots[i];
                if (!b.Actor.State.Alive ||
                    b.Actor.State.Team != team.Team)
                    continue;
                if (b.Reactive != null &&
                    (b.Reactive.Kind == BotOrderKind.Plant ||
                     b.Reactive.Kind == BotOrderKind.Defuse ||
                     b.Reactive.Kind == BotOrderKind.PickupSpike ||
                     b.Reactive.Kind == BotOrderKind.ClutchIsolate ||
                     b.Reactive.Kind == BotOrderKind.Save))
                    continue;
                float score = Vector3.Distance(_positionOf(b.Actor),
                    carrierAt) * 0.35f;
                switch (b.Role)
                {
                    case BotRole.Support: break;
                    case BotRole.Trade: score += 1f; break;
                    case BotRole.Flex: score += 2f; break;
                    case BotRole.Mid: score += 3f; break;
                    case BotRole.Rotator: score += 4f; break;
                    case BotRole.Entry: score += 5f; break;
                    case BotRole.Anchor: score += 6f; break;
                    case BotRole.Lurker: score += 10f; break;
                    default: score += 4f; break;
                }
                if (b.Specialist == BotSpecialist.Operator) score += 5f;
                if (b.Reactive != null &&
                    b.Reactive.Kind == BotOrderKind.PickupWeapon)
                    score += 3f;
                if (score < bestScore) { bestScore = score; best = b; }
            }
            team.EscortBotId = best != null ? best.Actor.Id : -1;
            return best;
        }

        private bool IssueSupportOrder(BotState bot, BotOrderKind kind,
            Vector3 at, TacticalMovementMode movement, int priority,
            string nodeId, bool crouchPosture = false)
        {
            if (bot.Reactive != null && bot.Reactive.Kind == kind &&
                Vector3.Distance(bot.Reactive.TargetPosition, at) <= 1.5f)
            {
                // Refresh in place: reissuing would reset the path and
                // micro-anchor every decision tick.
                bot.Reactive.ExpireTick = TickNow + Tps * 3;
                return false;
            }
            return SetReactive(bot, kind, at, movement, priority,
                TickNow + Tps * 3, nodeId, 0, crouchPosture);
        }

        private void HumanCarrierDecision(TeamState team,
            SpikeController spike)
        {
            MatchActorRuntime human = _mode.ActorById(0);
            if (human == null) return;
            Vector3 carrierAt = _positionOf(human);
            int site = team.Site == TacticalSite.B ? 1 : 0;
            int zoneSite;
            bool inZone = _mode.Spike.SiteAt(carrierAt, out zoneSite);
            if (inZone) site = zoneSite;
            bool channelling = spike.ActiveChannel == SpikeChannel.Plant &&
                               spike.ChannelPlayerId == 0;
            bool planting = inZone || channelling ||
                (_mode.Spike.HumanEquipped &&
                 Vector3.Distance(carrierAt, SiteCentre(site)) < 14f);
            team.HoldExecuteForHumanCarrier = !team.CommitFired &&
                Vector3.Distance(carrierAt, SiteCentre(site)) > 24f;
            BotState escort = SelectEscort(team, carrierAt);
            if (escort == null) return;
            string[] cover = site == 0
                ? new[] { "Cover_SiteACenter", "Hold_ALongExit",
                          "Hold_AShortExit", "Hold_ABack" }
                : new[] { "Cover_SiteBCenter", "Hold_BTunnelExit",
                          "Hold_BShortExit", "Hold_BBack" };
            if (planting)
            {
                TacticalNode node = Node(cover[0]);
                if (node != null && IssueSupportOrder(escort,
                        BotOrderKind.Hold,
                        SlotPoint(node.transform.position,
                            TeamBotIndex(escort)),
                        TacticalMovementMode.RunThenQuiet, 68, node.Id,
                        true) &&
                    _record != null)
                    _record.PlantCoverOrders++;
                BotState second = BotById(team.PlantCoverBotId);
                if (second == null || !second.Actor.State.Alive ||
                    second == escort)
                {
                    second = null;
                    float best = float.MaxValue;
                    for (int i = 0; i < _bots.Count; i++)
                    {
                        BotState b = _bots[i];
                        if (b == escort || !b.Actor.State.Alive ||
                            b.Actor.State.Team != team.Team ||
                            b.Role == BotRole.Lurker)
                            continue;
                        float d = Vector3.Distance(_positionOf(b.Actor),
                            carrierAt);
                        if (d < best) { best = d; second = b; }
                    }
                    team.PlantCoverBotId =
                        second != null ? second.Actor.Id : -1;
                }
                if (second != null)
                {
                    TacticalNode node2 = Node(cover[1]);
                    if (node2 != null && IssueSupportOrder(second,
                            BotOrderKind.Hold,
                            SlotPoint(node2.transform.position,
                                TeamBotIndex(second)),
                            TacticalMovementMode.RunThenQuiet, 68,
                            node2.Id, true) && _record != null)
                        _record.PlantCoverOrders++;
                }
                return;
            }
            team.PlantCoverBotId = -1;
            Vector3 target = TacticalLogic.EscortOffset(carrierAt,
                SiteCentre(site), escort.Actor.Id % 2 == 0 ? 1 : -1);
            float distance = Vector3.Distance(_positionOf(escort.Actor),
                target);
            if (IssueSupportOrder(escort, BotOrderKind.Escort, target,
                    distance > 9f ? TacticalMovementMode.Run
                        : TacticalMovementMode.RunThenQuiet,
                    58, cover[0]) && _record != null)
                _record.EscortOrders++;
        }

        /// <summary>b19: carrier or dropped-state change resets the
        /// commit latch, so the next commit check re-issues Plant to
        /// whoever holds the device now instead of the round dying
        /// with orders addressed to a dead carrier. First sighting
        /// each round and the plant itself are not changes.</summary>
        private void TrackDeviceChange(TeamState team,
            SpikeController spike)
        {
            if (spike.Phase == SpikePhase.Planted)
            {
                team.LastCarrierId = spike.CarrierPlayerId;
                team.LastDeviceDropped = false;
                return;
            }
            if (team.LastCarrierId == -2)
            {
                team.LastCarrierId = spike.CarrierPlayerId;
                team.LastDeviceDropped = spike.DeviceDropped;
                return;
            }
            if (spike.CarrierPlayerId == team.LastCarrierId &&
                spike.DeviceDropped == team.LastDeviceDropped)
                return;
            team.LastCarrierId = spike.CarrierPlayerId;
            team.LastDeviceDropped = spike.DeviceDropped;
            if (!spike.DeviceDropped)
                ClearPickupSpikeOrders(team);
            team.CommitFired = false;
            if (team.Stage == TeamStage.Committed)
                team.Stage = TeamStage.Plan;
            if (_record != null) _record.CommitResets++;
            AddLog(team, "commit-reset", "carrier=" +
                spike.CarrierPlayerId + " dropped=" +
                spike.DeviceDropped);
        }

        private void ClearSaveOrders(TeamState team)
        {
            for (int i = 0; i < _bots.Count; i++)
                if (_bots[i].Actor.State.Team == team.Team &&
                    _bots[i].Reactive != null &&
                    _bots[i].Reactive.Kind == BotOrderKind.Save)
                    _bots[i].Reactive = null;
        }

        private void ClearPickupSpikeOrders(TeamState team)
        {
            for (int i = 0; i < _bots.Count; i++)
                if (_bots[i].Actor.State.Team == team.Team &&
                    _bots[i].Reactive != null &&
                    _bots[i].Reactive.Kind == BotOrderKind.PickupSpike)
                    _bots[i].Reactive = null;
        }

        /// <summary>Best dropped-device runner by TOTAL time
        /// bot -> device -> nearest site (b19; the old pick used
        /// bot-to-device distance only). Slack is the full
        /// pickup+plant budget against the round clock.</summary>
        private BotState BestDroppedSpikeRunner(TeamState team,
            SpikeController spike, out int site, out float slack)
        {
            float toA = TravelSeconds(spike.DevicePosition,
                "Plant_ACenter", SiteCentre(0));
            float toB = TravelSeconds(spike.DevicePosition,
                "Plant_BCenter", SiteCentre(1));
            site = toB < toA ? 1 : 0;
            float spikeToSite = Mathf.Min(toA, toB);
            float left = Match.RoundClockTicksRemaining / (float)Tps;
            BotState best = null;
            float bestTotal = float.MaxValue;
            slack = float.NegativeInfinity;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState b = _bots[i];
                if (b.Actor.State.Team != team.Team ||
                    !b.Actor.State.Alive)
                    continue;
                float botToSpike = TravelSeconds(
                    _positionOf(b.Actor), null, spike.DevicePosition);
                float total = botToSpike + spikeToSite;
                if (total >= bestTotal) continue;
                bestTotal = total;
                best = b;
                slack = TacticalLogic.PickupPlantSlack(left,
                    botToSpike, spikeToSite,
                    spike.Config.PlantSeconds,
                    _catalog.DeadlineBufferSeconds);
            }
            return best;
        }

        /// <summary>b19: an attack Save is not forever. Every
        /// SaveReevaluateSeconds it is re-read: device picked up, or
        /// pickup+plant fits again, or the gun is no longer worth
        /// saving - any of those releases the save and AttackDecision
        /// runs in the same tick.</summary>
        private void ReevaluateAttackSave(TeamState team,
            SpikeController spike)
        {
            if (TickNow < team.SaveNextCheckTick) return;
            team.SaveNextCheckTick = TickNow +
                (long)(Tps * _catalog.SaveReevaluateSeconds);
            bool release = spike.CarrierPlayerId >= 0 ||
                spike.Phase == SpikePhase.Planted;
            if (!release && spike.DeviceDropped && spike.HasPosition)
            {
                int site; float slack;
                BotState best = BestDroppedSpikeRunner(team, spike,
                    out site, out slack);
                release = best != null &&
                    (slack >= 0f ||
                     WeaponValue(best) <
                         _catalog.PickupPlantSaveWeaponValue ||
                     IsLastRoundOfHalf() || Match.IsPistolRound);
            }
            if (!release) return;
            ClearSaveOrders(team);
            team.Stage = TeamStage.Plan;
            team.SaveDecided = false;
            team.SaveCall = false;
            team.CommitFired = false;
            if (_record != null) _record.AttackSaveReevaluations++;
            AddLog(team, "attack-save-released",
                "carrier=" + spike.CarrierPlayerId);
        }

        private void AttackDecision(TeamState team, SpikeController spike)
        {
            if (team.Stage == TeamStage.PostPlant)
            {
                ClearHumanCarrierSupport(team);
                // Defuse contest (patch v2 spec 1.4): the defuse
                // sound arrived through EmitSound; style follows
                // numbers and clock via DefuseContestLogic - LOS
                // fires, 2+ swing wide together, a lone bot
                // shoulders/jiggles first, checkpoint/clock forces
                // the commit. Pre-aim at crouch head height is set
                // on the bot for the swing (Orders aim layer).
                float left = spike.TicksRemaining / (float)Tps;
                if (TickNow - team.DefuseHeardTick < Tps * 2)
                {
                    System.Collections.Generic.List<BotState> near =
                        new System.Collections.Generic.List<BotState>();
                    for (int i = 0; i < _bots.Count; i++)
                    {
                        BotState b = _bots[i];
                        if (b.Actor.State.Team != team.Team ||
                            !b.Actor.State.Alive) continue;
                        if (b.Reactive != null &&
                            (b.Reactive.Kind == BotOrderKind.Investigate ||
                             b.Reactive.Kind == BotOrderKind.ClutchIsolate ||
                             b.Reactive.Kind == BotOrderKind.Save))
                            continue;
                        if (TravelSeconds(_positionOf(b.Actor), null,
                                spike.DevicePosition) < 7f) near.Add(b);
                    }
                    near.Sort((x, y) => TravelSeconds(_positionOf(x.Actor),
                            null, spike.DevicePosition).CompareTo(
                            TravelSeconds(_positionOf(y.Actor), null,
                                spike.DevicePosition)));
                    for (int i = 0; i < near.Count && i < 2; i++)
                    {
                        BotState b = near[i];
                        DefuseContestInput input =
                            new DefuseContestInput();
                        input.HeardDefuse = true;
                        input.HasLineOfSight = b.Sensor.Current.Visible;
                        input.SwingersNear = near.Count;
                        input.OwnAlive = AliveOf(team.Team);
                        input.EnemyAliveBelieved =
                            AliveOf(MatchSides.Other(team.Team));
                        input.DeviceSecondsLeft = left;
                        input.DefuseSecondsLeft =
                            DefuseSecondsLeft(spike);
                        input.BeforeCheckpoint =
                            spike.DefuseSavedTicks <= 0;
                        input.TravelSecondsToDevice = TravelSeconds(
                            _positionOf(b.Actor), null,
                            spike.DevicePosition);
                        input.Roll = b.Rng.NextFloat();
                        input.PeeksShown = b.DefusePeeksShown;
                        DefuseContestDecision decision =
                            DefuseContestLogic.Decide(team.Preset, input);
                        if (decision.Action ==
                                DefuseContestAction.HoldCrossfire ||
                            decision.Action ==
                                DefuseContestAction.HoldAndFire)
                            continue;
                        b.AimCrouchHeadHeight =
                            decision.AimAtCrouchHeadHeight;
                        bool bait =
                            decision.Action ==
                                DefuseContestAction.ShoulderPeek ||
                            decision.Action ==
                                DefuseContestAction.JigglePeek;
                        if (bait) b.DefusePeeksShown++;
                        SetReactive(b, BotOrderKind.Investigate,
                            spike.DevicePosition,
                            bait ? TacticalMovementMode.RunThenQuiet
                                 : TacticalMovementMode.Run,
                            70, TickNow + Tps * 6, "",
                            (long)(decision.SwingDelaySeconds * Tps));
                    }
                }
                return;
            }
            // Dropped device: attackers only know where (spec).
            // b19: runner by bot->device->site total time; slack
            // decides urgent (90, beats Save, Save orders cleared,
            // second bot covers the site crouched) vs save (only
            // when pickup+plant cannot fit AND the gun is worth a
            // rifle, never pistol/last round).
            if (spike.DeviceDropped && spike.HasPosition)
            {
                ClearHumanCarrierSupport(team);
                int site; float slack;
                BotState best = BestDroppedSpikeRunner(team, spike,
                    out site, out slack);
                if (best != null)
                {
                    bool urgent = TacticalLogic.IsPickupPlantUrgent(
                        slack, _catalog.PickupPlantUrgentSlackSeconds);
                    if (slack < 0f &&
                        WeaponValue(best) >=
                            _catalog.PickupPlantSaveWeaponValue &&
                        !IsLastRoundOfHalf() && !Match.IsPistolRound)
                    {
                        if (!team.SaveDecided)
                        {
                            team.SaveDecided = true;
                            team.Stage = TeamStage.Save;
                            team.SaveNextCheckTick = TickNow +
                                (long)(Tps *
                                    _catalog.SaveReevaluateSeconds);
                            if (_record != null)
                            {
                                _record.SavesCalled++;
                                _record.DroppedSpikeSaveCalls++;
                            }
                            OrderSave(team);
                            AddLog(team, "save",
                                "dropped device unreachable slack=" +
                                slack.ToString("0.0"));
                        }
                        return;
                    }
                    if (urgent)
                    {
                        ClearSaveOrders(team);
                        if (team.Stage == TeamStage.Save)
                        {
                            team.Stage = TeamStage.Plan;
                            team.SaveDecided = false;
                        }
                    }
                    int priority = urgent
                        ? _catalog.PickupSpikeUrgentPriority
                        : _catalog.PickupSpikePriority;
                    bool already = best.Reactive != null &&
                        best.Reactive.Kind == BotOrderKind.PickupSpike &&
                        best.Reactive.Priority >= priority;
                    if (!already)
                    {
                        bool accepted = SetReactive(best,
                            BotOrderKind.PickupSpike,
                            spike.DevicePosition,
                            TacticalMovementMode.Run, priority,
                            TickNow + Tps * 20);
                        if (!accepted && urgent)
                        {
                            // A stale higher order refused the run:
                            // clear it and retry once - the clock
                            // does not wait for order hygiene.
                            best.Reactive = null;
                            accepted = SetReactive(best,
                                BotOrderKind.PickupSpike,
                                spike.DevicePosition,
                                TacticalMovementMode.Run, priority,
                                TickNow + Tps * 20);
                        }
                        if (accepted && _record != null)
                        {
                            _record.DroppedSpikePickupOrders++;
                            if (urgent)
                                _record.UrgentDroppedSpikePickupOrders++;
                        }
                        else if (!accepted)
                            AddLog(team, "pickup-refused",
                                "bot " + best.Actor.Id);
                    }
                    if (urgent)
                    {
                        // Second bot to the site, crouched cover.
                        BotState cover = null;
                        float coverTravel = float.MaxValue;
                        for (int i = 0; i < _bots.Count; i++)
                        {
                            BotState b = _bots[i];
                            if (b == best ||
                                b.Actor.State.Team != team.Team ||
                                !b.Actor.State.Alive)
                                continue;
                            float t = TravelSeconds(
                                _positionOf(b.Actor), null,
                                SiteCentre(site));
                            if (t < coverTravel)
                            { coverTravel = t; cover = b; }
                        }
                        if (cover != null &&
                            (cover.Reactive == null ||
                             cover.Reactive.Kind != BotOrderKind.Hold))
                        {
                            TacticalNode node = Node(site == 0
                                ? "Cover_SiteACenter"
                                : "Cover_SiteBCenter");
                            if (node != null && SetReactive(cover,
                                    BotOrderKind.Hold,
                                    SlotPoint(node.transform.position,
                                        TeamBotIndex(cover)),
                                    TacticalMovementMode.RunThenQuiet,
                                    _catalog.PickupCoverPriority,
                                    TickNow + Tps * 20, node.Id, 0,
                                    true) && _record != null)
                                _record.DroppedSpikeCoverOrders++;
                        }
                    }
                }
                return;
            }
            if (HumanCarrier(team, spike))
                HumanCarrierDecision(team, spike);
            else
                ClearHumanCarrierSupport(team);
            // Commit deadline (attack clock, NOT the retake formula).
            if (!team.CommitFired && team.Plan != null)
            {
                int site = team.Site == TacticalSite.B ? 1 : 0;
                BotState carrier = BotById(spike.CarrierPlayerId);
                MatchActorRuntime human = HumanCarrier(team, spike)
                    ? _mode.ActorById(0) : null;
                float travel = carrier != null
                    ? TravelSeconds(_positionOf(carrier.Actor),
                        site == 0 ? "Plant_ACenter" : "Plant_BCenter",
                        SiteCentre(site))
                    : human != null
                        ? TravelSeconds(_positionOf(human),
                            site == 0 ? "Plant_ACenter" : "Plant_BCenter",
                            SiteCentre(site))
                        : -1f;
                float left = Match.RoundClockTicksRemaining / (float)Tps;
                if (TacticalLogic.MustCommit(left,
                        _catalog.CommitDeadlineSecondsRemaining, travel,
                        spike.Config.PlantSeconds, _catalog.DeadlineBufferSeconds))
                {
                    bool committed = CommitSite(team, site, spike);
                    team.CommitFired = committed;
                    if (committed)
                    {
                        team.Stage = TeamStage.Committed;
                        if (_record != null) _record.CommitDeadlineFired = true;
                        AddLog(team, "commit", "site=" + site + " left=" +
                            left.ToString("0.0") + " travel=" + travel.ToString("0.0"));
                    }
                }
            }
        }

        private bool CommitSite(TeamState team, int site, SpikeController spike)
        {
            string[] cover = site == 0
                ? new[] { "Cover_SiteACenter", "Hold_ALongExit", "Hold_AShortExit", "Hold_ABack" }
                : new[] { "Cover_SiteBCenter", "Hold_BTunnelExit", "Hold_BShortExit", "Hold_BBack" };
            int plantPriority = _catalog.PlantOrderPriority > 0
                ? _catalog.PlantOrderPriority : 92;
            // b20 review fix: only a human carrier (id 0) needs no
            // Plant order; a bot carrier must actually be assigned,
            // otherwise CommitFired must not latch and we retry.
            bool carrierAssigned = spike.CarrierPlayerId == 0;
            int n = 0;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState b = _bots[i];
                if (b.Actor.State.Team != team.Team || !b.Actor.State.Alive)
                    continue;
                if (b.Actor.Id == spike.CarrierPlayerId)
                {
                    if (b.Reactive != null &&
                        b.Reactive.Kind == BotOrderKind.PickupSpike)
                        b.Reactive = null;
                    TacticalNode plant = Node(site == 0
                        ? "Plant_ACenter" : "Plant_BCenter");
                    if (plant != null &&
                        SetReactive(b, BotOrderKind.Plant,
                            plant.transform.position, TacticalMovementMode.Run,
                            plantPriority, -1, plant.Id))
                    {
                        carrierAssigned = true;
                    }
                    else
                    {
                        carrierAssigned = false;
                        AddLog(team, "plant-refused", "bot " + b.Actor.Id);
                    }
                }
                else if (spike.CarrierPlayerId == 0 &&
                         b.Actor.Id == team.EscortBotId)
                {
                    // The escort stays with the human carrier; the
                    // commit covers the site with everyone else.
                    continue;
                }
                else if (b.Role != BotRole.Lurker ||
                         Match.RoundClockTicksRemaining < Tps * 30)
                {
                    TacticalNode node = Node(cover[n++ % cover.Length]);
                    if (node != null &&
                        !SetReactive(b, BotOrderKind.Execute,
                            SlotPoint(node.transform.position, TeamBotIndex(b)),
                            TacticalMovementMode.Run, 65, -1, node.Id, 0,
                            b.Personality != null &&
                            b.Personality.Patience >=
                                _catalog.OrderCrouchPatienceThreshold))
                        AddLog(team, "execute-refused",
                            "bot " + b.Actor.Id);
                }
            }
            return carrierAssigned;
        }

        private void DefenseDecision(TeamState team, SpikeController spike)
        {
            if (team.Stage == TeamStage.Retake || spike.IsPlanted) return;
            float[] evidences = new float[2];
            int[] independents = new int[2];
            int[] deathsAt = new int[2];
            for (int site = 0; site < 2; site++)
            {
                float confidence; bool spikeHeard;
                independents[site] = IndependentNear(team, SiteCentre(site),
                    16f, out confidence, out spikeHeard);
                int deaths = 0;
                for (int i = 0; i < Mathf.Min(5, team.DeathsThisRound); i++)
                    // Fresh deaths only: a cumulative death let any
                    // later contact at that site jump to stage 2.
                    if (TacticalLogic.IsRecentDeath(team.DeathTick[i],
                            TickNow, Tps) &&
                        Vector3.Distance(team.DeathAt[i],
                            SiteCentre(site)) < 16f)
                        deaths++;
                deathsAt[site] = deaths;
                evidences[site] = TacticalLogic.RotateEvidence(
                    independents[site], confidence, deaths, spikeHeard, false);
            }
            team.LastEvidenceA = evidences[0];
            team.LastEvidenceB = evidences[1];
            // One site per decision, pending orders first, else the
            // stronger evidence: the old same-frame A-then-B loop let
            // the second site overwrite the first call.
            int first = team.RotatePendingA > 0 ? 0
                : team.RotatePendingB > 0 ? 1
                : evidences[1] > evidences[0] ? 1 : 0;
            for (int k = 0; k < 2; k++)
            {
                int site = (first + k) % 2;
                if (TryRotateSite(team, site, evidences[site],
                        independents[site], deathsAt[site]))
                    break;
            }
        }

        private void SaveRotateState(TeamState team, int site, int stage,
            int pending, int pendingStage)
        {
            if (site == 0)
            {
                team.RotateStageA = stage;
                team.RotatePendingA = pending;
                team.RotatePendingStageA = pendingStage;
            }
            else
            {
                team.RotateStageB = stage;
                team.RotatePendingB = pending;
                team.RotatePendingStageB = pendingStage;
            }
        }

        /// <summary>Two-stage rotation (2026-12-16 rework, refusal fix
        /// in review). Stage 1 on threshold (catalog counts: one
        /// man, two for a low-threshold Easy brain), stage 2 on
        /// confirmed evidence with
        /// far anchors included, one man left watching the far site at
        /// either stage. Orders are attempted first and the stage
        /// commits only when every owed order was accepted: a bot on a
        /// live higher-priority order refuses silently no longer -
        /// he stays pending for the next decision and nothing is
        /// counted for him. Contacts and fresh deaths only.</summary>
        private bool TryRotateSite(TeamState team, int site, float evidence,
            int independent, int deaths)
        {
            int stage = site == 0 ? team.RotateStageA : team.RotateStageB;
            int pending = site == 0 ? team.RotatePendingA : team.RotatePendingB;
            int pendingStage = site == 0
                ? team.RotatePendingStageA : team.RotatePendingStageB;
            System.Collections.Generic.List<BotState> candidates =
                new System.Collections.Generic.List<BotState>();
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState b = _bots[i];
                if (b.Actor.State.Team != team.Team || !b.Actor.State.Alive)
                    continue;
                if (Vector3.Distance(_positionOf(b.Actor),
                        SiteCentre(site)) < 14f) continue;
                if (b.Reactive != null &&
                    b.Reactive.Kind == BotOrderKind.Rotate) continue;
                candidates.Add(b);
            }
            candidates.Sort((x, y) =>
            {
                int ax = x.Role == BotRole.Anchor ? 1 : 0;
                int ay = y.Role == BotRole.Anchor ? 1 : 0;
                if (ax != ay) return ax.CompareTo(ay);
                return Vector3.Distance(_positionOf(x.Actor), SiteCentre(site))
                    .CompareTo(Vector3.Distance(_positionOf(y.Actor),
                        SiteCentre(site)));
            });
            float rotateDelay = team.Preset != null
                ? team.Preset.RotateDelaySeconds : 1f;
            if (pending == 0)
            {
                float confirmThreshold =
                    _catalog.RotateConfirmedEvidenceThreshold > 0f
                        ? _catalog.RotateConfirmedEvidenceThreshold : 1.35f;
                bool confirmed = evidence >= confirmThreshold || deaths > 0;
                if (stage >= 2 || evidence <= 0f) return false;
                if (stage == 1 && !confirmed) return false;
                if (candidates.Count == 0) return false;
                float travel = TravelSeconds(_positionOf(candidates[0].Actor),
                    site == 0 ? "Plant_ACenter" : "Plant_BCenter",
                    SiteCentre(site));
                if (TacticalLogic.DecideRotate(team.Preset, evidence,
                        travel, 26f) != RotateDecision.Rotate)
                    return false;
                float threshold = team.Preset != null
                    ? team.Preset.RotateConfirmationThreshold : 0.55f;
                pending = TacticalLogic.RotateMoverCount(threshold,
                    confirmed, candidates.Count,
                    _catalog.RotateStage1Movers,
                    _catalog.RotateStage1MoversLowThreshold,
                    _catalog.RotateConfirmedMovers);
                if (pending <= 0) return false;
                pendingStage = confirmed ? 2 : 1;
                team.RotateSite = site;
                team.RotateReadyTick = TickNow + (long)(rotateDelay * Tps);
            }
            if (candidates.Count == 0)
            {
                // Nobody left to send (dead or already there): the
                // stage is done, not pending forever.
                stage = pendingStage; pending = 0; pendingStage = 0;
                SaveRotateState(team, site, stage, pending, pendingStage);
                return true;
            }
            pending = Mathf.Min(pending, candidates.Count);
            string[] spots = site == 0
                ? new[] { "Hold_ABack", "Peek_ABackDoor", "Cover_SiteACenter", "Hold_APlatform" }
                : new[] { "Hold_BBack", "Peek_BBackDoor", "Cover_SiteBCenter", "Cover_BWarehouseW" };
            int n = 0;
            for (int i = 0; i < candidates.Count && pending > 0; i++)
            {
                int slot = TeamBotIndex(candidates[i]);
                TacticalNode node = Node(spots[slot % spots.Length]);
                if (node == null) continue;
                // Real delayed order: the bot does not move on it
                // until StartTick (hesitation after confirmation).
                if (!SetReactive(candidates[i], BotOrderKind.Rotate,
                        SlotPoint(node.transform.position, slot),
                        TacticalMovementMode.Run, 55, -1, node.Id,
                        (long)(rotateDelay * Tps)))
                    continue; // refused: still owed, counted nowhere
                pending--; n++; RotationOrdersTotal++;
                RotateDelaySecondsTotal += rotateDelay;
            }
            if (pending == 0)
            {
                stage = pendingStage; pendingStage = 0;
                if (site == 0) team.RotatedToA = true;
                else team.RotatedToB = true;
                if (_record != null) _record.Rotations++;
            }
            SaveRotateState(team, site, stage, pending, pendingStage);
            if (_record != null) _record.RotationMovers += n;
            if (n > 0) // refused-only retries must not spam the log
                AddLog(team, "rotate", "site=" + site + " evidence=" +
                    evidence.ToString("0.00") + " independent=" + independent +
                    " deaths=" + deaths + " movers=" + n +
                    " pending=" + pending + " stage=" + stage +
                    " delay=" + rotateDelay.ToString("0.0") + "s");
            // No order accepted: let the other site try this decision
            // instead of a refused pending stage starving it until the
            // blocking order expires. The pending stage stays owed.
            return n > 0 || pending == 0;
        }
    }
}
