using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;

namespace FpsTraining.Stage5
{
    public enum MapMarkerKind
    {
        Self = 0, Teammate = 1, Enemy = 2, Death = 3, Device = 4
    }

    /// <summary>One actor as the gate is allowed to know them. Positions
    /// of enemies are only ever copied out when a sight line below
    /// justifies it.</summary>
    public struct MapActor
    {
        public int PlayerId;
        public MatchSide Side;
        public bool Alive;
        public float X;
        public float Z;
        /// <summary>Unity yaw: 0 faces +Z, 90 faces +X.</summary>
        public float YawDegrees;
        /// <summary>Half the view cone, degrees. 0 = gate default
        /// (60). The caller passes the real camera cone for the local
        /// player and the bot's facing cone for bots; the gate checks
        /// it, so an unoccluded enemy BEHIND a teammate never shows
        /// even if an upstream raycast said "clear".</summary>
        public float ViewHalfAngleDegrees;
        /// <summary>Metres; 0 = no distance limit beyond the caller's
        /// own perception range.</summary>
        public float MaxSightDistance;
    }

    /// <summary>One REAL line of sight, this instant: observer can see
    /// target. The caller builds these from perception raycasts only -
    /// never from the team blackboard, sound inference, last-known
    /// positions, orders or AI alertness/reaction state - geometric
    /// visibility only, and the type has nowhere to put anything else. The gate re-checks both ends anyway: the
    /// observer must be a living teammate of the viewer (or the viewer),
    /// the target a living opponent.</summary>
    public struct MapSightLine
    {
        public int ObserverId;
        public int TargetId;

        public MapSightLine(int observerId, int targetId)
        {
            ObserverId = observerId;
            TargetId = targetId;
        }
    }

    public struct MapDevice
    {
        public SpikePhase Phase;
        public int CarrierId;       // -1 when not carried
        public float X;
        public float Z;
        /// <summary>Core lethal radius in metres, drawn only once
        /// planted. The caller passes SpikeConfig's real number.</summary>
        public float LethalRadius;
        public bool Present;
    }

    public struct MapMarker
    {
        public MapMarkerKind Kind;
        public int PlayerId;        // -1 for the device
        public MatchSide Side;
        public float X;
        public float Z;
        public float YawDegrees;
        /// <summary>1 = live, falling to 0 across the fade.</summary>
        public float Alpha;
        /// <summary>True only while a real sight line holds this enemy
        /// right now. A fading marker is a memory, and the UI should
        /// draw it as one.</summary>
        public bool InSightNow;
        public float LethalRadius;  // planted device only, else 0
    }

    /// <summary>
    /// The minimap fairness gate, pure logic with no scene, no blackboard
    /// and no audio: the same instance rules feed the minimap, the
    /// hold-for-full-map and spectating, so no view can leak what another
    /// hides.
    ///
    /// Rules:
    /// - Living teammates (and the viewer) always show. That is the
    ///   team's own information.
    /// - An enemy shows only while a living teammate really sees them,
    ///   then fades for about a second AT THE LAST SEEN POSITION - the
    ///   marker never tracks movement through a wall - and is gone.
    /// - The pulse core: carried, dropped or being planted, attackers
    ///   only; planted, both sides plus the lethal circle; defused or
    ///   exploded, nobody (the round is over).
    /// - Death markers are brief. A teammate's always shows; an enemy's
    ///   only when that enemy was in sight (or still fading) when they
    ///   died, because the kill feed says who died, not where.
    /// - Nothing here knows orders, economy, health or intentions.
    ///
    /// Times are seconds from any monotonic clock the caller owns.
    /// Update fills a caller-owned list; the steady state allocates
    /// nothing beyond dictionary growth on first sightings.
    /// Estimates: 1.0 s enemy fade, 3.0 s death marker.
    /// </summary>
    public sealed class MapVisibility
    {
        public const float DefaultEnemyFadeSeconds = 1f;
        public const float DefaultDeathMarkerSeconds = 3f;
        public const float DefaultViewHalfAngleDegrees = 60f;

        private struct Memory
        {
            public float LastSeenAt;
            public float X;
            public float Z;
            public float YawDegrees;
            public MatchSide Side;
        }

        private struct DeathMark
        {
            public float At;
            public float X;
            public float Z;
            public MatchSide Side;
        }

        private readonly Dictionary<int, Memory> _seen =
            new Dictionary<int, Memory>();
        private readonly Dictionary<int, DeathMark> _deaths =
            new Dictionary<int, DeathMark>();
        private readonly Dictionary<int, bool> _wasAlive =
            new Dictionary<int, bool>();
        private readonly HashSet<int> _inSight = new HashSet<int>();
        private readonly List<int> _expired = new List<int>();

