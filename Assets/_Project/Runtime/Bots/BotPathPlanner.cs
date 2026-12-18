using FpsTraining.Maps;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining
{
    public enum BotPlanKind
    {
        /// <summary>No graph, no mesh: the goal is the steering point
        /// (strafe lanes, peek edges, a rush across known ground).
        /// The motor still collides with everything on the way.</summary>
        Direct,
        /// <summary>The range's explicit waypoint graph.</summary>
        Waypoint,
        /// <summary>A baked NavMesh, agent planning only.</summary>
        NavMesh
    }

    public enum BotPlanStatus
    {
        Idle,
        Following,
        /// <summary>NavMesh path asked for, not answered yet.</summary>
        Pending,
        /// <summary>NavMesh could only get part way; followed to its
        /// end, then reported, never called arrived.</summary>
        Partial,
        /// <summary>Not on the mesh and no snap within reach.</summary>
        OffMesh,
        /// <summary>No path at all; retried at the replan rate.</summary>
        Invalid,
        /// <summary>Barriers just switched; carving has not landed.</summary>
        Settling,
        /// <summary>A waypoint goal with no route in the graph.</summary>
        NoRoute
    }

    /// <summary>
    /// Goal to steering point, for the three kinds of ground this
    /// project has. The planner produces a point and nothing else:
    /// no velocity, no position, no transform. BotSteering turns the
    /// point into an IMovementInput wish and the shared
    /// KinematicMotor walks it, so a NavMesh bot, a waypoint bot and
    /// a lane bot all accelerate, brake, step, crouch and collide
    /// exactly as the player does.
    ///
    /// NavMesh protocol (the core contract, 2026-12-16): the agent
    /// only plans. updatePosition and updateRotation are off,
    /// obstacle avoidance is off - MovementWorld's capsule pass is
    /// the one actor avoidance there is - auto-repath and off-mesh
    /// links are off, nextPosition is written back from the motor's
    /// simulation position every tick, isOnNavMesh is checked before
    /// anything is asked, a bot off the mesh is Warp()ed to the
    /// nearest snap or reported OffMesh, pathPending / partial /
    /// invalid are states rather than surprises, and a barrier switch
    /// is waited out for MapNavMesh.CarvingSettleFrames before the
    /// next query. Planning runs at BotConfig's replan rate,
    /// staggered across the pool, never in the 128 Hz hot path; the
    /// motor is never slowed down to match it.
    ///
    /// Dockyard's bake climbs 0.35 m and the motor steps 0.4 m: the
    /// conservative direction (the motor could get up something the
    /// mesh does not connect), stated rather than "fixed" by moving
    /// frozen geometry or rebaking around the motor.
    /// </summary>
    public sealed class BotPathPlanner
    {
        private readonly int[] _path = new int[WaypointGraph.MaxNodes];

        private GameObject _host;
        private int _index;
        private BotConfig _config;
        private MovementConfig _movement;
        private WaypointGraph _graph;
        private NavMeshAgent _agent;

        private Vector3 _goal;
        private bool _hasGoal;
        private int _pathCount;
        private int _pathAt;
        private float _replanIn;
        private bool _forceReplan;
        private int _settleUntilFrame;
        // The agent's path, copied once per answer and followed from
        // the MOTOR's position. Measured 2026-12-16: steeringTarget
        // belongs to the agent's own simulation, which updatePosition
        // = false plus a nextPosition write a tick never advances the
        // way the motor moves - the test bot ran straight at the wall
        // and jumped against it. Corners are the plan; following them
        // is ours, like the waypoint graph.
        private readonly Vector3[] _corners = new Vector3[64];
        private int _cornerCount;
        private int _cornerAt;
        private bool _pathCopied;
        private bool _pathPartial;

        /// <summary>Probe/test readout of the copied plan.</summary>
        public string CornerReport()
        {
            string text = "corners=" + _cornerCount + " at=" + _cornerAt;
            for (int i = 0; i < _cornerCount; i++)
                text += " " + _corners[i];
            return text;
        }

        public BotPlanKind Kind { get; private set; }
        public BotPlanStatus Status { get; private set; }
        /// <summary>The planning agent, when one exists. Exposed so a
        /// test can prove it does not drive the transform.</summary>
        public NavMeshAgent Agent { get { return _agent; } }
        /// <summary>Path queries issued (SetDestination / graph
        /// searches), for the performance report.</summary>
        public int Queries { get; private set; }

        public void Bind(GameObject host, int index)
        {
            _host = host;
            _index = index;
        }

        public void Configure(BotConfig config, MovementConfig movement,
            WaypointGraph graph, bool useNavMesh)
        {
            _config = config;
            _movement = movement;
            _graph = graph;
            Kind = useNavMesh ? BotPlanKind.NavMesh
                : graph != null && graph.Count > 0 ? BotPlanKind.Waypoint
                : BotPlanKind.Direct;
            Status = BotPlanStatus.Idle;
            _hasGoal = false;
            _pathCount = 0;
            _pathAt = 0;
            _forceReplan = false;
            _settleUntilFrame = 0;
            _pathCopied = false;
            _cornerCount = 0;
            // Stagger the pool across the replan interval so fifty
            // bots never ask the mesh on the same tick.
            _replanIn = ReplanSeconds * ((_index % 16) / 16f);
            if (Kind == BotPlanKind.NavMesh)
                EnsureAgent();
            else if (_agent != null)
                _agent.enabled = false;
        }

        private float ReplanSeconds
        {
            get
            {
                return _config != null && _config.NavMeshReplanSeconds > 0f
                    ? _config.NavMeshReplanSeconds : 0.25f;
            }
        }

        private void EnsureAgent()
        {
            if (_agent == null && _host != null)
                _agent = _host.AddComponent<NavMeshAgent>();
            if (_agent == null)
                return;
            _agent.updatePosition = false;
            _agent.updateRotation = false;
            _agent.updateUpAxis = false;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
            _agent.avoidancePriority = 50;
            _agent.autoRepath = false;
            _agent.autoBraking = false;
            _agent.autoTraverseOffMeshLink = false;
            _agent.stoppingDistance = 0f;
            _agent.speed = _movement != null ? _movement.RunSpeed : 5.4f;
            _agent.acceleration = 100f;
            _agent.angularSpeed = 720f;
            if (_movement != null)
            {
                _agent.radius = _movement.Radius;
                _agent.height = _movement.StandingHeight;
            }
            _agent.enabled = true;
        }

        /// <summary>Barriers switched (or the mesh rebaked): hold every
        /// query until carving has landed, then replan once. Whoever
        /// switches a barrier calls this through BotSystem; a query in
        /// the same frame is planning on the old map.</summary>
        public void NotifyNavMeshChanged()
        {
            if (Kind != BotPlanKind.NavMesh)
                return;
            _settleUntilFrame = Time.frameCount + MapNavMesh.CarvingSettleFrames;
            _forceReplan = true;
            Status = BotPlanStatus.Settling;
        }

        /// <summary>The motor's simulation position back into the agent,
        /// every tick, so the plan and the capsule cannot drift apart.
        /// Only when the agent is really on the mesh: nextPosition on
        /// an off-mesh agent is a warning a tick.</summary>
        public void SyncPosition(Vector3 simulationPosition)
        {
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                _agent.nextPosition = simulationPosition;
        }

        public void ClearGoal()
        {
            _hasGoal = false;
            _pathCount = 0;
            _pathAt = 0;
            Status = BotPlanStatus.Idle;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                _agent.ResetPath();
        }

        /// <summary>The steering point for this tick, or false when
        /// there is honestly nothing to steer at (pending with no old
        /// path, off the mesh, settling, no route) - the agent then
        /// releases the keys and the motor stops it. finalLeg says
        /// whether an exact stop belongs at this point or only at the
        /// goal behind it.</summary>
        public bool TrySteering(Vector3 position, Vector3 goal, float dt,
            out Vector3 steering, out bool finalLeg)
        {
            steering = goal;
            finalLeg = true;
            if (_replanIn > 0f)
                _replanIn -= dt;
            bool goalMoved = !_hasGoal ||
                (goal - _goal).sqrMagnitude >
                    GoalMoveMetres * GoalMoveMetres;
            if (!_hasGoal || goalMoved)
            {
                _goal = goal;
                _hasGoal = true;
                // Remembered, not acted on at once: the mesh is asked
                // when the replan interval allows, the graph at once.
                _forceReplan = true;
            }
            switch (Kind)
            {
                case BotPlanKind.Waypoint:
                    return WaypointSteering(position, goal,
                        out steering, out finalLeg);
                case BotPlanKind.NavMesh:
                    return NavMeshSteering(position, goal, goalMoved,
                        out steering, out finalLeg);
                default:
                    Status = BotPlanStatus.Following;
                    return true;
            }
        }

        private float GoalMoveMetres
        {
            get
            {
                return _config != null && _config.NavMeshGoalMoveMetres > 0f
                    ? _config.NavMeshGoalMoveMetres : 1f;
            }
        }

        // ---- waypoint graph (the range has no NavMesh) -------------------

        private bool WaypointSteering(Vector3 position, Vector3 goal,
            out Vector3 steering, out bool finalLeg)
        {
            steering = goal;
            finalLeg = true;
            if (_graph == null || _graph.Count == 0)
            {
                Status = BotPlanStatus.NoRoute;
                return false;
            }
            if (_forceReplan || _pathAt >= _pathCount)
            {
                _forceReplan = false;
                int start = _graph.Nearest(position);
                int end = _graph.Nearest(goal);
                _pathCount = _graph.FindPath(start, end, _path);
                _pathAt = _pathCount > 1 ? 1 : 0;
                Queries++;
                if (_pathCount == 0)
                {
                    Status = BotPlanStatus.NoRoute;
                    return false;
                }
            }
            float reach = _config != null && _config.WaypointReachMetres > 0f
                ? _config.WaypointReachMetres : 0.35f;
            while (_pathAt < _pathCount - 1)
            {
                Vector3 node = _graph.Node(_path[_pathAt]);
                Vector3 to = node - position;
                to.y = 0f;
                if (to.sqrMagnitude > reach * reach)
                    break;
                _pathAt++;
            }
            Status = BotPlanStatus.Following;
            if (_pathAt >= _pathCount - 1)
                return true; // last node is the goal's node: go to the goal
            steering = _graph.Node(_path[_pathAt]);
            finalLeg = false;
            return true;
        }

        // ---- NavMesh, planning only ---------------------------------------

        private bool NavMeshSteering(Vector3 position, Vector3 goal,
            bool goalMoved, out Vector3 steering, out bool finalLeg)
        {
            steering = goal;
            finalLeg = true;
            EnsureAgent();
            if (_agent == null)
            {
                Status = BotPlanStatus.Invalid;
                return false;
            }
            if (Time.frameCount < _settleUntilFrame)
            {
                Status = BotPlanStatus.Settling;
                return false;
            }
            if (!_agent.isOnNavMesh)
            {
                if (_replanIn > 0f)
                {
                    Status = BotPlanStatus.OffMesh;
                    return false;
                }
                _replanIn = ReplanSeconds;
                NavMeshHit hit;
                float snap = _config != null && _config.NavMeshSnapMetres > 0f
                    ? _config.NavMeshSnapMetres : 2f;
                if (!NavMesh.SamplePosition(position, out hit, snap,
                        NavMesh.AllAreas) || !_agent.Warp(hit.position))
                {
                    Status = BotPlanStatus.OffMesh;
                    return false;
                }
                _forceReplan = true;
            }
            _agent.nextPosition = position;

            bool wantPath = _forceReplan || goalMoved ||
                (!_agent.hasPath && !_agent.pathPending);
            if (wantPath && _replanIn <= 0f)
            {
                _replanIn = ReplanSeconds;
                _forceReplan = false;
                NavMeshHit hit;
                float snap = _config != null && _config.NavMeshSnapMetres > 0f
                    ? _config.NavMeshSnapMetres : 2f;
                Vector3 destination = NavMesh.SamplePosition(goal, out hit,
                    snap, NavMesh.AllAreas) ? hit.position : goal;
                Queries++;
                _pathCopied = false;
                if (!_agent.SetDestination(destination))
                {
                    Status = BotPlanStatus.Invalid;
                    return false;
                }
            }
            if (!_pathCopied)
            {
                // Pending means the answer is not in, even when a
                // stub path already exists: copying it measured a
                // two-corner partial to the wall face (2026-12-16).
                if (_agent.pathPending)
                {
                    Status = BotPlanStatus.Pending;
                    return false;
                }
                if (!_agent.hasPath)
                {
                    Status = _agent.pathPending
                        ? BotPlanStatus.Pending : BotPlanStatus.Invalid;
                    return false;
                }
                if (_agent.pathStatus == NavMeshPathStatus.PathInvalid)
                {
                    Status = BotPlanStatus.Invalid;
                    return false;
                }
                _pathPartial =
                    _agent.pathStatus == NavMeshPathStatus.PathPartial;
                _cornerCount = _agent.path.GetCornersNonAlloc(_corners);
                _cornerAt = _cornerCount > 1 ? 1 : 0;
                _pathCopied = _cornerCount > 0;
                if (!_pathCopied)
                {
                    Status = BotPlanStatus.Invalid;
                    return false;
                }
            }
            Status = _pathPartial ? BotPlanStatus.Partial
                : BotPlanStatus.Following;
            float reach = _config != null && _config.WaypointReachMetres > 0f
                ? _config.WaypointReachMetres : 0.35f;
            while (_cornerAt < _cornerCount - 1)
            {
                Vector3 to = _corners[_cornerAt] - position;
                to.y = 0f;
                if (to.sqrMagnitude > reach * reach)
                    break;
                _cornerAt++;
            }
            // The end of a partial path is as far as the mesh goes;
            // standing there and replanning at the interval is the
            // honest behaviour, not running at the wall behind it.
            if (_pathPartial && _cornerAt >= _cornerCount - 1)
            {
                Vector3 toEnd = _corners[_cornerCount - 1] - position;
                toEnd.y = 0f;
                if (toEnd.sqrMagnitude < 0.09f)
                {
                    _forceReplan = true;
                    return false;
                }
            }
            finalLeg = _cornerAt >= _cornerCount - 1;
            steering = finalLeg && !_pathPartial ? goal
                : _corners[_cornerAt];
            return true;
        }
    }
}
