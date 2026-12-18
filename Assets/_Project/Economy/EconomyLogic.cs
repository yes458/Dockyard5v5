using System;
using FpsTraining.Loadout;

namespace FpsTraining.Economy
{
    public enum IncomeBaseKind
    {
        Win = 0,
        LossStreak = 1,
        /// <summary>Lost but kept the gun: the flat alive payment.</summary>
        LossAlive = 2,
        /// <summary>Attacker alive at an unplanted timeout, paid the
        /// full streak value by the config switch.</summary>
        TimeoutFullLoss = 3,
        /// <summary>Overtime pays no income at all; credits are set.</summary>
        Overtime = 4
    }

    /// <summary>
    /// One player's round income, itemised for the buy-phase panel and
    /// the saved JSON. Gross is what the round earned, TruncatedByCap
    /// is what the 9000 ceiling ate, Credited is what actually lands -
    /// the panel shows all three instead of silently capping. A
    /// breakdown computed at round end may still never be paid: a half
    /// or overtime reset swallows it, and the flags say so rather than
    /// the history pretending the money arrived.
    /// </summary>
    [Serializable]
    public sealed class IncomeBreakdown
    {
        public int PlayerId;
        public IncomeBaseKind BaseKind;
        public int Base;
        public int KillCredits;
        public int PlantCredits;
        public int DefuseCredits;
        public int Gross;
        public int TruncatedByCap;
        public int Credited;
        public int CreditsBefore;
        public int CreditsAfter;
        public int LossStreakBefore;
        public int LossStreakAfter;
        public bool Applied;
        public bool SwallowedByReset;
        public bool NotAppliedMatchEnd;
    }

    /// <summary>The facts of one finished round for one player. The
    /// match assembly fills this in; the economy never asks who won a
    /// round it cannot see.</summary>
    public struct RoundIncomeContext
    {
        public bool Won;
        public bool AliveAtEnd;
        public bool IsAttacker;
        /// <summary>The device was planted this round (attackers only
        /// are paid, whoever carried it).</summary>
        public bool TeamPlanted;
        public bool DefusedByPlayer;
        /// <summary>The round ended on the clock, unplanted.</summary>
        public bool IsTimeout;
        /// <summary>The device detonated. With TeamPlanted (the device
        /// was planted at all, read from either side) this is what
        /// narrows the flat survivor payment to its two documented
        /// cases.</summary>
        public bool IsDetonation;
        public bool IsOvertime;
        public int KillsThisRound;
        public int LossStreakBefore;
        public bool KillRewardEnabled;
    }

    /// <summary>What the next round is, for the minimum-next-round
    /// readout. MatchMayEnd still shows the formula, labelled.</summary>
    public enum NextRoundSituation
    {
        Normal = 0,
        HalfStart = 1,
        Overtime = 2,
        MatchMayEnd = 3
    }

    public struct MinNextCredits
    {
        /// <summary>The specification planning formula: remaining plus
        /// the streak value one more loss pays a DEAD player, capped.
        /// Not a mathematical minimum - see AbsoluteFloor.</summary>
        public int Amount;
        /// <summary>The true floor over every loss branch: the flat
        /// survivor payment is lower than the streak table, so a loser
        /// who stays alive in a documented survivor case ends here.
        /// The UI must label Amount "if we lose and I die" (or show
        /// both), never plain "minimum".</summary>
        public int AbsoluteFloor;
        public NextRoundSituation Situation;
        /// <summary>True when Amount is the loss formula but the match
        /// may simply be over; the UI labels it instead of promising
        /// money.</summary>
        public bool IsFormulaOnly;
    }

