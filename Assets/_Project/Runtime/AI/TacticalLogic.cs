using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>The AI's own seeded RNG (xorshift32). Separate from the
    /// weapon SeededRandom on purpose: a bot decision must never shift
    /// the next bullet, and a shot must never shift a tactic. Same seed,
    /// same match, in the exe and in headless batch alike.</summary>
    public sealed class TacticalRandom
    {
        private uint _state;
        public long Seed { get; private set; }

        public TacticalRandom(long seed) { Reseed(seed); }

        public void Reseed(long seed)
        {
            Seed = seed;
            unchecked
            {
                ulong mixed = (ulong)seed * 0x9E3779B97F4A7C15UL;
                _state = (uint)(mixed >> 32) ^ (uint)mixed;
            }
            if (_state == 0u) _state = 0x9E3779B9u;
            for (int i = 0; i < 4; i++) NextUInt();
        }

        public uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>[0, 1).</summary>
        public float NextFloat()
        {
            return (NextUInt() >> 8) * (1f / 16777216f);
        }

        public float Range(float min, float max)
        {
            return min + (max - min) * NextFloat();
        }

        public bool Roll(float probability)
        {
            if (probability <= 0f) return false;
            if (probability >= 1f) return true;
            return NextFloat() < probability;
        }

        /// <summary>A derived stream (one per team/round/bot) that does
        /// not disturb this sequence.</summary>
        public TacticalRandom Fork(long salt)
        {
            unchecked
            {
                return new TacticalRandom(Seed * 1000003L + salt * 9176L + 17L);
            }
        }
    }

    public enum TacticalRandomStream
    {
        Selection = 0,
        Perception = 1,
        CombatDecision = 2,
        Personality = 3,
        Execution = 4
    }

    /// <summary>
    /// Independent random streams derived from one master seed (plan
    /// reviews 2026-12-16): tactic selection, perception error, AI
    /// combat decisions, personality assignment and execution rolls
    /// can never shift each other when event order changes. Weapon
    /// spread keeps its own SeededRandom; UnityEngine.Random is not
    /// used. Record MasterSeed plus StreamSeed() values in batch CSVs.
    /// Reproducibility claim: same build, same platform, same seed.
    /// Iterate bots in stable slot order when drawing.
    /// </summary>
    public sealed class TacticalRandomStreams
    {
        public readonly long MasterSeed;
        public readonly TacticalRandom Selection;
        public readonly TacticalRandom Perception;
        public readonly TacticalRandom CombatDecision;
        public readonly TacticalRandom Personality;
        public readonly TacticalRandom Execution;

        public TacticalRandomStreams(long masterSeed)
        {
            MasterSeed = masterSeed;
            Selection = new TacticalRandom(StreamSeed(TacticalRandomStream.Selection));
            Perception = new TacticalRandom(StreamSeed(TacticalRandomStream.Perception));
            CombatDecision = new TacticalRandom(StreamSeed(TacticalRandomStream.CombatDecision));
            Personality = new TacticalRandom(StreamSeed(TacticalRandomStream.Personality));
            Execution = new TacticalRandom(StreamSeed(TacticalRandomStream.Execution));
        }

        public long StreamSeed(TacticalRandomStream stream)
        {
            unchecked
            {
                return MasterSeed * 1000003L + ((long)stream + 1L) * 917629L + 17L;
            }
        }

        public TacticalRandom For(TacticalRandomStream stream)
        {
            switch (stream)
            {
                case TacticalRandomStream.Selection: return Selection;
                case TacticalRandomStream.Perception: return Perception;
                case TacticalRandomStream.CombatDecision: return CombatDecision;
                case TacticalRandomStream.Personality: return Personality;
                default: return Execution;
            }
        }
    }

    /// <summary>
    /// Persistent correlated error for one listener hearing one sound
    /// source (plan reviews 2026-12-16). The perception layer keeps one
    /// bias per sensor-internal track/event source and reuses it for
    /// every repeat (beeps, footsteps), so N hearings cannot average
    /// the error away; only the radius rescales with distance. The
    /// offset is two-dimensional (bearing AND range error), at least
    /// half the error radius, with an absolute floor so close sounds
    /// are not near-exact, and an occlusion multiplier. The track key
    /// stays inside the sensor - contacts carry no identity.
    /// </summary>
    public struct SoundErrorBias
    {
        public float X;
        public float Z;
        public bool Initialized;

        public static SoundErrorBias Create(TacticalRandom random)
        {
            float angle = random.NextFloat() * Mathf.PI * 2f;
            float magnitude = 0.5f + 0.5f * random.NextFloat();
            SoundErrorBias bias = new SoundErrorBias();
            bias.X = Mathf.Cos(angle) * magnitude;
            bias.Z = Mathf.Sin(angle) * magnitude;
            bias.Initialized = true;
            return bias;
        }

        public Vector3 Apply(Vector3 listener, Vector3 eventPosition,
            float errorFraction, float minErrorMetres,
            float occlusionMultiplier = 1f)
        {
            Vector3 flat = eventPosition - listener;
            flat.y = 0f;
            float radius = Mathf.Max(minErrorMetres,
                flat.magnitude * Mathf.Max(0f, errorFraction)) *
                Mathf.Max(0.1f, occlusionMultiplier);
            return new Vector3(eventPosition.x + X * radius,
                eventPosition.y, eventPosition.z + Z * radius);
        }
    }

    /// <summary>Recent picks for anti-repeat and success adaptation.
    /// Fixed ring of the last 24, oldest shifted out; round-start only,
    /// but still allocation-free after construction.</summary>
    public sealed class TacticHistory
    {
        public const int Capacity = 24;

        private struct Entry
        {
            public string Id;
            public TacticCategory Category;
            public TacticalSite Site;
            public MatchSide Side;
            public TacticPhase Phase;
            public bool ResultKnown;
            public bool Won;
        }

        private readonly Entry[] _entries = new Entry[Capacity];
        private int _count;
        public int Count { get { return _count; } }

        public void Clear() { _count = 0; }

        public void Record(TacticPlan plan)
        {
            if (plan == null) return;
            if (_count >= Capacity)
            {
                for (int i = 1; i < _count; i++) _entries[i - 1] = _entries[i];
                _count--;
            }
            _entries[_count].Id = plan.Id;
            _entries[_count].Category = plan.Category;
            _entries[_count].Site = plan.Site;
            _entries[_count].Side = plan.Side;
            _entries[_count].Phase = plan.Phase;
            _entries[_count].ResultKnown = false;
            _entries[_count].Won = false;
            _count++;
        }

        /// <summary>Attach the round result to the newest pick of a
        /// side+phase (the runtime records at pick time, settles later).</summary>
        public void MarkResult(MatchSide side, TacticPhase phase, bool won)
        {
            for (int i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].Side != side || _entries[i].Phase != phase ||
                    _entries[i].ResultKnown) continue;
                _entries[i].ResultKnown = true;
                _entries[i].Won = won;
                return;
            }
        }

        public bool TryLast(MatchSide side, TacticPhase phase,
            out TacticCategory category, out string id)
        {
            category = TacticCategory.Default;
            id = null;
            for (int i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].Side != side || _entries[i].Phase != phase) continue;
                category = _entries[i].Category;
                id = _entries[i].Id;
                return true;
            }
            return false;
        }

        public int RecentCategoryUses(MatchSide side, TacticPhase phase,
            TacticCategory category, int window = 6)
        {
            int seen = 0, uses = 0;
            for (int i = _count - 1; i >= 0 && seen < window; i--)
            {
                if (_entries[i].Side != side || _entries[i].Phase != phase) continue;
                seen++;
                if (_entries[i].Category == category) uses++;
            }
            return uses;
        }

        public int RecentSiteUses(MatchSide side, TacticPhase phase,
            TacticalSite site, int window = 6)
        {
            if (site == TacticalSite.None) return 0;
            int seen = 0, uses = 0;
            for (int i = _count - 1; i >= 0 && seen < window; i--)
            {
                if (_entries[i].Side != side || _entries[i].Phase != phase) continue;
                seen++;
                if (_entries[i].Site == site) uses++;
            }
            return uses;
        }

        /// <summary>Wins minus losses for a category, settled rounds only.</summary>
        public int CategoryRecord(MatchSide side, TacticPhase phase,
            TacticCategory category)
        {
            int record = 0;
            for (int i = 0; i < _count; i++)
            {
                if (_entries[i].Side != side || _entries[i].Phase != phase ||
                    _entries[i].Category != category ||
                    !_entries[i].ResultKnown) continue;
                record += _entries[i].Won ? 1 : -1;
            }
            return record;
        }
    }

    public enum RotateDecision
    {
        Hold = 0,
        Rotate = 1,
        /// <summary>Confirmed, but travel time says the site is gone
        /// before help arrives: play retake/save instead of feeding.</summary>
        TooLate = 2
    }

    /// <summary>
    /// Pure tactical maths: utility selection, rotation confirmation,
    /// commit/retake deadlines, save/trade/quiet/fake-defuse calls,
    /// sound error, stuck detection, decision staggering. No scene, no
    /// bodies, no hidden information - every input is a number the
    /// runtime legitimately has, which is what makes the EditMode
    /// large-sample tests mean anything. Hot paths allocate nothing;
    /// the selector keeps one preallocated weight buffer.
    /// </summary>
    public sealed class TacticalSelector
    {
        private float[] _weights = new float[128];
        private TacticPlan[] _eligible = new TacticPlan[128];

        /// <summary>
        /// Weighted pick with hard filters first (side, phase, required
        /// site, economy, bodies), then anti-repeat, then utility.
        /// Filters relax in a fixed order (bodies, then economy) rather
        /// than ever returning a wrong-side plan; null only when the
        /// catalog has nothing for that side+phase+site at all.
        /// Anti-repeat: the previous category is excluded while another
        /// category exists; when every eligible plan shares it
        /// (post-plant/retake), the exact previous plan is excluded
        /// while an alternative exists.
        /// </summary>
        public TacticPlan Select(List<TacticPlan> plans,
            TacticSelectionContext context, TacticHistory history,
            TacticalRandom random)
        {
            if (plans == null || plans.Count == 0 || random == null) return null;
            if (plans.Count > _weights.Length)
            {
                _weights = new float[plans.Count];
                _eligible = new TacticPlan[plans.Count];
            }

            int count = Collect(plans, context, true, true);
            if (count == 0) count = Collect(plans, context, true, false);
            if (count == 0) count = Collect(plans, context, false, false);
            if (count == 0) return null;

            if (history != null && count > 1)
            {
                TacticCategory lastCategory;
                string lastId;
                if (history.TryLast(context.Side, context.Phase,
                        out lastCategory, out lastId))
                {
                    bool otherCategory = false;
                    for (int i = 0; i < count; i++)
                        if (_eligible[i].Category != lastCategory)
                            otherCategory = true;
                    int kept = 0;
                    for (int i = 0; i < count; i++)
                    {
                        bool drop = otherCategory
                            ? _eligible[i].Category == lastCategory
                            : _eligible[i].Id == lastId;
                        if (!drop) _eligible[kept++] = _eligible[i];
                    }
                    if (kept > 0) count = kept;
                }
            }

            float total = 0f;
            for (int i = 0; i < count; i++)
            {
                _weights[i] = TacticalLogic.Utility(_eligible[i], context, history);
                total += _weights[i];
            }
            if (total <= 0f) return _eligible[0];
            float roll = random.NextFloat() * total;
            for (int i = 0; i < count; i++)
            {
                roll -= _weights[i];
                if (roll < 0f) return _eligible[i];
            }
            return _eligible[count - 1];
        }

        private int Collect(List<TacticPlan> plans,
            TacticSelectionContext context, bool economy, bool bodies)
        {
            int count = 0;
            for (int i = 0; i < plans.Count; i++)
            {
                TacticPlan p = plans[i];
                if (p == null || p.Side != context.Side ||
                    p.Phase != context.Phase) continue;
                if (context.RequiredSite != TacticalSite.None &&
                    p.Site != context.RequiredSite) continue;
                if (economy &&
                    !TacticalEconomy.Allows(p.AllowedEconomies, context.Economy))
                    continue;
                if (bodies && (context.AvailablePlayers < p.MinPlayers ||
                               context.AvailablePlayers > p.MaxPlayers))
                    continue;
                _eligible[count++] = p;
            }
            return count;
        }
    }


    /// <summary>What a planted-device save call may actually do
    /// (2026-12-16 review fix). Accuracy never flips a hard constraint
    /// and never sends a whole must-retake team to save: in the grey
    /// zone a mistake is a delayed retake, or one valuable gun saving
    /// while the rest still go.</summary>
    public enum SaveOutcome
    {
        Retake = 0,
        RetakeDelayed = 1,
        RetakeOneSaves = 2,
        SaveTeam = 3
    }

    public struct SaveCall
    {
        public SaveOutcome Outcome;
        public float DelaySeconds;
        /// <summary>CorrectSaveCall's binary answer, for logs/CSV.</summary>
        public bool CorrectSave;
        /// <summary>True when no accuracy roll was allowed at all.</summary>
        public bool HardConstraint;
    }

    public static class TacticalLogic
    {
        /// <summary>
        /// One plan's utility: base weight times bounded modifiers for
        /// economy, round, score, recent use, settled success, adaptive
        /// site bias, personality fit and bodies. Every factor is
        /// clamped so no single input can make a plan deterministic -
        /// the anti-repeat rule plus these bounds are what keep any one
        /// category well under half of a long run (tested large-sample).
        /// </summary>
        public static float Utility(TacticPlan plan,
            TacticSelectionContext c, TacticHistory history)
        {
            if (plan == null) return 0f;
            float w = Mathf.Max(0.01f, plan.BaseWeight);

            // Economy shape: broke teams rush/stack together, bought
            // teams can afford splits and fakes.
            if (c.Economy == BuyStrategy.Eco || c.Economy == BuyStrategy.ForceBuy)
            {
                if (plan.Category == TacticCategory.Rush ||
                    plan.Category == TacticCategory.Stack) w *= 1.7f;
                if (plan.Category == TacticCategory.SlowLurk ||
                    plan.Category == TacticCategory.FakeHit) w *= 0.45f;
            }
            else if (c.Economy == BuyStrategy.FullBuy)
            {
                if (plan.Category == TacticCategory.Split ||
                    plan.Category == TacticCategory.Default ||
                    plan.Category == TacticCategory.Standard212) w *= 1.25f;
                if (plan.Category == TacticCategory.Rush) w *= 0.75f;
            }
            if (c.IsPistolRound)
            {
                if (plan.Category == TacticCategory.Rush ||
                    plan.Category == TacticCategory.Aggressive) w *= 1.5f;
                if (plan.Category == TacticCategory.SlowLurk) w *= 0.5f;
            }

            // Score: losing teams take risks, winning teams play the
            // percentages. Capped at a four-round swing either way.
            float swing = Mathf.Clamp(-c.ScoreDifference, -4, 4) / 4f;
            w *= 1f + swing * (plan.Aggression - 0.5f) * 0.7f;
            if (c.LossStreak >= 3 && plan.Risk > 0.6f) w *= 1.2f;
            if (c.IsLastRoundOfHalf && plan.Category == TacticCategory.SlowLurk)
                w *= 0.6f;

            // Bodies: a split or fake with three alive is a donation.
            if (c.AvailablePlayers < c.TeamSize)
            {
                if (plan.Category == TacticCategory.Split ||
                    plan.Category == TacticCategory.FakeHit ||
                    plan.Category == TacticCategory.MidHeavy131) w *= 0.5f;
                if (plan.Category == TacticCategory.Rush ||
                    plan.Category == TacticCategory.Stack ||
                    plan.Category == TacticCategory.Conservative) w *= 1.3f;
            }
            if (c.AvailablePlayers > c.EnemyAlive && plan.Aggression > 0.6f)
                w *= 1.15f;

            // Personality fit, gentle: temperament tilts, never decides.
            w *= 1f + (c.TeamAggression - 0.5f) * (plan.Aggression - 0.5f) * 0.8f;
            w *= 1f + (c.TeamPatience - 0.5f) * (plan.Patience - 0.5f) * 0.8f;
            if (plan.Category == TacticCategory.SlowLurk)
                w *= 0.7f + c.TeamIndependence * 0.6f;

            // Adaptive site bias from actually-seen enemies only.
            if (plan.Site == TacticalSite.A)
                w *= Mathf.Clamp(1f + c.SiteABias * 0.6f, 0.35f, 1.8f);
            else if (plan.Site == TacticalSite.B)
                w *= Mathf.Clamp(1f + c.SiteBBias * 0.6f, 0.35f, 1.8f);

            if (history != null)
            {
                int recent = history.RecentCategoryUses(c.Side, c.Phase,
                    plan.Category);
                for (int i = 0; i < recent; i++) w *= 0.72f;
                int siteRecent = history.RecentSiteUses(c.Side, c.Phase, plan.Site);
                for (int i = 0; i < siteRecent; i++) w *= 0.88f;
                int record = Mathf.Clamp(history.CategoryRecord(c.Side,
                    c.Phase, plan.Category), -4, 4);
                w *= 1f + record * 0.10f;
            }
            return Mathf.Max(0.01f, w);
        }

        // ---- rotation ---------------------------------------------------

        /// <summary>Evidence scale the difficulty thresholds read: one
        /// footstep ~0.35, one visual ~0.70, two independent visuals
        /// ~1.0, a death on top of a visual ~1.05, planted device 2.
        /// Easy (0.35) rotates on a sound and gets faked out; Expert
        /// (0.90) waits for confirmation.</summary>
        public static float RotateEvidence(int independentContacts,
            float bestConfidence, int teammateDeathsAtSite,
            bool spikeSeenAtSite, bool plantedAtSite)
        {
            if (plantedAtSite) return 2f;
            float evidence = Mathf.Clamp01(bestConfidence) * 0.70f;
            if (independentContacts > 1)
                evidence += Mathf.Min(3, independentContacts - 1) * 0.30f;
            evidence += Mathf.Min(3, Mathf.Max(0, teammateDeathsAtSite)) * 0.35f;
            if (spikeSeenAtSite) evidence += 0.60f;
            return Mathf.Min(2f, evidence);
        }

        /// <summary>travelSeconds is the analysis-matrix time for the
        /// rotating bot; secondsUntilLost is when help stops mattering
        /// (plant completion, anchor death estimate - runtime's call).
        /// Unknown travel (-1) never blocks a confirmed rotation.</summary>
        public static RotateDecision DecideRotate(AIDifficultyPreset preset,
            float evidence, float travelSeconds, float secondsUntilLost)
        {
            float threshold = preset != null
                ? preset.RotateConfirmationThreshold : 0.55f;
            if (evidence < threshold) return RotateDecision.Hold;
            float delay = preset != null ? preset.RotateDelaySeconds : 0f;
            if (travelSeconds >= 0f && secondsUntilLost >= 0f &&
                travelSeconds + delay > secondsUntilLost)
                return RotateDecision.TooLate;
            return RotateDecision.Rotate;
        }

        // ---- deadlines ----------------------------------------------------

        /// <summary>Attackers must commit by the catalog deadline (45 s
        /// remaining, estimate) or earlier when travel+plant+buffer
        /// says so. Unknown travel falls back to the plain deadline.</summary>
        public static bool MustCommit(float secondsRemaining,
            float commitDeadlineSecondsRemaining, float travelSeconds,
            float plantSeconds, float bufferSeconds)
        {
            float needed = commitDeadlineSecondsRemaining;
            if (travelSeconds >= 0f)
                needed = Mathf.Max(needed,
                    travelSeconds + plantSeconds + bufferSeconds);
            return secondsRemaining <= needed;
        }

        /// <summary>b19 dropped-device maths: seconds to spare for
        /// bot -> device -> nearest site -> plant, buffer included.
        /// Slack &gt;= 0 fits, slack &lt; 0 cannot plant in time, and
        /// small positive slack is urgent. The device-to-site leg is
        /// the part the old unreachable check forgot. Negative legs
        /// clamp to zero so a bad travel estimate cannot invent
        /// time.</summary>
        public static float PickupPlantSlack(float roundSecondsLeft,
            float botToSpikeSeconds, float spikeToSiteSeconds,
            float plantSeconds, float bufferSeconds)
        {
            return roundSecondsLeft -
                (Mathf.Max(0f, botToSpikeSeconds) +
                 Mathf.Max(0f, spikeToSiteSeconds) +
                 Mathf.Max(0f, plantSeconds) +
                 Mathf.Max(0f, bufferSeconds));
        }

        public static bool IsPickupPlantUrgent(float slackSeconds,
            float urgentSlackSeconds)
        {
            return slackSeconds <= urgentSlackSeconds;
        }

        /// <summary>b19 bot crouch judgement, one place: crouch-move
        /// orders, an arrived hold/cover order that asked for the
        /// posture, or combat crouch (visible + CrouchWanted) under
        /// the speed cap. Channel crouch is separate (motor input
        /// while channelling).</summary>
        public static bool BotShouldCrouch(bool movementCrouch,
            bool orderCrouchArrived, bool visible, bool crouchWanted,
            float horizontalSpeed, float combatCrouchMaxSpeed)
        {
            if (movementCrouch || orderCrouchArrived) return true;
            return visible && crouchWanted &&
                   horizontalSpeed < combatCrouchMaxSpeed;
        }

        /// <summary>b21 bot jump kinds, counted separately in batch
        /// data so "bots jump" is measured per scenario, not claimed.
        /// Escape is the pre-existing stuck/high hop.</summary>
        public enum BotJumpKind
        {
            None = 0, Peek = 1, MovingPeek = 2, Obstacle = 3,
            CombatDodge = 4, AlertHop = 5, Escape = 6
        }

        /// <summary>Own-state inputs for one jump decision. Every field
        /// is the bot's own order/sensor/alert/geometry state - never an
        /// enemy body, health or position beyond the visible snapshot
        /// distance the sensor already handed combat.</summary>
        public struct BotJumpInputs
        {
            public bool Grounded;
            public bool ChannelOwner;
            public bool Quiet;          // clutch-quiet / walk-quiet order
            public bool CrouchPosture;  // arrived order posture or crouch-move
            public bool Holding;        // arrived Hold/Peek/Cover/Lurk
            public bool WantsMove;
            public bool Visible;        // sensor snapshot visible now
            public float VisibleDistance; // snapshot distance, -1 if none
            public float AlertAgeSeconds; // own heard/damage alert, 99 none
            public bool AlertIsThreat;  // gunshot/damage, not footsteps
            public bool LowObstacleAhead; // world geometry only
            public float HorizontalSpeed;
            public float PreAimDanger;  // belief danger at own pre-aim
        }

        /// <summary>Hard exclusions for every discretionary jump kind
        /// (reviews b21): channel, quiet and crouch posture suppress all
        /// of them; airborne never re-jumps. Obstacle/Escape are
        /// movement necessities and keep only the grounded/channel gate
        /// at their call sites.</summary>
        public static bool BotJumpExcluded(BotJumpInputs i)
        {
            return !i.Grounded || i.ChannelOwner || i.Quiet ||
                   i.CrouchPosture;
        }

        /// <summary>Probability for one cooldown-window roll of a kind,
        /// scaled from the preset JumpPeekProbability base. The roll
        /// happens once per cooldown window, never per tick, so these
        /// are per-opportunity chances (WorkBuddy b21).</summary>
        public static float BotJumpProbability(BotJumpKind kind,
            float baseProbability)
        {
            float b = Mathf.Clamp01(baseProbability);
            switch (kind)
            {
                case BotJumpKind.Peek: return Mathf.Clamp01(b * 2.5f);
                case BotJumpKind.MovingPeek: return b * 0.8f;
                case BotJumpKind.AlertHop: return Mathf.Clamp01(b * 1.2f);
                case BotJumpKind.CombatDodge: return Mathf.Clamp01(b * 2f);
                case BotJumpKind.Obstacle: return 1f;
                default: return 0f;
            }
        }

        /// <summary>Which discretionary jump this bot may roll for now,
        /// priority CombatDodge &gt; AlertHop &gt; MovingPeek &gt; Peek.
        /// Obstacle is decided by geometry at the call site. Returns
        /// None when excluded or no scenario matches.</summary>
        public static BotJumpKind BotJumpScenario(BotJumpInputs i)
        {
            if (BotJumpExcluded(i)) return BotJumpKind.None;
            // Close visible fight while actually moving: hop with the
            // wish kept, never a standing hop in front of a gun.
            if (i.Visible && i.VisibleDistance >= 0f &&
                i.VisibleDistance <= 12f &&
                (i.WantsMove || i.HorizontalSpeed > 1.2f))
                return BotJumpKind.CombatDodge;
            if (i.Visible) return BotJumpKind.None;
            // Heard gunfire / took damage direction recently: jump
            // out of the held angle or while travelling.
            if (i.AlertIsThreat && i.AlertAgeSeconds <= 1.2f &&
                (i.Holding || i.WantsMove))
                return BotJumpKind.AlertHop;
            // Travelling with a fresh alert or a dangerous pre-aim
            // angle ahead: moving jump-peek over the next corner.
            if (i.WantsMove && i.HorizontalSpeed > 1.2f &&
                (i.AlertAgeSeconds <= 2.5f || i.PreAimDanger >= 0.45f))
                return BotJumpKind.MovingPeek;
            if (i.Holding) return BotJumpKind.Peek;
            return BotJumpKind.None;
        }

        /// <summary>Shared per-bot cooldown seconds by tier: better
        /// brains jump a little more often, nobody bunny-hops. The
        /// catalog base is the Medium value; tier scales it.</summary>
        private static readonly float[] JumpCooldownScale =
            { 1.5f, 1.2f, 1f, 0.85f, 0.75f, 0.65f };

        public static float BotJumpCooldownSeconds(float catalogBase,
            int tierIndex)
        {
            float b = catalogBase > 0f ? catalogBase : 5f;
            int ti = Mathf.Clamp(tierIndex, 0, 5);
            return b * JumpCooldownScale[ti];
        }

        /// <summary>The last moment (seconds of device time remaining) a
        /// retake can start and still defuse: travel + clear buffer +
        /// defuse channel.</summary>
        public static float LatestRetakeStart(float travelSeconds,
            float defuseSeconds, float bufferSeconds)
        {
            if (travelSeconds < 0f) return defuseSeconds + bufferSeconds;
            return travelSeconds + defuseSeconds + bufferSeconds;
        }

        public static bool CanRetakeInTime(float deviceSecondsRemaining,
            float travelSeconds, float defuseSeconds, float bufferSeconds)
        {
            return deviceSecondsRemaining >=
                   LatestRetakeStart(travelSeconds, defuseSeconds, bufferSeconds);
        }

        /// <summary>Channel time still owed: the full defuse, or only
        /// the part after the 3.5 s checkpoint once it was reached.</summary>
        public static float RemainingDefuseSeconds(float defuseSeconds,
            float checkpointSeconds, bool checkpointReached)
        {
            if (!checkpointReached) return defuseSeconds;
            return Mathf.Max(0f, defuseSeconds - checkpointSeconds);
        }

        /// <summary>Retake deadline with fight margin and checkpoint:
        /// latest start (device seconds remaining) = NavMesh travel +
        /// fight/clear margin + remaining defuse channel. The planted
        /// countdown (45 s) is only the clock this is compared against,
        /// never the deadline itself, and never the attack commit
        /// deadline that happens to share the number.</summary>
        public static float LatestRetakeStart(float travelSeconds,
            float fightMarginSeconds, float defuseSeconds,
            float checkpointSeconds, bool checkpointReached)
        {
            float travel = travelSeconds >= 0f ? travelSeconds : 0f;
            return travel + Mathf.Max(0f, fightMarginSeconds) +
                   RemainingDefuseSeconds(defuseSeconds, checkpointSeconds,
                       checkpointReached);
        }

        /// <summary>Tick-exact boundary: the last tick a retake may
        /// start and still finish by detonationTick. Starting ON this
        /// tick is feasible; one tick later is not (tested). Travel
        /// ticks come from the Editor analysis matrix; a PathPartial
        /// route is not a travel time and must not be passed here.</summary>
        public static long LatestRetakeStartTick(long detonationTick,
            long travelTicks, long fightMarginTicks, long defuseTicks,
            long checkpointTicks, bool checkpointReached)
        {
            long channel = checkpointReached
                ? System.Math.Max(0L, defuseTicks - checkpointTicks)
                : defuseTicks;
            return detonationTick - System.Math.Max(0L, travelTicks) -
                   System.Math.Max(0L, fightMarginTicks) - channel;
        }

        public static bool CanStartRetake(long tick, long detonationTick,
            long travelTicks, long fightMarginTicks, long defuseTicks,
            long checkpointTicks, bool checkpointReached)
        {
            return tick <= LatestRetakeStartTick(detonationTick, travelTicks,
                fightMarginTicks, defuseTicks, checkpointTicks,
                checkpointReached);
        }

        // ---- save / trade / quiet / fake ----------------------------------

        /// <summary>The correct save call, before difficulty accuracy is
        /// applied. Never save on the last round of a half or with a
        /// worthless gun; save when the retake cannot arrive, or badly
        /// outnumbered with real equipment and little time.</summary>
        public static bool CorrectSaveCall(int ownAlive, int enemyAlive,
            int weaponValue, bool planted, bool canReachInTime,
            float secondsRemaining, bool isLastRoundOfHalf)
        {
            if (isLastRoundOfHalf) return false;
            if (weaponValue < 1000) return false;
            if (planted && !canReachInTime) return true;
            if (ownAlive <= 0) return false;
            if (enemyAlive - ownAlive >= 3) return true;
            if (enemyAlive - ownAlive >= 2 && secondsRemaining < 25f) return true;
            if (planted && enemyAlive - ownAlive >= 2) return true;
            return false;
        }

        /// <summary>The raw accuracy roll ONLY (probability-table
        /// primitive). The runtime must not use this as a team save
        /// decision: flipping CorrectSaveCall whole is the bug the
        /// 2026-12-16 diagnosis measured (pistol rounds saving at
        /// exactly 1-accuracy). Team calls go through DecideSaveCall,
        /// which keeps hard constraints unflippable.</summary>
        public static bool DecideSave(AIDifficultyPreset preset,
            TacticalRandom random, bool correctCall,
            BotPersonality personality = null)
        {
            float accuracy = preset != null ? preset.SaveAccuracy : 0.65f;
            if (personality != null)
                accuracy = Mathf.Clamp01(accuracy +
                    (correctCall ? 1f : -1f) *
                    (personality.SaveTendency - 0.5f) * 0.2f);
            return random.Roll(accuracy) ? correctCall : !correctCall;
        }

        /// <summary>
        /// Planted-device save call with hard constraints (review fix
        /// 2026-12-16). Never save, no roll at all: last round of a
        /// half, pistol round, nothing worth saving, or a defender
        /// already beside the device (nearest travel &lt;= 3 s) who can
        /// reach it. Never flip the other way either: unreachable or
        /// outnumbered by 3+ saves. Accuracy is read only in the grey
        /// zone - outnumbered by 2 (a mistake keeps one valuable gun
        /// back and sends the rest), or a must-retake that is tight
        /// (down 1, two or fewer alive, or under 8 s of slack), where
        /// a mistake is a delayed departure, never a team save. Even
        /// numbers above two with a full clock do not roll (1v1/2v2
        /// count as tight, but the mistake is still only a delay). slackSeconds is
        /// device time minus travel+defuse+buffer, computed at plant
        /// time - the old "deviceLeft &lt; 25" gate was dead code there
        /// (the device starts at 45 s); the clock is re-read for real
        /// by the save-stage re-evaluation in the runtime.
        /// </summary>
        public static SaveCall DecideSaveCall(AIDifficultyPreset preset,
            TacticalRandom random, int ownAlive, int enemyAlive,
            int weaponValue, bool canReachInTime, float deviceSecondsLeft,
            bool isLastRoundOfHalf, bool isPistolRound,
            float nearestTravelSeconds, float slackSeconds)
        {
            SaveCall call = new SaveCall();
            call.Outcome = SaveOutcome.Retake;
            call.CorrectSave = CorrectSaveCall(ownAlive, enemyAlive,
                weaponValue, true, canReachInTime, deviceSecondsLeft,
                isLastRoundOfHalf);
            if (ownAlive <= 0) { call.HardConstraint = true; return call; }
            if (isLastRoundOfHalf || isPistolRound || weaponValue < 1000 ||
                (canReachInTime && nearestTravelSeconds >= 0f &&
                 nearestTravelSeconds <= 3f))
            {
                call.HardConstraint = true;
                return call;
            }
            int diff = enemyAlive - ownAlive;
            if (!canReachInTime || diff >= 3)
            {
                call.Outcome = SaveOutcome.SaveTeam;
                call.HardConstraint = true;
                return call;
            }
            float accuracy = preset != null ? preset.SaveAccuracy : 0.65f;
            // A worse brain hesitates longer; even an Expert mistake
            // costs a beat. Design estimate, not a measured constant.
            float mistakeDelay = 0.8f + (1f - accuracy) * 3f;
            if (diff == 2)
            {
                if (random.Roll(accuracy))
                    call.Outcome = SaveOutcome.SaveTeam;
                else
                {
                    call.Outcome = SaveOutcome.RetakeOneSaves;
                    call.DelaySeconds = mistakeDelay * 0.5f;
                }
                return call;
            }
            bool tight = diff == 1 || ownAlive <= 2 || slackSeconds < 8f;
            if (tight && !random.Roll(accuracy))
            {
                call.Outcome = SaveOutcome.RetakeDelayed;
                call.DelaySeconds = mistakeDelay;
            }
            return call;
        }

        /// <summary>Rotation movers by brain threshold, with one honest
        /// man left watching the far site whenever there are two or
        /// more candidates - confirmed stage 2 included (the old code
        /// only kept him while unconfirmed, so a stage-0-to-2 jump
        /// emptied the far site). Counts come from the catalog
        /// (final3 tuning 2026-12-16: stage 1 sends one, a
        /// low-threshold Easy brain two, confirmed three). One
        /// visual contact scores 0.70, already above the Medium
        /// 0.55 threshold, so final2's two unconfirmed Medium
        /// movers meant a single sighting pulled most of the far
        /// defence across before anything confirmed the hit;
        /// confirmation (fresh death or evidence at least 1.15)
        /// still sends the full rotation.</summary>
        public static int RotateMoverCount(float threshold, bool confirmed,
            int candidates, int stage1Movers = 1,
            int stage1LowThresholdMovers = 2, int confirmedMovers = 3)
        {
            if (candidates <= 0) return 0;
            int movers = confirmed ? confirmedMovers
                : threshold >= 0.5f ? stage1Movers
                : stage1LowThresholdMovers;
            movers = Mathf.Max(0, movers);
            if (candidates > 1) movers = Mathf.Min(movers, candidates - 1);
            return Mathf.Min(movers, candidates);
        }

        /// <summary>A team-mate death only confirms a rotation while it
        /// is fresh. Cumulative deaths let any later contact at that
        /// site jump straight to stage 2 (review 2026-12-16).</summary>
        public const float DeathConfirmWindowSeconds = 12f;

        public static bool IsRecentDeath(long deathTick, long tick,
            int ticksPerSecond)
        {
            return tick >= deathTick && tick - deathTick <=
                (long)(DeathConfirmWindowSeconds * ticksPerSecond);
        }

        /// <summary>Reactive-order replacement rule, pure so the
        /// refusal path is testable: a live higher-priority order
        /// refuses the new one, and callers must not count or commit
        /// anything for a refused order.</summary>
        public static bool CanReplaceOrder(bool hasExisting,
            int existingPriority, bool existingExpired, int newPriority)
        {
            return !hasExisting || existingExpired ||
                   existingPriority <= newPriority;
        }

        /// <summary>1vX objective from known information only: the
        /// public planted device, else the nearest contact cluster,
        /// else the team's planned site, else where the bot already
        /// is. Site=None defence must never default to A (a B-site
        /// clutch was dragged across the map, review 2026-12-16).</summary>
        public static Vector3 ClutchObjective(bool planted, Vector3 device,
            bool hasCluster, Vector3 nearestCluster, bool hasSite,
            Vector3 siteCentre, Vector3 ownPosition)
        {
            if (planted) return device;
            if (hasCluster) return nearestCluster;
            if (hasSite) return siteCentre;
            return ownPosition;
        }

        /// <summary>Seconds a planted-device defender may spend
        /// isolating angles before the defuse deadline owns him:
        /// device minus travel, remaining channel and a 3 s fight
        /// buffer, capped at the 9 s replan. 0 = go and defuse now.
        /// The clutch order expires on this, so it cannot sit quiet
        /// through the deadline.</summary>
        public static float PlantedDefenderClutchSeconds(float deviceLeft,
            float travelSeconds, float defuseLeft)
        {
            float slack = deviceLeft - travelSeconds - defuseLeft - 3f;
            return slack < 2f ? 0f : Mathf.Min(9f, slack);
        }

        /// <summary>Unplanted clutch window from the round clock.
        /// neededSeconds is what the objective still owes after the
        /// isolation (travel+plant+buffer for an attacker, 0 for a
        /// defender playing the clock). 0 = no quiet isolation.</summary>
        public static float UnplantedClutchSeconds(float roundLeft,
            float neededSeconds)
        {
            float slack = roundLeft - neededSeconds;
            return slack < 2f ? 0f : Mathf.Min(9f, slack);
        }

        /// <summary>A channel may not start before its order's
        /// StartTick, and a defuser who arrived with the covers holds
        /// his gun up until holdUntilTick - unless the clock is
        /// critical, when neither delay may eat the defuse. The hold
        /// is set at order time, so a defuser still travelling spends
        /// it on the road instead of standing still (review
        /// 2026-12-16: TryChannel used to ignore StartTick entirely,
        /// and the 1 s delay was either bypassed or wasted).</summary>
        public static bool ChannelDelayBlocks(long tick, long startTick,
            long holdUntilTick, bool critical)
        {
            if (critical) return false;
            return tick < startTick || tick < holdUntilTick;
        }

        /// <summary>Deterministic per-slot ring offset so bots sharing
        /// a regroup/cover/save node do not share one point and
        /// balance Separate against the goal there. The runtime snaps
        /// the result to the NavMesh; slot 0 keeps the node itself.</summary>
        public static Vector3 SlotOffset(int slot, float radius = 1.6f)
        {
            if (slot <= 0) return Vector3.zero;
            float angle = (slot - 1) * (Mathf.PI * 2f / 5f) + 0.6f;
            return new Vector3(Mathf.Cos(angle) * radius, 0f,
                Mathf.Sin(angle) * radius);
        }

        /// <summary>Arrival with height: standing under the A platform
        /// at the right xz is not arriving on it.</summary>
        public static bool ArrivedAt(Vector3 position, Vector3 goal,
            float flatRadius)
        {
            Vector3 flat = goal - position; flat.y = 0f;
            return flat.magnitude < flatRadius &&
                   Mathf.Abs(goal.y - position.y) < 1f;
        }

        public static bool ShouldTrade(AIDifficultyPreset preset,
            TacticalRandom random, BotPersonality personality = null)
        {
            float p = preset != null ? preset.TradeProbability : 0.6f;
            if (personality != null)
                p = Mathf.Clamp01(p + (personality.Aggression - 0.5f) * 0.2f);
            return random.Roll(p);
        }

        public static bool ShouldMoveQuiet(AIDifficultyPreset preset,
            TacticalRandom random, BotPersonality personality = null)
        {
            float p = preset != null ? preset.QuietMovementProbability : 0.45f;
            if (personality != null)
                p = Mathf.Clamp01(p + (personality.Patience - 0.5f) * 0.2f);
            return random.Roll(p);
        }

        public static bool ShouldSyncRetake(AIDifficultyPreset preset,
            TacticalRandom random)
        {
            return random.Roll(preset != null
                ? preset.RetakeSyncProbability : 0.4f);
        }

        public static bool RollMistake(AIDifficultyPreset preset,
            TacticalRandom random)
        {
            return random.Roll(preset != null
                ? preset.MistakeProbability : 0.15f);
        }

        public static bool ShouldCheckClear(AIDifficultyPreset preset,
            TacticalRandom random, BotPersonality personality = null)
        {
            float p = preset != null ? preset.ClearCheckProbability : 0.7f;
            if (personality != null)
                p = Mathf.Clamp01(p + (personality.Alertness - 0.5f) * 0.2f);
            return random.Roll(p);
        }

        /// <summary>No fake when the clock only just fits the real
        /// defuse, and nobody fakes against a dead team.</summary>
        public static bool ShouldFakeDefuse(AIDifficultyPreset preset,
            TacticalRandom random, float deviceSecondsRemaining,
            float defuseSeconds, int enemyAlive)
        {
            if (enemyAlive <= 0) return false;
            if (deviceSecondsRemaining < defuseSeconds + 4f) return false;
            return random.Roll(preset != null
                ? preset.FakeDefuseProbability : 0.15f);
        }

        /// <summary>One bot's execute offset, uniform in the preset's
        /// +/- sync error.</summary>
        public static float SyncOffsetSeconds(AIDifficultyPreset preset,
            TacticalRandom random)
        {
            float error = preset != null ? preset.SyncErrorSeconds : 3f;
            return random.Range(-error, error);
        }

        // ---- perception helpers (numbers only) ------------------------------

        /// <summary>
        /// Sound position estimate: the event position blurred inside a
        /// disc of errorFraction * listener distance (15 % shipped).
        /// ONLY the perception layer may call this, on an audio event it
        /// legitimately received; what it stores is the blurred point,
        /// never the input. Height is kept: ears hear floors better
        /// than bearings, and a contact under the map helps nobody.
        /// One-shot convenience: REPEATED sounds from one source must
        /// reuse a SoundErrorBias instead, or the error averages away.
        /// </summary>
        public static Vector3 EstimateSoundPosition(Vector3 listener,
            Vector3 eventPosition, float errorFraction, TacticalRandom random,
            float minErrorMetres = 0.8f, float occlusionMultiplier = 1f)
        {
            return SoundErrorBias.Create(random).Apply(listener, eventPosition,
                errorFraction, minErrorMetres, occlusionMultiplier);
        }

        /// <summary>Velocity from two snapshots of the same sensor track,
        /// clamped to a plausible run so a teleporting mis-track cannot
        /// predict across the map.</summary>
        public static Vector3 EstimateVelocity(Vector3 previous,
            Vector3 current, float deltaSeconds, float maxSpeed = 7f)
        {
            if (deltaSeconds <= 0.001f) return Vector3.zero;
            Vector3 v = (current - previous) / deltaSeconds;
            v.y = 0f;
            if (v.magnitude > maxSpeed) v = v.normalized * maxSpeed;
            return v;
        }

        // ---- human-like holding (2026-12-17) --------------------------
        // Authored defence holds are often indefinite and attack holds
        // run 8-20 s. The tactical position is not the problem; a body
        // frozen on one pixel for the whole hold is. Non-final timed
        // holds are therefore capped by temperament, while indefinite
        // and final holds keep their tactical meaning and instead get
        // small, quiet, own-anchor repositioning in the order layer.
        // Nothing here reads an enemy: anchor, role, temperament and a
        // deterministic cycle seed are the whole input.

        /// <summary>Effective length of a timed, non-final hold. A
        /// patient bot may hold about 11 s, an impatient one about
        /// 6.5 s; shorter authored holds are untouched and 0 stays
        /// indefinite (micro-movement handles its appearance).</summary>
        public static float EffectiveHoldSeconds(float authoredSeconds,
            bool lastStep, float patience)
        {
            if (authoredSeconds <= 0f || lastStep) return authoredSeconds;
            float cap = 6.5f + Mathf.Clamp01(patience) * 4.5f;
            return Mathf.Min(authoredSeconds, cap);
        }

        /// <summary>WaitFor safety timeout, capped so one missing
        /// squad-mate cannot freeze the rest for the authored 12 s.
        /// The earliest-time and trigger rules are unchanged.</summary>
        public static float EffectiveWaitTimeoutSeconds(
            float authoredSeconds, float patience)
        {
            if (authoredSeconds <= 0f) return authoredSeconds;
            return Mathf.Min(authoredSeconds,
                4.5f + Mathf.Clamp01(patience) * 2f);
        }

        /// <summary>Seconds between small reposition/peek changes while
        /// holding. Anchors are steadier, entry/trade bots shift more
        /// often; the range is deliberately narrow so this reads as a
        /// person adjusting an angle, not pacing.</summary>
        public static float MicroMovePeriodSeconds(float patience,
            float aggression, BotRole role)
        {
            float period = 3.55f + Mathf.Clamp01(patience) * 0.75f -
                           Mathf.Clamp01(aggression) * 0.85f;
            if (role == BotRole.Anchor || role == BotRole.Lurker)
                period += 0.45f;
            else if (role == BotRole.Entry || role == BotRole.Trade)
                period -= 0.3f;
            return Mathf.Clamp(period, 2.35f, 4.6f);
        }

        /// <summary>Deterministic peek/reposition offset around a held
        /// anchor. Cycle 0 is the anchor itself; later cycles alternate
        /// side peeks with returns toward centre and a small depth
        /// change. The basis yaw is locked by the caller at anchor
        /// entry, so aim sweeping never rotates the offset basis.
        /// Radius is clamped to the small local band the runtime
        /// validates against the NavMesh.</summary>
        public static Vector3 MicroOffset(int cycle, int seed,
            float anchorYawDegrees, float radius)
        {
            if (cycle <= 0) return Vector3.zero;
            float r = Mathf.Clamp(radius, 0.55f, 1.5f);
            // (right, forward) in anchor space. The seed rotates the
            // sequence and mirrors it, so team-mates on nearby angles
            // do not all peek the same way on the same tick.
            float[,] pattern =
            {
                { 1f, 0.12f }, { 0.25f, -0.35f }, { -1f, 0.12f },
                { -0.2f, 0.45f }, { 0.65f, -0.55f }, { -0.65f, -0.55f },
                { 0f, 0.75f }, { 0f, -0.75f }
            };
            int index = (cycle - 1 + ((seed % 8) + 8) % 8) % 8;
            float mirror = (seed & 16) != 0 ? -1f : 1f;
            float right = pattern[index, 0] * r * mirror;
            float forward = pattern[index, 1] * r;
            float yaw = anchorYawDegrees * Mathf.Deg2Rad;
            Vector3 f = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            Vector3 side = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
            return side * right + f * forward;
        }

        /// <summary>Small aim sweep around a held angle, in degrees.
        /// A triangle wave (not a sine) keeps the crosshair moving at
        /// a roughly human, non-mechanical rate and is trivially
        /// reproducible in tests. Alert/contact aim overrides it.</summary>
        public static float AimSweepDegrees(float elapsedSeconds,
            float periodSeconds, int seed)
        {
            float period = Mathf.Max(1.5f, periodSeconds);
            float phase = elapsedSeconds / period +
                          (((seed % 16) + 16) % 16) / 16f;
            phase -= Mathf.Floor(phase);
            float triangle = phase < 0.5f
                ? phase * 4f - 1f
                : 3f - phase * 4f;
            return triangle * 14f;
        }

        /// <summary>Escort point beside/behind the human carrier,
        /// relative to the planned site rather than the human's view
        /// yaw: turning to check a corner must not swing the escort
        /// across the doorway. Own-team/public information only.</summary>
        public static Vector3 EscortOffset(Vector3 carrier,
            Vector3 siteCentre, int sideSign)
        {
            Vector3 forward = siteCentre - carrier;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            float side = sideSign < 0 ? -1f : 1f;
            return carrier + right * (3.2f * side) - forward * 1.7f;
        }

        // ---- NavMesh sampling gates (stage-6 regression) -------------
        // SamplePosition is a sphere: without a level gate it happily
        // snaps a slot/micro/goal candidate onto a crate top or the
        // mesh under a bot that geometry has lifted, and the order
        // layer then steers into the side of that geometry forever
        // (2026-12-17 batch: net stuck 935, almost all at y~2.8).
        // Ordinary samples must stay on the anchor's level; the one
        // exception is a downward rescue for a bot already high above
        // its goal mesh, and that rescue is deliberately narrow.

        /// <summary>Flat (XZ) distance, the only distance a level gate
        /// may spend; height is judged separately.</summary>
        public static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>An ordinary NavMesh sample (slot, micro-goal,
        /// goal, escape point) belongs to the anchor's level: at most
        /// 0.55 m of height change (a ramp seam, never a crate top)
        /// and a bounded flat snap.</summary>
        public static bool SameLevelSample(Vector3 anchor, Vector3 sampled,
            float maxFlat)
        {
            return Mathf.Abs(sampled.y - anchor.y) <= 0.55f &&
                   FlatDistance(anchor, sampled) <= maxFlat;
        }

        /// <summary>Downward rescue sample for a bot stranded high
        /// above the mesh: the mesh must be at least 1.2 m BELOW the
        /// bot (never a sideways or upward snap) and within 2.0 m
        /// flat, so the rescue steers off the edge the bot is on,
        /// not across the map. Used only after the ordinary 1.8 m
        /// sample fails, with a 3.4 m sphere.</summary>
        public static bool IsDownwardRescue(Vector3 bot, Vector3 sampled)
        {
            return sampled.y <= bot.y - 1.2f &&
                   FlatDistance(bot, sampled) <= 2.0f;
        }

        /// <summary>First corner a rescue path may steer to. Corner 0
        /// is the sampled mesh point below the bot; steering at it
        /// presses the capsule into the crate/wall side and the
        /// height gate in Steer never advances it. Skipping it aims
        /// at the next corner, off the edge. Ordinary paths keep
        /// corner 0 - skipping there could cut a wall.</summary>
        public static int RescueCornerStart(bool rescue, int cornerCount,
            Vector3 bot, Vector3 firstCorner)
        {
            // Only the sampled point below the bot may be skipped;
            // a first corner that is not that point is a real turn
            // and skipping it would cut the wall it exists to avoid.
            return rescue && cornerCount > 1 &&
                   firstCorner.y <= bot.y - 1.2f &&
                   FlatDistance(bot, firstCorner) <= 2.0f ? 1 : 0;
        }

        /// <summary>An escape sample may not lift the bot: at most
        /// 0.35 m above its feet (one step), and a normal escape may
        /// not drop it off a level either. A high escape (goal far
        /// below) must land on the lower mesh.</summary>
        public static bool EscapeSampleAllowed(Vector3 bot, Vector3 sampled,
            bool highEscape)
        {
            if (sampled.y > bot.y + 0.35f) return false;
            if (highEscape) return sampled.y <= bot.y - 1.2f;
            return sampled.y >= bot.y - 0.55f;
        }

        /// <summary>8-10 Hz decisions staggered by slot on a 128 Hz sim:
        /// interval = round(tps/hz), each slot offset inside it, so ten
        /// bots never all think on the same tick.</summary>
        public static bool IsDecisionTick(long tick, int slot,
            float decisionHz, int ticksPerSecond)
        {
            int interval = Mathf.Max(1, Mathf.RoundToInt(
                ticksPerSecond / Mathf.Max(1f, decisionHz)));
            int offset = ((slot % interval) + interval) % interval;
            long phase = ((tick - offset) % interval + interval) % interval;
            return phase == 0;
        }
    }

    /// <summary>One bot's stuck detector. Feed it every tick with
    /// whether the bot wants to move; it reports true once per stuck
    /// window (3 s / 0.35 m shipped) and re-anchors, so recovery code
    /// gets a fresh chance instead of a stuck flag that never clears.</summary>
    public sealed class StuckTracker
    {
        private Vector3 _anchor;
        private long _sinceTick;
        private bool _anchored;
        public int StuckEvents { get; private set; }

        public void Reset()
        {
            _anchored = false;
            StuckEvents = 0;
        }

        public bool Update(Vector3 position, long tick, bool wantsToMove,
            int ticksPerSecond, float stuckSeconds, float stuckDistance)
        {
            if (!wantsToMove)
            {
                _anchored = false;
                return false;
            }
            if (!_anchored)
            {
                _anchor = position;
                _sinceTick = tick;
                _anchored = true;
                return false;
            }
            Vector3 d = position - _anchor;
            d.y = 0f;
            if (d.sqrMagnitude >= stuckDistance * stuckDistance)
            {
                _anchor = position;
                _sinceTick = tick;
                return false;
            }
            if (tick - _sinceTick >= (long)(stuckSeconds * ticksPerSecond))
            {
                _anchor = position;
                _sinceTick = tick;
                StuckEvents++;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Stuck INSTRUMENTS beside the unchanged raw/net detectors
    /// (review 2026-12-16). Net measures "3 s under 0.35 m", so two
    /// real failures hide from it: a live-lock (escape, get pulled
    /// back into the same wedge, repeat - body moves, goal never gets
    /// closer) and a slow slide along geometry (over 0.35 m per 3 s,
    /// still nowhere near walking pace). This tracker counts both
    /// without touching either detector's definition: flag 1 = six
    /// continuous wants-to-move seconds without improving the goal
    /// distance by 0.5 m, flag 2 = a 3 s wants-to-move window whose
    /// net displacement was 0.35..1.5 m. A goal change or not wanting
    /// to move resets it, so combat stops and new orders are not
    /// charged. Slow-slide is a proxy (a tight U-turn can read slow),
    /// labelled as one in reports.
    /// </summary>
    public sealed class ProgressAuditTracker
    {
        public const int LivelockFlag = 1;
        public const int SlowSlideFlag = 2;

        private bool _active;
        private Vector3 _goal;
        private float _bestDistance;
        private long _bestTick;
        private Vector3 _windowAt;
        private long _windowTick;

        public void Reset() { _active = false; }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a; d.y = 0f;
            return d.magnitude;
        }

        public int Update(Vector3 position, Vector3 goal, long tick,
            bool wantsToMove, int ticksPerSecond)
        {
            if (!wantsToMove) { _active = false; return 0; }
            if (!_active || FlatDistance(_goal, goal) > 1.2f)
            {
                _active = true;
                _goal = goal;
                _bestDistance = FlatDistance(position, goal);
                _bestTick = tick;
                _windowAt = position;
                _windowTick = tick;
                return 0;
            }
            int flags = 0;
            float distance = FlatDistance(position, goal);
            if (distance <= _bestDistance - 0.5f)
            {
                _bestDistance = distance;
                _bestTick = tick;
            }
            else if (tick - _bestTick >= 6L * ticksPerSecond)
            {
                flags |= LivelockFlag;
                _bestDistance = distance;
                _bestTick = tick;
            }
            if (tick - _windowTick >= 3L * ticksPerSecond)
            {
                float moved = FlatDistance(_windowAt, position);
                if (moved >= 0.35f && moved < 1.5f) flags |= SlowSlideFlag;
                _windowAt = position;
                _windowTick = tick;
            }
            return flags;
        }
    }

    /// <summary>
    /// Continuous stationary-window instrument for the batch report.
    /// A window only counts once the bot has stayed inside 0.35 m for
    /// half a second, so ordinary travel does not flood the
    /// distribution with 0.1 s "stops"; from then on the whole window
    /// (including that first half second) is timed until the bot
    /// moves 0.35 m, becomes ineligible, dies or the round ends.
    /// The caller excludes visible-enemy combat stops and channels,
    /// which are meaningful stillness, not the frozen-hold problem.
    /// Fixed buckets keep the hot path allocation-free; median/p90
    /// are interpolated from those buckets and labelled estimates.
    /// </summary>
    public sealed class StationaryTracker
    {
        public const int BucketCount = 5;
        private Vector3 _anchor;
        private long _candidateTick = -1;
        private bool _active;

        public void Reset()
        {
            _candidateTick = -1;
            _active = false;
        }

        /// <returns>Completed window seconds, or -1.</returns>
        public float Update(Vector3 position, long tick, bool eligible,
            int ticksPerSecond)
        {
            if (!eligible) return Flush(tick, ticksPerSecond);
            if (_candidateTick < 0)
            {
                _anchor = position;
                _candidateTick = tick;
                _active = false;
                return -1f;
            }
            Vector3 d = position - _anchor;
            d.y = 0f;
            if (d.sqrMagnitude >= 0.35f * 0.35f)
            {
                float done = _active
                    ? (tick - _candidateTick) / (float)ticksPerSecond
                    : -1f;
                _anchor = position;
                _candidateTick = tick;
                _active = false;
                return done;
            }
            if (!_active &&
                tick - _candidateTick >= ticksPerSecond / 2)
                _active = true;
            return -1f;
        }

        public float Flush(long tick, int ticksPerSecond)
        {
            float done = _active && _candidateTick >= 0
                ? (tick - _candidateTick) / (float)ticksPerSecond
                : -1f;
            Reset();
            return done;
        }

        public static int BucketFor(float seconds)
        {
            if (seconds < 2f) return 0;
            if (seconds < 4f) return 1;
            if (seconds < 6f) return 2;
            if (seconds < 10f) return 3;
            return 4;
        }

        /// <summary>Interpolated percentile from the fixed buckets
        /// (&lt;2, 2-4, 4-6, 6-10, &gt;10 s). The open top bucket is
        /// read as 10-16 s for interpolation only; the recorded max
        /// carries the true tail.</summary>
        public static float EstimatePercentile(int[] buckets,
            float percentile)
        {
            if (buckets == null) return -1f;
            int total = 0;
            for (int i = 0; i < buckets.Length && i < BucketCount; i++)
                total += buckets[i];
            if (total <= 0) return -1f;
            float[] low = { 0f, 2f, 4f, 6f, 10f };
            float[] high = { 2f, 4f, 6f, 10f, 16f };
            float target = Mathf.Clamp01(percentile) * total;
            int seen = 0;
            for (int i = 0; i < BucketCount && i < buckets.Length; i++)
            {
                if (buckets[i] <= 0) continue;
                if (seen + buckets[i] >= target)
                {
                    float within = buckets[i] > 0
                        ? (target - seen) / buckets[i] : 0f;
                    return low[i] + (high[i] - low[i]) *
                           Mathf.Clamp01(within);
                }
                seen += buckets[i];
            }
            return high[BucketCount - 1];
        }
    }
}
