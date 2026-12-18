using System;
using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining.Match
{
    /// <summary>
    /// The single match state machine: Setup, buy, live, round end,
    /// half-time, match end, counted in whole ticks at the config's
    /// 128 Hz and never in wall time. Runtime feeds it one Tick per
    /// fixed step - pause is Time.timeScale 0 in this project, so a
    /// paused match simply receives no ticks and every clock freezes
    /// together - and submits damage, purchases and debug actions
    /// between ticks. Seconds become ticks once, on phase entry,
    /// rounded to nearest (45/30/100/5/8 are exact at 128).
    ///
    /// Adjudication has a lock and a total order. Submitted events are
    /// judged at the top of a tick, before any clock advances, so a
    /// defuse reported before the detonation boundary beats it and a
    /// plant submitted on the last tick stops the clock instead of
    /// timing out. Whatever is true in one batch resolves detonation,
    /// defuse, defenders eliminated, attackers eliminated unplanted,
    /// timeout unplanted; attackers dead with the device planted plays
    /// on. The first settlement sets the lock, so score, income and
    /// history are committed exactly once however often an event is
    /// re-dispatched.
    ///
    /// Money timing: eligibility (alive, kills, plant) is frozen at
    /// settlement, breakdowns are computed then and paid when the next
    /// buy phase opens. A half or overtime reset swallows the pending
    /// breakdowns and says so on them; a finished match leaves them
    /// unpaid, also flagged. Bot buy plans are written at the top of
    /// every buy phase from the match seed and executed on their
    /// distinct seeded ticks through the same shop a human uses.
    ///
    /// Settlement order after a round: score first, then match end,
    /// then exhausted regulation (tie to overtime or draw, leader
    /// wins a custom format), then half-time, then the next round's
    /// sides, money and equipment.
    /// </summary>
    public sealed class MatchStateMachine
    {
        private enum RoundKind { Normal, HalfStart, Overtime }

        public readonly MatchConfig Config;
        public readonly EconomyConfig Economy;
        public readonly BuyCatalog Catalog;
        public readonly MatchSettings Settings;
        public readonly EffectiveMatchFormat Format;
        public readonly List<PlayerState> Players;
        public readonly LoadoutService Loadout;
        public ISpikeState Spike { get; private set; }
        public readonly MatchStats Stats = new MatchStats();
        public readonly List<RoundRecord> History = new List<RoundRecord>();
        public readonly List<TeamBuyPlan> LastBuyPlans =
            new List<TeamBuyPlan>();
        /// <summary>Open and settled weapon requests this buy phase
        /// (patch v2). Cleared when a new round is prepared; the buy
        /// menu reads markers through RequestMarkersFor.</summary>
        public readonly List<WeaponRequest> WeaponRequests =
            new List<WeaponRequest>();

        public MatchPhase Phase { get; private set; }
        public int RoundNumber { get; private set; }
        /// <summary>1, 2, or 3 in overtime.</summary>
        public int Half { get; private set; }
        public bool IsOvertime { get; private set; }
        public int OvertimeRound { get; private set; }
        public long CurrentTick { get; private set; }
        public int PhaseTicksElapsed { get; private set; }
        /// <summary>-1 while undecided or drawn; see IsDraw.</summary>
        public int WinnerTeam { get; private set; }
        public bool IsDraw { get; private set; }
        /// <summary>The last settlement's breakdowns, for the income
        /// panel. The same objects the history holds.</summary>
        public List<IncomeBreakdown> LastIncome { get; private set; }

        public event Action<MatchPhase, MatchPhase> PhaseChanged;
        public event Action<RoundRecord> RoundEnded;
        public event Action<KillFeedEntry> PlayerDied;
        public event Action MatchEnded;
        /// <summary>A player asked a team-mate to buy them a weapon.
        /// UI shows the marker/notification from this.</summary>
        public event Action<WeaponRequest> WeaponRequested;
        /// <summary>A bot gift landed: payer, recipient, item. UI
        /// notification keys buy.gift_received / buy.gift_done.</summary>
        public event Action<int, int, string> GiftDelivered;
        public event Action<WeaponRequest> WeaponRequestExpired;

        private readonly int[] _score = new int[2];
        private int _debugPlayedOffset;
        private readonly int[] _lossStreak = new int[2];
        private int _phaseTicksRemaining;
        private int _roundClockTicks;
        private long _liveTicks;
        private long _eventSequence;
        private bool _roundSettled;
        private List<IncomeBreakdown> _pendingIncome;
        private readonly HashSet<int> _executedBuyOrders = new HashSet<int>();
        private readonly HashSet<int> _executedGiftOrders = new HashSet<int>();
        private readonly GiftReservationBook _requestBook =
            new GiftReservationBook();

        public MatchStateMachine(MatchConfig config, EconomyConfig economy,
            BuyCatalog catalog, MatchSettings settings,
            List<PlayerState> players, ISpikeState spike)
        {
            Config = config != null ? config
                : ScriptableObject.CreateInstance<MatchConfig>();
            Economy = economy != null ? economy : EconomyConfig.CreateDefault();
            Catalog = catalog != null ? catalog : BuyCatalog.CreateDefault();
            Settings = (settings ?? new MatchSettings()).Normalize();
            Format = Settings.Resolve(Config, Economy);
            Players = players != null && players.Count > 0
                ? players : MatchRoster.Create(Settings, null);
            Loadout = new LoadoutService(Catalog)
            {
                DeathDropsBothGuns = Config.DeathDropsBothGuns
            };
            Spike = spike ?? new SpikeStub();
            AttachSpike(Spike);
            Phase = MatchPhase.Setup;
            Half = 1;
            WinnerTeam = -1;
            LastIncome = new List<IncomeBreakdown>();
        }

        public MatchStateMachine(MatchConfig config, EconomyConfig economy,
            BuyCatalog catalog, MatchSettings settings)
            : this(config, economy, catalog, settings, null, null) { }

        // ---- reading the match ------------------------------------------

        public int TicksPerSecond { get { return Math.Max(1, Config.TicksPerSecond); } }

        public int SecondsToTicks(float seconds)
        {
            return Mathf.RoundToInt(seconds * TicksPerSecond);
        }

        public int Score(MatchTeam team) { return _score[(int)team]; }
        public int LossStreak(MatchTeam team) { return _lossStreak[(int)team]; }

        public MatchTeam AttackingTeam
        {
            get
            {
                for (int i = 0; i < Players.Count; i++)
                    if (Players[i].Side == MatchSide.Attack)
                        return Players[i].Team;
                return MatchTeam.Alpha;
            }
        }

        public bool IsPistolRound
        {
            get
            {
                return !IsOvertime && (RoundNumber == 1 ||
                    RoundNumber == Format.RoundsPerHalf + 1);
            }
        }

        /// <summary>The clock the HUD prints: detonation once planted,
        /// the round clock before that, the phase clock elsewhere.</summary>
        public int ClockTicksRemaining
        {
            get
            {
                if (Phase != MatchPhase.RoundLive) return _phaseTicksRemaining;
                return Spike.IsPlanted ? Spike.TicksRemaining
                    : _roundClockTicks;
            }
        }

        public float ClockSecondsRemaining
        {
            get { return ClockTicksRemaining / (float)TicksPerSecond; }
        }

        public int RoundClockTicksRemaining { get { return _roundClockTicks; } }

        public RoundRecord LastRound
        {
            get { return History.Count > 0 ? History[History.Count - 1] : null; }
        }

        public int RoundsForAdr
        {
            get
            {
                return History.Count +
                       (Phase == MatchPhase.RoundLive ? 1 : 0);
            }
        }

        public PlayerState PlayerById(int playerId)
        {
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].PlayerId == playerId) return Players[i];
            return null;
        }

        public List<PlayerState> TeamPlayers(MatchTeam team)
        {
            List<PlayerState> list = new List<PlayerState>();
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].Team == team) list.Add(Players[i]);
            return list;
        }

        /// <summary>Carrier draw for one round: uniform over the whole
        /// attacking roster (human included), reproducible from match
        /// seed + round alone. Pure, so the distribution is testable
        /// without a scene.</summary>
        public static int PickCarrierIndex(long seed, int roundNumber,
            int attackerCount)
        {
            if (attackerCount <= 0) return -1;
            return new MatchRandom(MatchRandom.DeriveSeed(
                seed, 424243, roundNumber)).NextInt(attackerCount);
        }

        public int AliveCount(MatchSide side)
        {
            int n = 0;
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].Side == side && Players[i].Alive) n++;
            return n;
        }

        public float Adr(PlayerState player)
        {
            return MatchStats.Adr(player, RoundsForAdr);
        }

        // ---- running -----------------------------------------------------

        public void StartMatch()
        {
            if (Phase != MatchPhase.Setup) return;
            for (int i = 0; i < Players.Count; i++)
                Players[i].ResetMatchStatistics();
            RoundNumber = 1;
            Half = 1;
            PrepareRound(RoundKind.HalfStart);
        }

        public void Tick(int count)
        {
            for (int i = 0; i < count; i++) Tick();
        }

        public void Tick()
        {
            if (Phase == MatchPhase.Setup || Phase == MatchPhase.MatchEnd)
                return;
            // Submitted events first, clocks second: the boundary rule.
            if (Phase == MatchPhase.RoundLive && Adjudicate()) return;
            CurrentTick++;
            PhaseTicksElapsed++;
            switch (Phase)
            {
                case MatchPhase.BuyPhase:
                    ExecuteDueBuyOrders();
                    _phaseTicksRemaining--;
                    if (_phaseTicksRemaining <= 0) StartLive();
                    break;
                case MatchPhase.RoundLive:
                    _liveTicks++;
                    // Device first, round clock second: a plant channel
                    // completing on the timeout tick (exactly the minimum
                    // clock left at start) is planted, not timed out, and
                    // the frozen clock never decrements under it. The stub
                    // no-ops while unplanted, so stage-2 timing is intact.
                    Spike.Tick();
                    if (!Spike.IsPlanted)
                        _roundClockTicks--;
                    else if (!Config.StopClockOnPlant && _roundClockTicks > 0)
                        _roundClockTicks--;
                    Adjudicate();
                    break;
                case MatchPhase.RoundEnd:
                    _phaseTicksRemaining--;
                    if (_phaseTicksRemaining <= 0) AdvanceAfterRound();
                    break;
                case MatchPhase.Halftime:
                    _phaseTicksRemaining--;
                    if (_phaseTicksRemaining <= 0) BeginSecondHalf();
                    break;
            }
        }

        /// <summary>Debug and tests: finish a timed phase now. A live
        /// round is not skippable here - force a winner instead, so the
        /// settlement path is the only road out of RoundLive.</summary>
        public bool EndPhaseNow()
        {
            switch (Phase)
            {
                case MatchPhase.BuyPhase:
                    ExecuteAllBuyOrders();
                    StartLive();
                    return true;
                case MatchPhase.RoundEnd:
                    AdvanceAfterRound();
                    return true;
                case MatchPhase.Halftime:
                    BeginSecondHalf();
                    return true;
                default:
                    return false;
            }
        }

        private void EnterPhase(MatchPhase phase, int ticks)
        {
            MatchPhase before = Phase;
            Phase = phase;
            PhaseTicksElapsed = 0;
            _phaseTicksRemaining = Math.Max(0, ticks);
            if (PhaseChanged != null && before != phase)
                PhaseChanged(before, phase);
        }

        private void StartLive()
        {
            ExpireWeaponRequests();
            if (Config.RefillAmmoAtRoundStart)
                for (int i = 0; i < Players.Count; i++)
                    Loadout.RefillAll(Players[i]);
            _roundClockTicks = SecondsToTicks(Format.RoundSeconds);
            _liveTicks = 0;
            EnterPhase(MatchPhase.RoundLive, _roundClockTicks);
        }

        // ---- adjudication and settlement --------------------------------

        /// <summary>Judge the live round once. Public so a caller that
        /// just submitted the deciding event need not wait a tick; the
        /// lock makes every later call a no-op.</summary>
        public bool Adjudicate()
        {
            if (Phase != MatchPhase.RoundLive || _roundSettled) return false;
            MatchTeam attack = AttackingTeam;
            MatchTeam defense = MatchSides.Other(attack);
            if (Spike.HasDetonated && Config.DetonationEndsRound)
                return Settle(attack, MatchRoundEndReason.Detonation);
            if (Spike.IsDefused && Config.DefuseEndsRound)
                return Settle(defense, MatchRoundEndReason.Defused);
            if (Config.EliminationEndsRound)
            {
                if (AliveCount(MatchSide.Defense) == 0)
                    return Settle(attack,
                        MatchRoundEndReason.DefendersEliminated);
                if (AliveCount(MatchSide.Attack) == 0 && !Spike.IsPlanted)
                    return Settle(defense,
                        MatchRoundEndReason.AttackersEliminated);
            }
            if (_roundClockTicks <= 0 && !Spike.IsPlanted &&
                Config.TimeExpiryEndsRound)
                return Settle(defense, MatchRoundEndReason.TimeExpired);
            return false;
        }

        private bool Settle(MatchTeam winner, MatchRoundEndReason reason)
        {
            if (_roundSettled) return false;
            _roundSettled = true;
            _score[(int)winner]++;

            RoundRecord record = new RoundRecord
            {
                RoundNumber = RoundNumber,
                Half = Half,
                IsOvertime = IsOvertime,
                OvertimeRound = IsOvertime ? OvertimeRound : 0,
                AttackingTeam = (int)AttackingTeam,
                WinnerTeam = (int)winner,
                Reason = reason,
                ScoreAlphaAfter = _score[0],
                ScoreBravoAfter = _score[1],
                Planted = Spike.IsPlanted,
                PlantedSite = Spike.PlantedSite,
                PlantedByPlayerId = Spike.PlantedByPlayerId,
                DefusedByPlayerId = Spike.DefusedByPlayerId,
                LiveTicks = _liveTicks,
                Kills = Stats.KillsOfRound(RoundNumber)
            };
            PlayerState mvp = MatchStats.RoundMvp(Players);
            record.MvpPlayerId = mvp != null ? mvp.PlayerId : -1;

            List<IncomeBreakdown> income = new List<IncomeBreakdown>();
            for (int i = 0; i < Players.Count; i++)
            {
                PlayerState p = Players[i];
                p.AliveAtRoundEnd = p.Alive;
                RoundIncomeContext context = new RoundIncomeContext
                {
                    Won = p.Team == winner,
                    AliveAtEnd = p.Alive,
                    IsAttacker = p.Side == MatchSide.Attack,
                    TeamPlanted = Spike is SpikeController
                        ? ((SpikeController)Spike).TeamPlantedLatch : Spike.IsPlanted,
                    DefusedByPlayer = Spike.DefusedByPlayerId == p.PlayerId,
                    IsTimeout = reason == MatchRoundEndReason.TimeExpired,
                    IsDetonation = reason == MatchRoundEndReason.Detonation,
                    IsOvertime = IsOvertime,
                    KillsThisRound = p.RoundKills,
                    LossStreakBefore = _lossStreak[(int)p.Team],
                    KillRewardEnabled = !Settings.DisableKillReward
                };
                IncomeBreakdown b = EconomyLogic.Calculate(Economy, p, context);
                income.Add(b);
                record.Players.Add(new RoundPlayerLine
                {
                    PlayerId = p.PlayerId,
                    Team = (int)p.Team,
                    Side = (int)p.Side,
                    Kills = p.RoundKills,
                    Deaths = p.RoundDeaths,
                    Assists = p.RoundAssists,
                    Damage = p.RoundDamage,
                    AliveAtEnd = p.Alive,
                    CreditsAtRoundStart = p.RoundStartCredits,
                    WeaponId = p.BestWeaponId,
                    Income = b
                });
            }
            if (IsOvertime)
            {
                _lossStreak[0] = 0;
                _lossStreak[1] = 0;
            }
            else
            {
                _lossStreak[(int)winner] = 0;
                _lossStreak[(int)MatchSides.Other(winner)]++;
            }
            _pendingIncome = income;
            LastIncome = income;
            History.Add(record);
            if (RoundEnded != null) RoundEnded(record);

            if (Settings.SkipRoundEndDelay)
                AdvanceAfterRound();
            else
                EnterPhase(MatchPhase.RoundEnd,
                    SecondsToTicks(Config.RoundEndSeconds));
            return true;
        }

        private void AdvanceAfterRound()
        {
            int played = History.Count + _debugPlayedOffset;
            if (IsOvertime)
            {
                int lead = _score[0] - _score[1];
                if (Math.Abs(lead) >= Math.Max(1, Config.OvertimeLeadRequired))
                {
                    EndMatch(lead > 0 ? 0 : 1);
                    return;
                }
                if (Config.OvertimeMaxRounds > 0 &&
                    OvertimeRound >= Config.OvertimeMaxRounds)
                {
                    EndMatch(lead == 0 ? -1 : lead > 0 ? 0 : 1);
                    return;
                }
                SwallowPending();
                OvertimeRound++;
                RoundNumber++;
                if (Config.OvertimeSwapEveryRound) SwapSides();
                PrepareRound(RoundKind.Overtime);
                return;
            }

            if (_score[0] >= Format.RoundsToWin ||
                _score[1] >= Format.RoundsToWin)
            {
                EndMatch(_score[0] > _score[1] ? 0 : 1);
                return;
            }
            if (played >= Format.RoundsPerHalf * 2)
            {
                if (_score[0] != _score[1])
                {
                    EndMatch(_score[0] > _score[1] ? 0 : 1);
                    return;
                }
                if (!Format.OvertimeEnabled)
                {
                    EndMatch(-1);
                    return;
                }
                SwallowPending();
                IsOvertime = true;
                Half = 3;
                OvertimeRound = 1;
                RoundNumber++;
                if (Config.OvertimeFirstRoundSwapSides) SwapSides();
                PrepareRound(RoundKind.Overtime);
                return;
            }
            if (played == Format.RoundsPerHalf && Half == 1)
            {
                EnterPhase(MatchPhase.Halftime,
                    SecondsToTicks(Config.HalftimeSeconds));
                return;
            }
            RoundNumber++;
            PrepareRound(RoundKind.Normal);
        }

        private void BeginSecondHalf()
        {
            SwallowPending();
            Half = 2;
            RoundNumber++;
            if (Config.SwapSidesAfterHalf) SwapSides();
            PrepareRound(RoundKind.HalfStart);
        }

        private void EndMatch(int winnerTeam)
        {
            WinnerTeam = winnerTeam;
            IsDraw = winnerTeam < 0;
            if (_pendingIncome != null)
                for (int i = 0; i < _pendingIncome.Count; i++)
                    _pendingIncome[i].NotAppliedMatchEnd = true;
            _pendingIncome = null;
            EnterPhase(MatchPhase.MatchEnd, 0);
            if (MatchEnded != null) MatchEnded();
        }

        private void SwallowPending()
        {
            if (_pendingIncome != null)
                for (int i = 0; i < _pendingIncome.Count; i++)
                    _pendingIncome[i].SwallowedByReset = true;
            _pendingIncome = null;
        }

        private void SwapSides()
        {
            for (int i = 0; i < Players.Count; i++)
                Players[i].Side = MatchSides.Other(Players[i].Side);
        }

        // ---- round preparation -------------------------------------------

        private void PrepareRound(RoundKind kind)
        {
            _roundSettled = false;
            Loadout.ClearDrops();
            Stats.NewRound();
            _executedBuyOrders.Clear();
            _executedGiftOrders.Clear();
            ExpireWeaponRequests();
            WeaponRequests.Clear();
            _requestBook.Clear();

            if (kind == RoundKind.Normal && _pendingIncome != null)
                for (int i = 0; i < _pendingIncome.Count; i++)
                {
                    PlayerState p = PlayerById(_pendingIncome[i].PlayerId);
                    if (p != null)
                        EconomyLogic.Apply(Economy, p, _pendingIncome[i]);
                }
            _pendingIncome = null;

            if (kind == RoundKind.HalfStart && Economy.ClearLossStreakAtHalf)
            {
                _lossStreak[0] = 0;
                _lossStreak[1] = 0;
            }
            if (kind == RoundKind.Overtime)
            {
                _lossStreak[0] = 0;
                _lossStreak[1] = 0;
            }

            for (int i = 0; i < Players.Count; i++)
            {
                PlayerState p = Players[i];
                bool survived = p.AliveAtRoundEnd;
                p.Purchases.Clear();
                p.ResetRoundStatistics();
                p.Alive = true;
                p.Health = PlayerState.MaxHealth;
                p.HasDevice = false;

                if (kind == RoundKind.HalfStart)
                {
                    p.Credits = Format.StartingCredits;
                    Loadout.GiveStartingEquipment(p);
                }
                else if (kind == RoundKind.Overtime)
                {
                    // Set, never added: no balance, income or streak
                    // crosses an overtime boundary.
                    p.Credits = Economy.OvertimeCredits;
                    if (Config.OvertimeKeepsEquipment)
                        Inherit(p, survived);
                    else
                        Loadout.GiveStartingEquipment(p);
                }
                else
                {
                    Inherit(p, survived);
                }
                if (Settings.UnlimitedCredits)
                    p.Credits = Economy.MaxCredits;
                p.RoundStartCredits = p.Credits;
            }

            List<PlayerState> attackers = TeamPlayers(AttackingTeam);
            // Seeded random carrier (stage 3), own stream so buy plans
            // never shift: same seed + round, same carrier, either half.
            // The roster is the WHOLE attacking team, human included -
            // the human carries roughly one attacking round in five
            // (tested over a seed/round grid, 2026-12-17).
            PlayerState carrier = attackers.Count > 0
                ? attackers[PickCarrierIndex(Settings.Seed, RoundNumber,
                    attackers.Count)] : null;
            Spike.Reset(carrier != null ? carrier.PlayerId : -1);
            if (carrier != null) carrier.HasDevice = true;

            float buySeconds = kind == RoundKind.Overtime
                ? (OvertimeRound <= 1 ? Config.OvertimeFirstBuyPhaseSeconds
                    : Config.OvertimeLaterBuyPhaseSeconds)
                : IsPistolRound ? Format.FirstRoundBuyPhaseSeconds
                : Format.BuyPhaseSeconds;
            int buyTicks = SecondsToTicks(buySeconds);
            PlanBotBuys(buyTicks);
            EnterPhase(MatchPhase.BuyPhase, buyTicks);
            CreateBotHumanPayerRequests();
        }

        /// <summary>Survivor keeps guns and the vest's remaining points
        /// (or a restored vest, by config); the dead lose primary and
        /// armour and are reissued the starting pistol. The knife
        /// always stays.</summary>
        private void Inherit(PlayerState p, bool survived)
        {
            if (!survived)
            {
                p.Primary = null;
                p.Sidearm = null;
                p.Armor = ArmorKind.None;
                p.ArmorValue = 0;
            }
            else if (!Config.KeepArmorDurabilityOnSurvive &&
                     p.Armor != ArmorKind.None)
            {
                p.ArmorValue = Catalog.ArmorPoints(p.Armor);
            }
            Loadout.EnsureBasics(p);
        }

        private void PlanBotBuys(int buyTicks)
        {
            LastBuyPlans.Clear();
            bool matchPoint = IsOvertime ||
                _score[0] >= Format.RoundsToWin - 1 ||
                _score[1] >= Format.RoundsToWin - 1;
            bool lastOfHalf = !IsOvertime &&
                (RoundNumber == Format.RoundsPerHalf ||
                 RoundNumber == Format.RoundsPerHalf * 2);
            System.Collections.Generic.HashSet<int> usedDelayTicks = new System.Collections.Generic.HashSet<int>();
            for (int t = 0; t < 2; t++)
            {
                TeamBuyContext context = new TeamBuyContext
                {
                    Players = TeamPlayers((MatchTeam)t),
                    RoundNumber = RoundNumber,
                    IsPistolRound = IsPistolRound,
                    IsOvertime = IsOvertime,
                    LossStreak = _lossStreak[t],
                    IsLastRoundOfHalf = lastOfHalf,
                    IsMatchPoint = matchPoint,
                    MatchSeed = Settings.Seed,
                    TicksPerSecond = TicksPerSecond,
                    BuyPhaseTicks = buyTicks,
                    UsedDelayTicks = usedDelayTicks
                };
                LastBuyPlans.Add(TeamBuyPlanner.Plan(Economy, Catalog,
                    context));
            }
        }

        private void ExecuteDueBuyOrders()
        {
            if (!Settings.AutoBotPurchases) return;
            for (int i = 0; i < LastBuyPlans.Count; i++)
                for (int j = 0; j < LastBuyPlans[i].Orders.Count; j++)
                {
                    PlayerBuyOrder order = LastBuyPlans[i].Orders[j];
                    if (order.DelayTicks <= PhaseTicksElapsed)
                        ExecuteOrder(order);
                    int giftTick = order.GiftDelayTicks >= 0
                        ? order.GiftDelayTicks : order.DelayTicks;
                    if (giftTick <= PhaseTicksElapsed)
                        ExecuteGift(order);
                }
            ExecuteDueWeaponRequests();
        }

        private void ExecuteAllBuyOrders()
        {
            if (!Settings.AutoBotPurchases) return;
            for (int i = 0; i < LastBuyPlans.Count; i++)
                for (int j = 0; j < LastBuyPlans[i].Orders.Count; j++)
                {
                    ExecuteOrder(LastBuyPlans[i].Orders[j]);
                    ExecuteGift(LastBuyPlans[i].Orders[j]);
                }
            ExecuteDueWeaponRequests(true);
        }

        private void ExecuteOrder(PlayerBuyOrder order)
        {
            if (!_executedBuyOrders.Add(order.PlayerId)) return;
            PlayerState p = PlayerById(order.PlayerId);
            if (p == null) return;
            for (int i = 0; i < order.ItemIds.Count; i++)
                Loadout.TryBuy(p, order.ItemIds[i], Context());
        }

        /// <summary>The volunteered gift, on its own seeded tick,
        /// re-judged against actual credits and the recipient's actual
        /// slots: a plan written at the top of the phase must not
        /// overspend or duplicate if purchases landed differently.
        /// Delivery is EquipDirect through TryBuyFor (payer pays,
        /// recipient receives, replaced weapon drops at the
        /// recipient's feet, refund is the payer's); the drop/toss
        /// judgement for a physical fulfilment lives in
        /// GiftPlanner.DecideDelivery and needs a Loadout drop API
        /// before it can execute - see the patch report.</summary>
        private void ExecuteGift(PlayerBuyOrder order)
        {
            if (order.GiftRecipientId < 0 ||
                string.IsNullOrEmpty(order.GiftItemId))
                return;
            if (!_executedGiftOrders.Add(order.PlayerId)) return;
            PlayerState p = PlayerById(order.PlayerId);
            if (p == null) return;
            PlayerState recipient = PlayerById(order.GiftRecipientId);
            int price = Catalog.PriceOf(order.GiftItemId);
            if (recipient != null && recipient.Team == p.Team &&
                recipient.Alive && recipient.Primary == null &&
                (Settings.UnlimitedCredits ||
                 p.Credits - price >= Economy.BotBuy.GiftReserveCredits))
            {
                LoadoutTransaction tx = Loadout.TryBuyFor(p, recipient,
                    order.GiftItemId, Context());
                if (tx.Success)
                {
                    MarkRequestFulfilled(recipient.PlayerId,
                        order.GiftItemId, p.PlayerId);
                    if (GiftDelivered != null)
                        GiftDelivered(p.PlayerId, recipient.PlayerId,
                            order.GiftItemId);
                }
            }
        }

        // ---- weapon requests (patch v2) -------------------------------

        /// <summary>b19: poor Alpha bots ask the HUMAN for a rifle.
        /// Conditions, all required: not a pistol round, a human is
        /// on Alpha (bot-only batches never ask), the bot is alive
        /// with no primary, its credits are below the cheapest rifle
        /// price (2900 with the shipped catalog, read from the
        /// catalog, never hard-coded), and no bot gift is already
        /// planned for it. The request waits in AwaitHumanPayer:
        /// bot payers never reserve it, only the human clicking the
        /// team-mate card (TryBuyFor) answers it, and refunding that
        /// purchase reopens it.</summary>
        private void CreateBotHumanPayerRequests()
        {
            if (IsPistolRound) return;
            bool humanOnAlpha = false;
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].IsHuman &&
                    Players[i].Team == MatchTeam.Alpha)
                    humanOnAlpha = true;
            if (!humanOnAlpha) return;
            int cheapestRifle = Catalog.CheapestRiflePrice;
            for (int i = 0; i < Players.Count; i++)
            {
                PlayerState bot = Players[i];
                if (bot.IsHuman || bot.Team != MatchTeam.Alpha ||
                    !bot.Alive || bot.Primary != null ||
                    bot.Credits >= cheapestRifle)
                    continue;
                bool giftPlanned = false;
                for (int p = 0; p < LastBuyPlans.Count && !giftPlanned; p++)
                    for (int o = 0; o < LastBuyPlans[p].Orders.Count; o++)
                        if (LastBuyPlans[p].Orders[o].GiftRecipientId ==
                            bot.PlayerId)
                            giftPlanned = true;
                if (giftPlanned) continue;
                MatchRandom rng = new MatchRandom(
                    MatchRandom.DeriveSeed(Settings.Seed, 424243,
                        RoundNumber * 31 + bot.PlayerId));
                string itemId = rng.Chance(
                        Economy.BotBuy.VandalPreferencePercent)
                    ? ItemIds.Vandal : ItemIds.Phantom;
                BuyCatalog.Entry entry = Catalog.Find(itemId);
                if (entry == null) continue;
                WeaponRequest request = new WeaponRequest
                {
                    RequesterId = bot.PlayerId,
                    ItemId = itemId,
                    Price = entry.Price,
                    RoundNumber = RoundNumber,
                    CreatedPhaseTick = PhaseTicksElapsed,
                    EarliestFulfilTick = PhaseTicksElapsed,
                    State = WeaponRequestState.AwaitHumanPayer
                };
                WeaponRequests.Add(request);
                if (WeaponRequested != null) WeaponRequested(request);
            }
        }

        /// <summary>Close the requester's open request for this item
        /// as fulfilled by payerId (any open state, AwaitHumanPayer
        /// included), releasing any bot reservation lock.</summary>
        private void MarkRequestFulfilled(int requesterId,
            string itemId, int payerId)
        {
            for (int i = 0; i < WeaponRequests.Count; i++)
            {
                WeaponRequest r = WeaponRequests[i];
                if (r.RequesterId != requesterId || !r.IsOpen ||
                    r.ItemId != itemId)
                    continue;
                _requestBook.Release(requesterId, r.Price);
                r.State = WeaponRequestState.Fulfilled;
                r.ReservedByPayerId = -1;
                r.FulfilledByPayerId = payerId;
                return;
            }
        }

        /// <summary>Ask team-mates to buy itemId for the requester.
        /// Buy phase only, one open request per player (a new ask
        /// replaces the old), priced from the catalog now. A bot with
        /// real surplus reserves the money immediately (the lock stops
        /// a second bot promising it) and fulfils after the seeded
        /// 1-5 s response delay; with no payer yet the request stays
        /// pending and is re-judged every tick until the phase ends.
        /// Returns the request, or null when refused.</summary>
        public WeaponRequest RequestWeapon(int requesterId, string itemId)
        {
            PlayerState requester = PlayerById(requesterId);
            BuyCatalog.Entry entry = Catalog.Find(itemId);
            if (requester == null || entry == null || !entry.InShop ||
                Phase != MatchPhase.BuyPhase || !requester.Alive)
                return null;
            if (requester.HasWeaponId(itemId)) return null;
            for (int i = WeaponRequests.Count - 1; i >= 0; i--)
                if (WeaponRequests[i].RequesterId == requesterId &&
                    WeaponRequests[i].IsOpen)
                {
                    _requestBook.Release(requesterId,
                        WeaponRequests[i].Price);
                    WeaponRequests[i].State =
                        WeaponRequestState.Cancelled;
                }
            MatchRandom rng = new MatchRandom(MatchRandom.DeriveSeed(
                Settings.Seed, 515063, RoundNumber * 31 + requesterId));
            float response = GiftPlanner.SeededDelaySeconds(rng,
                Economy.BotBuy.RequestResponseMinSeconds,
                Economy.BotBuy.RequestResponseMaxSeconds);
            WeaponRequest request = new WeaponRequest
            {
                RequesterId = requesterId,
                ItemId = itemId,
                Price = entry.Price,
                RoundNumber = RoundNumber,
                CreatedPhaseTick = PhaseTicksElapsed,
                EarliestFulfilTick = PhaseTicksElapsed +
                    SecondsToTicks(response)
            };
            WeaponRequests.Add(request);
            TryReserveRequestPayer(request);
            if (WeaponRequested != null) WeaponRequested(request);
            return request;
        }

        public bool CancelWeaponRequest(int requesterId)
        {
            for (int i = 0; i < WeaponRequests.Count; i++)
            {
                WeaponRequest r = WeaponRequests[i];
                if (r.RequesterId == requesterId && r.IsOpen)
                {
                    _requestBook.Release(requesterId, r.Price);
                    r.State = WeaponRequestState.Cancelled;
                    r.ReservedByPayerId = -1;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Teammate-panel markers for one team's open
        /// requests (who / what / price / reserved).</summary>
        public List<RequestMarker> RequestMarkersFor(MatchTeam team)
        {
            HashSet<int> ids = new HashSet<int>();
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].Team == team) ids.Add(Players[i].PlayerId);
            return GiftPlanner.MarkersFor(WeaponRequests, ids);
        }

        /// <summary>Find a bot payer whose surplus (credits minus the
        /// reserve they must keep; their own planned spend is already
        /// gone from the purse once their order executed, and the
        /// execution re-check covers the not-yet-executed case) covers
        /// the request, and lock it. Richest surplus first.</summary>
        private bool TryReserveRequestPayer(WeaponRequest request)
        {
            // AwaitHumanPayer is the human's to answer; a bot payer
            // must never reserve (and so never fulfil) it.
            if (request.State == WeaponRequestState.AwaitHumanPayer)
                return false;
            PlayerState requester = PlayerById(request.RequesterId);
            if (requester == null) return false;
            int bestId = -1;
            int bestSurplus = -1;
            for (int i = 0; i < Players.Count; i++)
            {
                PlayerState payer = Players[i];
                if (payer.IsHuman || payer.Team != requester.Team ||
                    payer.PlayerId == requester.PlayerId || !payer.Alive)
                    continue;
                int surplus = GiftPlanner.Surplus(payer.Credits,
                    PlannedOwnSpend(payer.PlayerId),
                    Economy.BotBuy.GiftReserveCredits) -
                    _requestBook.PromisedBy(payer.PlayerId);
                if (surplus < request.Price || surplus <= bestSurplus)
                    continue;
                bestId = payer.PlayerId;
                bestSurplus = surplus;
            }
            if (bestId < 0) return false;
            _requestBook.DeclareSurplus(bestId,
                GiftPlanner.Surplus(PlayerById(bestId).Credits,
                    PlannedOwnSpend(bestId),
                    Economy.BotBuy.GiftReserveCredits));
            if (!_requestBook.TryReserve(bestId, request.RequesterId,
                    request.Price))
                return false;
            request.ReservedByPayerId = bestId;
            request.State = WeaponRequestState.Reserved;
            return true;
        }

        /// <summary>What this bot still plans to spend this buy
        /// phase: its own unexecuted order items PLUS its unexecuted
        /// planned gift price (b19: omitting the gift let the same
        /// credits be promised to a gift and a request - the double
        /// commitment). Each half drops out only when that order
        /// actually executed and the money really left the purse.</summary>
        private int PlannedOwnSpend(int payerId)
        {
            for (int i = 0; i < LastBuyPlans.Count; i++)
                for (int j = 0; j < LastBuyPlans[i].Orders.Count; j++)
                {
                    PlayerBuyOrder order = LastBuyPlans[i].Orders[j];
                    if (order.PlayerId != payerId) continue;
                    int spend = 0;
                    if (!_executedBuyOrders.Contains(payerId))
                        for (int k = 0; k < order.ItemIds.Count; k++)
                            spend += Catalog.PriceOf(order.ItemIds[k]);
                    if (!_executedGiftOrders.Contains(payerId) &&
                        order.GiftRecipientId >= 0 &&
                        !string.IsNullOrEmpty(order.GiftItemId))
                        spend += Catalog.PriceOf(order.GiftItemId);
                    return spend;
                }
            return 0;
        }

        private void ExecuteDueWeaponRequests(bool forceAll = false)
        {
            for (int i = 0; i < WeaponRequests.Count; i++)
            {
                WeaponRequest r = WeaponRequests[i];
                if (!r.IsOpen) continue;
                PlayerState requester = PlayerById(r.RequesterId);
                if (requester == null || !requester.Alive ||
                    requester.HasWeaponId(r.ItemId))
                {
                    _requestBook.Release(r.RequesterId, r.Price);
                    r.State = WeaponRequestState.Cancelled;
                    continue;
                }
                if (r.State == WeaponRequestState.AwaitHumanPayer)
                    continue; // only the human's card click answers
                if (r.State == WeaponRequestState.Pending)
                    TryReserveRequestPayer(r);
                if (r.State != WeaponRequestState.Reserved) continue;
                if (!forceAll && PhaseTicksElapsed < r.EarliestFulfilTick)
                    continue;
                PlayerState payer = PlayerById(r.ReservedByPayerId);
                bool ok = payer != null && payer.Alive &&
                    (Settings.UnlimitedCredits ||
                     payer.Credits - PlannedOwnSpend(payer.PlayerId) -
                     r.Price >= Economy.BotBuy.GiftReserveCredits);
                _requestBook.Release(r.RequesterId, r.Price);
                if (ok)
                {
                    LoadoutTransaction tx = Loadout.TryBuyFor(payer,
                        requester, r.ItemId, Context());
                    if (tx.Success)
                    {
                        r.State = WeaponRequestState.Fulfilled;
                        r.FulfilledByPayerId = payer.PlayerId;
                        if (GiftDelivered != null)
                            GiftDelivered(payer.PlayerId,
                                requester.PlayerId, r.ItemId);
                        continue;
                    }
                }
                // Payer's money moved: back to pending for another bot,
                // never a double charge and never a silent drop.
                r.ReservedByPayerId = -1;
                r.State = WeaponRequestState.Pending;
            }
        }

        private void ExpireWeaponRequests()
        {
            for (int i = 0; i < WeaponRequests.Count; i++)
            {
                WeaponRequest r = WeaponRequests[i];
                if (!r.IsOpen) continue;
                _requestBook.Release(r.RequesterId, r.Price);
                r.State = WeaponRequestState.Expired;
                if (WeaponRequestExpired != null)
                    WeaponRequestExpired(r);
            }
        }

        private BuyContext Context()
        {
            return new BuyContext(RoundNumber, Economy.MaxCredits,
                Settings.UnlimitedCredits);
        }

        // ---- player actions ----------------------------------------------

        /// <summary>Buy-phase and buy-zone gate in one place. Runtime
        /// answers the zone question; the phase is never negotiable, so
        /// a menu left open past the barriers buys nothing.</summary>
        public LoadoutTransaction TryBuy(int playerId, string itemId,
            bool inBuyZone)
        {
            PlayerState p = PlayerById(playerId);
            if (p == null || Phase != MatchPhase.BuyPhase || !inBuyZone)
                return LoadoutTransaction.Fail(TransactionResult.Blocked,
                    itemId);
            return Loadout.TryBuy(p, itemId, Context());
        }

        public LoadoutTransaction TryRefund(int playerId, string itemId)
        {
            PlayerState p = PlayerById(playerId);
            if (p == null || Phase != MatchPhase.BuyPhase)
                return LoadoutTransaction.Fail(TransactionResult.Blocked,
                    itemId);
            return Loadout.TryRefund(p, itemId, Context());
        }

        public BuyOffer OfferFor(int playerId, string itemId)
        {
            PlayerState p = PlayerById(playerId);
            return p != null ? Loadout.Offer(p, itemId, Context())
                : new BuyOffer { ItemId = itemId, Status = BuyStatus.Blocked };
        }

        /// <summary>Buy itemId for a team-mate with the payer's credits
        /// (the human clicking a requesting team-mate's card, b19).
        /// Same buy-phase/zone gate as a self purchase; the recipient
        /// must be a living team-mate, so a stale UI selection can
        /// never fund an opponent. Success fulfils the recipient's
        /// open request for the item and fires GiftDelivered.</summary>
        public LoadoutTransaction TryBuyFor(int payerId, int recipientId,
            string itemId, bool inBuyZone)
        {
            PlayerState payer = PlayerById(payerId);
            PlayerState recipient = PlayerById(recipientId);
            if (payer == null || recipient == null ||
                Phase != MatchPhase.BuyPhase || !inBuyZone ||
                recipient.Team != payer.Team || !recipient.Alive ||
                recipientId == payerId)
                return LoadoutTransaction.Fail(TransactionResult.Blocked,
                    itemId);
            LoadoutTransaction tx = Loadout.TryBuyFor(payer, recipient,
                itemId, Context());
            if (tx.Success)
            {
                MarkRequestFulfilled(recipientId, itemId, payerId);
                if (GiftDelivered != null)
                    GiftDelivered(payerId, recipientId, itemId);
            }
            return tx;
        }

        /// <summary>Refund a gift the payer bought for the recipient;
        /// money returns to the payer, equipment unwinds on the
        /// recipient (LoadoutService owns the anti-copy rules). When
        /// the refunded purchase had answered a poor bot's
        /// AwaitHumanPayer request and the bot is still gunless and
        /// poor, the request reopens for the human (b19).</summary>
        public LoadoutTransaction TryRefundFor(int payerId,
            int recipientId, string itemId)
        {
            PlayerState payer = PlayerById(payerId);
            PlayerState recipient = PlayerById(recipientId);
            if (payer == null || recipient == null ||
                Phase != MatchPhase.BuyPhase ||
                recipient.Team != payer.Team)
                return LoadoutTransaction.Fail(TransactionResult.Blocked,
                    itemId);
            LoadoutTransaction tx = Loadout.TryRefund(payer, recipient,
                itemId, Context());
            if (tx.Success && payer.IsHuman && !recipient.IsHuman &&
                recipient.Team == MatchTeam.Alpha && !IsPistolRound &&
                recipient.Primary == null &&
                recipient.Credits < Catalog.CheapestRiflePrice)
                for (int i = 0; i < WeaponRequests.Count; i++)
                {
                    WeaponRequest r = WeaponRequests[i];
                    if (r.RequesterId != recipientId ||
                        r.ItemId != itemId ||
                        r.State != WeaponRequestState.Fulfilled ||
                        r.FulfilledByPayerId != payerId ||
                        r.RoundNumber != RoundNumber)
                        continue;
                    r.State = WeaponRequestState.AwaitHumanPayer;
                    r.ReservedByPayerId = -1;
                    r.FulfilledByPayerId = -1;
                    if (WeaponRequested != null) WeaponRequested(r);
                    break;
                }
            return tx;
        }

        public bool HasRefundableGift(int payerId, int recipientId,
            string itemId)
        {
            PlayerState payer = PlayerById(payerId);
            PlayerState recipient = PlayerById(recipientId);
            return payer != null && recipient != null &&
                   Loadout.HasRefundableGift(payer, recipient, itemId,
                       RoundNumber);
        }

        public BuyOffer OfferForTeammate(int payerId, int recipientId,
            string itemId)
        {
            PlayerState payer = PlayerById(payerId);
            PlayerState recipient = PlayerById(recipientId);
            return payer != null && recipient != null
                ? Loadout.OfferFor(payer, recipient, itemId, Context())
                : new BuyOffer { ItemId = itemId, Status = BuyStatus.Blocked };
        }

        /// <summary>Voluntary weapon drop (G): the gun in the named slot
        /// becomes a normal pickable drop. Knife/device never reach
        /// here (slot gate in LoadoutService); buy phase and live round
        /// only, alive only. Null = refused, nothing changed.</summary>
        public DroppedWeapon TryDropWeapon(int playerId,
            EquipmentSlot slot, Vector3 position)
        {
            PlayerState p = PlayerById(playerId);
            if (p == null || !p.Alive ||
                (Phase != MatchPhase.BuyPhase &&
                 Phase != MatchPhase.RoundLive))
                return null;
            return Loadout.DropEquipped(p, slot, RoundNumber, position);
        }

        /// <summary>What follows this round, for the buy menu's floor:
        /// a half start, an overtime round, a round that may end the
        /// match, or an ordinary one.</summary>
        public NextRoundSituation SituationAfterThisRound()
        {
            if (IsOvertime) return NextRoundSituation.Overtime;
            if (_score[0] >= Format.RoundsToWin - 1 ||
                _score[1] >= Format.RoundsToWin - 1)
                return NextRoundSituation.MatchMayEnd;
            if (RoundNumber == Format.RoundsPerHalf)
                return NextRoundSituation.HalfStart;
            // The last regulation round may end the match or open
            // overtime; which is unknowable in the buy phase, so the
            // readout is the labelled formula, never a promised 5000.
            if (RoundNumber >= Format.RoundsPerHalf * 2)
                return NextRoundSituation.MatchMayEnd;
            if (_score[0] >= Format.RoundsToWin - 1 ||
                _score[1] >= Format.RoundsToWin - 1)
                return NextRoundSituation.MatchMayEnd;
            return NextRoundSituation.Normal;
        }

        public MinNextCredits MinNextFor(int playerId)
        {
            PlayerState p = PlayerById(playerId);
            if (p == null) return new MinNextCredits();
            return EconomyLogic.MinimumNext(Economy, p.Credits,
                _lossStreak[(int)p.Team], SituationAfterThisRound(),
                Format.StartingCredits, p.Side == MatchSide.Attack);
        }

        public LoadoutTransaction TryPickup(int playerId, long dropId)
        {
            PlayerState p = PlayerById(playerId);
            if (p == null || Phase == MatchPhase.Setup ||
                Phase == MatchPhase.MatchEnd)
                return LoadoutTransaction.Fail(TransactionResult.Blocked, "");
            return Loadout.TryPickup(p, dropId, RoundNumber);
        }

        /// <summary>
        /// The single damage gate. Only a live round takes damage - buy,
        /// round-end and half-time submissions are refused here, not in
        /// each weapon and bot - friendly fire follows the setting, and
        /// applied damage is clamped to the health and armour actually
        /// present. The caller splits armour first (Runtime's
        /// DamageCalculator, same 66); death, drops, the device and the
        /// statistics all settle inside this call, stamped with the
        /// current tick and the next event sequence.
        /// </summary>
        public DamageOutcome ApplyDamage(int attackerId, int victimId,
            int healthDamage, int armorDamage, string weaponId,
            bool headshot, Vector3 victimPosition,
            bool throughWall = false)
        {
            DamageOutcome outcome = new DamageOutcome();
            PlayerState victim = PlayerById(victimId);
            PlayerState attacker = PlayerById(attackerId);
            if (Phase != MatchPhase.RoundLive || victim == null ||
                !victim.Alive)
                return outcome;
            if (attacker != null && attacker.Team == victim.Team &&
                attacker.PlayerId != victim.PlayerId &&
                !Settings.FriendlyFire)
                return outcome;

            outcome.ArmorDamage = Mathf.Clamp(armorDamage, 0,
                victim.ArmorValue);
            outcome.HealthDamage = Mathf.Clamp(healthDamage, 0,
                victim.Health);
            if (outcome.ArmorDamage == 0 && outcome.HealthDamage == 0)
                return outcome;
            outcome.Applied = true;
            victim.ArmorValue -= outcome.ArmorDamage;
            if (victim.ArmorValue <= 0)
            {
                victim.ArmorValue = 0;
                victim.Armor = ArmorKind.None;
            }
            victim.Health -= outcome.HealthDamage;
            Stats.RecordDamage(attacker, victim,
                outcome.HealthDamage + outcome.ArmorDamage, CurrentTick,
                throughWall);
            if (victim.Health <= 0)
            {
                outcome.Died = true;
                outcome.Kill = Kill(attacker, victim, weaponId, headshot,
                    victimPosition, throughWall);
            }
            return outcome;
        }

        /// <summary>A death with no damage line: falls, debug, the
        /// carrier-died button. Live rounds only.</summary>
        public KillFeedEntry ReportDeath(int victimId, int killerId,
            string weaponId, Vector3 position)
        {
            PlayerState victim = PlayerById(victimId);
            if (Phase != MatchPhase.RoundLive || victim == null ||
                !victim.Alive)
                return null;
            return Kill(PlayerById(killerId), victim, weaponId, false,
                position);
        }

        private KillFeedEntry Kill(PlayerState killer, PlayerState victim,
            string weaponId, bool headshot, Vector3 position,
            bool throughWall = false)
        {
            victim.Alive = false;
            victim.Health = 0;
            victim.LastKnownPosition = position;
            Loadout.DropOnDeath(victim, RoundNumber, position);
            SpikeController real = Spike as SpikeController;
            if (real != null)
                real.NotifyPlayerDied(victim.PlayerId, position);
            else if (Spike.CarrierPlayerId == victim.PlayerId)
                Spike.CarrierDied();
            victim.HasDevice = false;
            KillFeedEntry entry = Stats.RecordKill(Players, killer, victim,
                weaponId, headshot, CurrentTick, ++_eventSequence,
                RoundNumber, SecondsToTicks(Config.AssistWindowSeconds),
                throughWall);
            if (PlayerDied != null) PlayerDied(entry);
            return entry;
        }

        // ---- scoreboard ---------------------------------------------------

        public List<ScoreboardRow> ScoreboardFor(MatchTeam viewer)
        {
            List<ScoreboardRow> rows = new List<ScoreboardRow>();
            for (int i = 0; i < Players.Count; i++)
            {
                PlayerState p = Players[i];
                bool ally = p.Team == viewer || Settings.DebugFullInformation;
                ScoreboardRow row = new ScoreboardRow
                {
                    PlayerId = p.PlayerId,
                    DisplayName = p.DisplayName,
                    Team = p.Team,
                    Side = p.Side,
                    IsHuman = p.IsHuman,
                    Alive = p.Alive,
                    Health = p.Health,
                    Kills = p.Kills,
                    Deaths = p.Deaths,
                    Assists = p.Assists,
                    DamageDealt = p.DamageDealt,
                    Adr = Adr(p),
                    FirstKills = p.FirstKills
                };
                if (ally)
                {
                    row.Credits = p.Credits;
                    row.RoundStartCredits = p.RoundStartCredits;
                }
                else if (Config.ShowEnemyRoundStartCredits)
                {
                    row.RoundStartCredits = p.RoundStartCredits;
                }
                if (ally || Config.ShowEnemyCurrentEquipment)
                {
                    row.WeaponId = p.BestWeaponId;
                    row.ArmorKindValue = (int)p.Armor;
                    row.ArmorValue = p.ArmorValue;
                    row.HasDevice = p.HasDevice;
                }
                rows.Add(row);
            }
            return rows;
        }

        // ---- debug ---------------------------------------------------------

        public bool DebugPlant(int site, int playerId)
        {
            if (Phase != MatchPhase.RoundLive || Spike.IsPlanted)
                return false;
            PlayerState p = PlayerById(playerId);
            if (p == null || !p.Alive || p.Side != MatchSide.Attack)
                p = FirstAlive(MatchSide.Attack, Spike.CarrierPlayerId);
            if (p == null) return false;
            if (!Spike.Plant(site, p.PlayerId,
                    SecondsToTicks(Config.DetonationSeconds)))
                return false;
            if (!(Spike is SpikeController)) p.Plants++;
            for (int i = 0; i < Players.Count; i++)
                Players[i].HasDevice = false;
            ++_eventSequence;
            return true;
        }

        public bool DebugDefuse(int playerId)
        {
            if (Phase != MatchPhase.RoundLive || !Spike.IsPlanted)
                return false;
            PlayerState p = PlayerById(playerId);
            if (p == null || !p.Alive || p.Side != MatchSide.Defense)
                p = FirstAlive(MatchSide.Defense, -1);
            if (p == null || !Spike.Defuse(p.PlayerId)) return false;
            if (!(Spike is SpikeController)) p.Defuses++;
            ++_eventSequence;
            return true;
        }

        public bool DebugDetonate()
        {
            if (Phase != MatchPhase.RoundLive || !Spike.IsPlanted)
                return false;
            Spike.Detonate();
            ++_eventSequence;
            return true;
        }

        /// <summary>Kill the carrier where they stand, for the dropped
        /// device path. False when nobody carries it.</summary>
        public bool DebugCarrierDied()
        {
            PlayerState carrier = PlayerById(Spike.CarrierPlayerId);
            if (carrier == null) return false;
            return ReportDeath(carrier.PlayerId, -1, "",
                carrier.LastKnownPosition) != null;
        }

        public bool ForceRoundWin(MatchTeam winner)
        {
            if (Phase == MatchPhase.BuyPhase) StartLive();
            if (Phase != MatchPhase.RoundLive) return false;
            return Settle(winner, MatchRoundEndReason.Forced);
        }

        /// <summary>Debug credits, capped at the moment they land like
        /// every other crediting.</summary>
        /// <summary>Probe staging only (b19 capture): create the same
        /// AwaitHumanPayer request CreateBotHumanPayerRequests would
        /// create for a poor Alpha bot, through the same event, so
        /// the request card + banner can be photographed in round 1.
        /// Never called by gameplay or batch paths.</summary>
        public WeaponRequest DebugStageHumanPayerRequest(int botId,
            string itemId)
        {
            PlayerState bot = PlayerById(botId);
            BuyCatalog.Entry entry = Catalog.Find(itemId);
            if (bot == null || bot.IsHuman || entry == null ||
                bot.Team != MatchTeam.Alpha || !bot.Alive ||
                bot.Primary != null || Phase != MatchPhase.BuyPhase)
                return null;
            WeaponRequest request = new WeaponRequest
            {
                RequesterId = botId,
                ItemId = itemId,
                Price = entry.Price,
                RoundNumber = RoundNumber,
                CreatedPhaseTick = PhaseTicksElapsed,
                EarliestFulfilTick = PhaseTicksElapsed,
                State = WeaponRequestState.AwaitHumanPayer
            };
            WeaponRequests.Add(request);
            if (WeaponRequested != null) WeaponRequested(request);
            return request;
        }

        public void AddCredits(int playerId, int amount)
        {
            PlayerState p = PlayerById(playerId);
            if (p == null) return;
            long next = (long)p.Credits + amount;
            p.Credits = (int)Math.Max(0L, Math.Min((long)Economy.MaxCredits, next));
        }

        public bool SkipToHalftime()
        {
            if (IsOvertime || Half != 1 || Phase == MatchPhase.Setup ||
                Phase == MatchPhase.MatchEnd)
                return false;
            RoundNumber = Format.RoundsPerHalf;
            _debugPlayedOffset = Math.Max(_debugPlayedOffset, Format.RoundsPerHalf - History.Count);
            EnterPhase(MatchPhase.Halftime,
                SecondsToTicks(Config.HalftimeSeconds));
            return true;
        }

        /// <summary>Debug jump: score tied at the half length, first
        /// overtime round prepared by the normal overtime rules. The
        /// history keeps only rounds actually played, so a debug match
        /// is visibly a debug match in its JSON.</summary>
        public bool SkipToOvertime()
        {
            if (Phase == MatchPhase.Setup || Phase == MatchPhase.MatchEnd)
                return false;
            SwallowPending();
            _score[0] = Format.RoundsPerHalf;
            _score[1] = Format.RoundsPerHalf;
            IsOvertime = true;
            Half = 3;
            OvertimeRound = 1;
            RoundNumber = Format.RoundsPerHalf * 2 + 1;
            _debugPlayedOffset = Math.Max(_debugPlayedOffset, Format.RoundsPerHalf * 2 - History.Count);
            if (Config.OvertimeFirstRoundSwapSides) SwapSides();
            PrepareRound(RoundKind.Overtime);
            return true;
        }

        /// <summary>Real-device bookkeeping: statistics and HasDevice
        /// follow the controller's own events. Plant money is deliberately
        /// absent here - planting only marks the round planted and the
        /// stage-2 settlement ledger pays every attacker +300 exactly
        /// once at round end (user "only when the plant completes" is the
        /// eligibility mark; paying instantly too would double it).</summary>
        private void AttachSpike(ISpikeState spike)
        {
            SpikeController c = spike as SpikeController;
            if (c == null) return;
            c.Planted += delegate(int site, int playerId)
            {
                PlayerState p = PlayerById(playerId);
                if (p != null) p.Plants++;
                for (int i = 0; i < Players.Count; i++)
                    Players[i].HasDevice = false;
                ++_eventSequence;
            };
            c.Defused += delegate(int playerId)
            {
                PlayerState p = PlayerById(playerId);
                if (p != null) p.Defuses++;
                ++_eventSequence;
            };
            c.PickedUp += delegate(int playerId)
            {
                for (int i = 0; i < Players.Count; i++)
                    Players[i].HasDevice = Players[i].PlayerId == playerId;
            };
            c.DroppedAt += delegate(Vector3 at)
            {
                for (int i = 0; i < Players.Count; i++)
                    Players[i].HasDevice = false;
            };
        }

        /// <summary>Debug stub/real toggle. Only while unplanted: the
        /// carrier carries over, channels and checkpoints do not.</summary>
        public bool ReplaceSpike(ISpikeState next)
        {
            if (next == null || Spike.IsPlanted) return false;
            int carrier = Spike.CarrierPlayerId;
            Spike = next;
            AttachSpike(Spike);
            Spike.Reset(carrier);
            for (int i = 0; i < Players.Count; i++)
                Players[i].HasDevice = Players[i].PlayerId == carrier;
            return true;
        }

        private PlayerState FirstAlive(MatchSide side, int preferredId)
        {
            PlayerState preferred = PlayerById(preferredId);
            if (preferred != null && preferred.Alive &&
                preferred.Side == side)
                return preferred;
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].Side == side && Players[i].Alive)
                    return Players[i];
            return null;
        }
    }
}