    /// <summary>
    /// Pure money arithmetic. Income is computed at round end and paid
    /// when the next buy phase opens - the state machine owns that
    /// timing - so Calculate never mutates the player and Apply does
    /// nothing but land the credited amount under the cap.
    ///
    /// The table (rules check 2026-12-16; the money table itself is
    /// consistent second-hand sources, not an official total table):
    /// win 3000 and the streak clears; a loss pays the streak value for
    /// the streak INCLUDING this round (1900/2400/2900) - the streak
    /// is incremented first, then read, exactly once. The flat 1000
    /// survivor payment replaces the streak in only the two documented
    /// cases, attackers alive in an unplanted loss (an official patch
    /// note) and defenders alive at detonation; attackers alive after
    /// a plant is defused get the normal streak plus the plant money.
    /// The streak grows on every loss, alive or not. Kills pay the
    /// killer, a plant pays every attacker, a defuse pays the
    /// configured zero. Order of account, fixed: eligibility is frozen
    /// by the caller at round end, base and bonuses are summed gross,
    /// the 9000 cap truncates the total once per crediting (never per
    /// line, so no line is blamed for the truncation), and
    /// TruncatedByCap records what the ceiling ate. Every other
    /// crediting in the match - refunds, debug grants - caps at the
    /// moment it lands too.
    /// </summary>
    public static class EconomyLogic
    {
        public static IncomeBreakdown Calculate(EconomyConfig config,
            PlayerState player, RoundIncomeContext context)
        {
            IncomeBreakdown b = new IncomeBreakdown
            {
                PlayerId = player.PlayerId,
                CreditsBefore = player.Credits,
                LossStreakBefore = context.LossStreakBefore
            };
            if (context.IsOvertime)
            {
                // Credits are set to the overtime amount each round;
                // no base, no kill money, no streak to grow.
                b.BaseKind = IncomeBaseKind.Overtime;
                b.LossStreakAfter = 0;
                b.CreditsAfter = player.Credits;
                return b;
            }

            if (context.Won)
            {
                b.BaseKind = IncomeBaseKind.Win;
                b.Base = config.WinReward;
                b.LossStreakAfter = 0;
            }
            else
            {
                b.LossStreakAfter = context.LossStreakBefore + 1;
                int streakPay = config.LossRewardForStreak(b.LossStreakAfter);
                bool survivorCase = context.AliveAtEnd &&
                    ((context.IsAttacker && !context.TeamPlanted) ||
                     (!context.IsAttacker && context.IsDetonation));
                if (survivorCase && context.IsTimeout &&
                    context.IsAttacker && config.TimeoutAttackersAliveFullLoss)
                {
                    b.BaseKind = IncomeBaseKind.TimeoutFullLoss;
                    b.Base = streakPay;
                }
                else if (survivorCase)
                {
                    b.BaseKind = IncomeBaseKind.LossAlive;
                    b.Base = config.LossAliveReward;
                }
                else
                {
                    b.BaseKind = IncomeBaseKind.LossStreak;
                    b.Base = streakPay;
                }
            }

            if (context.KillRewardEnabled)
                b.KillCredits = (int)Math.Min(int.MaxValue,
                    (long)Math.Max(0, context.KillsThisRound) * config.KillReward);
            if (context.IsAttacker && context.TeamPlanted)
                b.PlantCredits = config.PlantTeamReward;
            if (context.DefusedByPlayer)
                b.DefuseCredits = config.DefuseReward;

            long gross = (long)b.Base + b.KillCredits + b.PlantCredits + b.DefuseCredits;
            b.Gross = (int)Math.Max(0L, Math.Min(int.MaxValue, gross));
            b.CreditsAfter = (int)Math.Min(config.MaxCredits,
                (long)player.Credits + b.Gross);
            b.Credited = Math.Max(0, b.CreditsAfter - player.Credits);
            b.TruncatedByCap = b.Gross - b.Credited;
            return b;
        }

        /// <summary>Land a computed breakdown. Re-capped against the
        /// credits actually held, so a debug grant between round end
        /// and the buy phase cannot push anybody past the ceiling.</summary>
        public static void Apply(EconomyConfig config, PlayerState player,
            IncomeBreakdown breakdown)
        {
            if (breakdown == null || breakdown.Applied) return;
            // Reconcile the ledger with money actually held (a debug
            // grant while pending must not leave Credited lying).
            int before = player.Credits;
            player.Credits = (int)Math.Min(config.MaxCredits,
                (long)before + breakdown.Gross);
            breakdown.CreditsBefore = before;
            breakdown.CreditsAfter = player.Credits;
            breakdown.Credited = Math.Max(0, player.Credits - before);
            breakdown.TruncatedByCap = breakdown.Gross - breakdown.Credited;
            breakdown.Applied = true;
        }

