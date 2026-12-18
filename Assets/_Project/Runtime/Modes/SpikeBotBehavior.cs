using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining
{
    /// <summary>Stage-3 minimum bot device behaviour, not tactical AI:
    /// the carrier pathfinds on the baked Dockyard NavMesh to a PlantSpot
    /// and channels a real plant (retrying after a break), the nearest
    /// attacker walks to a dropped device, and after a plant the nearest
    /// defender goes to the device and defuses when no enemy is visible,
    /// fighting instead when one is. Channel cues and beeps alert bots
    /// inside the configured sound radius (they turn toward the sound).
    /// Movement is the shared KinematicMotor, channels go through the
    /// same SpikeController submissions and timers as the human - no
    /// bypass, no teleport, no holding angles or rotations (stage 4).</summary>
    public sealed class SpikeBotBehavior
    {
        private sealed class State
        {
            public MatchActorRuntime Actor;
            public KinematicMotor Motor;
            public readonly NavMeshPath Path = new NavMeshPath();
            public Vector3[] Corners = new Vector3[32];
            public int CornerCount, Corner;
            public Vector3 Goal;
            public bool HasGoal;
            public long NextPathTick;
            public float AlertUntil;
            public Vector3 AlertAt;
            public bool MotorSynced;
            public int PathFailures;
            public long CooldownUntil;
            public Vector3 StuckAt;
            public long StuckTick;
            public bool ReachedDefuseSpot;
        }

        private readonly List<State> _states = new List<State>();
        private SpikeRuntime _runtime;
        public bool Enabled = true;
        private int _actionCode, _actionId = -1, _actionExtra;
        private static readonly string[] ActionNames = { "", "retrieving dropped device",
            "carrier fighting visible enemy", "carrier planting", "carrier pathing to plant spot",
            "defender fighting visible enemy", "defender defusing", "defender pathing to device" };
        public string LastAction { get { return _actionCode == 0 ? "" :
            "bot " + _actionId + " " + ActionNames[_actionCode] +
            (_actionExtra > 0 ? " (path failures " + _actionExtra + ")" : ""); } }
        private void Act(int code, int id) { _actionCode = code; _actionId = id; }

        public void Bind(SpikeRuntime runtime) { _runtime = runtime; }
        public void ResetRound()
        {
            for (int i = 0; i < _states.Count; i++)
            {
                _states[i].HasGoal = false;
                _states[i].CornerCount = 0;
                _states[i].MotorSynced = false;
                _states[i].NextPathTick = 0;
                _states[i].ReachedDefuseSpot = false;
                if (_states[i].Motor != null)
                    _states[i].Motor.MovementLock = MovementLock.None;
            }
            _actionCode = 0; _actionExtra = 0;
        }

        public void Alert(Vector3 at, float radius)
        {
            MatchMode mode = _runtime.Mode;
            for (int i = 0; i < mode.Actors.Count; i++)
            {
                MatchActorRuntime a = mode.Actors[i];
                if (a.IsHuman || !a.State.Alive) continue;
                if (Vector3.Distance(mode.ActorPosition(a), at) > radius) continue;
                State s = StateOf(a);
                s.AlertUntil = Time.time + 2.5f;
                s.AlertAt = at;
            }
        }

        private State StateOf(MatchActorRuntime actor)
        {
            for (int i = 0; i < _states.Count; i++)
                if (_states[i].Actor == actor) return _states[i];
            State s = new State { Actor = actor };
            _states.Add(s);
            return s;
        }

        /// <summary>Called once per fixed tick before the match ticks, so
        /// a bot channel submission lands on the same tick as a human's.</summary>
        public void Tick()
        {
            if (!Enabled || _runtime == null) return;
            MatchMode mode = _runtime.Mode;
            MatchStateMachine match = mode.Match;
            SpikeController spike = _runtime.Controller;
            if (match == null || spike == null ||
                match.Phase != MatchPhase.RoundLive)
                return;
            // Locks follow the channel owner exactly.
            for (int i = 0; i < _states.Count; i++)
                if (_states[i].Motor != null)
                    _states[i].Motor.MovementLock =
                        spike.ActiveChannel != SpikeChannel.None &&
                        spike.ChannelPlayerId == _states[i].Actor.Id
                            ? MovementLock.All : MovementLock.None;

            if (spike.Phase == SpikePhase.Planted)
            {
                MatchActorRuntime def = Nearest(MatchSide.Defense,
                    spike.DevicePosition, float.MaxValue);
                if (def != null) Defend(def, spike);
                return;
            }
            if (spike.IsPlanted) return;
            if (spike.DeviceDropped && spike.HasPosition)
            {
                MatchActorRuntime a = Nearest(MatchSide.Attack,
                    spike.DevicePosition, spike.Config.BotPickupSeekRadiusMetres);
                if (a != null && !a.TargetVisible)
                {
                    Act(1, a.Id);
                    MoveToward(a, spike.DevicePosition, 0.6f);
                }
                return;
            }
            MatchActorRuntime carrier = mode.ActorById(spike.CarrierPlayerId);
            if (carrier == null || carrier.IsHuman || !carrier.State.Alive)
                return;
            Carry(carrier, spike);
        }

        private void Carry(MatchActorRuntime bot, SpikeController spike)
        {
            MatchMode mode = _runtime.Mode;
            Vector3 at = mode.ActorPosition(bot);
            int site;
            bool inZone = _runtime.SiteAt(at, out site);
            bool channeling = spike.ActiveChannel == SpikeChannel.Plant &&
                              spike.ChannelPlayerId == bot.Id;
            if (bot.TargetVisible && !channeling)
            {
                Act(2, bot.Id);
                return; // MatchBotBrain owns the fight this tick
            }
            if (inZone)
            {
                Act(3, bot.Id);
                spike.SubmitPlant(bot.Id, true, site, _runtime.GroundSnap(at),
                    mode.Match.RoundClockTicksRemaining);
                return;
            }
            Vector3 spot;
            if (!_runtime.PlantSpotFor(mode.Match.RoundNumber + StateOf(bot).PathFailures, at, out spot))
                return;
            Act(4, bot.Id);
            MoveToward(bot, spot, 0.5f);
        }

        private void Defend(MatchActorRuntime bot, SpikeController spike)
        {
            MatchMode mode = _runtime.Mode;
            Vector3 at = mode.ActorPosition(bot);
            float distance = Vector3.Distance(at, spike.DevicePosition);
            bool channeling = spike.ActiveChannel == SpikeChannel.Defuse &&
                              spike.ChannelPlayerId == bot.Id;
            if (bot.TargetVisible && !channeling)
            {
                Act(5, bot.Id);
                return;
            }
            if (distance <= spike.Config.DefuseRadiusMetres * 0.8f)
            {
                Act(6, bot.Id);
                Face(bot, spike.DevicePosition);
                spike.SubmitDefuse(bot.Id, true, true, distance);
                return;
            }
            Vector3 spot;
            // The DefuseSpot is only an approach waypoint: once the bot
            // reaches it (it can sit ~8m from the actual plant) the goal
            // must become the device itself, or it stops there forever
            // (found by the -spikeBot probe, stuck at 8.0m).
            State state = StateOf(bot);
            bool hasSpot = _runtime.DefuseSpotNear(spike.DevicePosition, out spot);
            if (hasSpot && Vector3.Distance(at, spot) <= 1.2f)
                state.ReachedDefuseSpot = true; // latched: no spot/device oscillation
            Vector3 goal = hasSpot && !state.ReachedDefuseSpot
                && distance > spike.Config.DefuseRadiusMetres * 2f
                    ? spot : spike.DevicePosition;
            Act(7, bot.Id);
            MoveToward(bot, goal, 0.4f);
        }

        private MatchActorRuntime Nearest(MatchSide side, Vector3 at, float max)
        {
            MatchMode mode = _runtime.Mode;
            MatchActorRuntime best = null;
            float bestD = max;
            for (int i = 0; i < mode.Actors.Count; i++)
            {
                MatchActorRuntime a = mode.Actors[i];
                if (a.IsHuman || !a.State.Alive || a.State.Side != side) continue;
                float d = Vector3.Distance(mode.ActorPosition(a), at);
                if (d < bestD) { bestD = d; best = a; }
            }
            return best;
        }

        public bool IsChannelOwner(int playerId)
        {
            SpikeController s = _runtime != null ? _runtime.Controller : null;
            return s != null && s.ActiveChannel != SpikeChannel.None &&
                   s.ChannelPlayerId == playerId;
        }

        /// <summary>NavMesh corners into the shared kinematic motor. A
        /// failed path is reported through LastAction and retried, never
        /// replaced by walking through walls.</summary>
        private void MoveToward(MatchActorRuntime bot, Vector3 goal, float stop)
        {
            MatchMode mode = _runtime.Mode;
            State s = StateOf(bot);
            EnsureMotor(s);
            Vector3 at = s.Motor.SimulationPosition;
            long tick = mode.Match.CurrentTick;
            if (tick < s.CooldownUntil) return;
            if (!s.HasGoal || Vector3.Distance(s.Goal, goal) > 1.5f ||
                (s.CornerCount == 0 && tick >= s.NextPathTick))
            {
                s.Goal = goal; s.HasGoal = true; s.NextPathTick = tick + 64;
                s.Corner = 0; s.CornerCount = 0;
                NavMeshHit from, to;
                if (NavMesh.SamplePosition(at, out from, 4f, NavMesh.AllAreas) &&
                    NavMesh.SamplePosition(goal, out to, 4f, NavMesh.AllAreas) &&
                    NavMesh.CalculatePath(from.position, to.position,
                        NavMesh.AllAreas, s.Path) &&
                    s.Path.status != NavMeshPathStatus.PathInvalid)
                {
                    s.CornerCount = s.Path.GetCornersNonAlloc(s.Corners);
                }
                else
                {
                    // Bounded retry: three failures cool down and the
                    // carrier's spot choice rotates to the other site.
                    s.PathFailures++;
                    if (s.PathFailures % 3 == 0) s.CooldownUntil = tick + 256;
                    s.HasGoal = false;
                    _actionExtra = s.PathFailures;
                }
            }
            while (s.Corner < s.CornerCount)
            {
                Vector3 flat = s.Corners[s.Corner] - at; flat.y = 0f;
                if (flat.magnitude > 0.75f) break;
                s.Corner++;
            }
            // Stuck against geometry the NavMesh corner cut too close:
            // after a second without progress skip the corner, or force
            // a fresh path when none are left. Never teleport.
            if (tick - s.StuckTick >= 128)
            {
                if (Vector3.Distance(at, s.StuckAt) < 0.25f && s.StuckTick > 0)
                {
                    if (s.Corner < s.CornerCount - 1) s.Corner++;
                    else { s.HasGoal = false; s.CornerCount = 0; }
                }
                s.StuckAt = at; s.StuckTick = tick;
            }
            Vector3 target = s.Corner < s.CornerCount ? s.Corners[s.Corner] : goal;
            Vector3 wish = target - at; wish.y = 0f;
            float distance = Vector3.Distance(
                new Vector3(at.x, 0f, at.z), new Vector3(goal.x, 0f, goal.z));
            MovementInputSnapshot input = new MovementInputSnapshot();
            if (distance > stop && wish.sqrMagnitude > 0.001f)
            {
                input.WishDirection = wish.normalized;
                input.FacingYawDegrees =
                    Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg;
                Face(bot, target);
            }
            s.Motor.Tick(Time.fixedDeltaTime, input);
            bot.Root.transform.position = s.Motor.SimulationPosition;
        }

        private void EnsureMotor(State s)
        {
            MatchMode mode = _runtime.Mode;
            if (s.Motor == null)
            {
                MovementConfig config = mode.Motor.Config;
                s.Motor = new KinematicMotor(config, 5000 + s.Actor.Id, null);
                Collider[] own = s.Actor.Root.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < own.Length; i++) s.Motor.AddIgnoredCollider(own[i]);
                s.MotorSynced = false;
            }
            if (!s.MotorSynced ||
                Vector3.Distance(s.Motor.SimulationPosition,
                    s.Actor.Root.transform.position) > 2f)
            {
                s.Motor.Teleport(s.Actor.Root.transform.position + Vector3.up * 0.05f);
                s.MotorSynced = true;
            }
        }

        private static void Face(MatchActorRuntime bot, Vector3 at)
        {
            Vector3 d = at - bot.Root.transform.position; d.y = 0f;
            if (d.sqrMagnitude < 0.001f) return;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            bot.Root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            bot.Combat.SetAim(yaw, 0f);
        }

        /// <summary>Alerted idle bots turn toward the last device sound.</summary>
        public void ApplyAlerts()
        {
            for (int i = 0; i < _states.Count; i++)
            {
                State s = _states[i];
                if (Time.time < s.AlertUntil && s.Actor.State.Alive &&
                    !s.Actor.TargetVisible)
                    Face(s.Actor, s.AlertAt);
            }
        }
    }
}