        private int _roundId = int.MinValue;

        public float EnemyFadeSeconds { get; private set; }
        public float DeathMarkerSeconds { get; private set; }

        public MapVisibility()
            : this(DefaultEnemyFadeSeconds, DefaultDeathMarkerSeconds)
        {
        }

        public MapVisibility(float enemyFadeSeconds,
            float deathMarkerSeconds)
        {
            EnemyFadeSeconds = Mathf.Max(0.01f, enemyFadeSeconds);
            DeathMarkerSeconds = Mathf.Max(0.01f, deathMarkerSeconds);
        }

        /// <summary>Round start, side switch, new match: no memory may
        /// cross any of them.</summary>
        /// <summary>Call with the match's round id before Update; a
        /// changed id clears every memory, so last round's marker can
        /// never walk into this round's spawn. Spectate target changes
        /// need no clear: the gate is per TEAM, and a new target on the
        /// same team is owed exactly the same markers.</summary>
        public void SetRound(int roundId)
        {
            if (roundId == _roundId) return;
            _roundId = roundId;
            Reset();
        }

        public void Reset()
        {
            _seen.Clear();
            _deaths.Clear();
            _wasAlive.Clear();
            _inSight.Clear();
        }

        public void Update(float now, int viewerId, MatchSide viewerSide,
            IList<MapActor> actors, IList<MapSightLine> sightLines,
            MapDevice device, List<MapMarker> output)
        {
            output.Clear();
            _inSight.Clear();
            if (actors == null) return;

            // 1. Validate sight lines against the actor list itself.
            if (sightLines != null)
            {
                for (int i = 0; i < sightLines.Count; i++)
                {
                    MapActor observer, target;
                    if (!Find(actors, sightLines[i].ObserverId, out observer) ||
                        !Find(actors, sightLines[i].TargetId, out target))
                        continue;
                    if (!observer.Alive || observer.Side != viewerSide)
                        continue;
                    if (!target.Alive || target.Side == viewerSide)
                        continue;
                    if (!InViewCone(observer, target)) continue;
                    _inSight.Add(target.PlayerId);
                    _seen[target.PlayerId] = new Memory
                    {
                        LastSeenAt = now, X = target.X, Z = target.Z,
                        YawDegrees = target.YawDegrees, Side = target.Side
                    };
                }
            }

            // 2. Deaths, detected as transitions so the caller cannot
            //    hand in a location the gate never approved.
            for (int i = 0; i < actors.Count; i++)
            {
                MapActor actor = actors[i];
                bool was;
                bool known = _wasAlive.TryGetValue(actor.PlayerId, out was);
                if (known && was && !actor.Alive)
                {
                    if (actor.Side == viewerSide)
                    {
                        _deaths[actor.PlayerId] = new DeathMark
                        {
                            At = now, X = actor.X, Z = actor.Z,
                            Side = actor.Side
                        };
                    }
                    else
                    {
                        Memory memory;
                        if (_seen.TryGetValue(actor.PlayerId, out memory) &&
                            now - memory.LastSeenAt <= EnemyFadeSeconds)
                        {
                            // Last seen spot, not the corpse's real one.
                            _deaths[actor.PlayerId] = new DeathMark
                            {
                                At = now, X = memory.X, Z = memory.Z,
                                Side = actor.Side
                            };
                        }
                        _seen.Remove(actor.PlayerId);
                    }
                }
                if (actor.Alive) _deaths.Remove(actor.PlayerId);
                _wasAlive[actor.PlayerId] = actor.Alive;
            }

            // 3. Own team, live.
            for (int i = 0; i < actors.Count; i++)
            {
                MapActor actor = actors[i];
                if (!actor.Alive || actor.Side != viewerSide) continue;
                output.Add(new MapMarker
                {
                    Kind = actor.PlayerId == viewerId
                        ? MapMarkerKind.Self : MapMarkerKind.Teammate,
                    PlayerId = actor.PlayerId, Side = actor.Side,
                    X = actor.X, Z = actor.Z, YawDegrees = actor.YawDegrees,
                    Alpha = 1f, InSightNow = true
                });
            }

            // 4. Enemies: live in sight, then a fading memory.
            _expired.Clear();
            foreach (KeyValuePair<int, Memory> pair in _seen)
            {
                float age = now - pair.Value.LastSeenAt;
                MapActor actor;
                bool stillAlive = Find(actors, pair.Key, out actor) &&
                                  actor.Alive && actor.Side != viewerSide;
                if (!stillAlive || age >= EnemyFadeSeconds)
                {
                    _expired.Add(pair.Key);
                    continue;
                }
                bool live = _inSight.Contains(pair.Key);
                output.Add(new MapMarker
                {
                    Kind = MapMarkerKind.Enemy,
                    PlayerId = pair.Key, Side = pair.Value.Side,
                    // Live and fading both read the memory, which a live
                    // sight line just refreshed: one code path, so the
                    // fade can never accidentally read the real position.
                    X = pair.Value.X, Z = pair.Value.Z,
                    YawDegrees = pair.Value.YawDegrees,
                    Alpha = live ? 1f
                        : Mathf.Clamp01(1f - age / EnemyFadeSeconds),
                    InSightNow = live
                });
            }
            for (int i = 0; i < _expired.Count; i++)
                _seen.Remove(_expired[i]);

            // 5. Death markers, brief.
            _expired.Clear();
            foreach (KeyValuePair<int, DeathMark> pair in _deaths)
            {
                float age = now - pair.Value.At;
                if (age >= DeathMarkerSeconds)
                {
                    _expired.Add(pair.Key);
                    continue;
                }
                output.Add(new MapMarker
                {
                    Kind = MapMarkerKind.Death,
                    PlayerId = pair.Key, Side = pair.Value.Side,
                    X = pair.Value.X, Z = pair.Value.Z,
                    Alpha = Mathf.Clamp01(1f - age / DeathMarkerSeconds)
                });
            }
            for (int i = 0; i < _expired.Count; i++)
                _deaths.Remove(_expired[i]);

            // 6. The device.
            MapMarker deviceMarker;
            if (TryDeviceMarker(viewerSide, actors, device,
                    out deviceMarker))
                output.Add(deviceMarker);
        }