        /// <summary>
        /// The buy menu's floor for next round: what is left now plus
        /// the streak value one more loss would pay, capped. It is the
        /// specification formula, not a promise about every branch - a
        /// loser who stays alive is paid the flat alive amount instead,
        /// which can be less, and the contract says so out loud. A half
        /// start and an overtime round set credits outright, so those
        /// readouts are the set amounts; a round that may end the match
        /// still shows the formula, flagged.
        /// </summary>
        public static MinNextCredits MinimumNext(EconomyConfig config,
            int creditsRemaining, int currentLossStreak,
            NextRoundSituation situation, int startingCredits,
            bool isAttacker)
        {
            MinNextCredits result = new MinNextCredits
            {
                Situation = situation
            };
            switch (situation)
            {
                case NextRoundSituation.HalfStart:
                    result.Amount = startingCredits;
                    break;
                case NextRoundSituation.Overtime:
                    result.Amount = config.OvertimeCredits;
                    break;
                default:
                {
                    int streak = config.LossRewardForStreak(
                        currentLossStreak + 1);
                    result.Amount = Math.Min(config.MaxCredits,
                        creditsRemaining + streak);
                    // Both sides have a documented flat-survivor branch,
                    // unless the (default-off) full-streak timeout switch
                    // removes the attackers' one.
                    int worstBase = isAttacker &&
                        config.TimeoutAttackersAliveFullLoss
                        ? streak
                        : Math.Min(streak, config.LossAliveReward);
                    result.AbsoluteFloor = Math.Min(config.MaxCredits,
                        creditsRemaining + worstBase);
                    result.IsFormulaOnly =
                        situation == NextRoundSituation.MatchMayEnd;
                    break;
                }
            }
            if (situation == NextRoundSituation.HalfStart ||
                situation == NextRoundSituation.Overtime)
                result.AbsoluteFloor = result.Amount;
            return result;
        }
    }

    /// <summary>
    /// A small deterministic generator (xorshift64*) for bot purchases
    /// and any other seeded match choice. System.Random would also be
    /// seeded, but its sequence is a runtime implementation detail;
    /// this one is twelve lines that can never change under a saved
    /// seed. Not for security, not for spread - for reproducible buys.
    /// </summary>
    public sealed class MatchRandom
    {
        private ulong _state;

        public MatchRandom(long seed)
        {
            // SplitMix64 finaliser so nearby seeds (round 3, round 4)
            // do not start with nearby states. Zero is impossible out
            // of the mix for the seeds we feed it, but guard anyway:
            // xorshift at zero is zero forever.
            ulong z = (ulong)seed + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            _state = z ^ (z >> 31);
            if (_state == 0) _state = 0x9E3779B97F4A7C15UL;
        }

        public ulong NextUInt64()
        {
            ulong x = _state;
            x ^= x >> 12;
            x ^= x << 25;
            x ^= x >> 27;
            _state = x;
            return x * 0x2545F4914F6CDD1DUL;
        }

        /// <summary>Uniform in [0, exclusiveMax). Modulo bias is below
        /// anything a buy weight can feel.</summary>
        public int NextInt(int exclusiveMax)
        {
            if (exclusiveMax <= 0) return 0;
            return (int)(NextUInt64() % (ulong)exclusiveMax);
        }

        public int NextInt(int inclusiveMin, int exclusiveMax)
        {
            return inclusiveMin + NextInt(exclusiveMax - inclusiveMin);
        }

        public bool Chance(int percent)
        {
            if (percent <= 0) return false;
            if (percent >= 100) return true;
            return NextInt(100) < percent;
        }

        /// <summary>Derive a stream seed from a match seed and small
        /// integers (round, team) without collisions between rounds.</summary>
        public static long DeriveSeed(long matchSeed, int a, int b)
        {
            unchecked
            {
                long h = matchSeed * 6364136223846793005L + 1442695040888963407L;
                h ^= (long)(a + 1) * 3202034522624059733L;
                h = h * 6364136223846793005L + 1442695040888963407L;
                h ^= (long)(b + 1) * 3935559000370003845L;
                return h;
            }
        }
    }
}
