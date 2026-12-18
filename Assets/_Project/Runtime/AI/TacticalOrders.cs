using System;
using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using FpsTraining.Stage5;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining
{
    /// <summary>
    /// Individual layer of the stage-4 brain. One BotState per bot,
    /// preallocated path/corner buffers, one reusable reactive order on
    /// top of the plan step. Movement is NavMesh corners into the shared
    /// KinematicMotor at 128 Hz; node routes must be PathComplete,
    /// dynamic goals (device, contact point) may use a partial path but
    /// never count it as arrival; no Teleport during a live round, no
    /// corner skipping through walls. Stuck (3 s) recovery: replan,
    /// sidestep, then abandon the step and say so in the log.
    /// Combat eats only the sensor snapshot; occluded = stop firing.
    /// </summary>
    public sealed partial class TacticalAiRuntime
    {
        private sealed class BotState
        {
            public MatchActorRuntime Actor;
            public KinematicMotor Motor;
            public readonly TacticalSensor Sensor = new TacticalSensor();
            public BotPersonality Personality;
            public TacticalRandom Rng;
            public TacticalRandom PerceptionRng;
            public TacticalRoleSlot Slot;
            public TacticPlan Plan;
            public BotRole Role = BotRole.Flex;
            public BotSpecialist Specialist;
            public int StepIndex;
            public long StepStartedTick;
            public long ArrivedTick = -1;
            public readonly BotOrder Order = new BotOrder();
            public readonly BotOrder ReactiveOrder = new BotOrder();
            public BotOrder Reactive;
            public float SyncOffset;
            public Vector3 AlertAt;
            public long AlertTick = -100000;
            public ContactSource AlertSource;
            public readonly NavMeshPath Path = new NavMeshPath();
            public readonly Vector3[] Corners = new Vector3[64];
            public int CornerCount, Corner;
            public Vector3 Goal;
            public string GoalNodeId = "";
            public bool HasGoal, PathComplete;
            /// <summary>Current path started from a downward-rescue
            /// sample below a stranded bot; Steer may advance its
            /// low corners on flat distance alone until the bot is
            /// back near mesh level.</summary>
            public bool PathRescue;
            /// <summary>One jump press owed to a high escape, consumed
            /// by the next TickMotor so the bot hops off the edge it
            /// is stranded on instead of pressing its side.</summary>
            public bool EscapeJump;
            /// <summary>Cooldown so a bot that cannot hop free does
            /// not bunny-hop against the wall every landing.</summary>
            public long NextEscapeJumpTick;
            public long NextPathTick;
            public readonly StuckTracker Stuck = new StuckTracker();
            public int Recovery;
            public long SidestepUntil;
            public Vector3 SidestepDir;
            public bool Quiet;
            public int StepKey = -1;
            public int FakeShots;
            public long NextFakeTick;
            public int FakeDefusePhase;
            public long FakeDefuseTick;
            public bool WasReloading;
            public long LastShotTick = -100000;
            public long OperatorShiftTick;
            public bool ClutchQuiet;
            public Vector3 CurrentTarget;
            public string CurrentNodeId = "";
            public BotOrderKind CurrentKind;
            public Vector3 ProgressAnchor; public long ProgressTick=-1; public int StallStage;
            public Vector3 RawAnchor; public long RawSince=-1;
            public readonly int[] RawTicks=new int[5];
            public readonly ProgressAuditTracker Audit =
                new ProgressAuditTracker();
            /// <summary>Defuse gun-up hold set at order time (covers
            /// enter first); travelling spends it on the road.</summary>
            public long DefuseHoldUntil;
            public string ViaKey = ""; public int ViaStage;
            public Vector3 ViaGoal;
            public int PlantAlt;
            /// <summary>NavMesh-sampled goal of the current path; the
            /// only point a finished path may still walk straight to.</summary>
            public Vector3 PathGoal;
            public long LastPathFailLogTick = -100000;
            // Human-like holding (2026-12-17): micro-goal around a
            // locked anchor, plus the stationary-window instrument.
            // Micro movement never touches StepIndex/ArrivedTick.
            public readonly StationaryTracker Stationary =
                new StationaryTracker();
            public Vector3 MicroAnchor;
            public float MicroAnchorYaw;
            public bool MicroAnchorValid;
            public int MicroCycle;
            public Vector3 MicroGoal;
            public long NextMicroTick;
            public bool CurrentGoalIsMicro;
            public Vector3 IdleAnchor;
            public bool IdleAnchorValid;
            public long PickupDropId = -1;
            // Patch v2 belief/pre-aim state (BotDecision writes,
            // Steer/Fight read).
            public bool HasPreAim;
            public float PreAimYaw, PreAimPitch, PreAimDanger;
            public int PrefireBurst;
            // b22 wallbang burst approved by BotWallbangLogic
            // (BotDecision writes, Fight consumes through the same
            // BeliefFire input as prefire - no snapshot is faked).
            public int WallbangBurst;
            public float WallbangYaw, WallbangPitch;
            public long WallbangBurstExpireTick;
            /// <summary>Cooldown clock: next tick a wallbang may
            /// fire again (decision CooldownSeconds after a burst).</summary>
            public long NextWallbangTick;
            /// <summary>Attempt throttle so the skill roll is per
            /// second of evidence, not per 9 Hz decision tick.</summary>
            public long WallbangAttemptTick;
            public int DefusePeeksShown, BaitPeeksShown;
            public PeekStyleChoice BaitStyle;
            public bool AimCrouchHeadHeight;
            /// <summary>b19 jump-peek: next tick a roll is allowed,
            /// and whether a jump-peek is airborne (walk held so the
            /// landing is the silent one).</summary>
            public long NextJumpPeekTick;
            public bool JumpPeekAirborne;
            /// <summary>b21 obstacle jump-over has its own short
            /// cooldown so a discretionary dodge cannot eat the
            /// movement-necessity budget (review).</summary>
            public long NextObstacleJumpTick;
            public void ResetMicro()
            {
                MicroAnchorValid = false;
                MicroCycle = 0;
                NextMicroTick = 0;
                CurrentGoalIsMicro = false;
                IdleAnchorValid = false;
            }
            public int SlotIndex { get { return Slot != null ? Slot.SlotIndex : 9; } }
        }

        private BotState BotById(int id)
        {
            for (int i = 0; i < _bots.Count; i++)
                if (_bots[i].Actor.Id == id) return _bots[i];
            return null;
        }

        private void SyncBotStates(bool roundSetup)
        {
            for (int i = 0; i < _mode.Actors.Count; i++)
            {
                MatchActorRuntime actor = _mode.Actors[i];
                if (actor.IsHuman) continue;
                BotState bot = null;
                for (int j = 0; j < _bots.Count; j++)
                    if (_bots[j].Actor == actor) bot = _bots[j];
                if (bot == null)
                {
                    bot = new BotState { Actor = actor };
                    long seed = Match.Settings.Seed;
                    bot.Rng = new TacticalRandom(seed).Fork(3000 + actor.Id);
                    bot.PerceptionRng = new TacticalRandom(seed)
                        .Fork(5000 + actor.Id);
                    if (_catalog.Personalities.Count > 0)
                    {
                        int pick = (int)(Math.Abs(seed + actor.Id * 7919L) %
                            _catalog.Personalities.Count);
                        bot.Personality = _catalog.Personalities[pick];
                    }
                    _bots.Add(bot);
                }
                EnsureMotor(bot);
                if (roundSetup)
                {
                    // Spawn sync is the one legal teleport.
                    bot.Motor.Teleport(actor.Root.transform.position +
                        Vector3.up * 0.05f);
                    bot.Motor.MovementLock = MovementLock.None;
                    bot.Sensor.Reset();
                    bot.ResetMicro(); bot.Stationary.Reset();
                    bot.PickupDropId = -1;
                    bot.HasPreAim = false; bot.DefusePeeksShown = 0;
                    bot.BaitPeeksShown = 0;
                    bot.AimCrouchHeadHeight = false;
                    bot.PrefireBurst = 0;
                    bot.WallbangBurst = 0;
                    bot.WallbangBurstExpireTick = 0;
                    bot.NextWallbangTick = 0;
                    bot.WallbangAttemptTick = 0;
                    bot.Stuck.Reset(); bot.RawSince=-1;
                    bot.Audit.Reset(); bot.ProgressTick = -1;
                    bot.StallStage = 0; bot.Recovery = 0;
                    bot.SidestepUntil = 0; bot.DefuseHoldUntil = 0;
                    bot.PathRescue = false; bot.EscapeJump = false;
                    bot.NextEscapeJumpTick = 0;
                    bot.NextJumpPeekTick = 0;
                    bot.JumpPeekAirborne = false;
                    bot.NextObstacleJumpTick = 0;
                    bot.ViaKey = ""; bot.ViaStage = 0; bot.PlantAlt = 0;
                    bot.NextPathTick = 0;
                    bot.Reactive = null;
                    bot.Order.Clear();
                    bot.HasGoal = false;
                    bot.CornerCount = 0;
                    bot.StepIndex = 0;
                    bot.StepKey = -1;
                    bot.FakeDefusePhase = 0;
                    bot.AlertTick = -100000;
                    actor.TargetVisible = false;
                    actor.Crouching = false;
                }
            }
            _bots.Sort((a, b) => a.Actor.Id.CompareTo(b.Actor.Id));
        }

        /// <summary>Probe/debug staging only (ForceFight): move the
        /// motor with the body, or MoveBot writes the root straight
        /// back to the spawn motor position next tick and the staged
        /// fight never happens (stage5 fight probe: 0 shots).</summary>
        public void TeleportBotForProbe(MatchActorRuntime actor,
            Vector3 world)
        {
            for (int i = 0; i < _bots.Count; i++)
                if (_bots[i].Actor == actor && _bots[i].Motor != null)
                {
                    _bots[i].Motor.Teleport(world + Vector3.up * 0.05f);
                    return;
                }
            Debug.LogWarning("[Stage5] TeleportBotForProbe no-op: " +
                "bot or motor missing (probe staging will not hold)");
        }

        private void EnsureMotor(BotState bot)
        {
            if (bot.Motor != null) return;
            bot.Motor = new KinematicMotor(_mode.Motor.Config,
                7000 + bot.Actor.Id, null);
            Collider[] own = bot.Actor.Root
                .GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < own.Length; i++)
                bot.Motor.AddIgnoredCollider(own[i]);
            BotState captured = bot;
            bot.Motor.OnFootstep += step =>
            {
                EmitSound(step.Position, 20f,
                    ContactSource.AudioFootstep,
                    (int)captured.Actor.State.Team, true);
                // Stage 5D presentation, after hearing and never read
                // by it: the same running/landing step, its real
                // surface, 20 m linear gate = the hearing radius,
                // wall-filtered by the bus. Quiet movement raised no
                // event at all, so it stays silent here too. Batch and
                // probes suppress presentation as always.
                if (Enabled && Match != null &&
                    Match.Phase == MatchPhase.RoundLive &&
                    !_mode.SuppressPresentation)
                    AudioBus5.Ensure().PlayRemoteFootstep(step);
            };
            bot.Motor.Teleport(bot.Actor.Root.transform.position +
                Vector3.up * 0.05f);
        }

        /// <summary>Issue a reactive order; false when a live
        /// higher-priority order refuses it. Callers that count,
        /// commit a stage or log must read the result - a refused
        /// order used to be counted and to consume its rotation
        /// stage anyway (review 2026-12-16).</summary>
        private bool SetReactive(BotState bot, BotOrderKind kind, Vector3 at,
            TacticalMovementMode movement, int priority, long expire,
            string nodeId = "", long delayTicks = 0,
            bool crouchPosture = false)
        {
            if (!TacticalLogic.CanReplaceOrder(bot.Reactive != null,
                    bot.Reactive != null ? bot.Reactive.Priority : 0,
                    bot.Reactive != null && bot.Reactive.IsExpired(TickNow),
                    priority))
                return false;
            if (bot.Reactive == null || bot.Reactive.Kind != kind ||
                bot.Reactive.NodeId != (nodeId ?? "") ||
                Vector3.Distance(bot.Reactive.TargetPosition, at) > 1.5f)
                bot.ResetMicro();
            bot.ReactiveOrder.Set(kind, bot.SlotIndex, nodeId, at, movement,
                priority, TickNow, expire, crouchPosture);
            bot.ReactiveOrder.Role = bot.Role;
            bot.ReactiveOrder.StartTick = TickNow + System.Math.Max(0L, delayTicks);
            bot.Reactive = bot.ReactiveOrder;
            bot.HasGoal = false;
            bot.NextPathTick = 0;
            bot.Recovery = 0;
            bot.ViaKey = ""; bot.ViaStage = 0;
            return true;
        }

        /// <summary>Stable index among the team's bots (dead included,
        /// so slots do not shuffle mid-round). Own team only.</summary>
        private int TeamBotIndex(BotState bot)
        {
            int index = 0;
            for (int i = 0; i < _bots.Count; i++)
            {
                if (_bots[i].Actor.State.Team != bot.Actor.State.Team)
                    continue;
                if (_bots[i] == bot) return index;
                index++;
            }
            return 0;
        }

        /// <summary>One bot's point around a shared node, snapped back
        /// to the NavMesh so a ring offset can never order a bot into
        /// a wall; the node itself when the snap finds nothing. The
        /// snap must also be REACHABLE from the node: measured
        /// 2026-12-16, slot 4 of Cover_DefYard lands inside the
        /// DefYard centre container and SamplePosition returned a
        /// disconnected mesh sliver at its foot, so every save path
        /// to it was PathPartial - 246 failures in 4 shard0 rounds,
        /// the bot escaping in circles instead of saving. Only a
        /// slot with no complete path from the node (or a different
        /// level) falls back to the verified node itself; a slot
        /// reachable around a corner keeps its offset, so this
        /// does not collapse every ring onto the node.</summary>
        // Lazy: TacticalAiRuntime is field-initialized inside the
        // MatchMode MonoBehaviour, and NavMeshPath may not be created
        // in a MonoBehaviour constructor (it threw, aborting the rest
        // of MatchMode's field initializers - stage5 real-machine find).
        private NavMeshPath _slotPath;

        private Vector3 SlotPoint(Vector3 node, int slot)
        {
            if (_slotPath == null) _slotPath = new NavMeshPath();
            Vector3 at = node + TacticalLogic.SlotOffset(slot);
            NavMeshHit hit, anchor;
            if (!NavMesh.SamplePosition(at, out hit, 1.2f, NavMesh.AllAreas) ||
                !TacticalLogic.SameLevelSample(node, hit.position, 2.2f) ||
                !NavMesh.SamplePosition(node, out anchor, 1.2f,
                    NavMesh.AllAreas) ||
                !TacticalLogic.SameLevelSample(node, anchor.position, 1.2f) ||
                !NavMesh.CalculatePath(anchor.position, hit.position,
                    NavMesh.AllAreas, _slotPath) ||
                _slotPath.status != NavMeshPathStatus.PathComplete)
                return node;
            return hit.position;
        }

        /// <summary>Carrier and defuser own the doorway: Separate never
        /// pushes them, and a stationary team-mate steps aside. There
        /// is no actor collision in the tactical motor - the wedge was
        /// always geometry plus the Separate force, so this is the
        /// honest fix for it (review 2026-12-16).</summary>
        private bool IsPriorityBot(BotState bot)
        {
            SpikeController spike = _mode.Spike.Controller;
            if (spike != null && spike.CarrierPlayerId == bot.Actor.Id)
                return true;
            return bot.Reactive != null &&
                (bot.Reactive.Kind == BotOrderKind.Defuse ||
                 bot.Reactive.Kind == BotOrderKind.Plant ||
                 bot.Reactive.Kind == BotOrderKind.PickupSpike);
        }

        // ---- tick entry points ------------------------------------------------

        public void BeforeMatchTick()
        {
            if (!Enabled || Match == null ||
                Match.Phase != MatchPhase.RoundLive) return;
            float started = Time.realtimeSinceStartup;
            for (int t = 0; t < 2; t++)
                if (_teams[t] != null) _teams[t].Board.Tick(TickNow);
            PollHumanShots();
            if (!CombatOnly)
                for (int t = 0; t < 2; t++)
                    if (_teams[t] != null && TacticalLogic.IsDecisionTick(
                            TickNow, t * 7 + 3, _catalog.DecisionHz, Tps))
                    {
                        BeliefTick(_teams[t]);
                        TeamDecision(_teams[t]);
                    }
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState bot = _bots[i];
                if (!bot.Actor.State.Alive)
                {
                    FlushStationary(bot);
                    continue;
                }
                int offset = Math.Abs(bot.Actor.Id) % 4;
                if ((TickNow + offset) % 4 == 0) Sense(bot);
                if (!CombatOnly && TacticalLogic.IsDecisionTick(TickNow,
                        i * 2 + (bot.Actor.Id >= 100 ? 1 : 0),
                        _catalog.DecisionHz, Tps))
                    BotDecision(bot);
                MoveBot(bot);
            }
            // One sync for all bots (BotSystem's own contract): hitbox
            // colliders must be where the motors put the bodies before
            // combat rays settle. Without it a manual tick loop shoots
            // at spawn-position colliders forever (measured 2026-12-16:
            // 18117 shots, 0 kills).
            Physics.SyncTransforms();
            float ms = (Time.realtimeSinceStartup - started) * 1000f;
            AiMsTotal += ms; AiTicks++;
            if (ms > AiMsWorst) AiMsWorst = ms;
        }

        public void AfterMatchTick()
        {
            if (!Enabled || Match == null ||
                Match.Phase != MatchPhase.RoundLive) return;
            for (int i = 0; i < _bots.Count; i++)
                if (_bots[i].Actor.State.Alive) Fight(_bots[i]);
        }

        private void PollHumanShots()
        {
            if (Match.Settings.BotOnlyMatch || _mode.Weapons == null) return;
            bool reloading = _mode.Weapons.IsReloading;
            if (reloading && !_humanReloading)
                EmitSound(_mode.Motor.SimulationPosition, 13f,
                    ContactSource.AudioReload, (int)MatchTeam.Alpha, true);
            _humanReloading = reloading;
            int shots = _mode.Weapons.ShotSequence;
            if (shots == _humanShots) return;
            _humanShots = shots;
            if (_mode.Weapons.Current != null &&
                _mode.Weapons.Current.WeaponId == ItemIds.Knife) return;
            EmitSound(_mode.Motor.SimulationPosition, 48f,
                ContactSource.AudioGunshot, (int)MatchTeam.Alpha, true);
        }

        private void Sense(BotState bot)
        {
            Vector3 eye = _positionOf(bot.Actor) +
                Vector3.up * bot.Motor.EyeHeight;
            bot.Sensor.Sense(bot.Actor, _mode.Actors, _positionOf, eye,
                _mode.BotConfiguration, TickNow, Tps, bot.SlotIndex,
                _catalog.VisualConfidence);
            TeamState team = _teams[(int)bot.Actor.State.Team];
            for (int i = 0; i < bot.Sensor.FreshCount; i++)
            {
                ContactsSeen++;
                if (_record != null && _record.FirstContactSeconds < 0f)
                    _record.FirstContactSeconds = LiveSeconds;
                team.Board.Report(bot.Sensor.Fresh[i],
                    team.Preset != null ? team.Preset.CommDelaySeconds : 0.9f);
            }
            if (bot.Sensor.SawHuman && Match.Settings.AdaptiveAI)
            {
                string near = null; float best = float.MaxValue;
                foreach (KeyValuePair<string, TacticalNode> pair in _nodes)
                {
                    float d = Vector3.Distance(bot.Sensor.HumanSeenAt,
                        pair.Value.transform.position);
                    if (d < best) { best = d; near = pair.Key; }
                }
                if (near != null && best < 12f)
                {
                    float w;
                    team.HumanNodes.TryGetValue(near, out w);
                    team.HumanNodes[near] = Mathf.Min(4f, w + 0.2f);
                    // Patch v2 habit prior: same legit sighting,
                    // same AdaptiveAI gate, capped in the prior.
                    if (team.Habit != null && team.Belief != null)
                        team.Habit.ObserveSighting(
                            team.Belief.NearestNode(
                                bot.Sensor.HumanSeenAt));
                }
            }
        }

        // ---- individual decision ----------------------------------------------

        /// <summary>
        /// b22 wallbang wiring (BotWallbangLogic gate, C design):
        /// assemble LEGAL evidence only - own visual memory (sensor
        /// LastSeen snapshot), own hearing alert (error already
        /// inside AlertAt), delivered blackboard contacts, heard
        /// defuse/plant at the public device / heard position -
        /// measure the shot line with WallbangLines.Evaluate (map
        /// knowledge; bodies skipped by the solver), and let
        /// DecideAudited judge. An approved burst is fired through
        /// Fight's BeliefFire input at the decision's floored-error
        /// aim point; settlement is the shared PenetrationSolver
        /// path and nothing about the result returns here. A silent
        /// stationary enemy produces no evidence and no decision.
        /// Attempts throttle to 1/s so the skill roll means what
        /// the ladder says; the burst cooldown clock is stamped
        /// from the decision.
        /// </summary>
        private void DecideWallbang(BotState bot, TeamState team,
            SpikeController spike)
        {
            if (CombatOnly || bot.Sensor.Current.Visible)
                return;
            if (TickNow < bot.WallbangAttemptTick ||
                bot.WallbangBurst > 0)
                return;
            BotCombatState combat = bot.Actor.Combat;
            if (combat.Weapon == null || combat.Weapon.IsMelee ||
                combat.Weapon.PenetrationTier == PenetrationTier.None ||
                combat.Reloading || combat.Ammo <= 0)
                return;
            if (bot.Motor.HorizontalSpeed > 1.0f ||
                bot.Motor.IsAirborne)
                return;
            if (spike != null &&
                spike.CarrierPlayerId == bot.Actor.Id)
                return; // carrier keeps ammo and concealment
            bool channelOwner = spike != null &&
                spike.ActiveChannel != SpikeChannel.None &&
                spike.ChannelPlayerId == bot.Actor.Id;
            if (channelOwner)
                return;

            WallbangEvidence evidence = new WallbangEvidence
            {
                Source = WallbangEvidenceSource.None,
                TargetNodeIndex = -1
            };
            float alertAge = bot.AlertTick > 0
                ? (TickNow - bot.AlertTick) / (float)Tps : 999f;
            if (bot.AlertSource == ContactSource.AudioDefuse &&
                alertAge <= 3f && spike != null && spike.IsPlanted)
            {
                // Heard defuse: the device position is public, the
                // defuser must be on it - belief is near-certain by
                // construction, posture/offset is the error.
                evidence.Source = WallbangEvidenceSource.SpikeEvent;
                evidence.HeardDefuse = true;
                evidence.EstimatedPosition = spike.DevicePosition;
                evidence.PositionErrorMetres = 0.8f;
                evidence.AgeSeconds = alertAge;
                evidence.BeliefProbability = 0.85f;
            }
            else if (bot.AlertSource == ContactSource.AudioSpike &&
                alertAge <= 3f &&
                team.PlantHeardTick == bot.AlertTick)
            {
                evidence.Source = WallbangEvidenceSource.SpikeEvent;
                evidence.HeardPlant = true;
                evidence.EstimatedPosition = bot.AlertAt;
                evidence.PositionErrorMetres = 1.2f;
                evidence.AgeSeconds = alertAge;
                evidence.BeliefProbability = 0.8f;
            }
            else if (bot.Sensor.HasLastSeen &&
                TickNow - bot.Sensor.LastSeen.Tick <= Tps * 2)
            {
                float age = (TickNow - bot.Sensor.LastSeen.Tick) /
                    (float)Tps;
                evidence.Source = WallbangEvidenceSource.VisualMemory;
                evidence.EstimatedPosition =
                    bot.Sensor.LastSeen.At(TickNow, Tps);
                evidence.PositionErrorMetres = 0.4f + age * 0.5f;
                evidence.AgeSeconds = age;
            }
            else
            {
                // Delivered blackboard contact, freshest strong one.
                EnemyContact best = new EnemyContact();
                float bestScore = 0f;
                bool found = false;
                for (int i = 0; i < team.Board.ContactCount; i++)
                {
                    EnemyContact contact = team.Board.GetContact(i);
                    float age = (TickNow - contact.Tick) / (float)Tps;
                    if (age < 0f || age > 5f)
                        continue;
                    float confidence = team.Board.ConfidenceAt(
                        contact, TickNow);
                    float score = confidence * (1f - age / 6f);
                    if (score <= bestScore)
                        continue;
                    bestScore = score;
                    best = contact;
                    found = true;
                }
                if (found)
                {
                    float age = (TickNow - best.Tick) / (float)Tps;
                    evidence.EstimatedPosition =
                        team.Board.PredictedPosition(best, TickNow, 1f);
                    evidence.AgeSeconds = age;
                    switch (best.Source)
                    {
                        case ContactSource.Visual:
                            evidence.Source =
                                WallbangEvidenceSource.Callout;
                            evidence.PositionErrorMetres =
                                0.8f + age * 0.4f;
                            break;
                        case ContactSource.TeammateDeath:
                            evidence.Source =
                                WallbangEvidenceSource.TeammateDeath;
                            evidence.PositionErrorMetres = 1.5f;
                            break;
                        case ContactSource.AudioDefuse:
                            evidence.Source =
                                WallbangEvidenceSource.SpikeEvent;
                            evidence.HeardDefuse = true;
                            if (spike != null && spike.IsPlanted)
                                evidence.EstimatedPosition =
                                    spike.DevicePosition;
                            evidence.PositionErrorMetres = 0.8f;
                            evidence.BeliefProbability = 0.85f;
                            break;
                        default:
                            evidence.Source =
                                WallbangEvidenceSource.Audio;
                            evidence.PositionErrorMetres = 1.8f;
                            break;
                    }
                }
                else if (alertAge <= 2.5f &&
                    (bot.AlertSource == ContactSource.AudioGunshot ||
                     bot.AlertSource == ContactSource.AudioFootstep ||
                     bot.AlertSource == ContactSource.AudioReload ||
                     bot.AlertSource ==
                         ContactSource.DamageDirection))
                {
                    evidence.Source = WallbangEvidenceSource.Audio;
                    evidence.EstimatedPosition = bot.AlertAt;
                    evidence.AgeSeconds = alertAge;
                    evidence.PositionErrorMetres =
                        bot.AlertSource ==
                            ContactSource.DamageDirection ? 2.5f :
                        bot.AlertSource ==
                            ContactSource.AudioGunshot ? 1.5f : 1.0f;
                }
            }
            if (evidence.Source == WallbangEvidenceSource.None)
                return;
            Vector3 own = _positionOf(bot.Actor);
            Vector3 toEstimate = evidence.EstimatedPosition - own;
            toEstimate.y = 0f;
            float distance = toEstimate.magnitude;
            if (distance < 2f || distance > combat.Weapon.Range)
                return;
            if (team.Belief != null)
            {
                evidence.TargetNodeIndex =
                    team.Belief.NearestNode(evidence.EstimatedPosition);
                if (evidence.BeliefProbability <= 0f)
                    evidence.BeliefProbability =
                        team.Belief.MassInRadius(
                            evidence.EstimatedPosition, 7f);
            }
            // Cheap pre-gates mirror Decide's order so the physics
            // line trace only runs for a plausible attempt; the
            // audited Decide below remains the only judge.
            if (evidence.BeliefProbability <
                    BotWallbangLogic.BeliefThreshold(evidence.Source) ||
                evidence.AgeSeconds >
                    BotWallbangLogic.MaxAgeSeconds(evidence.Source) ||
                evidence.PositionErrorMetres >
                    BotWallbangLogic.MaxErrorMetres(evidence.Source))
                return;
            bot.WallbangAttemptTick = TickNow + Tps;
            Vector3 eye = own + Vector3.up * bot.Motor.EyeHeight;
            float aimHeight = evidence.HeardDefuse
                ? WallbangLines.CrouchHeight : WallbangLines.ChestHeight;
            WallbangLineResult line = WallbangLines.Evaluate(eye,
                evidence.EstimatedPosition + Vector3.up * aimHeight,
                combat.Weapon.PenetrationTier);
            float cooldown = BotWallbangLogic.CooldownForTier(
                team.Preset != null ? team.Preset.Tier
                    : TacticalDifficultyTier.Medium);
            float sinceLast = bot.NextWallbangTick <= 0
                ? 999f
                : cooldown - (bot.NextWallbangTick - TickNow) /
                    (float)Tps;
            WallbangContext context = new WallbangContext
            {
                WeaponTier = combat.Weapon.PenetrationTier,
                MagazineRounds = combat.Ammo,
                MagazineSize = combat.Weapon.MagazineSize,
                ReserveRounds = combat.Reserve,
                LineRetention = line.Retention,
                LineLayers = line.Layers,
                HasLineOfSight = bot.Sensor.Current.Visible,
                SecondsSinceLastWallbang = sinceLast,
                SkillRoll = bot.Rng.NextFloat(),
                BurstRoll = bot.Rng.NextFloat()
            };
            WallbangDecision decision = BotWallbangLogic.DecideAudited(
                team.Preset, evidence, context, WallbangAuditLog,
                TickNow, bot.SlotIndex);
            RecordWallbang(bot.Actor.State.Team, decision);
            if (!decision.Fire)
                return;
            float yaw, pitch;
            BotLogic.YawPitchOf(decision.AimPoint - eye,
                out yaw, out pitch);
            bot.WallbangBurst = decision.BurstRounds;
            bot.WallbangYaw = yaw;
            bot.WallbangPitch = pitch;
            bot.WallbangBurstExpireTick = TickNow + Tps * 3;
            bot.NextWallbangTick = TickNow +
                (long)(decision.CooldownSeconds * Tps);
        }

        private void BotDecision(BotState bot)
        {
            TeamState team = _teams[(int)bot.Actor.State.Team];
            SpikeController spike = _mode.Spike.Controller;
            if (bot.Reactive != null && bot.Reactive.IsExpired(TickNow))
                bot.Reactive = null;
            // Specialist follows the gun actually held (pickup/drop).
            if (bot.Actor.State.BestWeaponId == ItemIds.Operator)
                bot.Specialist = BotSpecialist.Operator;
            else if (bot.Specialist == BotSpecialist.Operator)
                bot.Specialist = BotSpecialist.None;
            bot.ClutchQuiet = AliveOf(bot.Actor.State.Team) == 1 &&
                AliveOf(MatchSides.Other(bot.Actor.State.Team)) >= 2;
            if (bot.Actor.Combat.Weapon != null)
                bot.Motor.SetWeaponProfile(
                    bot.Actor.Combat.Weapon.MovementProfile(
                        bot.Actor.Combat.AimAmount));
            // Reload discipline: low magazine, nothing seen, no fresh alert.
            BotCombatState combat = bot.Actor.Combat;
            if (combat.Weapon != null && !combat.Weapon.IsMelee &&
                !bot.Sensor.Current.Visible && TickNow - bot.AlertTick > Tps * 2 &&
                combat.Ammo <= Mathf.Max(1, Mathf.RoundToInt(
                    combat.Weapon.MagazineSize *
                    (team.Preset != null
                        ? team.Preset.ReloadMagazineFraction : 0.25f))))
                combat.RequestReload();
            // Patch v2 pre-aim + human-like decisions (9 Hz). The
            // angle comes from team belief only; placement error is
            // the preset's. Prefire is evaluated as a gate only -
            // firing without a visible snapshot needs a combat-layer
            // belief-fire input (BotLogic, wiring report), faking a
            // snapshot is not an option.
            if (team.Belief != null && !bot.Sensor.Current.Visible)
            {
                float moveYaw = _yawOf(bot.Actor);
                PreAimDecision preAim = PreAimLogic.ChooseAngle(
                    team.Belief, _positionOf(bot.Actor), moveYaw,
                    team.Preset, bot.Rng.Range(-1f, 1f),
                    _catalog.PreAimMinDanger);
                bot.HasPreAim = preAim.HasAngle;
                if (preAim.HasAngle)
                {
                    bot.PreAimYaw = preAim.YawDegrees;
                    bot.PreAimPitch = bot.AimCrouchHeadHeight
                        ? PreAimLogic.HeadPitchDegrees(
                            _positionOf(bot.Actor) + Vector3.up *
                                PreAimLogic.StandingHeadHeight,
                            team.Belief.NodePosition(preAim.NodeIndex),
                            true)
                        : preAim.PitchDegrees;
                    bot.PreAimDanger = preAim.Danger;
                    float contactAge = bot.AlertTick > 0
                        ? (TickNow - bot.AlertTick) / (float)Tps : 99f;
                    int burst;
                    bot.PrefireBurst = combat.Weapon != null &&
                        PreAimLogic.PrefireGate(team.Preset,
                            preAim.Danger, contactAge, combat.Ammo,
                            combat.Weapon.MagazineSize,
                            bot.Rng.NextFloat(), out burst)
                        ? burst : 0;
                }
                else bot.PrefireBurst = 0;
                // Bait peek style while holding on a fresh alert.
                if (bot.ArrivedTick >= 0 &&
                    TickNow - bot.AlertTick < Tps * 3)
                {
                    bot.BaitStyle = HumanlikeLogic.BaitPeek(
                        team.Preset, bot.BaitPeeksShown,
                        bot.Rng.NextFloat());
                    if (bot.BaitStyle != PeekStyleChoice.Hold)
                        bot.BaitPeeksShown++;
                }
                // Low-health / man-disadvantage fallback: save the
                // gun and crossfire instead of dry-peeking. Never
                // overrides channel/clutch/save/carrier duties.
                bool busyDuty = bot.ClutchQuiet ||
                    team.Stage == TeamStage.Save ||
                    team.Stage == TeamStage.Retake ||
                    (spike != null &&
                     spike.CarrierPlayerId == bot.Actor.Id) ||
                    (bot.Reactive != null &&
                     bot.Reactive.Priority >= 55);
                if (!busyDuty &&
                    HumanlikeLogic.LowHealthDecision(team.Preset,
                        bot.Actor.State.Health,
                        AliveOf(bot.Actor.State.Team),
                        AliveOf(MatchSides.Other(bot.Actor.State.Team)),
                        WeaponValue(bot) >= 2900,
                        bot.Rng.NextFloat()) ==
                        HumanlikeAction.FallBackSave)
                {
                    TacticalNode cover = NearestNodeOfType(
                        _positionOf(bot.Actor),
                        TacticalNodeType.CoverNode, bot.CurrentNodeId);
                    if (cover != null)
                        SetReactive(bot, BotOrderKind.Retreat,
                            cover.transform.position,
                            TacticalMovementMode.RunThenQuiet, 55,
                            TickNow + Tps * 15, cover.Id,
                            (long)(HumanlikeLogic.HesitationSeconds(
                                team.Preset, bot.Rng.NextFloat()) * Tps));
                }
            }
            else bot.HasPreAim = false;
            DecideWallbang(bot, team, spike);
            // 1vX first: a planted-device defender with clock to
            // spare isolates angles instead of being unconditionally
            // occupied by the retake order; when the defuse deadline
            // is near ClutchPlan declines and the retake owns him.
            // A live clutch order expires on that same deadline.
            bool clutchHeld = false;
            if (bot.ClutchQuiet)
            {
                // A bot usually BECOMES the 1vX while already holding a
                // hold/rotate/regroup/retake/defuse order (team-mates
                // die around him), so Reactive==null made the planted
                // clutch nearly unreachable again (cloud re-review
                // 2026-12-16). Those orders are preemptible; a live
                // channel, trade, pickup, plant, save or defuse-tap
                // swing is not. ClutchPlan only drops the old order
                // once it has a real isolation order to put in its
                // place, so a declined clutch changes nothing.
                bool channelling = spike != null &&
                    spike.ActiveChannel != SpikeChannel.None &&
                    spike.ChannelPlayerId == bot.Actor.Id;
                if (bot.Reactive != null &&
                    bot.Reactive.Kind == BotOrderKind.ClutchIsolate)
                    clutchHeld = true;
                else if (!channelling && (bot.Reactive == null ||
                        ClutchPreemptible(bot.Reactive.Kind)))
                    clutchHeld = ClutchPlan(bot, team);
            }
            if (!clutchHeld && spike != null &&
                team.Stage == TeamStage.Retake &&
                spike.Phase == SpikePhase.Planted)
                RetakeOrder(bot, team, spike);
            // Operator: after a shot with no target, change the line.
            if (bot.Specialist == BotSpecialist.Operator &&
                !bot.Sensor.Current.Visible &&
                TickNow - bot.LastShotTick < Tps * 3 &&
                TickNow > bot.OperatorShiftTick && bot.Reactive == null)
            {
                bot.OperatorShiftTick = TickNow + Tps * 10;
                TacticalNode alt = NearestNodeOfType(_positionOf(bot.Actor),
                    TacticalNodeType.HoldAngle, bot.CurrentNodeId);
                if (alt != null)
                    SetReactive(bot, BotOrderKind.Hold, alt.transform.position,
                        TacticalMovementMode.RunThenQuiet, 40,
                        TickNow + Tps * 25, alt.Id, 0,
                        bot.Personality != null &&
                        bot.Personality.Patience >=
                            _catalog.OrderCrouchPatienceThreshold);
            }
            HandlePickupWeaponOrder(bot);
            MaybePickupWeapon(bot, team, spike);
            AdvanceStep(bot, team);
            if (bot.Reactive == null && CurrentStep(bot) == null)
                FallbackOrder(bot, team);
        }

        // ---- dropped-weapon pickup (own team only) ---------------------
        // A bot may fetch a weapon a team-mate dropped (the human's G
        // drop included) when it actually needs that slot. Enemy drops
        // are never magically known: origin must be own team, which is
        // information the team legitimately has. Combat, clutch, save,
        // carrier and dropped-device duties all outrank the fetch.

        private static bool NeedsDrop(BotState bot, DroppedWeapon drop)
        {
            if (drop == null || drop.Weapon == null ||
                drop.Weapon.TotalRounds <= 0)
                return false;
            PlayerState p = bot.Actor.State;
            if (drop.Slot == EquipmentSlot.Primary)
                return p.Primary == null;
            if (drop.Slot == EquipmentSlot.Sidearm)
                return p.Sidearm == null ||
                       (p.Sidearm.WeaponId == ItemIds.StartingPistol &&
                        drop.Weapon.WeaponId != ItemIds.StartingPistol);
            return false;
        }

        private void HandlePickupWeaponOrder(BotState bot)
        {
            if (bot.Reactive == null ||
                bot.Reactive.Kind != BotOrderKind.PickupWeapon)
                return;
            DroppedWeapon drop = null;
            List<DroppedWeapon> drops = Match.Loadout.ActiveDrops();
            for (int i = 0; i < drops.Count; i++)
                if (drops[i].DropId == bot.PickupDropId) drop = drops[i];
            if (drop == null || !NeedsDrop(bot, drop))
            {
                bot.Reactive = null;
                bot.PickupDropId = -1;
                return;
            }
            if (Vector3.Distance(_positionOf(bot.Actor), drop.Position) <=
                    1.65f && !bot.Sensor.Current.Visible)
            {
                if (_mode.BotPickupDrop(bot.Actor.Id, drop.DropId) &&
                    _record != null)
                    _record.WeaponPickups++;
                bot.Reactive = null;
                bot.PickupDropId = -1;
                bot.ResetMicro();
            }
        }

        private void MaybePickupWeapon(BotState bot, TeamState team,
            SpikeController spike)
        {
            if (bot.Sensor.Current.Visible || bot.ClutchQuiet ||
                team.Stage == TeamStage.Save ||
                team.Stage == TeamStage.Retake ||
                (spike != null && spike.CarrierPlayerId == bot.Actor.Id) ||
                (spike != null && spike.DeviceDropped &&
                 SideOf(team) == MatchSide.Attack))
                return;
            if (bot.Reactive != null &&
                bot.Reactive.Kind != BotOrderKind.Hold &&
                bot.Reactive.Kind != BotOrderKind.Regroup &&
                bot.Reactive.Kind != BotOrderKind.Rotate)
                return;
            Vector3 at = _positionOf(bot.Actor);
            DroppedWeapon best = null;
            float bestDistance = 14f;
            List<DroppedWeapon> drops = Match.Loadout.ActiveDrops();
            for (int i = 0; i < drops.Count; i++)
            {
                DroppedWeapon drop = drops[i];
                PlayerState origin = Match.PlayerById(drop.OriginPlayerId);
                if (origin == null || origin.Team != bot.Actor.State.Team ||
                    !NeedsDrop(bot, drop))
                    continue;
                float distance = Vector3.Distance(at, drop.Position);
                if (distance >= bestDistance) continue;
                bool claimed = false;
                for (int j = 0; j < _bots.Count; j++)
                {
                    BotState other = _bots[j];
                    if (other == bot || !other.Actor.State.Alive ||
                        other.Actor.State.Team != bot.Actor.State.Team)
                        continue;
                    if (other.Reactive != null &&
                        other.Reactive.Kind == BotOrderKind.PickupWeapon &&
                        other.PickupDropId == drop.DropId)
                        claimed = true;
                    // The neediest nearby team-mate goes, not whoever's
                    // decision tick happened to land first.
                    if (NeedsDrop(other, drop) &&
                        Vector3.Distance(_positionOf(other.Actor),
                            drop.Position) < distance - 0.5f)
                        claimed = true;
                }
                if (claimed) continue;
                best = drop;
                bestDistance = distance;
            }
            if (best == null) return;
            if (SetReactive(bot, BotOrderKind.PickupWeapon, best.Position,
                    TacticalMovementMode.RunThenQuiet, 56,
                    TickNow + Tps * 15))
                bot.PickupDropId = best.DropId;
        }

        // ---- micro-movement / stationary instrument --------------------

        private static int MicroSeed(BotState bot)
        {
            return bot.Actor.Id * 37 + bot.StepIndex * 131 +
                   (bot.Plan != null ? bot.Plan.Id.GetHashCode() : 0);
        }

        private float MicroPeriod(BotState bot)
        {
            BotPersonality p = bot.Personality;
            return TacticalLogic.MicroMovePeriodSeconds(
                p != null ? p.Patience : 0.5f,
                p != null ? p.Aggression : 0.5f, bot.Role);
        }

        private Vector3 ValidateMicroPoint(Vector3 anchor, Vector3 candidate)
        {
            if (Vector3.Distance(anchor, candidate) < 0.05f) return anchor;
            if (_slotPath == null) _slotPath = new NavMeshPath();
            NavMeshHit hit, anchorHit;
            // Validation shares the per-tick path budget with
            // RequestPath; MicroGoalFor defers the cycle when it is
            // spent instead of adding unbudgeted CalculatePath calls.
            if (_pathBudgetTick != TickNow)
            {
                _pathBudgetTick = (int)TickNow;
                _pathsThisTick = 0;
            }
            _pathsThisTick++;
            PathQueries++;
            if (!NavMesh.SamplePosition(candidate, out hit, 0.65f,
                    NavMesh.AllAreas) ||
                !TacticalLogic.SameLevelSample(anchor, hit.position, 1.65f) ||
                !NavMesh.SamplePosition(anchor, out anchorHit, 1.2f,
                    NavMesh.AllAreas) ||
                !TacticalLogic.SameLevelSample(anchor, anchorHit.position,
                    1.2f) ||
                !NavMesh.CalculatePath(anchorHit.position, hit.position,
                    NavMesh.AllAreas, _slotPath) ||
                _slotPath.status != NavMeshPathStatus.PathComplete)
                return anchor;
            return hit.position;
        }

        /// <summary>Current micro-goal around a locked anchor. Cycle 0
        /// is the anchor; later cycles peek/reposition and return
        /// toward centre. Only a cycle change may invalidate the path,
        /// and initial cycles are staggered by bot so the shared path
        /// budget is not spent by the whole team on one tick.</summary>
        private Vector3 MicroGoalFor(BotState bot, Vector3 anchor,
            float anchorYaw)
        {
            if (!bot.MicroAnchorValid ||
                Vector3.Distance(bot.MicroAnchor, anchor) > 1.5f ||
                Mathf.Abs(bot.MicroAnchor.y - anchor.y) >= 1f)
            {
                bot.MicroAnchor = anchor;
                bot.MicroAnchorYaw = anchorYaw;
                bot.MicroAnchorValid = true;
                bot.MicroCycle = 0;
                bot.MicroGoal = anchor;
                float stagger = 0.55f +
                    (Math.Abs(MicroSeed(bot)) % 45) / 100f;
                bot.NextMicroTick = TickNow +
                    (long)(MicroPeriod(bot) * stagger * Tps);
                return anchor;
            }
            if (bot.Sensor.Current.Visible)
            {
                // Combat owns the body; do not queue a peek for the
                // tick the target disappears.
                long soon = TickNow + (long)(MicroPeriod(bot) * 0.5f * Tps);
                if (bot.NextMicroTick < soon) bot.NextMicroTick = soon;
                return bot.MicroGoal;
            }
            if (TickNow >= bot.NextMicroTick)
            {
                if (_pathBudgetTick == TickNow &&
                    _pathsThisTick >= Mathf.Max(1,
                        _catalog.PathQueriesPerTick))
                {
                    bot.NextMicroTick = TickNow + 8 +
                        Math.Abs(bot.Actor.Id) % 8;
                    return bot.MicroGoal;
                }
                bot.MicroCycle++;
                BotPersonality p = bot.Personality;
                float radius = bot.Role == BotRole.Anchor ? 0.85f
                    : bot.Role == BotRole.Lurker ? 0.75f
                    : bot.Role == BotRole.Entry ||
                      bot.Role == BotRole.Trade ? 1.35f : 1.1f;
                radius += (p != null ? p.Aggression : 0.5f) * 0.25f;
                Vector3 offset = TacticalLogic.MicroOffset(bot.MicroCycle,
                    MicroSeed(bot), bot.MicroAnchorYaw, radius);
                Vector3 candidate = bot.MicroAnchor + offset;
                bot.MicroGoal = ValidateMicroPoint(bot.MicroAnchor,
                    candidate);
                // b20: narrow perches (e.g. Hold_APlatform) can reject a
                // full-radius peek; try one tighter opposite step within
                // the path budget so the holder does not freeze for 30+ s.
                if (Vector3.Distance(bot.MicroGoal, bot.MicroAnchor) < 0.05f &&
                    offset.sqrMagnitude > 0.04f &&
                    (_pathBudgetTick != TickNow ||
                     _pathsThisTick < Mathf.Max(1, _catalog.PathQueriesPerTick)))
                {
                    bot.MicroGoal = ValidateMicroPoint(bot.MicroAnchor,
                        bot.MicroAnchor - offset * 0.55f);
                }
                bot.NextMicroTick = TickNow +
                    (long)(MicroPeriod(bot) * Tps);
                if (Vector3.Distance(bot.Motor.SimulationPosition,
                        bot.MicroGoal) > 0.35f)
                {
                    bot.HasGoal = false;
                    bot.NextPathTick = TickNow;
                }
            }
            return bot.MicroGoal;
        }

        private bool IdleMicroGoal(BotState bot, out Vector3 goal,
            out TacticalMovementMode movement, out string nodeId,
            out float lookYaw, out bool hasLook)
        {
            Vector3 at = _positionOf(bot.Actor);
            if (!bot.IdleAnchorValid ||
                Vector3.Distance(bot.IdleAnchor, at) > 2.6f)
            {
                bot.IdleAnchor = at;
                bot.IdleAnchorValid = true;
                bot.ResetMicro();
                bot.IdleAnchor = at;
                bot.IdleAnchorValid = true;
            }
            goal = MicroGoalFor(bot, bot.IdleAnchor,
                bot.Actor.Combat.AimYaw);
            movement = TacticalMovementMode.WalkQuiet;
            nodeId = "";
            lookYaw = bot.Actor.Combat.AimYaw;
            hasLook = true;
            bot.CurrentGoalIsMicro = true;
            bot.CurrentKind = BotOrderKind.Hold;
            return true;
        }

        private void RecordStationary(float seconds)
        {
            if (seconds < 0f || _record == null) return;
            int bucket = StationaryTracker.BucketFor(seconds);
            if (bucket == 0) _record.StationaryUnder2++;
            else if (bucket == 1) _record.Stationary2To4++;
            else if (bucket == 2) _record.Stationary4To6++;
            else if (bucket == 3) _record.Stationary6To10++;
            else _record.StationaryOver10++;
            _record.StationaryWindows++;
            if (seconds > 6f) _record.StationaryOver6Seconds++;
            if (seconds > _record.StationaryMaxSeconds)
                _record.StationaryMaxSeconds = seconds;
            int[] buckets =
            {
                _record.StationaryUnder2, _record.Stationary2To4,
                _record.Stationary4To6, _record.Stationary6To10,
                _record.StationaryOver10
            };
            _record.StationaryMedianSeconds =
                StationaryTracker.EstimatePercentile(buckets, 0.5f);
            _record.StationaryP90Seconds =
                StationaryTracker.EstimatePercentile(buckets, 0.9f);
        }

        private void FlushStationary(BotState bot)
        {
            if (bot != null)
                RecordStationary(bot.Stationary.Flush(TickNow, Tps));
        }

        /// <summary>Never no-target: an abandoned or finished plan
        /// ends in a real order - the carrier goes to plant, a save
        /// bot saves, anyone else holds the nearest angle. The old
        /// A-platform abandon left a defender standing goal-less for
        /// the whole round (diagnosis 2026-12-16).</summary>
        private void FallbackOrder(BotState bot, TeamState team)
        {
            SpikeController spike = _mode.Spike.Controller;
            if (team.Stage == TeamStage.Save) { OrderSave(team, bot); return; }
            if (spike != null && spike.CarrierPlayerId == bot.Actor.Id &&
                !spike.IsPlanted)
            {
                int site = team.Site == TacticalSite.B ? 1
                    : team.Site == TacticalSite.A ? 0
                    : Vector3.Distance(_positionOf(bot.Actor), SiteCentre(1)) <
                        Vector3.Distance(_positionOf(bot.Actor), SiteCentre(0))
                        ? 1 : 0;
                TacticalNode plant = Node(site == 0
                    ? "Plant_ACenter" : "Plant_BCenter");
                if (plant != null)
                {
                    int plantPriority = _catalog.PlantOrderPriority > 0
                        ? _catalog.PlantOrderPriority : 92;
                    SetReactive(bot, BotOrderKind.Plant,
                        plant.transform.position, TacticalMovementMode.Run,
                        plantPriority, -1, plant.Id);
                    return;
                }
            }
            TacticalNode hold = NearestNodeOfType(_positionOf(bot.Actor),
                TacticalNodeType.HoldAngle, "");
            if (hold != null)
                SetReactive(bot, BotOrderKind.Hold,
                    SlotPoint(hold.transform.position, TeamBotIndex(bot)),
                    TacticalMovementMode.RunThenQuiet, 35,
                    TickNow + Tps * 30, hold.Id, 0,
                    bot.Personality != null &&
                    bot.Personality.Patience >=
                        _catalog.OrderCrouchPatienceThreshold);
        }

        /// <summary>Explicit 1vX isolation (2026-12-16 rework, clock
        /// and objective fix in review). Known information only:
        /// blackboard contact clusters, the public planted device, the
        /// real clocks, and the Editor-measured node visibility matrix
        /// (contact-to-nearest-node is an approximation, and without a
        /// matrix under-18 m stands in for a sightline - neither is a
        /// guarantee of one exposed angle). Objective: device, else
        /// nearest cluster, else planned site, else where the bot is;
        /// Site=None defence never defaults to A. The order expires
        /// on the defuse/round deadline, so quiet isolation can never
        /// eat the objective. False = the objective owns the bot now
        /// (carrier, dropped-device pickup, save, or no clock).</summary>
        private static bool ClutchPreemptible(BotOrderKind kind)
        {
            return kind == BotOrderKind.Hold ||
                   kind == BotOrderKind.Rotate ||
                   kind == BotOrderKind.Regroup ||
                   kind == BotOrderKind.Retake ||
                   kind == BotOrderKind.Defuse ||
                   kind == BotOrderKind.Execute;
        }

        private bool ClutchPlan(BotState bot, TeamState team)
        {
            SpikeController spike = _mode.Spike.Controller;
            if (spike != null && spike.CarrierPlayerId == bot.Actor.Id)
                return false;
            if (team.Stage == TeamStage.Save) return false;
            MatchSide side = SideOf(team);
            // A dropped device is the solo attacker's job, not an
            // angle to isolate (PickupSpike outranks this anyway).
            if (spike != null && spike.DeviceDropped &&
                side == MatchSide.Attack) return false;
            // Cluster contacts spatially (identity is unknowable).
            Vector3[] clusters = new Vector3[5]; int clusterCount = 0;
            for (int i = 0; i < team.Board.ContactCount; i++)
            {
                EnemyContact c = team.Board.GetContact(i);
                if (team.Board.ConfidenceAt(c, TickNow) <
                        _catalog.ContactMinConfidence) continue;
                bool claimed = false;
                for (int j = 0; j < clusterCount; j++)
                    if (Vector3.Distance(c.Position, clusters[j]) < 7f)
                        claimed = true;
                if (!claimed && clusterCount < 5)
                    clusters[clusterCount++] = c.Position;
            }
            Vector3 own = _positionOf(bot.Actor);
            Vector3 nearestCluster = own; float clusterD = float.MaxValue;
            for (int j = 0; j < clusterCount; j++)
            {
                float d = Vector3.Distance(own, clusters[j]);
                if (d < clusterD) { clusterD = d; nearestCluster = clusters[j]; }
            }
            bool planted = spike != null && spike.IsPlanted;
            Vector3 objective = TacticalLogic.ClutchObjective(planted,
                planted ? spike.DevicePosition : own, clusterCount > 0,
                nearestCluster, team.Site != TacticalSite.None,
                team.Site != TacticalSite.None
                    ? SiteCentre(team.Site == TacticalSite.B ? 1 : 0) : own,
                own);
            float seconds;
            if (planted && side == MatchSide.Defense)
                seconds = TacticalLogic.PlantedDefenderClutchSeconds(
                    spike.TicksRemaining / (float)Tps,
                    TravelSeconds(own, null, spike.DevicePosition),
                    DefuseSecondsLeft(spike));
            else if (planted)
                seconds = Mathf.Min(9f, spike.TicksRemaining / (float)Tps);
            else if (side == MatchSide.Attack)
                seconds = TacticalLogic.UnplantedClutchSeconds(
                    Match.RoundClockTicksRemaining / (float)Tps,
                    TravelSeconds(own, null, objective) +
                    (spike != null ? spike.Config.PlantSeconds
                        : _catalog.FallbackPlantSeconds) + 6f);
            else
                seconds = TacticalLogic.UnplantedClutchSeconds(
                    Match.RoundClockTicksRemaining / (float)Tps, 0f);
            if (seconds < 2f) return false;
            TacticalNode best = null; float bestScore = float.MaxValue;
            int bestSeen = 0;
            foreach (KeyValuePair<string, TacticalNode> pair in _nodes)
            {
                TacticalNode node = pair.Value;
                if (node.Type != TacticalNodeType.HoldAngle &&
                    node.Type != TacticalNodeType.CoverNode &&
                    node.Type != TacticalNodeType.PeekPosition) continue;
                float toObjective = Vector3.Distance(
                    node.transform.position, objective);
                if (toObjective > 30f) continue;
                int seen = 0;
                for (int j = 0; j < clusterCount; j++)
                {
                    // Contact -> nearest node, then measured visibility.
                    string near = null; float bd = float.MaxValue;
                    foreach (KeyValuePair<string, TacticalNode> q in _nodes)
                    {
                        float d = Vector3.Distance(clusters[j],
                            q.Value.transform.position);
                        if (d < bd) { bd = d; near = q.Key; }
                    }
                    bool visible = _catalog.Analysis != null &&
                        _catalog.Analysis.HasMatrix && near != null
                        ? _catalog.Analysis.IsVisible(
                            _catalog.Analysis.IndexOf(node.Id),
                            _catalog.Analysis.IndexOf(near))
                        : Vector3.Distance(node.transform.position,
                            clusters[j]) < 18f;
                    if (visible) seen++;
                }
                // One angle at a time beats zero (blind) and two (crossed).
                float angleCost = seen == 1 ? 0f : seen == 0 ? 6f : seen * 14f;
                float score = angleCost + toObjective * 0.35f +
                    Vector3.Distance(own, node.transform.position) * 0.25f;
                if (score < bestScore)
                { bestScore = score; best = node; bestSeen = seen; }
            }
            if (best == null) return false;
            if (bot.Reactive != null && ClutchPreemptible(bot.Reactive.Kind))
                bot.Reactive = null; // replaced deliberately, see caller
            if (!SetReactive(bot, BotOrderKind.ClutchIsolate,
                    best.transform.position,
                    seconds < 4f ? TacticalMovementMode.RunThenQuiet
                        : TacticalMovementMode.WalkQuiet,
                    66, TickNow + (long)(seconds * Tps), best.Id))
                return false;
            if (_record != null)
            {
                _record.ClutchPlans++;
                if (planted) _record.ClutchPlanted++;
                else _record.ClutchUnplanted++;
            }
            AddLog(team, "clutch", "bot " + bot.Actor.Id + " 1v" +
                AliveOf(MatchSides.Other(team.Team)) + " isolate " + best.Id +
                " clusters=" + clusterCount + " anglesSeen=" + bestSeen +
                " planted=" + planted + " window=" +
                seconds.ToString("0.0") + "s");
            return true;
        }

        private TacticalNode NearestNodeOfType(Vector3 at,
            TacticalNodeType type, string exceptId)
        {
            TacticalNode best = null; float bestD = float.MaxValue;
            foreach (KeyValuePair<string, TacticalNode> pair in _nodes)
            {
                if (pair.Value.Type != type || pair.Key == exceptId) continue;
                float d = Vector3.Distance(at, pair.Value.transform.position);
                if (d < bestD) { bestD = d; best = pair.Value; }
            }
            return best;
        }

        private void RetakeOrder(BotState bot, TeamState team,
            SpikeController spike)
        {
            if (bot.Actor.Id == team.SaveBotId) return; // the kept gun
            int site = spike.PlantedSite;
            int slot = TeamBotIndex(bot);
            if (TickNow < team.RetakeGoTick)
            {
                string[] doors = site == 0
                    ? new[] { "Peek_ABackDoor", "Rotate_DefYardW", "Rotate_DefYardC" }
                    : new[] { "Peek_BBackDoor", "Rotate_DefYardE", "Rotate_DefYardC" };
                TacticalNode regroup = Node(doors[slot % doors.Length]);
                if (regroup != null && (bot.Reactive == null ||
                        bot.Reactive.Kind != BotOrderKind.Regroup))
                    SetReactive(bot, BotOrderKind.Regroup,
                        SlotPoint(regroup.transform.position, slot),
                        TacticalMovementMode.Run,
                        70, team.RetakeGoTick + Tps, regroup.Id);
                return;
            }
            // Defuser = fastest living retaker by travel time; everyone
            // else clears and covers. Recomputed, so a death hands it
            // over.
            BotState defuser = null; float bestD = float.MaxValue;
            int retakers = 0;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState b = _bots[i];
                if (b.Actor.State.Team != team.Team || !b.Actor.State.Alive ||
                    b.Actor.Id == team.SaveBotId)
                    continue;
                retakers++;
                float d = TravelSeconds(_positionOf(b.Actor), null,
                    spike.DevicePosition);
                if (d < bestD) { bestD = d; defuser = b; }
            }
            if (bot == defuser)
            {
                if (bot.Reactive == null ||
                    bot.Reactive.Kind != BotOrderKind.Defuse)
                {
                    // No StartTick stand-still: he travels now, and the
                    // 1 s covers-first hold is a channel hold set at
                    // order time - spent on the road when far, gun-up
                    // at the device when already there, never bypassed
                    // by TryChannel and never wasted standing still.
                    if (SetReactive(bot, BotOrderKind.Defuse,
                            spike.DevicePosition, TacticalMovementMode.Run,
                            90, -1, ""))
                        bot.DefuseHoldUntil = TickNow +
                            (retakers > 1 ? Tps : 0);
                }
            }
            else
            {
                // The fastest retaker can change as people move; a
                // stale Defuse (90) would refuse the cover order (72)
                // and leave two defusers. A live channel is kept.
                if (bot.Reactive != null &&
                    bot.Reactive.Kind == BotOrderKind.Defuse &&
                    !(spike.ActiveChannel != SpikeChannel.None &&
                      spike.ChannelPlayerId == bot.Actor.Id))
                    bot.Reactive = null;
                if (bot.Reactive != null &&
                    (bot.Reactive.Kind == BotOrderKind.Retake ||
                     bot.Reactive.Kind == BotOrderKind.Trade ||
                     bot.Reactive.Kind == BotOrderKind.Defuse))
                    return;
            }
            if (bot != defuser)
            {
                string[] cover = site == 0
                    ? new[] { "Defuse_AWest", "Defuse_AEast", "Cover_SiteACenter", "Hold_ABack" }
                    : new[] { "Defuse_BWest", "Defuse_BEast", "Cover_SiteBCenter", "Hold_BBack" };
                TacticalNode node = Node(cover[slot % cover.Length]);
                if (node != null)
                    SetReactive(bot, BotOrderKind.Retake,
                        SlotPoint(node.transform.position, slot),
                        TacticalMovementMode.Run, 72, -1, node.Id);
            }
        }

        private TacticalStep CurrentStep(BotState bot)
        {
            if (bot.Slot == null || bot.StepIndex >= bot.Slot.Steps.Count)
                return null;
            return bot.Slot.Steps[bot.StepIndex];
        }

        private void NextStep(BotState bot)
        {
            bot.StepIndex++;
            bot.StepStartedTick = TickNow;
            bot.ArrivedTick = -1;
            bot.HasGoal = false;
            bot.NextPathTick = 0;
            bot.Recovery = 0;
            bot.FakeShots = 0;
            bot.ResetMicro();
            bot.ViaKey = ""; bot.ViaStage = 0;
        }

        private bool TriggerFired(BotState bot, TeamState team, TacticalStep step)
        {
            SpikeController spike = _mode.Spike.Controller;
            switch (step.Trigger)
            {
                case TacticalTrigger.None: return true;
                case TacticalTrigger.TimeElapsed:
                    return LiveSeconds >= step.TriggerValue;
                case TacticalTrigger.TimeRemaining:
                    return Match.RoundClockTicksRemaining / (float)Tps <=
                        step.TriggerValue;
                case TacticalTrigger.EnemyContact:
                    return team.Board.ContactCount > 0;
                case TacticalTrigger.NoiseHeard:
                    for (int i = 0; i < team.Board.ContactCount; i++)
                        if (team.Board.GetContact(i).Source !=
                                ContactSource.Visual) return true;
                    return false;
                case TacticalTrigger.TeammateDeath:
                    return team.DeathsThisRound > 0;
                case TacticalTrigger.SpikePlanted:
                    return spike != null && spike.IsPlanted;
                case TacticalTrigger.SpikeDropped:
                    return spike != null && spike.DeviceDropped;
                case TacticalTrigger.FirstKill:
                    return AliveOf(MatchTeam.Alpha) + AliveOf(MatchTeam.Bravo) <
                        Match.Settings.TeamSize * 2;
                case TacticalTrigger.ManAdvantage:
                    return AliveOf(team.Team) >
                        AliveOf(MatchSides.Other(team.Team));
                case TacticalTrigger.ManDisadvantage:
                    return AliveOf(team.Team) <
                        AliveOf(MatchSides.Other(team.Team));
                case TacticalTrigger.SiteClear:
                    return team.Board.CountNear(SiteCentre(
                        team.Site == TacticalSite.B ? 1 : 0), 16f, TickNow) == 0;
                case TacticalTrigger.AllReady:
                    for (int i = 0; i < _bots.Count; i++)
                    {
                        BotState b = _bots[i];
                        if (b.Actor.State.Team != team.Team ||
                            !b.Actor.State.Alive || b == bot) continue;
                        TacticalStep s = CurrentStep(b);
                        if (s != null && s.Type == TacticalStepType.WaitFor &&
                            b.ArrivedTick < 0) return false;
                    }
                    return true;
                default: return false;
            }
        }

        private void AdvanceStep(BotState bot, TeamState team)
        {
            TacticalStep step = CurrentStep(bot);
            if (step == null) return;
            SpikeController spike = _mode.Spike.Controller;
            if (step.CarrierOnly && (spike == null ||
                    spike.CarrierPlayerId != bot.Actor.Id))
            {
                NextStep(bot);
                return;
            }
            int key = bot.StepIndex * 131 + (bot.Plan != null
                ? bot.Plan.Id.GetHashCode() : 0);
            if (key != bot.StepKey)
            {
                bot.StepKey = key;
                bot.Quiet = TacticalLogic.ShouldMoveQuiet(team.Preset,
                    bot.Rng, bot.Personality);
                bot.FakeShots = 0;
            }
            if (bot.Reactive != null) return;
            TacticalNode node = Node(step.NodeId);
            if (node == null) { NextStep(bot); return; }
            Vector3 at = _positionOf(bot.Actor);
            Vector3 goal = StepGoal(bot, step, node);
            // Height counts: under the A platform is not on it.
            bool arrived = TacticalLogic.ArrivedAt(at, goal, 1.4f);
            if (arrived && bot.ArrivedTick < 0) bot.ArrivedTick = TickNow;
            // Arrival LATCHES: micro-repositioning around the anchor
            // (<=1.5 m) must not clear it and restart Hold/Wait timing
            // forever. Only leaving the anchor neighbourhood for real
            // (combat chase, separation, a new order) unlatches.
            if (!arrived && bot.ArrivedTick >= 0 &&
                (Vector3.Distance(at, goal) > 2.65f ||
                 Mathf.Abs(at.y - goal.y) >= 1f))
            {
                bot.ArrivedTick = -1;
                bot.ResetMicro();
            }
            bool last = bot.StepIndex >= bot.Slot.Steps.Count - 1;
            if (step.LatestSeconds > 0f && LiveSeconds > step.LatestSeconds &&
                !last && step.Type != TacticalStepType.Plant)
            {
                NextStep(bot);
                return;
            }
            if (bot.ArrivedTick < 0) return;
            float held = (TickNow - bot.ArrivedTick) / (float)Tps;
            float patience = bot.Personality != null
                ? bot.Personality.Patience : 0.5f;
            switch (step.Type)
            {
                case TacticalStepType.MoveTo:
                case TacticalStepType.Rotate:
                case TacticalStepType.Regroup:
                case TacticalStepType.Execute:
                case TacticalStepType.Retreat:
                    if (!last) NextStep(bot);
                    break;
                case TacticalStepType.Clear:
                    if (held > 0.6f && !last)
                        NextStep(bot);
                    break;
                case TacticalStepType.WaitFor:
                    if (LiveSeconds >= step.EarliestSeconds &&
                        (TriggerFired(bot, team, step) ||
                         LiveSeconds > step.EarliestSeconds +
                             Mathf.Max(2f,
                                 TacticalLogic.EffectiveWaitTimeoutSeconds(
                                     step.TimeoutSeconds, patience))) &&
                        !last)
                        NextStep(bot);
                    break;
                case TacticalStepType.Fake:
                    FakeNoise(bot, node);
                    if (step.HoldSeconds > 0f && held >
                            TacticalLogic.EffectiveHoldSeconds(
                                step.HoldSeconds, last, patience) && !last)
                        NextStep(bot);
                    break;
                case TacticalStepType.Hold:
                case TacticalStepType.Lurk:
                case TacticalStepType.Cover:
                case TacticalStepType.Peek:
                case TacticalStepType.Trade:
                    if (step.Trigger != TacticalTrigger.None &&
                        TriggerFired(bot, team, step) && !last) NextStep(bot);
                    else if (step.HoldSeconds > 0f && held >
                             TacticalLogic.EffectiveHoldSeconds(
                                 step.HoldSeconds, last, patience) &&
                             !last) NextStep(bot);
                    break;
            }
        }

        private Vector3 StepGoal(BotState bot, TacticalStep step, TacticalNode node)
        {
            if (step.Type == TacticalStepType.Peek &&
                node.Type == TacticalNodeType.PeekPosition && _mode.Map != null)
                return _mode.Map.ToWorld(node.LocalPeek);
            return node.transform.position;
        }

        /// <summary>A fake is real: the bot actually fires its weapon
        /// (ammunition spent, bullet settled by physics, gunshot sound
        /// through the hearing chain). No contact is ever injected.</summary>
        private void FakeNoise(BotState bot, TacticalNode node)
        {
            if (bot.FakeShots >= 4 || TickNow < bot.NextFakeTick) return;
            BotCombatState combat = bot.Actor.Combat;
            if (combat.Weapon == null || combat.Weapon.IsMelee ||
                combat.Ammo <= 2) return;
            bot.NextFakeTick = TickNow + Tps / 2;
            bot.FakeShots++;
            combat.SetFiniteAmmo(combat.Ammo - 1, combat.Reserve);
            Vector3 eye = _positionOf(bot.Actor) + Vector3.up * bot.Motor.EyeHeight;
            BotShot shot = new BotShot
            {
                Origin = eye,
                Direction = BotLogic.DirectionOf(node.YawDegrees, 0f)
            };
            MatchShotSettlement.Resolve(bot.Actor, _mode.Actors, _mode,
                _mode.PresentationEffects, shot, _positionOf, _yawOf);
            ShotsFired++;
            EmitSound(_positionOf(bot.Actor), 48f,
                ContactSource.AudioGunshot, (int)bot.Actor.State.Team, true);
        }

        // ---- movement -----------------------------------------------------------

        /// <summary>Steps the execute clock gates: the execute
        /// itself, the trade and clear that belong to it, and
        /// anything after a WaitFor in the same seat (the carrier's
        /// move onto the site included). Gating only Execute steps
        /// let the trade and carrier walk in alone while the entry
        /// waited out his sync offset; opening moves and holds
        /// before any wait stay ungated, so nobody sits in spawn.
        /// Own plan only, no enemy information.</summary>
        private static bool IsExecutePhaseStep(BotState bot,
            TacticalStep step)
        {
            if (step.Type == TacticalStepType.Execute ||
                step.Type == TacticalStepType.Trade ||
                step.Type == TacticalStepType.Clear)
                return true;
            if (bot.Slot == null) return false;
            for (int i = 0; i < bot.StepIndex &&
                    i < bot.Slot.Steps.Count; i++)
                if (bot.Slot.Steps[i].Type == TacticalStepType.WaitFor)
                    return true;
            return false;
        }

        private static bool MicroEligibleStep(TacticalStepType type,
            bool last)
        {
            switch (type)
            {
                case TacticalStepType.Hold:
                case TacticalStepType.Lurk:
                case TacticalStepType.Cover:
                case TacticalStepType.Peek:
                case TacticalStepType.WaitFor:
                case TacticalStepType.Fake:
                case TacticalStepType.Trade:
                case TacticalStepType.PostPlant:
                    return true;
                case TacticalStepType.MoveTo:
                case TacticalStepType.Execute:
                case TacticalStepType.Rotate:
                case TacticalStepType.Regroup:
                case TacticalStepType.Retreat:
                    return last;
                default:
                    return false;
            }
        }

        public static bool MicroEligibleOrder(BotOrderKind kind)
        {
            return kind == BotOrderKind.Hold ||
                   kind == BotOrderKind.Rotate ||
                   kind == BotOrderKind.Retreat ||
                   kind == BotOrderKind.Regroup ||
                   kind == BotOrderKind.Retake ||
                   kind == BotOrderKind.Save ||
                   kind == BotOrderKind.Execute ||
                   kind == BotOrderKind.Escort;
        }

        private bool CurrentGoal(BotState bot, out Vector3 goal,
            out TacticalMovementMode movement, out string nodeId,
            out float lookYaw, out bool hasLook)
        {
            goal = _positionOf(bot.Actor);
            movement = TacticalMovementMode.Run;
            nodeId = "";
            lookYaw = bot.Actor.Combat.AimYaw;
            hasLook = false;
            bot.CurrentGoalIsMicro = false;
            if (CombatOnly) return false;
            if (bot.Reactive != null)
            {
                if (TickNow < bot.Reactive.StartTick)
                { bot.CurrentKind = bot.Reactive.Kind; return false; }
                goal = bot.Reactive.TargetPosition;
                movement = bot.Reactive.Movement;
                nodeId = bot.Reactive.NodeId;
                bot.CurrentKind = bot.Reactive.Kind;
                TacticalNode node = Node(nodeId);
                if (node != null) { lookYaw = node.YawDegrees; hasLook = true; }
                // Arrived reactive holders (cover, regroup, retake
                // cover, save, commit cover, escort waiting beside the
                // carrier) adjust around their anchor instead of
                // freezing on it. Plant/defuse/pickup/trade/clutch
                // keep their exact positions.
                Vector3 at = _positionOf(bot.Actor);
                if (MicroEligibleOrder(bot.Reactive.Kind) &&
                    TacticalLogic.ArrivedAt(at, goal, 1.45f))
                {
                    Vector3 anchor = goal;
                    goal = MicroGoalFor(bot, anchor,
                        hasLook ? lookYaw : bot.Actor.Combat.AimYaw);
                    bot.CurrentGoalIsMicro = true;
                    if (Vector3.Distance(at, goal) <= 2.2f)
                        movement = TacticalMovementMode.WalkQuiet;
                }
                return true;
            }
            TacticalStep step = CurrentStep(bot);
            if (step == null)
                return IdleMicroGoal(bot, out goal, out movement,
                    out nodeId, out lookYaw, out hasLook);
            TacticalNode target = Node(step.NodeId);
            if (target == null) return false;
            if (step.Type != TacticalStepType.WaitFor &&
                step.EarliestSeconds > 0f && LiveSeconds < step.EarliestSeconds)
                return IdleMicroGoal(bot, out goal, out movement,
                    out nodeId, out lookYaw, out hasLook);
            TeamState team = _teams[(int)bot.Actor.State.Team];
            if (team != null && team.HoldExecuteForHumanCarrier &&
                IsExecutePhaseStep(bot, step))
                return IdleMicroGoal(bot, out goal, out movement,
                    out nodeId, out lookYaw, out hasLook);
            if (IsExecutePhaseStep(bot, step) && bot.Plan != null &&
                bot.Plan.ExecuteAtSeconds > 0f)
            {
                float goAt = bot.Plan.ExecuteAtSeconds + bot.SyncOffset;
                float travel = Vector3.Distance(_positionOf(bot.Actor),
                    target.transform.position) * 1.35f / 5.4f;
                if (LiveSeconds < goAt - travel)
                    return IdleMicroGoal(bot, out goal, out movement,
                        out nodeId, out lookYaw, out hasLook);
            }
            goal = StepGoal(bot, step, target);
            movement = step.Movement;
            nodeId = step.NodeId;
            bot.CurrentKind = BotOrderKind.FollowPlanStep;
            TacticalNode secondary = Node(step.SecondaryNodeId);
            if (step.HasLookYaw) { lookYaw = step.LookYawDegrees; hasLook = true; }
            else if (secondary != null && bot.ArrivedTick >= 0)
            {
                Vector3 d = secondary.transform.position - _positionOf(bot.Actor);
                lookYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                hasLook = true;
            }
            else { lookYaw = target.YawDegrees; hasLook = true; }
            bool last = bot.Slot != null &&
                        bot.StepIndex >= bot.Slot.Steps.Count - 1;
            if (bot.ArrivedTick >= 0 &&
                MicroEligibleStep(step.Type, last))
            {
                Vector3 anchor = goal;
                goal = MicroGoalFor(bot, anchor, lookYaw);
                bot.CurrentGoalIsMicro = true;
                if (Vector3.Distance(_positionOf(bot.Actor), goal) <= 2.2f)
                    movement = TacticalMovementMode.WalkQuiet;
            }
            return true;
        }

        private void MoveBot(BotState bot)
        {
            SpikeController spike = _mode.Spike.Controller;
            bool channelOwner = spike != null &&
                spike.ActiveChannel != SpikeChannel.None &&
                spike.ChannelPlayerId == bot.Actor.Id;
            bot.Motor.MovementLock = channelOwner
                ? MovementLock.All : MovementLock.None;
            Vector3 goal; TacticalMovementMode movement; string nodeId;
            float lookYaw; bool hasLook;
            bool hasGoal = CurrentGoal(bot, out goal, out movement, out nodeId,
                out lookYaw, out hasLook);
            bot.CurrentTarget = goal;
            bot.CurrentNodeId = nodeId;
            if (TryChannel(bot, spike, hasGoal))
            {
                // Channel ticks are not wants-to-move ticks, and the
                // detectors must be TOLD so. Measured 2026-12-16
                // (shard0, 8 matches): all 51 net stuck events were
                // the carrier within 0.05 s of plant completion,
                // standing in the plant zone where the 4 s channel
                // had held it - this branch used to return without
                // updating Stuck/Audit/watchdog, so the pre-channel
                // anchor aged through the channel and the first
                // wants-to-move tick after it read "3 s under
                // 0.35 m". The net definition has always excluded
                // channelling (combat-visible stops already feed
                // wantsMove=false the same way below); this makes
                // the implementation match it. Definitions,
                // thresholds and the raw channel classification are
                // unchanged, and a bot wedged for 3 real
                // wants-to-move seconds still counts.
                Vector3 held = bot.Motor.SimulationPosition;
                RecordStationary(bot.Stationary.Update(held, TickNow,
                    false, Tps));
                bot.Stuck.Update(held, TickNow, false, Tps,
                    _catalog.StuckSeconds, _catalog.StuckDistanceMetres);
                bot.Audit.Update(held, goal, TickNow, false, Tps);
                bot.ProgressTick = -1; bot.StallStage = 0;
                UpdateRawAudit(bot, 0);
                // b19: plant/defuse channel is a real motor crouch
                // (capsule + hitboxes), not the old visual scale.
                TickMotor(bot, Vector3.zero, false, true);
                return;
            }

            Vector3 at = bot.Motor.SimulationPosition;
            RecordStationary(bot.Stationary.Update(at, TickNow,
                !bot.Sensor.Current.Visible && !channelOwner, Tps));
            Vector3 wish = Vector3.zero;
            bool walk = false, crouch = false;
            bool wantsMove = false;
            // b19 urgent dropped-device run + b20 urgent plant clock:
            // seeing an enemy does not freeze the legs when the round
            // clock is critical (aim/fire still run through Fight).
            bool urgentPickup = bot.Reactive != null &&
                bot.Reactive.Kind == BotOrderKind.PickupSpike &&
                bot.Reactive.Priority >=
                    _catalog.PickupSpikeUrgentPriority;
            float plantUrgentSeconds = _catalog.PlantUrgentClockSeconds > 0f
                ? _catalog.PlantUrgentClockSeconds : 12f;
            TacticalStep activeStep = bot.Reactive == null
                ? CurrentStep(bot) : null;
            bool carrierPlanting = spike != null &&
                spike.CarrierPlayerId == bot.Actor.Id &&
                !spike.IsPlanted &&
                ((bot.Reactive != null &&
                  bot.Reactive.Kind == BotOrderKind.Plant) ||
                 (activeStep != null &&
                  activeStep.Type == TacticalStepType.Plant));
            bool urgentPlant = carrierPlanting &&
                Match.RoundClockTicksRemaining <=
                    (long)(Tps * plantUrgentSeconds);
            if (hasGoal &&
                (!bot.Sensor.Current.Visible || urgentPickup || urgentPlant))
            {
                Vector3 flat = goal - at; flat.y = 0f;
                float stop = bot.CurrentGoalIsMicro ? 0.32f
                    : bot.Reactive != null &&
                      (bot.Reactive.Kind == BotOrderKind.Defuse ||
                       bot.Reactive.Kind == BotOrderKind.PickupSpike ||
                       bot.Reactive.Kind == BotOrderKind.PickupWeapon)
                        ? 0.5f : 1.1f;
                // Height mismatch still wants to move (under the A
                // platform is not on it). The net detector itself -
                // 3 s / 0.35 m, visible and channel exclusions - is
                // unchanged; this can only add honest events.
                if (flat.magnitude > stop ||
                    Mathf.Abs(goal.y - at.y) >= 1f)
                {
                    wantsMove = true;
                    wish = Steer(bot, goal, nodeId);
                    walk = bot.Specialist != BotSpecialist.Aggressor &&
                        (movement == TacticalMovementMode.WalkQuiet ||
                        bot.ClutchQuiet ||
                        (movement == TacticalMovementMode.RunThenQuiet &&
                         bot.Quiet && flat.magnitude < _catalog.QuietApproachMetres));
                    if (bot.ClutchQuiet) walk = true;
                    if (TickNow < bot.SidestepUntil)
                        wish = bot.SidestepDir; // escape: no Separate
                    else if (bot.ViaStage != 1) // ramp: single file
                        wish = Separate(bot, wish);
                }
            }
            if (!wantsMove && !bot.Sensor.Current.Visible && !channelOwner)
                wish = YieldWish(bot);
            // b19 crouch: crouch-move, arrived hold/cover order
            // posture, or combat crouch under the speed cap.
            bool orderCrouchArrived = false;
            if (bot.Reactive != null)
                orderCrouchArrived = bot.Reactive.CrouchPosture &&
                    TacticalLogic.ArrivedAt(at,
                        bot.Reactive.TargetPosition, 1.45f);
            else
            {
                TacticalStep step = CurrentStep(bot);
                orderCrouchArrived = step != null &&
                    step.CrouchPosture && bot.ArrivedTick >= 0 &&
                    (bot.Personality == null ||
                     bot.Personality.Patience >=
                         _catalog.OrderCrouchPatienceThreshold);
            }
            crouch = TacticalLogic.BotShouldCrouch(
                movement == TacticalMovementMode.Crouch && wantsMove,
                orderCrouchArrived, bot.Sensor.Current.Visible,
                bot.Actor.Combat.CrouchWanted,
                bot.Motor.HorizontalSpeed,
                _catalog.CombatCrouchMaxSpeed);
            // b21 bot jumps: holder peek, moving peek, alert hop and
            // close combat dodge from own sensor/alert/order state
            // only (TacticalLogic.BotJumpScenario), one roll per
            // shared cooldown window, probability by preset tier.
            // b19 shipped Medium probability 0, so default bots never
            // jumped at all. Obstacle jump-over is geometry-driven
            // with its own short cooldown.
            TacticalLogic.BotJumpKind jumpKind =
                TacticalLogic.BotJumpKind.None;
            {
                bool holding = false;
                if (bot.Reactive != null)
                    holding = bot.Reactive.Kind == BotOrderKind.Hold &&
                        TacticalLogic.ArrivedAt(at,
                            bot.Reactive.TargetPosition, 1.45f);
                else
                {
                    TacticalStep step = CurrentStep(bot);
                    holding = step != null && bot.ArrivedTick >= 0 &&
                        (step.Type == TacticalStepType.Hold ||
                         step.Type == TacticalStepType.Peek ||
                         step.Type == TacticalStepType.Cover ||
                         step.Type == TacticalStepType.Lurk);
                }
                TeamState team = _teams[(int)bot.Actor.State.Team];
                float probability = team != null && team.Preset != null
                    ? team.Preset.JumpPeekProbability : 0f;
                TacticalLogic.BotJumpInputs inputs =
                    new TacticalLogic.BotJumpInputs
                    {
                        Grounded = bot.Motor.IsGrounded,
                        ChannelOwner = channelOwner,
                        Quiet = bot.ClutchQuiet ||
                            movement == TacticalMovementMode.WalkQuiet,
                        CrouchPosture = orderCrouchArrived ||
                            (movement == TacticalMovementMode.Crouch &&
                             wantsMove),
                        Holding = holding,
                        WantsMove = wantsMove,
                        Visible = bot.Sensor.Current.Visible,
                        VisibleDistance = bot.Sensor.Current.Visible
                            ? Vector3.Distance(at,
                                bot.Sensor.Current.Position) : -1f,
                        AlertAgeSeconds = bot.AlertTick > 0
                            ? (TickNow - bot.AlertTick) / (float)Tps
                            : 99f,
                        AlertIsThreat =
                            bot.AlertSource == ContactSource.AudioGunshot ||
                            bot.AlertSource ==
                                ContactSource.DamageDirection,
                        HorizontalSpeed = bot.Motor.HorizontalSpeed,
                        PreAimDanger = bot.HasPreAim
                            ? bot.PreAimDanger : 0f
                    };
                TacticalLogic.BotJumpKind scenario =
                    TacticalLogic.BotJumpScenario(inputs);
                if (scenario != TacticalLogic.BotJumpKind.None &&
                    probability > 0f &&
                    TickNow >= bot.NextJumpPeekTick)
                {
                    int tier = team != null && team.Preset != null
                        ? (int)team.Preset.Tier : 1;
                    bot.NextJumpPeekTick = TickNow + (long)(Tps *
                        TacticalLogic.BotJumpCooldownSeconds(
                            _catalog.BotJumpCooldownSeconds, tier));
                    if (bot.Rng.NextFloat() <
                        TacticalLogic.BotJumpProbability(scenario,
                            probability))
                        jumpKind = scenario;
                }
                if (jumpKind == TacticalLogic.BotJumpKind.None &&
                    wantsMove && wish.sqrMagnitude > 0.01f &&
                    bot.Motor.IsGrounded && !channelOwner &&
                    !bot.ClutchQuiet &&
                    TickNow >= bot.NextObstacleJumpTick &&
                    (TickNow + bot.Actor.Id) % 8 == 0 &&
                    LowObstacleAhead(bot, wish))
                {
                    jumpKind = TacticalLogic.BotJumpKind.Obstacle;
                    bot.NextObstacleJumpTick = TickNow + Tps * 3 / 2;
                }
                if (jumpKind == TacticalLogic.BotJumpKind.Peek ||
                    jumpKind == TacticalLogic.BotJumpKind.AlertHop)
                    bot.JumpPeekAirborne = true;
            }
            if (jumpKind == TacticalLogic.BotJumpKind.Peek ||
                jumpKind == TacticalLogic.BotJumpKind.AlertHop ||
                bot.JumpPeekAirborne) walk = true;
            if (jumpKind != TacticalLogic.BotJumpKind.None)
                crouch = false;
            ProgressWatchdog(bot, wantsMove, wish, nodeId, goal);
            int audit = bot.Audit.Update(at, goal, TickNow, wantsMove, Tps);
            if ((audit & ProgressAuditTracker.LivelockFlag) != 0)
            {
                LivelockEvents++;
                if (_record != null) _record.LivelockEvents++;
            }
            if ((audit & ProgressAuditTracker.SlowSlideFlag) != 0)
            {
                SlowSlideEvents++;
                if (_record != null) _record.SlowSlideEvents++;
            }
            UpdateRawAudit(bot, wantsMove?4:(bot.Sensor.Current.Visible?1:(hasGoal?2:3)));
            if (bot.Stuck.Update(at, TickNow, wantsMove, Tps,
                    _catalog.StuckSeconds, _catalog.StuckDistanceMetres))
            {
                StuckEvents++;
                if (_record != null) _record.StuckEvents++;
                AuditNetStuck(bot,goal,nodeId,wish,channelOwner);
                bot.Recovery++;
                if (bot.Recovery == 1)
                { bot.HasGoal = false; bot.NextPathTick = 0; }
                else if (bot.Recovery == 2)
                {
                    IssueEscape(bot, wish, 2, goal);
                    bot.HasGoal = false; bot.NextPathTick = 0;
                }
                else
                {
                    AddLog(_teams[(int)bot.Actor.State.Team], "stuck-abandon",
                        "bot " + bot.Actor.Id + " node=" + nodeId);
                    if (bot.Reactive != null &&
                        bot.Reactive.Kind == BotOrderKind.Plant)
                        CyclePlantAlt(bot); // another entry, not the loop
                    else if (bot.Reactive != null &&
                        bot.Reactive.Kind != BotOrderKind.Defuse)
                        bot.Reactive = null;
                    else if (bot.Reactive == null) NextStep(bot);
                    bot.Recovery = 0;
                    bot.HasGoal = false; bot.NextPathTick = 0;
                    if (bot.Reactive == null && CurrentStep(bot) == null)
                        FallbackOrder(bot,
                            _teams[(int)bot.Actor.State.Team]);
                }
            }
            // Aim: visible snapshot owns combat; otherwise alert,
            // then belief pre-aim (most dangerous visible angle at
            // head height, patch v2), then the order's static angle
            // with micro sweep, then travel direction.
            if (!bot.Sensor.Current.Visible)
            {
                float yaw = lookYaw;
                float pitch = 0f;
                bool aim = hasLook;
                if (bot.HasPreAim)
                {
                    yaw = bot.PreAimYaw;
                    pitch = bot.PreAimPitch;
                    aim = true;
                    // Bait styles keep a small sweep around the
                    // pre-aim instead of a frozen crosshair.
                    if (bot.BaitStyle == PeekStyleChoice.Jiggle ||
                        bot.BaitStyle == PeekStyleChoice.Shoulder)
                        yaw += TacticalLogic.AimSweepDegrees(
                            LiveSeconds, MicroPeriod(bot) * 1.35f,
                            MicroSeed(bot)) * 0.35f;
                }
                else if (bot.CurrentGoalIsMicro && aim)
                    yaw += TacticalLogic.AimSweepDegrees(LiveSeconds,
                        MicroPeriod(bot) * 1.35f, MicroSeed(bot));
                if (TickNow - bot.AlertTick < Tps * 3)
                {
                    Vector3 d = bot.AlertAt - at;
                    if (d.sqrMagnitude > 0.5f)
                    {
                        yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                        pitch = PreAimLogic.HeadPitchDegrees(
                            at + Vector3.up *
                                PreAimLogic.StandingHeadHeight,
                            bot.AlertAt, bot.AimCrouchHeadHeight);
                        aim = true;
                    }
                }
                else if (!bot.HasPreAim && wantsMove &&
                         wish.sqrMagnitude > 0.01f &&
                         Vector3.Distance(at, goal) > 9f)
                {
                    yaw = Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg;
                    pitch = 0f;
                    aim = true;
                }
                if (aim)
                    bot.Actor.Combat.LookTowards(yaw, pitch, 1f / Tps);
            }
            TickMotor(bot, wish, walk, crouch, jumpKind);
            if (bot.JumpPeekAirborne &&
                jumpKind == TacticalLogic.BotJumpKind.None &&
                bot.Motor.IsGrounded)
                bot.JumpPeekAirborne = false;
        }


        /// <summary>A stationary bot steps aside for its own carrier
        /// or defuser within 1.3 m. Own team positions only; not a
        /// goal, so it never feeds the stuck detectors.</summary>
        private Vector3 YieldWish(BotState bot)
        {
            if (IsPriorityBot(bot)) return Vector3.zero;
            Vector3 at = bot.Motor.SimulationPosition;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState other = _bots[i];
                if (other == bot || !other.Actor.State.Alive ||
                    other.Actor.State.Team != bot.Actor.State.Team ||
                    !IsPriorityBot(other)) continue;
                if (Mathf.Abs(other.Motor.SimulationPosition.y - at.y) >= 1.2f)
                    continue; // another level: nobody to step aside for
                Vector3 d = at - other.Motor.SimulationPosition; d.y = 0f;
                if (d.sqrMagnitude < 1.69f)
                    return d.sqrMagnitude > 0.001f
                        ? d.normalized : Vector3.right;
            }
            return Vector3.zero;
        }

        /// <summary>Carrier stuck at a site mouth tries the site's
        /// next plant node instead of retrying one route forever.
        /// Planting triggers anywhere in the zone, so a different
        /// node is a different entry, not a different objective.</summary>
        private void CyclePlantAlt(BotState bot)
        {
            TeamState team = _teams[(int)bot.Actor.State.Team];
            int site = team.Site == TacticalSite.B ? 1
                : team.Site == TacticalSite.A ? 0
                : Vector3.Distance(bot.Motor.SimulationPosition,
                        SiteCentre(1)) <
                    Vector3.Distance(bot.Motor.SimulationPosition,
                        SiteCentre(0)) ? 1 : 0;
            string[] spots = site == 0
                ? new[] { "Plant_ACenter", "Plant_AHidden", "Plant_ABack", "Plant_AEast" }
                : new[] { "Plant_BCenter", "Plant_BHidden", "Plant_BEast", "Plant_BWest" };
            bot.PlantAlt++;
            TacticalNode node = Node(spots[bot.PlantAlt % spots.Length]);
            if (node == null) return;
            bot.Reactive = null; // own order, replaced deliberately
            int plantPriority = _catalog.PlantOrderPriority > 0
                ? _catalog.PlantOrderPriority : 92;
            SetReactive(bot, BotOrderKind.Plant, node.transform.position,
                TacticalMovementMode.Run, plantPriority, -1, node.Id);
            AddLog(team, "plant-alt", "bot " + bot.Actor.Id +
                " -> " + node.Id);
        }

        // ---- stuck audit (2026-12-16 rework) ------------------------------
        // RAW = every continuous 3 s window inside 0.35 m while alive in a
        // live round, classified by the majority state of that window
        // (0 channel, 1 visible-snapshot combat stop, 2 at goal holding,
        // 3 no goal / timing wait, 4 wants to move). NET = the pre-existing
        // wants-to-move detector only (has a goal > stop radius away, no
        // visible snapshot, not channelling). Reasonable raw windows are
        // never deleted from the raw count; net causes are measured, not
        // renamed. Own team / own path state only - no enemy reads.
        private static readonly string[] RawNames =
            { "Channel", "CombatVisible", "AtGoalHolding", "NoGoalOrTiming", "WantsMove" };

        private void UpdateRawAudit(BotState bot, int reason)
        {
            Vector3 at = bot.Motor.SimulationPosition;
            if (bot.RawSince < 0)
            { bot.RawAnchor = at; bot.RawSince = TickNow; Array.Clear(bot.RawTicks,0,5); }
            Vector3 d = at - bot.RawAnchor; d.y = 0f;
            if (d.sqrMagnitude >= _catalog.StuckDistanceMetres * _catalog.StuckDistanceMetres)
            { bot.RawAnchor = at; bot.RawSince = TickNow; Array.Clear(bot.RawTicks,0,5); }
            bot.RawTicks[reason]++;
            if (TickNow - bot.RawSince < (long)(_catalog.StuckSeconds * Tps)) return;
            int best = 0;
            for (int i = 1; i < 5; i++) if (bot.RawTicks[i] > bot.RawTicks[best]) best = i;
            StuckRaw++;
            if (_record != null) _record.StuckRaw++;
            int n; StuckRawByReason[RawNames[best]] =
                StuckRawByReason.TryGetValue(RawNames[best], out n) ? n + 1 : 1;
            bot.RawAnchor = at; bot.RawSince = TickNow; Array.Clear(bot.RawTicks,0,5);
        }

        private void AuditNetStuck(BotState bot, Vector3 goal, string nodeId,
            Vector3 wish, bool channelOwner)
        {
            Vector3 at = bot.Motor.SimulationPosition;
            float mate = 999f;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState o = _bots[i];
                if (o == bot || !o.Actor.State.Alive ||
                    o.Actor.State.Team != bot.Actor.State.Team) continue;
                mate = Mathf.Min(mate, Vector3.Distance(at, o.Motor.SimulationPosition));
            }
            Vector3 flat = goal - at; flat.y = 0f;
            float goalDist = flat.magnitude;
            // Heuristic labels, not verified roots: there is no actor
            // collision, so "TeammateBlock" means a team-mate was near
            // (Separate force), never a body in the way.
            string cause = bot.CornerCount == 0 ? "NoPath"
                : bot.Corner >= bot.CornerCount ? "PathExhaustedOffGoal"
                : mate < 1.05f ? "TeammateBlock"
                : goalDist < 2.5f ? "NearGoalGeometry" : "CornerGeometry";
            int n; StuckNetByCause[cause] =
                StuckNetByCause.TryGetValue(cause, out n) ? n + 1 : 1;
            if (StuckAuditLines.Count > 20000) return;
            TacticalStep step = CurrentStep(bot);
            float cornerDist = bot.Corner < bot.CornerCount
                ? Vector3.Distance(at, bot.Corners[bot.Corner]) : -1f;
            System.Globalization.CultureInfo inv =
                System.Globalization.CultureInfo.InvariantCulture;
            Func<float,string> f = v => v.ToString("0.00", inv);
            StuckAuditLines.Add(string.Join(",", new[]
            {
                Match.Settings.Seed.ToString(inv), Match.RoundNumber.ToString(inv),
                f(LiveSeconds), bot.Actor.Id.ToString(inv),
                bot.Actor.State.Team.ToString(), SideOf(_teams[(int)bot.Actor.State.Team]).ToString(),
                cause, bot.Reactive != null ? bot.Reactive.Kind.ToString() : "PlanStep",
                step != null ? step.Type.ToString() : "-",
                string.IsNullOrEmpty(nodeId) ? "-" : nodeId,
                bot.Path.status.ToString(), bot.HasGoal ? "1" : "0",
                bot.PathComplete ? "1" : "0", bot.Corner.ToString(inv),
                bot.CornerCount.ToString(inv), f(cornerDist), f(goalDist), f(mate),
                bot.Sensor.Current.Visible ? "1" : "0", channelOwner ? "1" : "0",
                bot.Recovery.ToString(inv), f(bot.Motor.HorizontalSpeed),
                f(at.x), f(at.y), f(at.z), f(goal.x), f(goal.y), f(goal.z),
                f(wish.x), f(wish.z), bot.Role.ToString()
            }));
        }


        /// <summary>Real recovery BEFORE the 3 s stuck definition: a bot
        /// that wants to move but covered under 0.22 m in 0.5 s replans
        /// from where it actually is, then escapes, then (carrier)
        /// changes plant entry. This moves the body; it does not touch
        /// the raw/net counters, a bot still immobile at 3 s is still
        /// counted, and every trigger and escape is instrumented so a
        /// low net cannot hide twenty escapes a round.</summary>
        private void ProgressWatchdog(BotState bot, bool wantsMove,
            Vector3 wish, string nodeId, Vector3 goal)
        {
            if (!wantsMove) { bot.ProgressTick = -1; bot.StallStage = 0; return; }
            Vector3 at = bot.Motor.SimulationPosition;
            if (bot.ProgressTick < 0)
            { bot.ProgressAnchor = at; bot.ProgressTick = TickNow; return; }
            if (TickNow - bot.ProgressTick < Tps / 2) return;
            Vector3 d = at - bot.ProgressAnchor; d.y = 0f;
            bot.ProgressAnchor = at; bot.ProgressTick = TickNow;
            if (d.magnitude >= 0.22f)
            {
                // Real progress also clears the 3 s recovery ladder,
                // so an old wedge cannot pre-escalate the next one.
                bot.StallStage = 0; bot.Recovery = 0;
                return;
            }
            bot.StallStage++;
            WatchdogTriggers++;
            if (_record != null) _record.WatchdogTriggers++;
            bot.HasGoal = false; bot.NextPathTick = 0;
            // Stage 1 is replan only (measured: immediate escape at the
            // A ramp mouth pushed bots back into the wall).
            if (bot.StallStage >= 2)
                IssueEscape(bot, wish, bot.StallStage, goal);
            if (bot.StallStage == 3)
            {
                SpikeController spike = _mode.Spike.Controller;
                if ((bot.Reactive != null &&
                        bot.Reactive.Kind == BotOrderKind.Plant) ||
                    (spike != null && spike.CarrierPlayerId == bot.Actor.Id &&
                        bot.Reactive == null))
                    CyclePlantAlt(bot);
                else if (nodeId == "Hold_APlatform")
                { bot.ViaKey = ""; bot.ViaStage = 0; } // re-approach ramp
            }
            if (bot.StallStage >= 4) bot.StallStage = 0;
        }

        private void IssueEscape(BotState bot, Vector3 wish, int stage,
            Vector3 goal)
        {
            bool high = bot.Motor.SimulationPosition.y >= goal.y + 1.2f;
            Vector3 dir = ClearestHeading(bot, wish, stage, goal, high);
            if (dir.sqrMagnitude < 0.01f) return;
            bot.SidestepDir = dir;
            bot.SidestepUntil = TickNow + Tps * 4 / 5;
            EscapeOrders++;
            if (_record != null) _record.EscapeOrders++;
            if (high)
            {
                // Stranded above the goal mesh: hop toward the lower
                // mesh instead of pressing the geometry side. Same
                // motor/jump rules as the player, no teleport.
                if (TickNow >= bot.NextEscapeJumpTick)
                {
                    bot.EscapeJump = true;
                    bot.NextEscapeJumpTick = TickNow + Tps * 2;
                    HighEscapes++;
                    if (_record != null) _record.HighEscapes++;
                }
            }
        }

        // 256 like the motor's overflow buffer: a 16-hit buffer could be
        // crowded out by body colliders before the world filter runs,
        // letting an unperceived body change the answer by truncation.
        private readonly RaycastHit[] _escapeHits = new RaycastHit[256];

        /// <summary>World geometry for escape casts: never a trigger,
        /// a hitbox or anything under an actor tag. Public so the
        /// PlayMode fairness probe can judge the exact filter.</summary>
        public static bool EscapeWorldCollider(Collider hit)
        {
            return hit != null && !hit.isTrigger &&
                hit.GetComponent<Hitbox>() == null &&
                hit.GetComponentInParent<MatchActorTag>() == null;
        }

        /// <summary>
        /// Escape heading from WORLD GEOMETRY ONLY. The previous
        /// all-layers ray let an unperceived enemy hitbox within 2.2 m
        /// change the chosen direction - not reading identity is not
        /// the same as not reading the body, and it broke the
        /// perception-only contract (review 2026-12-16; WorldMask
        /// alone still contains hitboxes). Capsule casts are filtered
        /// exactly like the motor's IsWorld and the sensor's Occluded:
        /// Hitbox and MatchActorTag colliders are skipped before any
        /// distance is read, so no body, seen or unseen, can move the
        /// answer. Team-mate spacing uses own-team known positions.
        /// The escape point must land on the NavMesh; zero when none
        /// does, rather than a blind step into the other half of the
        /// wedge. There is no actor collision here - the wedge is
        /// geometry plus the Separate force, and escapes are exempt
        /// from Separate in MoveBot.
        /// </summary>
        private Vector3 ClearestHeading(BotState bot, Vector3 wish, int stage,
            Vector3 goal, bool highEscape)
        {
            Vector3 at = bot.Motor.SimulationPosition;
            float radius = Mathf.Max(0.1f, bot.Motor.Radius - 0.03f);
            Vector3 bottom = at + Vector3.up * (radius + 0.05f);
            Vector3 top = at + Vector3.up *
                Mathf.Max(radius + 0.1f, bot.Motor.CapsuleHeight - radius);
            Vector3 baseDir = wish.sqrMagnitude > 0.01f
                ? wish.normalized : Vector3.forward;
            float[] angles = { 45f, -45f, 90f, -90f, 135f, -135f, 180f, 0f };
            Vector3 best = Vector3.zero; float bestScore = -1f;
            for (int i = 0; i < angles.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f,
                    angles[i] + (stage - 1) * 22f, 0f) * baseDir;
                dir.y = 0f; dir.Normalize();
                int count = Physics.CapsuleCastNonAlloc(bottom, top, radius,
                    dir, _escapeHits, 2.2f, GameLayers.WorldMask,
                    QueryTriggerInteraction.Ignore);
                float clear = 2.2f;
                for (int h = 0; h < count; h++)
                {
                    if (!EscapeWorldCollider(_escapeHits[h].collider))
                        continue;
                    clear = Mathf.Min(clear, _escapeHits[h].distance);
                }
                float travel = Mathf.Min(1.6f, clear - 0.1f);
                if (travel < 0.3f && !highEscape) continue;
                if (highEscape) travel = Mathf.Max(travel, 0.9f);
                // A high bot's mesh is below it: sample at goal level
                // or the sphere at bot height finds nothing and the
                // escape silently never happens (stage-6 batch).
                Vector3 probe = at + dir * travel;
                if (highEscape) probe.y = goal.y;
                NavMeshHit sampled;
                if (!NavMesh.SamplePosition(probe, out sampled,
                        highEscape ? 1.6f : 1f, NavMesh.AllAreas) ||
                    !TacticalLogic.EscapeSampleAllowed(at, sampled.position,
                        highEscape) ||
                    TacticalLogic.FlatDistance(at, sampled.position) >
                        (highEscape ? 2.0f : 2.2f))
                    continue;
                Vector3 to = sampled.position - at; to.y = 0f;
                if (to.magnitude < 0.3f) continue;
                float score = Mathf.Min(to.magnitude, 1.6f) -
                    Mathf.Abs(angles[i]) / 360f;
                for (int j = 0; j < _bots.Count; j++)
                {
                    BotState other = _bots[j];
                    if (other == bot || !other.Actor.State.Alive ||
                        other.Actor.State.Team != bot.Actor.State.Team)
                        continue;
                    if (Vector3.Distance(sampled.position,
                            other.Motor.SimulationPosition) < 0.8f)
                        score -= 0.6f;
                }
                if (score > bestScore)
                { bestScore = score; best = to.normalized; }
            }
            return best;
        }

        private readonly RaycastHit[] _obstacleHits =
            new RaycastHit[64];

        /// <summary>b21 low-obstacle jump-over probe: world geometry
        /// only (EscapeWorldCollider filter, actor colliders can never
        /// trigger or block it). A knee-height hit with a clear
        /// chest-height ray and NavMesh beyond is a crate/ledge the
        /// player would hop; walls (both rays hit) are not.</summary>
        private bool LowObstacleAhead(BotState bot, Vector3 wish)
        {
            Vector3 dir = wish; dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return false;
            dir.Normalize();
            Vector3 at = bot.Motor.SimulationPosition;
            float probe = _catalog.BotObstacleJumpProbeMetres > 0f
                ? _catalog.BotObstacleJumpProbeMetres : 0.95f;
            if (!WorldCapsuleHit(at, 0.35f, 0.75f, dir, probe))
                return false;
            if (WorldCapsuleHit(at, 1.05f, 1.45f, dir, probe))
                return false;
            NavMeshHit beyond;
            return NavMesh.SamplePosition(at + dir * 1.5f, out beyond,
                       1.2f, NavMesh.AllAreas) &&
                   Mathf.Abs(beyond.position.y - at.y) < 1.2f;
        }

        // Capsule cast like the escape probe: the source guard test
        // forbids decision raycasts in this file, and a capsule is
        // the honest body-width probe anyway.
        private bool WorldCapsuleHit(Vector3 at, float low, float high,
            Vector3 dir, float distance)
        {
            int count = Physics.CapsuleCastNonAlloc(
                at + Vector3.up * low, at + Vector3.up * high, 0.18f,
                dir, _obstacleHits, distance, GameLayers.WorldMask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (EscapeWorldCollider(_obstacleHits[i].collider) &&
                    _obstacleHits[i].distance > 0.15f)
                    return true;
            return false;
        }

        private void TickMotor(BotState bot, Vector3 wish, bool walk,
            bool crouch,
            TacticalLogic.BotJumpKind jumpKind =
                TacticalLogic.BotJumpKind.None)
        {
            MovementInputSnapshot input = new MovementInputSnapshot();
            input.WishDirection = wish;
            input.FacingYawDegrees = bot.Actor.Combat.AimYaw;
            input.Walk = walk;
            input.Crouch = crouch;
            // Escape jump keeps its wish requirement; b21 kinds carry
            // their wish (peek may be standing). Counted once here,
            // at the executed press, by kind and team.
            bool escape = bot.EscapeJump &&
                wish.sqrMagnitude > 0.01f;
            if (bot.Motor.IsGrounded &&
                (escape || jumpKind != TacticalLogic.BotJumpKind.None))
            {
                input.JumpPressed = true;
                input.JumpPressCount = 1;
                RecordBotJump(
                    jumpKind != TacticalLogic.BotJumpKind.None
                        ? jumpKind
                        : TacticalLogic.BotJumpKind.Escape,
                    bot.Actor.State.Team);
                bot.EscapeJump = false;
            }
            bot.Motor.Tick(1f / Tps, input);
            bot.Actor.Root.transform.position = bot.Motor.SimulationPosition;
            bot.Actor.Crouching = bot.Motor.IsCrouching;
            bot.Actor.HeightScale =
                HumanoidHitboxes.ActorScale(bot.Motor.CapsuleHeight);
            bot.Actor.SyncBodyScale();
            if (bot.Actor.State.Alive)
                bot.Actor.Root.transform.rotation = Quaternion.Euler(0f,
                    bot.Actor.Combat.AimYaw, 0f);
        }

        private Vector3 Separate(BotState bot, Vector3 wish)
        {
            if (wish.sqrMagnitude < 0.01f || IsPriorityBot(bot)) return wish;
            Vector3 at = bot.Motor.SimulationPosition;
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState other = _bots[i];
                if (other == bot || !other.Actor.State.Alive ||
                    other.Actor.State.Team != bot.Actor.State.Team) continue;
                // A team-mate on another level exerts no shove: the
                // flat force used to squeeze a bot into the wall
                // under/over its mate until geometry lifted it.
                if (Mathf.Abs(other.Motor.SimulationPosition.y - at.y) >= 1.2f)
                    continue;
                Vector3 d = at - other.Motor.SimulationPosition; d.y = 0f;
                if (d.sqrMagnitude < 1.2f && d.sqrMagnitude > 0.001f)
                    wish += d.normalized *
                        (IsPriorityBot(other) ? 0.8f : 0.38f);
            }
            return wish.sqrMagnitude > 0.001f ? wish.normalized : wish;
        }

        /// <summary>A-platform ramp waypoints (AI layer only; Dockyard
        /// geometry, routes and collision stay frozen). The 2.5 m ramp
        /// runs x -23..-16 at z 22.5..25, low east, high west: align
        /// with its mouth, climb its centre line, then the real goal -
        /// and the reverse coming down. Stage 1 is single file (no
        /// Separate). Points are layout-local and clear of the shipped
        /// covers; they still need the real-machine run to prove.</summary>
        private Vector3 RouteGoal(BotState bot, Vector3 goal, string nodeId)
        {
            if (_mode.Map == null) return goal;
            if (bot.ViaKey != nodeId ||
                Vector3.Distance(bot.ViaGoal, goal) > 1.2f)
            { bot.ViaKey = nodeId; bot.ViaGoal = goal; bot.ViaStage = 0; }
            if (bot.ViaStage >= 2) return goal;
            Vector3 at = _mode.Map.ToLocal(bot.Motor.SimulationPosition);
            Vector3 to = _mode.Map.ToLocal(goal);
            Vector3 bottom = new Vector3(-14.8f, 0f, 23.75f);
            Vector3 top = new Vector3(-23.8f, 3f, 23.75f);
            System.Func<Vector3, float> flat = v =>
            {
                Vector3 d = v - at; d.y = 0f; return d.magnitude;
            };
            if (to.y >= 2.2f)
            {
                if (at.y >= 2.6f) { bot.ViaStage = 2; return goal; }
                if (bot.ViaStage == 0 && flat(bottom) >= 0.9f)
                    return _mode.Map.ToWorld(bottom);
                bot.ViaStage = 1;
                return _mode.Map.ToWorld(top);
            }
            if (at.y >= 2.2f || bot.ViaStage == 1)
            {
                if (bot.ViaStage == 0 && flat(top) >= 0.9f)
                    return _mode.Map.ToWorld(top);
                if (at.y < 0.6f && bot.ViaStage == 1)
                { bot.ViaStage = 2; return goal; }
                bot.ViaStage = 1;
                return _mode.Map.ToWorld(bottom);
            }
            bot.ViaStage = 2;
            return goal;
        }

        private Vector3 Steer(BotState bot, Vector3 goal, string nodeId)
        {
            Vector3 at = bot.Motor.SimulationPosition;
            goal = RouteGoal(bot, goal, nodeId);
            if (Vector3.Distance(bot.Goal, goal) > 1.2f ||
                (!bot.HasGoal && TickNow >= bot.NextPathTick) ||
                (bot.CornerCount == 0 && TickNow >= bot.NextPathTick) ||
                (bot.CornerCount > 0 && bot.Corner >= bot.CornerCount &&
                    TickNow >= bot.NextPathTick))
                RequestPath(bot, goal, nodeId);
            while (bot.Corner < bot.CornerCount)
            {
                Vector3 flat = bot.Corners[bot.Corner] - at; flat.y = 0f;
                // Audit r0 (2026-12-16): 392/418 net stuck were complete
                // paths pressed into geometry, concentrated at the A
                // platform ramp mouth. NavMesh corners sit on wall edges;
                // advancing 0.75 m early aimed the capsule through the
                // wall the corner existed to avoid. Intermediate corners
                // must be reached properly; only the last may be loose.
                float reach = bot.Corner >= bot.CornerCount - 1 ? 0.75f : 0.38f;
                // Rescue path: corners on the mesh below a stranded
                // bot advance on flat distance alone. The height gate
                // is what froze rescued bots at corner 0 in the
                // stage-6 batch (complete path, body pressed to the
                // geometry side, corner never reached in 3D).
                bool rescueCorner = bot.PathRescue &&
                    bot.Corners[bot.Corner].y <= at.y - 1.2f;
                if (rescueCorner) reach = Mathf.Max(reach, 0.75f);
                if (flat.magnitude > reach ||
                    (!rescueCorner &&
                     Mathf.Abs(bot.Corners[bot.Corner].y - at.y) >= 1.2f))
                    break;
                bot.Corner++;
            }
            // No path, a rejected partial, or a spent partial: stand
            // and re-query. The old code fell through to walking
            // straight at the goal through whatever wall was between
            // (diagnosis 2026-12-16). Standing still still counts in
            // raw/net exactly as before.
            if (bot.CornerCount == 0) return Vector3.zero;
            Vector3 target;
            if (bot.Corner < bot.CornerCount)
                target = bot.Corners[bot.Corner];
            else if (bot.PathComplete)
            {
                NavMeshHit blocked;
                if (NavMesh.Raycast(at, bot.PathGoal, out blocked,
                        NavMesh.AllAreas))
                    return Vector3.zero;
                target = bot.PathGoal; // sampled point, never raw goal
            }
            else return Vector3.zero;
            Vector3 wish = target - at; wish.y = 0f;
            if (bot.PathRescue)
            {
                if (at.y - target.y < 1.2f) bot.PathRescue = false;
                else if (bot.Motor.IsGrounded &&
                         wish.magnitude < 2.2f &&
                         TickNow >= bot.NextEscapeJumpTick)
                {
                    bot.EscapeJump = true; // hop off, same jump as player
                    bot.NextEscapeJumpTick = TickNow + Tps * 2;
                }
            }
            return wish.sqrMagnitude > 0.001f ? wish.normalized : Vector3.zero;
        }

        private void RequestPath(BotState bot, Vector3 goal, string nodeId)
        {
            // Path budget: two CalculatePath per tick across all bots.
            if (_pathBudgetTick != TickNow)
            {
                _pathBudgetTick = (int)TickNow;
                _pathsThisTick = 0;
            }
            if (_pathsThisTick >= Mathf.Max(1, _catalog.PathQueriesPerTick))
            {
                bot.NextPathTick = TickNow + 2;
                return;
            }
            _pathsThisTick++;
            PathQueries++;
            bot.Goal = goal;
            bot.GoalNodeId = nodeId;
            bot.HasGoal = true;
            bot.NextPathTick = TickNow + Tps;
            bot.Corner = 0;
            bot.CornerCount = 0;
            bot.PathComplete = false;
            bot.PathRescue = false;
            Vector3 at = bot.Motor.SimulationPosition;
            NavMeshHit from = default(NavMeshHit), to = default(NavMeshHit);
            string fail = null;
            // Two-stage start sample (Codex+WorkBuddy guardrails,
            // stage-6 regression): ordinary 1.8 m first. Only when
            // that finds no mesh may a 3.4 m sphere look for a
            // DOWNWARD rescue - mesh at least 1.2 m below the bot
            // and within 2.0 m flat. The earlier blanket 3.4 m
            // sample also snapped sideways/upward and its first
            // corner froze bots at y~2.8 (184 net stuck / 296 path
            // failures in 5 seeds). A first-stage sample far below
            // the bot is the same rescue and is counted as one.
            bool rescue = false;
            if (!NavMesh.SamplePosition(at, out from, 1.8f, NavMesh.AllAreas))
            {
                if (!NavMesh.SamplePosition(at, out from, 3.4f,
                        NavMesh.AllAreas) ||
                    !TacticalLogic.IsDownwardRescue(at, from.position))
                    fail = "no-mesh-under-bot";
                else rescue = true;
            }
            else if (TacticalLogic.IsDownwardRescue(at, from.position))
                rescue = true;
            if (fail == null &&
                !NavMesh.SamplePosition(goal, out to, 2.5f, NavMesh.AllAreas))
                fail = "no-mesh-at-goal";
            else if (fail == null &&
                     !TacticalLogic.SameLevelSample(goal, to.position, 2.0f))
                // Goal sphere snapped onto a crate top / another
                // level: ordering that point is how bots were sent
                // into geometry sides. Fail loudly instead.
                fail = "goal-snap-off-level";
            else if (fail == null &&
                     !NavMesh.CalculatePath(from.position, to.position,
                         NavMesh.AllAreas, bot.Path))
                fail = "calculate-refused";
            if (fail == null)
            {
                bot.PathGoal = to.position;
                bot.PathComplete =
                    bot.Path.status == NavMeshPathStatus.PathComplete;
                if (!bot.PathComplete && !string.IsNullOrEmpty(nodeId))
                    // Node routes were Editor-verified complete; a
                    // partial here means something changed - retry,
                    // never fake it.
                    fail = "partial-" + bot.Path.status;
            }
            if (fail != null)
            {
                bot.HasGoal = false;
                bot.PathRescue = false;
                PathFailures++;
                if (_record != null) _record.PathFailures++;
                // Throttled evidence, own bot / own goal only: shard0
                // had 246 failures in 4 rounds with no record of who
                // or where, which is not diagnosable after the fact.
                if (TickNow - bot.LastPathFailLogTick >= Tps * 5)
                {
                    bot.LastPathFailLogTick = TickNow;
                    System.Globalization.CultureInfo inv =
                        System.Globalization.CultureInfo.InvariantCulture;
                    AddLog(_teams[(int)bot.Actor.State.Team], "path-fail",
                        "bot " + bot.Actor.Id + " " + fail +
                        " node=" + (string.IsNullOrEmpty(nodeId)
                            ? "-" : nodeId) +
                        " order=" + (bot.Reactive != null
                            ? bot.Reactive.Kind.ToString() : "PlanStep") +
                        " at=(" + at.x.ToString("0.0", inv) + "," +
                        at.y.ToString("0.0", inv) + "," +
                        at.z.ToString("0.0", inv) + ") goal=(" +
                        goal.x.ToString("0.0", inv) + "," +
                        goal.y.ToString("0.0", inv) + "," +
                        goal.z.ToString("0.0", inv) + ")");
                }
                return;
            }
            bot.CornerCount = bot.Path.GetCornersNonAlloc(bot.Corners);
            bot.PathRescue = rescue;
            bot.Corner = TacticalLogic.RescueCornerStart(rescue,
                bot.CornerCount, at,
                bot.CornerCount > 0 ? bot.Corners[0] : at);
            if (rescue)
            {
                PathRescues++;
                if (_record != null) _record.PathRescues++;
            }
        }

        // ---- channels -------------------------------------------------------------

        private bool TryChannel(BotState bot, SpikeController spike, bool hasGoal)
        {
            if (spike == null || CombatOnly) return false;
            Vector3 at = _positionOf(bot.Actor);
            // Plant: carrier with a plant order/step, in the zone.
            TacticalStep step = CurrentStep(bot);
            // A delayed order delays its channel too.
            if (bot.Reactive != null && TickNow < bot.Reactive.StartTick &&
                bot.Reactive.Kind == BotOrderKind.Plant)
                return false; // defuse delay is judged with its clock below
            bool wantPlant = spike.CarrierPlayerId == bot.Actor.Id &&
                ((bot.Reactive != null && bot.Reactive.Kind == BotOrderKind.Plant) ||
                 (bot.Reactive == null && step != null &&
                  step.Type == TacticalStepType.Plant) ||
                 (bot.Reactive == null && step == null));
            if (wantPlant && (spike.Phase == SpikePhase.Carried || spike.Phase == SpikePhase.Planting))
            {
                int site;
                float plantUrgentSeconds = _catalog.PlantUrgentClockSeconds > 0f
                    ? _catalog.PlantUrgentClockSeconds : 12f;
                if (_mode.Spike.SiteAt(at, out site) &&
                    (!bot.Sensor.Current.Visible ||
                     spike.ActiveChannel == SpikeChannel.Plant ||
                     Match.RoundClockTicksRemaining <=
                         (long)(Tps * plantUrgentSeconds)))
                {
                    return spike.SubmitPlant(bot.Actor.Id,
                        bot.Motor.IsGrounded, site,
                        _mode.Spike.GroundSnap(at),
                        Match.RoundClockTicksRemaining);
                }
                return false;
            }
            bool wantDefuse = bot.Reactive != null &&
                bot.Reactive.Kind == BotOrderKind.Defuse;
            if (wantDefuse && spike.Phase == SpikePhase.Planted)
            {
                float distance = Vector3.Distance(at, spike.DevicePosition);
                if (distance > spike.Config.DefuseRadiusMetres * 0.85f)
                    return false;
                float left = spike.TicksRemaining / (float)Tps;
                bool critical = left < DefuseSecondsLeft(spike) + 1.5f;
                // Covers-first hold: real at the device, spent on the
                // road when far, dropped when the clock is critical.
                if (TacticalLogic.ChannelDelayBlocks(TickNow,
                        bot.Reactive.StartTick, bot.DefuseHoldUntil, critical))
                    return false;
                if (bot.Sensor.Current.Visible && !critical &&
                    spike.ActiveChannel == SpikeChannel.None)
                    return false; // fight first
                TeamState team = _teams[(int)bot.Actor.State.Team];
                if (bot.FakeDefusePhase == 0)
                {
                    bot.FakeDefusePhase = TacticalLogic.ShouldFakeDefuse(
                        team.Preset, bot.Rng, left, DefuseSecondsLeft(spike),
                        AliveOf(MatchSides.Other(bot.Actor.State.Team))) ? 1 : 3;
                    bot.FakeDefuseTick = TickNow;
                }
                if (bot.FakeDefusePhase == 1 &&
                    TickNow - bot.FakeDefuseTick > Tps * 2 / 5)
                {
                    bot.FakeDefusePhase = 2; // tap done: hold the swing
                    bot.FakeDefuseTick = TickNow;
                    return true;
                }
                if (bot.FakeDefusePhase == 2)
                {
                    if (TickNow - bot.FakeDefuseTick < Tps * 8 / 5 && !critical)
                        return true; // standing off, gun up
                    bot.FakeDefusePhase = 3;
                }
                spike.SubmitDefuse(bot.Actor.Id, true, true, distance);
                return true;
            }
            return false;
        }

        // ---- combat (snapshot only) -----------------------------------------------

        private void Fight(BotState bot)
        {
            BotCombatState combat = bot.Actor.Combat;
            if (combat.Weapon == null) return;
            SpikeController spike = _mode.Spike.Controller;
            bool channelOwner = spike != null &&
                spike.ActiveChannel != SpikeChannel.None &&
                spike.ChannelPlayerId == bot.Actor.Id;
            Vector3 at = _positionOf(bot.Actor);
            Vector3 eye = at + Vector3.up * bot.Motor.EyeHeight;
            VisibleSnapshot snap = bot.Sensor.Current;
            if (bot.WallbangBurst > 0 &&
                (snap.Visible || TickNow > bot.WallbangBurstExpireTick))
                bot.WallbangBurst = 0; // seen = normal combat owns it
            bool wallbangFire = !snap.Visible && !channelOwner &&
                bot.WallbangBurst > 0;
            BotCombatInput input = new BotCombatInput
            {
                Eye = eye,
                TargetRoot = snap.Visible ? snap.At(TickNow, Tps)
                    : at + BotLogic.DirectionOf(combat.AimYaw, 0f) * 10f,
                Visible = snap.Visible && !channelOwner,
                TargetAlive = snap.Visible,
                WeaponsFree = !channelOwner,
                OwnCrouching = bot.Motor.IsCrouching,
                OwnSpeed = bot.Motor.HorizontalSpeed,
                OwnAirborne = bot.Motor.IsAirborne,
                FireBlocked = channelOwner,
                TargetHeightScale = snap.HeightScale,
                VisibleParts = snap.VisibleParts,
                TargetVelocity = snap.EstimatedVelocity,
                BeliefFire = wallbangFire ||
                    (!snap.Visible && !channelOwner &&
                        bot.PrefireBurst > 0 && bot.HasPreAim),
                BeliefYaw = wallbangFire
                    ? bot.WallbangYaw : bot.PreAimYaw,
                BeliefPitch = wallbangFire
                    ? bot.WallbangPitch : bot.PreAimPitch
            };
            BotShot shot;
            bool fired = combat.Tick(input, 1f / Tps, out shot);
            if (combat.Reloading && !bot.WasReloading)
            {
                EmitSound(at, 13f, ContactSource.AudioReload,
                    (int)bot.Actor.State.Team, true);
                if (!_mode.SuppressPresentation)
                    AudioBus5.Ensure().PlayRemoteReload(at);
            }
            bot.WasReloading = combat.Reloading;
            if (fired)
            {
                if (wallbangFire && bot.WallbangBurst > 0)
                    bot.WallbangBurst--;
                else if (!snap.Visible && bot.PrefireBurst > 0)
                    bot.PrefireBurst--;
                ShotsFired++;
                bot.LastShotTick = TickNow;
                MatchShotSettlement.Resolve(bot.Actor, _mode.Actors, _mode,
                    _mode.PresentationEffects, shot, _positionOf, _yawOf);
                if (!shot.Melee)
                    EmitSound(at, 48f, ContactSource.AudioGunshot,
                        (int)bot.Actor.State.Team, true);
            }
        }

        // ---- debug surface (known information only) --------------------------------

        public string DebugSummary()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int t = 0; t < 2; t++)
            {
                TeamState team = _teams[t];
                if (team == null) continue;
                sb.Append(team.Team).Append(' ').Append(SideOf(team))
                  .Append("  ").Append(team.Plan != null ? team.Plan.Id : "-")
                  .Append("  stage=").Append(team.Stage)
                  .Append("  contacts=").Append(team.Board.ContactCount)
                  .Append("  evidenceA=").Append(team.LastEvidenceA.ToString("0.00"))
                  .Append(" B=").Append(team.LastEvidenceB.ToString("0.00"))
                  .Append('\n');
                for (int i = 0; i < team.Board.ContactCount && i < 6; i++)
                {
                    EnemyContact c = team.Board.GetContact(i);
                    sb.Append("   ? ").Append(c.Source).Append(' ')
                      .Append(c.Position.ToString("0"))
                      .Append(" conf=")
                      .Append(team.Board.ConfidenceAt(c, TickNow).ToString("0.00"))
                      .Append('\n');
                }
            }
            for (int i = 0; i < _bots.Count; i++)
            {
                BotState b = _bots[i];
                sb.Append(b.Actor.Id).Append(' ').Append(b.Role)
                  .Append(b.Specialist != BotSpecialist.None
                      ? "/" + b.Specialist : "")
                  .Append(b.Actor.State.Alive ? " " : " dead ")
                  .Append(b.Reactive != null
                      ? b.Reactive.Kind.ToString()
                      : "step " + b.StepIndex)
                  .Append(" -> ").Append(b.CurrentNodeId)
                  .Append(b.Sensor.Current.Visible ? " [sees snapshot]" : "")
                  .Append('\n');
            }
            sb.Append("jumps peek=").Append(JumpsByKind[1])
              .Append(" moving=").Append(JumpsByKind[2])
              .Append(" obstacle=").Append(JumpsByKind[3])
              .Append(" dodge=").Append(JumpsByKind[4])
              .Append(" alert=").Append(JumpsByKind[5])
              .Append(" escape=").Append(JumpsByKind[6])
              .Append(" alpha=").Append(JumpsAlpha)
              .Append(" bravo=").Append(JumpsBravo).Append('\n');
            sb.Append("wallbang decisions=").Append(WallbangDecisions)
              .Append(" bursts alpha=").Append(WallbangBurstsAlpha)
              .Append(" bravo=").Append(WallbangBurstsBravo)
              .Append(" audit=").Append(WallbangAuditLog.Count)
              .Append('/').Append(WallbangAuditLog.FiredCount)
              .Append('\n');
            SpikeController spike = _mode.Spike.Controller;
            if (spike != null && spike.Phase == SpikePhase.Planted)
                sb.Append("device ").Append((spike.TicksRemaining / (float)Tps)
                    .ToString("0.0")).Append("s  defuseLeft=")
                  .Append(DefuseSecondsLeft(spike).ToString("0.0")).Append('\n');
            return sb.ToString();
        }

        public int BotCount { get { return _bots.Count; } }
        public bool BotVisibleSnapshot(int id, out Vector3 at)
        {
            BotState b = BotById(id);
            at = b != null ? b.Sensor.LastSeen.Position : Vector3.zero;
            return b != null && b.Sensor.Current.Visible;
        }
        public int ContactCountOf(MatchTeam team)
        {
            return _teams[(int)team] != null
                ? _teams[(int)team].Board.ContactCount : 0;
        }
        public string StageOf(MatchTeam team)
        {
            return _teams[(int)team] != null
                ? _teams[(int)team].Stage.ToString() : "-";
        }
        public string OrderOf(int id)
        {
            BotState b = BotById(id);
            if (b == null) return "-";
            return b.Reactive != null ? b.Reactive.Kind.ToString()
                : "step" + b.StepIndex + ":" + b.CurrentNodeId;
        }
        /// <summary>Remaining NavMesh polyline of one bot, for the F9
        /// overlay only. Own path state, never an AI input.</summary>
        public void BotRoute(int id, System.Collections.Generic.List<Vector3> into)
        {
            into.Clear();
            BotState b = BotById(id);
            if (b == null) return;
            into.Add(b.Motor.SimulationPosition);
            for (int i = b.Corner; i < b.CornerCount; i++) into.Add(b.Corners[i]);
            if (into.Count == 1 && b.HasGoal) into.Add(b.Goal);
        }
        public string SpecialistOf(int id)
        {
            BotState b = BotById(id);
            return b != null ? b.Specialist.ToString() : "-";
        }
        public void ForceDecisionForProbe()
        {
            for (int t = 0; t < 2; t++)
                if (_teams[t] != null) TeamDecision(_teams[t]);
            for (int i = 0; i < _bots.Count; i++)
                if (_bots[i].Actor.State.Alive) BotDecision(_bots[i]);
        }
    }
}
