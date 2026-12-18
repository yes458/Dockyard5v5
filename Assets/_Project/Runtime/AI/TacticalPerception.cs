using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// THE fairness boundary (stage 4, reviews 2026-12-16). This file
    /// is the only AI code allowed to look at an enemy body, and what
    /// leaves it is value snapshots: a position seen at one perception
    /// tick, a velocity estimated from consecutive snapshots of the
    /// same sensor-internal track, and contacts with no identity,
    /// health, weapon or facing. Enemy ids exist only in the private
    /// track table below so two snapshots can be associated; they never
    /// reach combat, orders, blackboards, logs or the overlay.
    ///
    /// Vision: every 4 ticks (32 Hz), staggered by bot, 103-degree
    /// cone (BotConfig) plus real world-occlusion rays to the five
    /// aim parts (head/chest/abdomen/pelvis/legs, patch v2); the
    /// snapshot carries which parts were clear. Any one clear part
    /// is contact - legs under a door gap engage. Occluded at a
    /// perception tick = target lost that tick;
    /// combat stops firing and may only pre-aim the ageing snapshot.
    /// Between perception ticks combat extrapolates the snapshot by
    /// its estimated velocity, capped, never the live body.
    ///
    /// Hearing: distance/loudness gate, walls shrink the radius and
    /// grow the error, position error is a CORRELATED bias per listener
    /// and source (15 percent of distance, 0.6 m floor, refreshed every
    /// 8 s) plus small jitter, so repeated beeps or steps cannot be
    /// averaged into an exact position.
    /// </summary>
    public struct VisibleSnapshot
    {
        public bool Visible;
        public Vector3 Position;
        public Vector3 EstimatedVelocity;
        public long Tick;
        public float HeightScale;
        /// <summary>Parts clear at the perception tick (patch v2).
        /// Combat clamps its intent part to this mask; it is a
        /// snapshot, refreshed only by Sense().</summary>
        public AimPartVisibility VisibleParts;

        /// <summary>Snapshot carried forward by its own estimated
        /// velocity, at most a quarter second: enough to bridge the
        /// 4-tick perception gap, never enough to track through walls.</summary>
        public Vector3 At(long tick, int ticksPerSecond)
        {
            float age = Mathf.Clamp((tick - Tick) / (float)ticksPerSecond,
                0f, 0.25f);
            return Position + EstimatedVelocity * age;
        }
    }

    /// <summary>One real sound in the world. Emitters state where and
    /// how loud; listeners decide, with error, what they heard. A fake
    /// hit works only by emitting real sounds through this same chain.</summary>
    public struct TacticalSound
    {
        public Vector3 Position;
        public float RadiusMetres;
        public ContactSource Source;
        /// <summary>MatchTeam of the emitter, -1 for the device itself.
        /// Only the opposing team turns a sound into an enemy contact.</summary>
        public int OriginTeam;
        public bool EnemyContact;
    }

    public sealed class TacticalSensor
    {
        private const int MaxTracks = 8;
        private readonly int[] _trackIds = new int[MaxTracks];
        private readonly Vector3[] _trackPos = new Vector3[MaxTracks];
        private readonly long[] _trackTick = new long[MaxTracks];
        private readonly long[] _trackReported = new long[MaxTracks];
        private int _trackCount;
        private readonly Vector2[] _bias = new Vector2[8];
        private readonly long[] _biasTick = new long[8];
        private readonly long[] _heardTick = new long[8];
        private static readonly RaycastHit[] Hits = new RaycastHit[32];
        private static readonly Vector3[] Samples = new Vector3[5];

        public VisibleSnapshot Current;
        public VisibleSnapshot LastSeen;
        public bool HasLastSeen;
        /// <summary>Contacts produced by the latest Sense(), for the
        /// runtime to report (delayed) to the team blackboard.</summary>
        public readonly EnemyContact[] Fresh = new EnemyContact[MaxTracks];
        public int FreshCount;
        /// <summary>Set only when the human was actually seen this
        /// Sense(): the one adaptive-AI input the spec allows.</summary>
        public bool SawHuman;
        public Vector3 HumanSeenAt;
        public int PerceptionTicks;

        public TacticalSensor() { Reset(); }

        public void Reset()
        {
            _trackCount = 0;
            FreshCount = 0;
            HasLastSeen = false;
            SawHuman = false;
            Current = new VisibleSnapshot();
            LastSeen = new VisibleSnapshot();
            for (int i = 0; i < 8; i++) { _biasTick[i] = -100000; _heardTick[i] = -100000; }
        }

        public void Sense(MatchActorRuntime bot,
            List<MatchActorRuntime> actors,
            Func<MatchActorRuntime, Vector3> positionOf,
            Vector3 eye, BotConfig config, long tick, int ticksPerSecond,
            int reporterSlot, float confidence)
        {
            PerceptionTicks++;
            FreshCount = 0;
            SawHuman = false;
            bool wasVisible = Current.Visible;
            VisibleSnapshot previous = Current;
            Current = new VisibleSnapshot();
            Vector3 root = positionOf(bot);
            float best = float.MaxValue;
            for (int i = 0; i < actors.Count; i++)
            {
                MatchActorRuntime other = actors[i];
                if (other == bot || other.State == null ||
                    !other.State.Alive || other.State.Team == bot.State.Team)
                    continue;
                Vector3 at = positionOf(other);
                float distance = Vector3.Distance(root, at);
                float sight = config != null ? config.SightRangeMetres : 80f;
                if (distance > sight) continue;
                AimPartVisibility parts = VisiblePartsOf(bot, other, eye,
                    at, config);
                if (!AimTargetSelector.AnyVisible(parts)) continue;

                int track = TrackFor(other.Id, tick);
                Vector3 velocity = Vector3.zero;
                if (_trackTick[track] > 0 && tick > _trackTick[track] &&
                    tick - _trackTick[track] <= ticksPerSecond / 2)
                    velocity = TacticalLogic.EstimateVelocity(
                        _trackPos[track], at,
                        (tick - _trackTick[track]) / (float)ticksPerSecond);
                bool newly = _trackTick[track] <= 0 ||
                    tick - _trackTick[track] > ticksPerSecond / 2;
                _trackPos[track] = at;
                _trackTick[track] = tick;
                if (other.IsHuman) { SawHuman = true; HumanSeenAt = at; }
                // Report on first sight, then at most every 1.5 s per
                // track: a callout, not a tracking feed.
                if ((newly || tick - _trackReported[track] >=
                        ticksPerSecond * 3 / 2) && FreshCount < Fresh.Length)
                {
                    _trackReported[track] = tick;
                    Fresh[FreshCount++] = new EnemyContact(at, velocity,
                        tick, confidence, ContactSource.Visual, reporterSlot);
                }
                if (distance < best)
                {
                    best = distance;
                    Current = new VisibleSnapshot
                    {
                        Visible = true, Position = at,
                        EstimatedVelocity = velocity, Tick = tick,
                        // Real current scale when the runtime writes
                        // it (capsule height through the crouch
                        // transition); boolean crouch otherwise.
                        HeightScale = other.HeightScale > 0f
                            ? other.HeightScale
                            : PlayerBody.HeightScale(other.Crouching,
                                config),
                        VisibleParts = parts
                    };
                }
            }
            if (Current.Visible) { LastSeen = Current; HasLastSeen = true; }
            else if (wasVisible) { LastSeen = previous; HasLastSeen = true; }
            bot.TargetVisible = Current.Visible;
        }

        private int TrackFor(int id, long tick)
        {
            for (int i = 0; i < _trackCount; i++)
                if (_trackIds[i] == id) return i;
            int slot;
            if (_trackCount < MaxTracks) slot = _trackCount++;
            else
            {
                slot = 0;
                for (int i = 1; i < MaxTracks; i++)
                    if (_trackTick[i] < _trackTick[slot]) slot = i;
            }
            _trackIds[slot] = id;
            _trackTick[slot] = 0;
            _trackReported[slot] = -100000;
            return slot;
        }

        /// <summary>Mask of aim parts with a clear, in-view ray at
        /// this perception tick, sampled at the target's current
        /// height scale. This is the only place part visibility is
        /// decided; combat never re-checks the live body.</summary>
        private static AimPartVisibility VisiblePartsOf(
            MatchActorRuntime bot, MatchActorRuntime other, Vector3 eye,
            Vector3 at, BotConfig config)
        {
            float scale = other.HeightScale > 0f ? other.HeightScale
                : PlayerBody.HeightScale(other.Crouching, config);
            AimTargetSelector.SamplePoints(at, scale, Samples);
            AimPartVisibility mask = AimPartVisibility.None;
            for (int i = 0; i < Samples.Length; i++)
            {
                if (!BotLogic.InView(eye, bot.Combat.AimYaw,
                        bot.Combat.AimPitch, Samples[i], config))
                    continue;
                if (Clear(bot, other, eye, Samples[i]))
                    mask |= AimTargetSelector.Bit((AimBodyPart)i);
            }
            return mask;
        }

        private static bool Clear(MatchActorRuntime bot,
            MatchActorRuntime other, Vector3 eye, Vector3 point)
        {
            Vector3 to = point - eye;
            float distance = to.magnitude;
            if (distance < 0.1f) return true;
            int count = Physics.RaycastNonAlloc(eye, to / distance, Hits,
                distance - 0.22f, GameLayers.WorldMask,
                QueryTriggerInteraction.Ignore);
            for (int h = 0; h < count; h++)
            {
                if (Hits[h].distance <= 0.05f) continue;
                Transform hit = Hits[h].collider.transform;
                if (bot.Root != null && hit.IsChildOf(bot.Root.transform))
                    continue;
                if (other.Root != null && !other.IsHuman &&
                    hit.IsChildOf(other.Root.transform))
                    continue;
                return false;
            }
            return true;
        }

        /// <summary>Wall between two points, world geometry only (actor
        /// hitboxes excluded by checking parents is overkill here: a
        /// body in the way is also muffling, honestly enough).</summary>
        public static bool Occluded(Vector3 a, Vector3 b)
        {
            Vector3 to = b - a;
            float d = to.magnitude;
            if (d < 0.5f) return false;
            int n = Physics.RaycastNonAlloc(a, to / d, Hits, d - 0.3f,
                GameLayers.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (Hits[i].distance > 0.4f &&
                    Hits[i].collider.GetComponentInParent<MatchActorTag>() == null)
                    return true;
            return false;
        }

        /// <summary>Try to hear one sound. Cooldown per source keeps a
        /// burst or a beep train one contact; the correlated bias means
        /// the contacts that do land share their error.</summary>
        public bool TryHear(Vector3 listener, TacticalSound sound, long tick,
            int ticksPerSecond, float errorFraction, float confidence,
            int reporterSlot, TacticalRandom random, out EnemyContact contact)
        {
            contact = new EnemyContact();
            int s = Mathf.Clamp((int)sound.Source, 0, 7);
            if (tick - _heardTick[s] < ticksPerSecond / 2) return false;
            Vector3 flat = sound.Position - listener;
            float distance = new Vector3(flat.x, 0f, flat.z).magnitude;
            bool occluded = Occluded(listener + Vector3.up * 1.6f,
                sound.Position + Vector3.up * 1.2f);
            float radius = sound.RadiusMetres * (occluded ? 0.65f : 1f);
            if (distance > radius) return false;
            _heardTick[s] = tick;
            if (tick - _biasTick[s] > ticksPerSecond * 8L)
            {
                _biasTick[s] = tick;
                float angle = random.NextFloat() * Mathf.PI * 2f;
                float r = 0.60f + 0.40f * random.NextFloat();
                _bias[s] = new Vector2(Mathf.Cos(angle) * r,
                    Mathf.Sin(angle) * r);
            }
            float error = Mathf.Max(0.6f,
                distance * Mathf.Max(0f, errorFraction)) *
                (occluded ? 1.5f : 1f);
            Vector2 jitter = new Vector2(random.Range(-0.1f, 0.1f),
                random.Range(-0.1f, 0.1f));
            Vector2 off = (_bias[s] + jitter) * error;
            Vector3 at = new Vector3(sound.Position.x + off.x,
                sound.Position.y, sound.Position.z + off.y);
            contact = new EnemyContact(at, Vector3.zero, tick,
                confidence * (occluded ? 0.8f : 1f), sound.Source,
                reporterSlot);
            return true;
        }
    }
}