        /// <summary>The device rule on its own, so a probe can assert it
        /// without building a whole round.</summary>
        public static bool DeviceVisibleTo(MatchSide viewerSide,
            SpikePhase phase)
        {
            switch (phase)
            {
                case SpikePhase.Carried:
                case SpikePhase.Dropped:
                case SpikePhase.Planting:
                    return viewerSide == MatchSide.Attack;
                case SpikePhase.Planted:
                    return true;
                default:
                    return false;
            }
        }

        private static bool TryDeviceMarker(MatchSide viewerSide,
            IList<MapActor> actors, MapDevice device, out MapMarker marker)
        {
            marker = new MapMarker();
            if (!device.Present ||
                !DeviceVisibleTo(viewerSide, device.Phase))
                return false;
            float x = device.X;
            float z = device.Z;
            if (device.Phase == SpikePhase.Carried ||
                device.Phase == SpikePhase.Planting)
            {
                MapActor carrier;
                if (!Find(actors, device.CarrierId, out carrier) ||
                    !carrier.Alive)
                    return false;
                x = carrier.X;
                z = carrier.Z;
            }
            marker = new MapMarker
            {
                Kind = MapMarkerKind.Device,
                PlayerId = -1,
                Side = MatchSide.Attack,
                X = x, Z = z, Alpha = 1f, InSightNow = true,
                LethalRadius = device.Phase == SpikePhase.Planted
                    ? Mathf.Max(0f, device.LethalRadius) : 0f
            };
            return true;
        }

        /// <summary>Geometric cone + distance, checked inside the
        /// gate. Occlusion is the caller's raycast (only the scene
        /// knows walls); cone and range are re-derived here so no
        /// upstream shortcut can widen them.</summary>
        public static bool InViewCone(MapActor observer, MapActor target)
        {
            float dx = target.X - observer.X;
            float dz = target.Z - observer.Z;
            float distance = Mathf.Sqrt(dx * dx + dz * dz);
            if (observer.MaxSightDistance > 0f &&
                distance > observer.MaxSightDistance)
                return false;
            if (distance < 0.001f) return true;
            float half = observer.ViewHalfAngleDegrees > 0f
                ? observer.ViewHalfAngleDegrees
                : DefaultViewHalfAngleDegrees;
            float yaw = observer.YawDegrees * Mathf.Deg2Rad;
            float dot = (Mathf.Sin(yaw) * dx + Mathf.Cos(yaw) * dz) /
                        distance;
            return dot >= Mathf.Cos(Mathf.Clamp(half, 1f, 179f) *
                                    Mathf.Deg2Rad);
        }

        private static bool Find(IList<MapActor> actors, int playerId,
            out MapActor found)
        {
            for (int i = 0; i < actors.Count; i++)
            {
                if (actors[i].PlayerId != playerId) continue;
                found = actors[i];
                return true;
            }
            found = new MapActor();
            return false;
        }
    }
}
