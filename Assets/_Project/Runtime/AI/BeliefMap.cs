using System;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Patch v2 item 5: belief map + pre-aim + defuse contest +
    /// human-like behaviour + player callouts + adaptive difficulty,
    /// all as pure logic over numbers the team legitimately has.
    ///
    /// FAIRNESS RED LINE, same as TeamBlackboard: inputs are only
    /// (a) EnemyContacts the blackboard has already delivered (comm
    /// delay already paid), (b) a bot's own perception negative
    /// information ("I looked there and saw nobody"), and (c) public
    /// match state (planted device site, alive counts, own deaths).
    /// Nothing in this file takes an enemy Transform, actor, health,
    /// weapon or facing; there is no parameter to pass one through.
    /// Every injection is recorded in a preallocated audit ring with
    /// its source so a probe can prove where belief came from.
    ///
    /// All hot paths are allocation-free after construction: fixed
    /// 46-node arrays, caller-supplied buffers, no LINQ/strings.
    /// Decision rate is the catalog 8-10 Hz; Tick() is O(nodes^2)
    /// = 2116 multiply-adds at 46 nodes, trivial at that rate.
    /// </summary>
    public enum BeliefSource
    {
        Prior = 0,
        BlackboardVisual = 1,
        BlackboardGunshot = 2,
        BlackboardFootstep = 3,
        BlackboardSpikeSound = 4,
        BlackboardDamageDirection = 5,
        BlackboardTeammateDeath = 6,
        BlackboardDefuseSound = 7,
        BlackboardReloadSound = 8,
        /// <summary>Own eyes saw nobody there. The only negative
        /// evidence allowed, and only from the looker's own cone.</summary>
        NegativeVisual = 9,
        /// <summary>Public: device planted (site is announced).</summary>
        PublicPlanted = 10,
        /// <summary>Public: an enemy died (kill feed / alive count).
        /// No position unless a contact separately supplied one.</summary>
        PublicEnemyDeath = 11,
        /// <summary>Learned player habit prior, from legit sightings
        /// only, capped and switchable (PlayerHabitPrior).</summary>
        HabitPrior = 12
    }

    public struct BeliefAuditEntry
    {
        public long Tick;
        public BeliefSource Source;
        public int NodeIndex;
        public float Strength;
        public int ReporterSlot;
    }

    /// <summary>
    /// Expected-enemies distribution over the tactical nodes: value =
    /// expected number of living enemies at that node, sum constrained
    /// to the living enemy count (public information). Observations
    /// blend the distribution toward a source-width kernel around the
    /// reported point; negative evidence multiplies looked-at nodes
    /// down and renormalisation moves that mass elsewhere; Tick()
    /// diffuses mass along the travel-time matrix (an enemy who was
    /// there 3 s ago can be 16 m of path away now) and regrows the
    /// prior, so stale certainty expires instead of freezing.
    ///
    /// Travel matrix: MapAnalysisData when the Editor analyzer has
    /// run. In the cloud / before analysis it is null, and the honest
    /// fallback is Euclidean distance with a detour factor - belief
    /// then diffuses through walls a little, which makes bots less
    /// certain, never more informed. UsingTravelMatrix says which.
    /// </summary>
    public sealed class BeliefMap
    {
        public const int AuditCapacity = 256;
        private const int SourceSlots = 16;

        private readonly Vector3[] _positions;
        private readonly int[] _regions;
        private readonly float[] _travelSeconds; // row-major n*n
        private readonly bool[] _visible;        // null = no matrix
        private readonly float[] _p;
        private readonly float[] _scratch;
        private readonly float[] _prior;         // sums to 1
        private readonly BeliefAuditEntry[] _audit =
            new BeliefAuditEntry[AuditCapacity];
        private readonly int[] _bySource = new int[SourceSlots];
        private int _auditHead;
        private int _observations;

        public readonly int NodeCount;
        public readonly bool UsingTravelMatrix;
        public readonly bool UsingVisibilityMatrix;
        public int AliveEnemies { get; private set; }
        public long LastTick { get; private set; }

        // Tuning (estimates). Set from the catalog at construction;
        // plain fields so a probe can vary them without an asset.
        /// <summary>Diffusion blend toward the travel-kernel smoothing
        /// per second. 0.55/s spreads a point sighting over the
        /// reachable neighbourhood in a few seconds.</summary>
        public float DiffusionPerSecond = 0.55f;
        /// <summary>Kernel width in travel-seconds for diffusion:
        /// mass 1 s of path away gets exp(-0.5) of the centre weight.</summary>
        public float DiffusionSigmaSeconds = 1.1f;
        /// <summary>Prior regrowth per second: after ~25 s without
        /// information belief is mostly "could be anywhere" again.</summary>
        public float PriorRegrowthPerSecond = 0.04f;

        public BeliefMap(Vector3[] nodePositions, int[] nodeRegions,
            float[] travelSecondsMatrix, bool[] visibleMatrix,
            float runSpeedMetresPerSecond = 5.4f)
        {
            NodeCount = nodePositions != null ? nodePositions.Length : 0;
            _positions = new Vector3[NodeCount];
            _regions = new int[NodeCount];
            for (int i = 0; i < NodeCount; i++)
            {
                _positions[i] = nodePositions[i];
                _regions[i] = nodeRegions != null && i < nodeRegions.Length
                    ? nodeRegions[i] : -1;
            }
            _travelSeconds = new float[NodeCount * NodeCount];
            UsingTravelMatrix = travelSecondsMatrix != null &&
                travelSecondsMatrix.Length == NodeCount * NodeCount &&
                NodeCount > 0;
            float speed = runSpeedMetresPerSecond > 0.5f
                ? runSpeedMetresPerSecond : 5.4f;
            for (int i = 0; i < NodeCount; i++)
                for (int j = 0; j < NodeCount; j++)
                {
                    float t = UsingTravelMatrix
                        ? travelSecondsMatrix[i * NodeCount + j] : -1f;
                    if (t < 0f)
                    {
                        // No matrix, or analyzer said unreachable: fall
                        // back to detoured Euclidean so diffusion still
                        // decays with distance instead of teleporting
                        // mass or freezing it. Unreachable pairs get a
                        // large-but-finite time for the same reason.
                        Vector3 d = _positions[j] - _positions[i];
                        d.y = 0f;
                        t = d.magnitude * 1.35f / speed;
                        if (UsingTravelMatrix && i != j)
                            t = Mathf.Max(t, 12f);
                    }
                    _travelSeconds[i * NodeCount + j] = t;
                }
            UsingVisibilityMatrix = visibleMatrix != null &&
                visibleMatrix.Length == NodeCount * NodeCount &&
                NodeCount > 0;
            _visible = UsingVisibilityMatrix
                ? (bool[])visibleMatrix.Clone() : null;
            _p = new float[NodeCount];
            _scratch = new float[NodeCount];
            _prior = new float[NodeCount];
            ResetRound(5, null, 0);
        }

        /// <summary>Dockyard convenience: 46 layout nodes, world
        /// positions via the caller's offset, analysis matrices when
        /// the asset exists (null in the cloud - handled above).</summary>
        public static BeliefMap ForDockyard(Vector3 worldOffset,
            MapAnalysisData analysis)
        {
            NodeDef[] nodes = DockyardLayout.Nodes;
            Vector3[] positions = new Vector3[nodes.Length];
            int[] regions = new int[nodes.Length];
            for (int i = 0; i < nodes.Length; i++)
            {
                positions[i] = nodes[i].LocalPosition + worldOffset;
                regions[i] = (int)nodes[i].Region;
            }
            float[] travel = null;
            bool[] visible = null;
            if (analysis != null && analysis.HasMatrix &&
                analysis.NodeCount == nodes.Length)
            {
                // Matrix rows are analyzer node order; only trust it
                // when ids line up with the layout order exactly.
                bool aligned = true;
                for (int i = 0; i < nodes.Length; i++)
                    if (analysis.NodeIds[i] != nodes[i].Id)
                        aligned = false;
                if (aligned)
                {
                    travel = analysis.TravelSecondsMatrix;
                    visible = analysis.VisibleMatrix;
                }
            }
            return new BeliefMap(positions, regions, travel, visible,
                analysis != null ? analysis.RunSpeed : 5.4f);
        }

        public void ResetRound(int aliveEnemies, float[] priorWeights,
            long tick)
        {
            AliveEnemies = Mathf.Max(0, aliveEnemies);
            float sum = 0f;
            for (int i = 0; i < NodeCount; i++)
            {
                float w = priorWeights != null && i < priorWeights.Length
                    ? Mathf.Max(0f, priorWeights[i]) : 1f;
                _prior[i] = w;
                sum += w;
            }
            if (sum <= 0f)
            {
                for (int i = 0; i < NodeCount; i++) _prior[i] = 1f;
                sum = NodeCount;
            }
            for (int i = 0; i < NodeCount; i++)
            {
                _prior[i] /= sum;
                _p[i] = _prior[i] * AliveEnemies;
            }
            _observations = 0;
            LastTick = tick;
            Audit(tick, BeliefSource.Prior, -1, AliveEnemies, -1);
        }

        // ---- injection ------------------------------------------------

        public static BeliefSource SourceFor(ContactSource source)
        {
            switch (source)
            {
                case ContactSource.Visual:
                    return BeliefSource.BlackboardVisual;
                case ContactSource.AudioGunshot:
                    return BeliefSource.BlackboardGunshot;
                case ContactSource.AudioFootstep:
                    return BeliefSource.BlackboardFootstep;
                case ContactSource.AudioSpike:
                    return BeliefSource.BlackboardSpikeSound;
                case ContactSource.DamageDirection:
                    return BeliefSource.BlackboardDamageDirection;
                case ContactSource.TeammateDeath:
                    return BeliefSource.BlackboardTeammateDeath;
                case ContactSource.AudioDefuse:
                    return BeliefSource.BlackboardDefuseSound;
                default:
                    return BeliefSource.BlackboardReloadSound;
            }
        }

        /// <summary>Kernel width (metres) and blend strength per
        /// source: eyes are tight and strong, ears are wide and weak.
        /// Estimates, ordered like the catalog confidences.</summary>
        public static void SourceShape(BeliefSource source,
            out float sigmaMetres, out float maxBlend)
        {
            switch (source)
            {
                case BeliefSource.BlackboardVisual:
                    sigmaMetres = 2.2f; maxBlend = 0.80f; break;
                case BeliefSource.BlackboardDefuseSound:
                    sigmaMetres = 2.6f; maxBlend = 0.65f; break;
                case BeliefSource.BlackboardSpikeSound:
                    sigmaMetres = 3.2f; maxBlend = 0.60f; break;
                case BeliefSource.BlackboardTeammateDeath:
                    sigmaMetres = 3.5f; maxBlend = 0.55f; break;
                case BeliefSource.BlackboardReloadSound:
                    sigmaMetres = 3.8f; maxBlend = 0.45f; break;
                case BeliefSource.BlackboardFootstep:
                    sigmaMetres = 4.5f; maxBlend = 0.45f; break;
                case BeliefSource.BlackboardGunshot:
                    sigmaMetres = 5.5f; maxBlend = 0.50f; break;
                case BeliefSource.PublicPlanted:
                    sigmaMetres = 7f; maxBlend = 0.35f; break;
                default: // damage direction: bearing only, very wide
                    sigmaMetres = 8f; maxBlend = 0.40f; break;
            }
        }

        /// <summary>Inject one DELIVERED blackboard contact. The
        /// caller must only pass contacts whose comm delay has already
        /// elapsed (Board.GetContact after Board.Tick); confidenceNow
        /// is Board.ConfidenceAt so an aged report injects aged.</summary>
        public void ObserveDelivered(EnemyContact contact,
            float confidenceNow, long tick)
        {
            BeliefSource source = SourceFor(contact.Source);
            float sigma, maxBlend;
            SourceShape(source, out sigma, out maxBlend);
            float blend = maxBlend * Mathf.Clamp01(confidenceNow);
            // Repeated reports of the same fight must not converge to
            // certainty: each further observation this round blends a
            // little less. Diffusion/prior still expire it.
            blend /= 1f + 0.12f * _observations;
            BlendToward(contact.Position, sigma, blend);
            _observations++;
            Audit(tick, source, NearestNode(contact.Position), blend,
                contact.ReporterSlot);
        }

        /// <summary>Public information with a place: planted device
        /// site (announced to everyone). Blend is capped low - the
        /// site is known, the retakers' positions are not.</summary>
        public void ObservePublicPlanted(Vector3 devicePosition, long tick)
        {
            float sigma, maxBlend;
            SourceShape(BeliefSource.PublicPlanted, out sigma, out maxBlend);
            BlendToward(devicePosition, sigma, maxBlend, 1.5f);
            Audit(tick, BeliefSource.PublicPlanted,
                NearestNode(devicePosition), maxBlend, -1);
        }

        /// <summary>Public alive-count change. No position: mass just
        /// renormalises to the new total.</summary>
        public void SetAliveEnemies(int aliveEnemies, long tick)
        {
            int next = Mathf.Max(0, aliveEnemies);
            if (next == AliveEnemies) return;
            bool death = next < AliveEnemies;
            AliveEnemies = next;
            Renormalise();
            if (death)
                Audit(tick, BeliefSource.PublicEnemyDeath, -1, next, -1);
        }

        /// <summary>
        /// Negative evidence from one bot's own eyes: nodes inside its
        /// look cone and range - and, when the visibility matrix
        /// exists, actually visible from its nearest node - are scaled
        /// down. Without a matrix the cone/range test is an
        /// approximation that can clear a node behind cover; that only
        /// ever makes the bot wrong, never informed, and strength is
        /// capped so one glance cannot zero a node.
        /// </summary>
        public void ObserveNegative(Vector3 observerPosition,
            float observerYawDegrees, float fovDegrees, float rangeMetres,
            float strength, long tick, int reporterSlot)
        {
            float s = Mathf.Clamp(strength, 0f, 0.85f);
            if (s <= 0f || NodeCount == 0) return;
            int from = NearestNode(observerPosition);
            float halfFov = Mathf.Max(5f, fovDegrees * 0.5f);
            float range2 = rangeMetres * rangeMetres;
            int cleared = 0;
            for (int i = 0; i < NodeCount; i++)
            {
                Vector3 d = _positions[i] - observerPosition;
                d.y = 0f;
                float dist2 = d.sqrMagnitude;
                if (dist2 > range2) continue;
                if (dist2 > 1f)
                {
                    float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    if (Mathf.Abs(Mathf.DeltaAngle(observerYawDegrees, yaw))
                        > halfFov) continue;
                }
                if (_visible != null && from >= 0 && i != from &&
                    !_visible[from * NodeCount + i]) continue;
                float falloff = 1f - 0.5f *
                    Mathf.Sqrt(dist2) / Mathf.Max(1f, rangeMetres);
                _p[i] *= 1f - s * falloff;
                cleared++;
            }
            if (cleared == 0) return;
            // Keep a prior floor so renormalisation has somewhere
            // honest to put the mass instead of bouncing it back.
            for (int i = 0; i < NodeCount; i++)
                _p[i] += _prior[i] * AliveEnemies * 0.02f;
            Renormalise();
            Audit(tick, BeliefSource.NegativeVisual, from, s, reporterSlot);
        }

        /// <summary>Blend toward "observedCount enemies are around
        /// here, the rest are wherever the prior puts them". One
        /// sighting is one enemy: it must not concentrate all five
        /// expected enemies onto one node.</summary>
        private void BlendToward(Vector3 at, float sigmaMetres,
            float blend, float observedCount = 1f)
        {
            if (NodeCount == 0 || AliveEnemies <= 0) return;
            float b = Mathf.Clamp01(blend);
            if (b <= 0f) return;
            float sigma = Mathf.Max(0.5f, sigmaMetres);
            float sum = 0f;
            for (int i = 0; i < NodeCount; i++)
            {
                Vector3 d = _positions[i] - at;
                d.y = 0f;
                float w = Mathf.Exp(-d.sqrMagnitude / (2f * sigma * sigma));
                _scratch[i] = w;
                sum += w;
            }
            if (sum <= 0f) return;
            float observed = Mathf.Clamp(observedCount, 0f,
                AliveEnemies);
            float rest = AliveEnemies - observed;
            for (int i = 0; i < NodeCount; i++)
            {
                float target = _scratch[i] / sum * observed +
                    _prior[i] * rest;
                _p[i] = _p[i] * (1f - b) + target * b;
            }
            Renormalise();
        }

        // ---- time -------------------------------------------------------

        /// <summary>One decision-rate step (8-10 Hz): diffuse along
        /// travel time, regrow prior, renormalise to alive count.</summary>
        public void Tick(float deltaSeconds, long tick)
        {
            LastTick = tick;
            if (NodeCount == 0 || AliveEnemies <= 0) return;
            float dt = Mathf.Clamp(deltaSeconds, 0f, 1f);
            if (dt <= 0f) return;
            float blend = 1f - Mathf.Exp(-DiffusionPerSecond * dt);
            float sigma = Mathf.Max(0.1f, DiffusionSigmaSeconds);
            for (int i = 0; i < NodeCount; i++)
            {
                float acc = 0f, wsum = 0f;
                int row = i * NodeCount;
                for (int j = 0; j < NodeCount; j++)
                {
                    float t = _travelSeconds[row + j];
                    float w = Mathf.Exp(-t * t / (2f * sigma * sigma));
                    acc += w * _p[j];
                    wsum += w;
                }
                _scratch[i] = wsum > 0f ? acc / wsum : _p[i];
            }
            float regrow = 1f - Mathf.Exp(-PriorRegrowthPerSecond * dt);
            for (int i = 0; i < NodeCount; i++)
            {
                float v = _p[i] * (1f - blend) + _scratch[i] * blend;
                v = v * (1f - regrow) +
                    _prior[i] * AliveEnemies * regrow;
                _p[i] = v;
            }
            Renormalise();
        }

        private void Renormalise()
        {
            if (NodeCount == 0) return;
            float sum = 0f;
            for (int i = 0; i < NodeCount; i++)
            {
                if (_p[i] < 0f || float.IsNaN(_p[i])) _p[i] = 0f;
                sum += _p[i];
            }
            if (AliveEnemies <= 0)
            {
                for (int i = 0; i < NodeCount; i++) _p[i] = 0f;
                return;
            }
            if (sum <= 0.0001f)
            {
                for (int i = 0; i < NodeCount; i++)
                    _p[i] = _prior[i] * AliveEnemies;
                return;
            }
            float scale = AliveEnemies / sum;
            for (int i = 0; i < NodeCount; i++) _p[i] *= scale;
        }

        // ---- queries ------------------------------------------------------

        public float TotalMass
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < NodeCount; i++) sum += _p[i];
                return sum;
            }
        }

        public float ProbabilityAt(int nodeIndex)
        {
            return nodeIndex >= 0 && nodeIndex < NodeCount
                ? _p[nodeIndex] : 0f;
        }

        public Vector3 NodePosition(int nodeIndex)
        {
            return nodeIndex >= 0 && nodeIndex < NodeCount
                ? _positions[nodeIndex] : Vector3.zero;
        }

        public int NodeRegion(int nodeIndex)
        {
            return nodeIndex >= 0 && nodeIndex < NodeCount
                ? _regions[nodeIndex] : -1;
        }

        public float TravelSeconds(int from, int to)
        {
            if (from < 0 || to < 0 || from >= NodeCount || to >= NodeCount)
                return -1f;
            return _travelSeconds[from * NodeCount + to];
        }

        public bool NodesVisible(int from, int to)
        {
            if (_visible == null || from < 0 || to < 0 ||
                from >= NodeCount || to >= NodeCount) return false;
            return _visible[from * NodeCount + to];
        }

        public int NearestNode(Vector3 at)
        {
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < NodeCount; i++)
            {
                Vector3 d = _positions[i] - at;
                d.y = 0f;
                float dist2 = d.sqrMagnitude;
                if (dist2 < bestD) { bestD = dist2; best = i; }
            }
            return best;
        }

        public float RegionMass(MapRegion region)
        {
            float sum = 0f;
            for (int i = 0; i < NodeCount; i++)
                if (_regions[i] == (int)region) sum += _p[i];
            return sum;
        }

        public float MassInRadius(Vector3 at, float radiusMetres)
        {
            float r2 = radiusMetres * radiusMetres;
            float sum = 0f;
            for (int i = 0; i < NodeCount; i++)
            {
                Vector3 d = _positions[i] - at;
                d.y = 0f;
                if (d.sqrMagnitude <= r2) sum += _p[i];
            }
            return sum;
        }

        /// <summary>Kernel-smoothed expected enemies near a point
        /// (not just at nodes), for danger scoring between nodes.</summary>
        public float DangerAt(Vector3 at, float sigmaMetres = 6f)
        {
            float sigma = Mathf.Max(1f, sigmaMetres);
            float sum = 0f;
            for (int i = 0; i < NodeCount; i++)
            {
                Vector3 d = _positions[i] - at;
                d.y = 0f;
                sum += _p[i] *
                    Mathf.Exp(-d.sqrMagnitude / (2f * sigma * sigma));
            }
            return sum;
        }

        public int TopNode(out float mass)
        {
            int best = -1;
            mass = 0f;
            for (int i = 0; i < NodeCount; i++)
                if (_p[i] > mass) { mass = _p[i]; best = i; }
            return best;
        }

        /// <summary>Copy into a caller buffer (debug/tests). Returns
        /// nodes written. No allocation.</summary>
        public int CopyProbabilities(float[] into)
        {
            if (into == null) return 0;
            int n = Mathf.Min(into.Length, NodeCount);
            for (int i = 0; i < n; i++) into[i] = _p[i];
            return n;
        }

        // ---- audit --------------------------------------------------------

        private void Audit(long tick, BeliefSource source, int node,
            float strength, int reporterSlot)
        {
            _audit[_auditHead].Tick = tick;
            _audit[_auditHead].Source = source;
            _audit[_auditHead].NodeIndex = node;
            _audit[_auditHead].Strength = strength;
            _audit[_auditHead].ReporterSlot = reporterSlot;
            _auditHead = (_auditHead + 1) % AuditCapacity;
            int s = (int)source;
            if (s >= 0 && s < SourceSlots) _bySource[s]++;
        }

        public int SourceCount(BeliefSource source)
        {
            int s = (int)source;
            return s >= 0 && s < SourceSlots ? _bySource[s] : 0;
        }

        public BeliefAuditEntry AuditAt(int indexFromOldest)
        {
            int i = (_auditHead + indexFromOldest) % AuditCapacity;
            if (i < 0) i += AuditCapacity;
            return _audit[i];
        }

        public int ObservationsThisRound { get { return _observations; } }
    }

    /// <summary>
    /// Learned player-habit prior: where the human was legitimately
    /// SEEN (sensor sightings only - the runtime feeds SawHuman, the
    /// same gate the existing AdaptiveAI site bias uses). Counts decay
    /// per round, influence is capped so habit can shade a prior but
    /// never outweigh a fresh contact, and Enabled=false (the existing
    /// AdaptiveAI toggle) makes it a no-op. This is memory of past
    /// rounds, exactly what a human opponent would carry; it contains
    /// no current-round hidden information.
    /// </summary>
    public sealed class PlayerHabitPrior
    {
        private readonly float[] _counts;
        public bool Enabled = true;
        /// <summary>Max prior-weight multiplier a hot node can reach.</summary>
        public float MaxBoost = 2.5f;
        /// <summary>Count decay applied once per round.</summary>
        public float RoundDecay = 0.85f;

        public PlayerHabitPrior(int nodeCount)
        {
            _counts = new float[Mathf.Max(0, nodeCount)];
        }

        public int NodeCount { get { return _counts.Length; } }

        public void ObserveSighting(int nodeIndex, float weight = 0.2f)
        {
            if (!Enabled || nodeIndex < 0 || nodeIndex >= _counts.Length)
                return;
            _counts[nodeIndex] = Mathf.Min(4f,
                _counts[nodeIndex] + Mathf.Max(0f, weight));
        }

        public void DecayRound()
        {
            for (int i = 0; i < _counts.Length; i++)
                _counts[i] *= RoundDecay;
        }

        /// <summary>Write prior weights (1 = neutral) into a caller
        /// buffer for BeliefMap.ResetRound. Disabled = all neutral.</summary>
        public void WriteWeights(float[] into)
        {
            if (into == null) return;
            int n = Mathf.Min(into.Length, _counts.Length);
            for (int i = 0; i < n; i++)
                into[i] = Enabled
                    ? Mathf.Min(MaxBoost, 1f + _counts[i] * 0.4f) : 1f;
            for (int i = n; i < into.Length; i++) into[i] = 1f;
        }

        public float CountAt(int nodeIndex)
        {
            return nodeIndex >= 0 && nodeIndex < _counts.Length
                ? _counts[nodeIndex] : 0f;
        }
    }

    public enum PeekStyleChoice
    {
        Hold = 0,
        Wide = 1,
        Shoulder = 2,
        Jiggle = 3
    }

    public struct PreAimDecision
    {
        public bool HasAngle;
        public float YawDegrees;
        /// <summary>Pitch keeping the crosshair at head height of the
        /// believed angle (project convention: positive = up).</summary>
        public float PitchDegrees;
        public int NodeIndex;
        /// <summary>Belief mass at the chosen node.</summary>
        public float Danger;
        public bool PrefireAllowed;
        public int PrefireBurst;
    }

    /// <summary>
    /// Pre-aim model (patch v2): while moving or holding, the
    /// crosshair sits on the most dangerous angle the bot can
    /// actually see next, at head height - not on a static node yaw
    /// with a +-14 degree sweep. Candidates are nodes visible from
    /// the bot's nearest node (visibility matrix) or, without a
    /// matrix, nodes inside a forward cone/range; scoring is belief
    /// mass discounted by distance and by how far off the movement
    /// direction the angle is. Corner clearing walks candidate
    /// angles in yaw order so a bot slices a corner angle by angle
    /// instead of swinging wide onto the last one. Placement error
    /// comes from the difficulty preset; the chosen angle itself is
    /// belief-only. Counter-strafe before firing stays with the
    /// existing motor/combat layer - this model never fires.
    /// </summary>
    public static class PreAimLogic
    {
        public const float StandingHeadHeight = 1.62f;
        public const float CrouchHeadHeight = 1.05f;

        public static float HeadPitchDegrees(Vector3 eye,
            Vector3 angleBase, bool crouchedTarget)
        {
            Vector3 d = angleBase - eye;
            float flat = Mathf.Sqrt(d.x * d.x + d.z * d.z);
            float headY = angleBase.y + (crouchedTarget
                ? CrouchHeadHeight : StandingHeadHeight);
            // Project pitch convention (BotLogic): positive is up,
            // so a crouched head below eye height pitches down.
            return Mathf.Atan2(headY - eye.y, Mathf.Max(0.5f, flat)) *
                Mathf.Rad2Deg;
        }

        /// <summary>
        /// Most dangerous visible angle. errorRoll is a caller-rolled
        /// -1..1 value (bot rng) scaled by the preset placement error,
        /// so the same seed reproduces the same placement.
        /// minDanger gates noise: below it the caller keeps its
        /// authored/static angle.
        /// </summary>
        public static PreAimDecision ChooseAngle(BeliefMap belief,
            Vector3 ownPosition, float moveYawDegrees,
            AIDifficultyPreset preset, float errorRoll,
            float minDanger = 0.18f, float maxRangeMetres = 42f)
        {
            PreAimDecision result = new PreAimDecision();
            result.NodeIndex = -1;
            if (belief == null || belief.NodeCount == 0) return result;
            int from = belief.NearestNode(ownPosition);
            float bestScore = 0f;
            int best = -1;
            float bestDanger = 0f;
            for (int i = 0; i < belief.NodeCount; i++)
            {
                if (i == from) continue;
                float mass = belief.ProbabilityAt(i);
                if (mass < minDanger) continue;
                Vector3 at = belief.NodePosition(i);
                Vector3 d = at - ownPosition;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist < 1.5f || dist > maxRangeMetres) continue;
                if (belief.UsingVisibilityMatrix)
                {
                    if (!belief.NodesVisible(from, i)) continue;
                }
                else
                {
                    float yawCheck = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    if (Mathf.Abs(Mathf.DeltaAngle(moveYawDegrees, yawCheck))
                        > 75f) continue;
                }
                float yawTo = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                float offAxis = Mathf.Abs(
                    Mathf.DeltaAngle(moveYawDegrees, yawTo)) / 180f;
                float score = mass / (1f + dist * 0.045f) *
                    (1f - 0.45f * offAxis);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = i;
                    bestDanger = mass;
                }
            }
            if (best < 0) return result;
            Vector3 target = belief.NodePosition(best);
            Vector3 flat = target - ownPosition;
            float yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            float error = preset != null ? preset.PreAimErrorDegrees : 6f;
            yaw += Mathf.Clamp(errorRoll, -1f, 1f) * error;
            result.HasAngle = true;
            result.YawDegrees = yaw;
            result.NodeIndex = best;
            result.Danger = bestDanger;
            Vector3 eye = ownPosition + Vector3.up * StandingHeadHeight;
            result.PitchDegrees = HeadPitchDegrees(eye, target, false);
            return result;
        }

        /// <summary>
        /// Corner-clearing order: candidate node indices sorted by
        /// yaw around the corner from the approach direction, written
        /// into a caller buffer (insertion sort, candidates are few).
        /// The bot checks them in this order - slice, don't swing.
        /// Returns count written.
        /// </summary>
        public static int ClearOrder(BeliefMap belief,
            Vector3 ownPosition, float approachYawDegrees,
            float minDanger, int[] into)
        {
            if (belief == null || into == null) return 0;
            int count = 0;
            int from = belief.NearestNode(ownPosition);
            for (int i = 0; i < belief.NodeCount && count < into.Length;
                 i++)
            {
                if (i == from || belief.ProbabilityAt(i) < minDanger)
                    continue;
                Vector3 d = belief.NodePosition(i) - ownPosition;
                d.y = 0f;
                if (d.magnitude < 1.5f || d.magnitude > 42f) continue;
                if (belief.UsingVisibilityMatrix &&
                    !belief.NodesVisible(from, i)) continue;
                into[count++] = i;
            }
            for (int i = 1; i < count; i++)
            {
                int node = into[i];
                float yaw = YawTo(belief, ownPosition, node);
                float key = Mathf.DeltaAngle(approachYawDegrees, yaw);
                int j = i - 1;
                while (j >= 0 && Mathf.DeltaAngle(approachYawDegrees,
                           YawTo(belief, ownPosition, into[j])) > key)
                {
                    into[j + 1] = into[j];
                    j--;
                }
                into[j + 1] = node;
            }
            return count;
        }

        private static float YawTo(BeliefMap belief, Vector3 from, int node)
        {
            Vector3 d = belief.NodePosition(node) - from;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Pre-fire gate: only on high belief AND a short-lived
        /// contact (someone was just heard/seen crossing that angle),
        /// with magazine reserve kept and a short burst cap. Roll is
        /// caller rng 0..1 against the preset probability. This is a
        /// decision only - actually firing without a visible snapshot
        /// needs the combat layer to accept a belief-fire input
        /// (BotLogic, not owned here; see wiring report). Faking a
        /// visible snapshot to reuse the fire path is not allowed.
        /// </summary>
        public static bool PrefireGate(AIDifficultyPreset preset,
            float beliefMass, float contactAgeSeconds, int ammoInMagazine,
            int magazineSize, float roll, out int burstRounds)
        {
            burstRounds = 0;
            if (preset == null) return false;
            if (beliefMass < preset.PrefireBeliefThreshold) return false;
            if (contactAgeSeconds < 0f || contactAgeSeconds > 1.6f)
                return false;
            int reserve = Mathf.Max(5, magazineSize / 3);
            if (ammoInMagazine <= reserve + 3) return false;
            if (roll > preset.PrefireProbability) return false;
            burstRounds = Mathf.Min(4, ammoInMagazine - reserve);
            return burstRounds > 0;
        }

        /// <summary>
        /// Heard-reload punish decision. The reload must have arrived
        /// through the existing EmitSound -> TryHear chain as an
        /// AudioReload contact/alert; this only decides whether the
        /// listener swings on it. High tiers punish, low tiers mostly
        /// hold. Returns swing delay seconds, -1 = do not swing.
        /// </summary>
        public static float ReloadPunishDelay(AIDifficultyPreset preset,
            float distanceMetres, float roll)
        {
            if (preset == null || distanceMetres > 22f) return -1f;
            if (roll > preset.ReloadPunishProbability) return -1f;
            // Closer and smarter = faster, but never instant: a human
            // still has to decide and move.
            float tierSpeed = Mathf.Clamp01(
                preset.ReloadPunishProbability);
            return Mathf.Lerp(0.85f, 0.25f, tierSpeed) +
                distanceMetres * 0.012f;
        }
    }

    public enum DefuseContestAction
    {
        /// <summary>Has line of sight: shoot, do not swing.</summary>
        HoldAndFire = 0,
        WideSwing = 1,
        ShoulderPeek = 2,
        JigglePeek = 3,
        /// <summary>Clock forces it: go now, together if possible.</summary>
        FullCommit = 4,
        /// <summary>Clock already won / cannot matter: keep crossfire.</summary>
        HoldCrossfire = 5
    }

    public struct DefuseContestInput
    {
        public bool HeardDefuse;
        public bool HasLineOfSight;
        /// <summary>Own bots close enough to swing within ~2 s.</summary>
        public int SwingersNear;
        public int OwnAlive;
        public int EnemyAliveBelieved;
        public float DeviceSecondsLeft;
        /// <summary>Channel time still owed (checkpoint-aware).</summary>
        public float DefuseSecondsLeft;
        /// <summary>True while the defuser has not reached the 3.5 s
        /// checkpoint: interrupting now resets the whole channel.</summary>
        public bool BeforeCheckpoint;
        public float TravelSecondsToDevice;
        /// <summary>Caller rng 0..1, seeded per bot/decision.</summary>
        public float Roll;
        /// <summary>How many bait peeks this bot already showed.</summary>
        public int PeeksShown;
    }

    public struct DefuseContestDecision
    {
        public DefuseContestAction Action;
        /// <summary>Delay before swinging, seconds. Tendency band
        /// 1.0-2.5 s for a discretionary swing (spec 1.4), compressed
        /// toward 0 as the clock/checkpoint forces the issue.</summary>
        public float SwingDelaySeconds;
        public bool Simultaneous;
        public bool MustInterruptBeforeCheckpoint;
        /// <summary>Pre-aim at crouched head height: the defuser is
        /// crouched on the device (spec 1.4).</summary>
        public bool AimAtCrouchHeadHeight;
    }

    /// <summary>One uncovered defuse spot, as data for the Map
    /// Analyzer warning list (Editor wiring: analyzer is not owned
    /// here, this struct is the hand-off).</summary>
    public struct DefuseCoverageWarning
    {
        public int DefuseNodeIndex;
        public int CoverNodesChecked;
        public int CoverNodesWithSight;
        /// <summary>0 = nobody covers the spot, 1 = fully covered.</summary>
        public float CoverageFraction;
        /// <summary>Yaw of the widest uncovered approach, degrees.</summary>
        public float WorstUncoveredYawDegrees;
        /// <summary>0 info, 1 warning, 2 hard problem.</summary>
        public int Severity;
    }

    /// <summary>
    /// Defuse contest (spec 1.4). The defuse sound arrives through
    /// the existing EmitSound chain as AudioDefuse; with line of
    /// sight the answer is fire, without it the swing style follows
    /// numbers: 2+ swingers go wide together, a lone bot shoulders/
    /// jiggles to bait the shot before committing, and the clock
    /// overrides style - interrupt before the checkpoint, and when
    /// device time only just covers the remaining channel, commit
    /// immediately instead of baiting. Coverage checking is pure
    /// matrix/position maths so the Map Analyzer can warn about a
    /// defuse spot no post-plant position can see.
    /// </summary>
    public static class DefuseContestLogic
    {
        public static DefuseContestDecision Decide(
            AIDifficultyPreset preset, DefuseContestInput input)
        {
            DefuseContestDecision d = new DefuseContestDecision();
            d.Action = DefuseContestAction.HoldCrossfire;
            d.AimAtCrouchHeadHeight = true;
            if (!input.HeardDefuse && !input.HasLineOfSight) return d;
            if (input.HasLineOfSight)
            {
                d.Action = DefuseContestAction.HoldAndFire;
                d.SwingDelaySeconds = 0f;
                return d;
            }
            float slack = input.DeviceSecondsLeft -
                input.DefuseSecondsLeft;
            // Clock already wins: even a finished channel is too
            // late, or there is so much slack the tap is surely fake
            // bait and crossfire is worth more than the swing.
            if (slack < 0f) return d;
            bool checkpointUrgent = input.BeforeCheckpoint &&
                slack < 6f;
            d.MustInterruptBeforeCheckpoint = checkpointUrgent;
            bool clockCritical = slack <
                input.TravelSecondsToDevice + 1.5f;
            float simultaneousP = preset != null
                ? preset.SimultaneousSwingProbability : 0.3f;
            d.Simultaneous = input.SwingersNear >= 2 &&
                input.Roll <= simultaneousP;
            if (clockCritical || checkpointUrgent && slack < 3f)
            {
                d.Action = DefuseContestAction.FullCommit;
                d.SwingDelaySeconds = clockCritical ? 0f : 0.3f;
                d.Simultaneous = input.SwingersNear >= 2;
                return d;
            }
            if (input.SwingersNear >= 2)
            {
                d.Action = DefuseContestAction.WideSwing;
            }
            else if (input.PeeksShown <= 0)
            {
                d.Action = DefuseContestAction.ShoulderPeek;
            }
            else
            {
                d.Action = input.PeeksShown % 2 == 1
                    ? DefuseContestAction.JigglePeek
                    : DefuseContestAction.WideSwing;
            }
            // 1.0-2.5 s tendency, earlier for better brains and as
            // slack shrinks; roll spreads bots so they do not swing
            // on the same frame like a drill team (unless the
            // simultaneous roll above said together).
            float skill = preset != null
                ? Mathf.Clamp01(preset.SimultaneousSwingProbability)
                : 0.3f;
            float urgency = Mathf.Clamp01(1f - slack / 20f);
            float delay = Mathf.Lerp(2.5f, 1.0f,
                Mathf.Clamp01(skill * 0.6f + urgency * 0.6f));
            if (!d.Simultaneous)
                delay += (input.Roll - 0.5f) * 0.6f;
            d.SwingDelaySeconds = Mathf.Clamp(delay, 0.2f, 2.8f);
            return d;
        }

        /// <summary>
        /// Coverage of one defuse spot from candidate cover nodes.
        /// With a visibility matrix this is exact eye-line data;
        /// without one it falls back to range+angle from positions
        /// and says so via CoverageFraction being an estimate (the
        /// analyzer should prefer the matrix and warn when absent).
        /// Uncovered approach yaw = direction of the nearest node
        /// that can reach the spot unseen, for the warning text.
        /// </summary>
        public static DefuseCoverageWarning CheckCoverage(
            BeliefMap belief, int defuseNodeIndex,
            int[] coverNodeIndices, int coverCount)
        {
            DefuseCoverageWarning w = new DefuseCoverageWarning();
            w.DefuseNodeIndex = defuseNodeIndex;
            w.WorstUncoveredYawDegrees = 0f;
            if (belief == null || defuseNodeIndex < 0 ||
                coverNodeIndices == null) { w.Severity = 2; return w; }
            Vector3 spot = belief.NodePosition(defuseNodeIndex);
            int checkedCount = 0, withSight = 0;
            for (int i = 0; i < coverCount && i < coverNodeIndices.Length;
                 i++)
            {
                int node = coverNodeIndices[i];
                if (node < 0 || node == defuseNodeIndex) continue;
                checkedCount++;
                bool sees;
                if (belief.UsingVisibilityMatrix)
                {
                    sees = belief.NodesVisible(node, defuseNodeIndex);
                }
                else
                {
                    Vector3 d = spot - belief.NodePosition(node);
                    d.y = 0f;
                    sees = d.magnitude <= 30f;
                }
                if (sees) withSight++;
            }
            w.CoverNodesChecked = checkedCount;
            w.CoverNodesWithSight = withSight;
            w.CoverageFraction = checkedCount > 0
                ? withSight / (float)checkedCount : 0f;
            // Widest uncovered approach: nearest node (by travel)
            // that cannot see the spot - a retaker/defuser approach
            // nobody watches. Matrix only; positions cannot prove it.
            float bestTravel = float.MaxValue;
            if (belief.UsingVisibilityMatrix)
            {
                for (int i = 0; i < belief.NodeCount; i++)
                {
                    if (i == defuseNodeIndex) continue;
                    if (belief.NodesVisible(i, defuseNodeIndex)) continue;
                    float t = belief.TravelSeconds(i, defuseNodeIndex);
                    if (t >= 0f && t < bestTravel)
                    {
                        bestTravel = t;
                        Vector3 d = belief.NodePosition(i) - spot;
                        w.WorstUncoveredYawDegrees =
                            Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    }
                }
            }
            w.Severity = withSight == 0 ? 2
                : w.CoverageFraction < 0.34f ? 1 : 0;
            return w;
        }

        /// <summary>All defuse spots (node type from the layout)
        /// checked against all hold/cover nodes. Writes warnings
        /// with Severity &gt; 0 into the caller buffer; returns count.
        /// This is the Map Analyzer warning data hand-off.</summary>
        public static int BuildCoverageWarnings(BeliefMap belief,
            int[] defuseNodeIndices, int defuseCount,
            int[] coverNodeIndices, int coverCount,
            DefuseCoverageWarning[] into)
        {
            if (belief == null || into == null) return 0;
            int written = 0;
            for (int i = 0; i < defuseCount && written < into.Length; i++)
            {
                DefuseCoverageWarning w = CheckCoverage(belief,
                    defuseNodeIndices[i], coverNodeIndices, coverCount);
                if (w.Severity > 0) into[written++] = w;
            }
            return written;
        }
    }

    public enum HumanlikeAction
    {
        Continue = 0,
        /// <summary>Low HP / man down: fall back, save, crossfire.</summary>
        FallBackSave = 1,
        /// <summary>Change position after revealing by a kill.</summary>
        Reposition = 2,
        BaitPeek = 3,
        /// <summary>Isolate 1v1s instead of grouped fight (clutch).</summary>
        Isolate = 4
    }

    /// <summary>
    /// Human-like behaviour decisions (patch v2), pure functions of
    /// own state + preset + caller rng. Existing systems already
    /// cover: micro repositioning while holding, aim sweep, save/
    /// retake calls with clock maths, clutch isolation orders,
    /// economy-masked plan selection, commit deadline, anti-repeat
    /// category selection. This fills the gaps: hesitation spread,
    /// low-health/man-disadvantage fallback, reposition after kill,
    /// jiggle/shoulder bait choice, crossfire pairing, fake
    /// resistance, and a diversity weight so tactic picks do not
    /// repeat even when categories allow it.
    /// </summary>
    public static class HumanlikeLogic
    {
        /// <summary>Hesitation before a discretionary order: preset
        /// mean with +-60% spread, floored so Apex is fast but never
        /// frame-perfect. roll01 is caller rng.</summary>
        public static float HesitationSeconds(AIDifficultyPreset preset,
            float roll01)
        {
            float mean = preset != null ? preset.HesitationSeconds : 0.45f;
            float spread = Mathf.Clamp01(roll01) * 1.2f - 0.6f;
            return Mathf.Max(0.05f, mean * (1f + spread));
        }

        public static HumanlikeAction LowHealthDecision(
            AIDifficultyPreset preset, int health, int ownAlive,
            int enemyAlive, bool weaponValuable, float roll)
        {
            if (health > 35) return HumanlikeAction.Continue;
            bool disadvantaged = ownAlive < enemyAlive;
            if (!disadvantaged && health > 20)
                return HumanlikeAction.Continue;
            float p = preset != null
                ? preset.LowHealthRetreatProbability : 0.35f;
            if (weaponValuable) p = Mathf.Clamp01(p + 0.2f);
            if (health <= 20) p = Mathf.Clamp01(p + 0.15f);
            return roll <= p
                ? HumanlikeAction.FallBackSave : HumanlikeAction.Continue;
        }

        public static bool ShouldRepositionAfterKill(
            AIDifficultyPreset preset, float roll)
        {
            float p = preset != null
                ? preset.RepositionAfterKillProbability : 0.3f;
            return roll <= p;
        }

        /// <summary>Bait peek style for a holder with a fresh alert
        /// but no visible enemy: shoulder first, jiggle to draw the
        /// shot, wide only when the preset/roll says commit.</summary>
        public static PeekStyleChoice BaitPeek(
            AIDifficultyPreset preset, int peeksShown, float roll)
        {
            float p = preset != null ? preset.BaitPeekProbability : 0.25f;
            if (roll > p) return PeekStyleChoice.Hold;
            if (peeksShown <= 0) return PeekStyleChoice.Shoulder;
            return peeksShown % 2 == 1
                ? PeekStyleChoice.Jiggle : PeekStyleChoice.Shoulder;
        }

        /// <summary>Crossfire pairing: second holder watches the
        /// angle 60-120 degrees off the first holder's angle instead
        /// of doubling the same line. Returns the yaw offset to apply
        /// to the partner's pre-aim, 0 = no crossfire this time.</summary>
        public static float CrossfireYawOffset(
            AIDifficultyPreset preset, float roll, float signRoll)
        {
            float p = preset != null ? preset.CrossfireProbability : 0.35f;
            if (roll > p) return 0f;
            float magnitude = 60f + Mathf.Clamp01(signRoll) * 60f;
            return signRoll < 0.5f ? -magnitude : magnitude;
        }

        /// <summary>Fake resistance: given rotation evidence from a
        /// possibly-fake hit, does this brain hold? The threshold is
        /// the main gate (Master/Apex thresholds sit above one-visual
        /// evidence); this residual roll models reading the fake.</summary>
        public static bool ReadsFake(AIDifficultyPreset preset,
            float evidence, float roll)
        {
            if (preset == null) return false;
            if (evidence >= preset.RotateConfirmationThreshold + 0.35f)
                return false; // confirmed hit, not a fake any more
            return roll <= preset.FakeResistanceProbability;
        }

        /// <summary>
        /// Diversity weight multiplier for tactic selection: a plan
        /// used k times in the recent window is down-weighted
        /// geometrically, so 10 rounds do not collapse onto one
        /// opener even inside one category. Pure; the selector's
        /// existing category anti-repeat stays as the hard rule.
        /// </summary>
        public static float DiversityWeight(int recentUses)
        {
            if (recentUses <= 0) return 1f;
            float w = 1f;
            for (int i = 0; i < recentUses && i < 6; i++) w *= 0.45f;
            return Mathf.Max(0.02f, w);
        }

        /// <summary>Clock pressure 0..1 for time awareness: how much
        /// of the remaining round the travel+objective already eats.
        /// Existing commit/save maths own the hard deadlines; this
        /// shades discretionary choices (bait vs go, save vs hunt).</summary>
        public static float ClockPressure(float secondsLeft,
            float travelSeconds, float objectiveSeconds)
        {
            float needed = Mathf.Max(0f, travelSeconds) +
                Mathf.Max(0f, objectiveSeconds);
            if (secondsLeft <= 0f) return 1f;
            return Mathf.Clamp01(needed / secondsLeft);
        }

        /// <summary>Economy awareness shade: 0 = eco (play for exit/
        /// save), 1 = full buy (play the round). Inputs are own-team
        /// public economy only. Existing buy planner owns purchases;
        /// this only shades tactical risk.</summary>
        public static float EconomyRiskAppetite(int ownCredits,
            int teamAlive, bool lastRoundOfHalf)
        {
            if (lastRoundOfHalf) return 1f; // money dies with the half
            float perPlayer = teamAlive > 0
                ? ownCredits / (float)teamAlive : ownCredits;
            return Mathf.Clamp01(perPlayer / 4500f);
        }
    }

    public enum CalloutKind
    {
        Visual = 0,
        Footstep = 1,
        Gunshot = 2,
        SpikeSound = 3,
        TeammateDeath = 4,
        Planted = 5,
        ReloadHeard = 6,
        DefuseHeard = 7
    }

    /// <summary>
    /// One text callout for the human's own team. Carries region +
    /// estimated count + kind only - no exact position, no enemy
    /// identity - and is delivered after the same comm delay (with
    /// the same position error already inside the contact it came
    /// from) as the blackboard report, so the player hears nothing
    /// earlier or sharper than the bots do. Presentation subscribes
    /// to TacticalAiRuntime.CalloutReceived / polls PollCallouts;
    /// HUD rendering is the presentation layer's job.
    /// </summary>
    public struct CalloutEvent
    {
        public int Team;
        public MapRegion Region;
        public CalloutKind Kind;
        /// <summary>Independent-contact estimate, 1..5.</summary>
        public int CountEstimate;
        public long ObservedTick;
        public long DeliverTick;
        public int ReporterSlot;
        public float Confidence;
    }

    /// <summary>
    /// Preallocated callout queue with per-region+kind cooldown so a
    /// firefight does not spam the feed. Enqueue at report time with
    /// deliverTick = observed + comm delay (identical to the
    /// blackboard); Poll releases due events for one team only.
    /// Enabled=false drops everything (player setting).
    /// </summary>
    public sealed class CalloutQueue
    {
        public const int Capacity = 32;
        private readonly CalloutEvent[] _queue = new CalloutEvent[Capacity];
        private int _count;
        private readonly long[] _lastByRegionKind = new long[12 * 8];
        public bool Enabled = true;
        public long CooldownTicks = 384; // 3 s at 128 Hz
        public int Enqueued { get; private set; }
        public int Delivered { get; private set; }
        public int DroppedCooldown { get; private set; }
        public int PendingCount { get { return _count; } }

        public CalloutQueue()
        {
            for (int i = 0; i < _lastByRegionKind.Length; i++)
                _lastByRegionKind[i] = -1000000;
        }

        public void Clear()
        {
            _count = 0;
            Enqueued = Delivered = DroppedCooldown = 0;
            for (int i = 0; i < _lastByRegionKind.Length; i++)
                _lastByRegionKind[i] = -1000000;
        }

        public static CalloutKind KindFor(ContactSource source)
        {
            switch (source)
            {
                case ContactSource.Visual: return CalloutKind.Visual;
                case ContactSource.AudioFootstep:
                    return CalloutKind.Footstep;
                case ContactSource.AudioGunshot:
                    return CalloutKind.Gunshot;
                case ContactSource.AudioSpike:
                    return CalloutKind.SpikeSound;
                case ContactSource.TeammateDeath:
                    return CalloutKind.TeammateDeath;
                case ContactSource.AudioDefuse:
                    return CalloutKind.DefuseHeard;
                case ContactSource.AudioReload:
                    return CalloutKind.ReloadHeard;
                default: return CalloutKind.Gunshot;
            }
        }

        /// <summary>Region of a contact position from belief nodes
        /// (nearest node region) - the callout never carries the raw
        /// contact point.</summary>
        public bool Enqueue(int team, MapRegion region, CalloutKind kind,
            int countEstimate, long observedTick, long deliverTick,
            int reporterSlot, float confidence)
        {
            if (!Enabled) return false;
            int key = (int)region * 8 + (int)kind;
            if (key >= 0 && key < _lastByRegionKind.Length &&
                observedTick - _lastByRegionKind[key] < CooldownTicks)
            {
                DroppedCooldown++;
                return false;
            }
            if (key >= 0 && key < _lastByRegionKind.Length)
                _lastByRegionKind[key] = observedTick;
            if (_count >= Capacity)
            {
                // Drop the oldest pending; a stale callout is noise.
                for (int i = 1; i < _count; i++) _queue[i - 1] = _queue[i];
                _count--;
            }
            CalloutEvent e;
            e.Team = team;
            e.Region = region;
            e.Kind = kind;
            e.CountEstimate = Mathf.Clamp(countEstimate, 1, 5);
            e.ObservedTick = observedTick;
            e.DeliverTick = deliverTick < observedTick
                ? observedTick : deliverTick;
            e.ReporterSlot = reporterSlot;
            e.Confidence = Mathf.Clamp01(confidence);
            _queue[_count++] = e;
            Enqueued++;
            return true;
        }

        /// <summary>Release the oldest due event for this team.
        /// Events for the other team are never returned here - the
        /// queue is per-team in the runtime, and this team check is
        /// the second lock.</summary>
        public bool Poll(long tick, int team, out CalloutEvent callout)
        {
            callout = new CalloutEvent();
            if (!Enabled) return false;
            for (int i = 0; i < _count; i++)
            {
                if (_queue[i].DeliverTick > tick) continue;
                if (_queue[i].Team != team) continue;
                callout = _queue[i];
                for (int j = i + 1; j < _count; j++)
                    _queue[j - 1] = _queue[j];
                _count--;
                Delivered++;
                return true;
            }
            return false;
        }
    }

    public static class CalloutText
    {
        /// <summary>Chinese feed line, e.g. "A长道 脚步 ×2". Region
        /// names are the map's own callouts (MapNames). Presentation
        /// may format differently; this is the default.</summary>
        public static string FormatChinese(CalloutEvent e)
        {
            string kind;
            switch (e.Kind)
            {
                case CalloutKind.Visual: kind = "看到敌人"; break;
                case CalloutKind.Footstep: kind = "脚步"; break;
                case CalloutKind.Gunshot: kind = "枪声"; break;
                case CalloutKind.SpikeSound: kind = "装置声音"; break;
                case CalloutKind.TeammateDeath: kind = "队友倒下"; break;
                case CalloutKind.Planted: kind = "装置已安装"; break;
                case CalloutKind.ReloadHeard: kind = "换弹声"; break;
                default: kind = "拆除声"; break;
            }
            string text = MapNames.Chinese(e.Region) + " " + kind;
            if (e.CountEstimate > 1)
                text += " ×" + e.CountEstimate;
            return text;
        }

        public static string FormatEnglish(CalloutEvent e)
        {
            string kind;
            switch (e.Kind)
            {
                case CalloutKind.Visual: kind = "spotted"; break;
                case CalloutKind.Footstep: kind = "footsteps"; break;
                case CalloutKind.Gunshot: kind = "gunfire"; break;
                case CalloutKind.SpikeSound: kind = "device sound"; break;
                case CalloutKind.TeammateDeath: kind = "teammate down"; break;
                case CalloutKind.Planted: kind = "device planted"; break;
                case CalloutKind.ReloadHeard: kind = "reload heard"; break;
                default: kind = "defuse heard"; break;
            }
            string text = MapNames.English(e.Region) + " " + kind;
            if (e.CountEstimate > 1)
                text += " x" + e.CountEstimate;
            return text;
        }
    }

    /// <summary>
    /// Adaptive difficulty (opt-in, DEFAULT OFF): a bounded rating
    /// that nudges one team's cloned preset between rounds based on
    /// round outcomes only. It never touches sensing, comm delay
    /// floor, or the other team, steps are capped per round, and the
    /// rating is clamped to +-1 tier-equivalent so a streak cannot
    /// turn Medium into Apex. Disabled = ApplyTo is a no-op and the
    /// preset stays exactly as authored.
    /// </summary>
    public sealed class AdaptiveDifficultyState
    {
        public bool Enabled;
        /// <summary>-1 (easier) .. +1 (harder), 0 = as authored.</summary>
        public float Rating;
        public float StepPerRound = 0.12f;
        public int RoundsObserved { get; private set; }

        public void Reset(bool enabled)
        {
            Enabled = enabled;
            Rating = 0f;
            RoundsObserved = 0;
        }

        /// <summary>botTeamWon: did the adaptive team win the round;
        /// margin: alive difference at round end, -5..5.</summary>
        public void ObserveRound(bool botTeamWon, int margin)
        {
            if (!Enabled) return;
            RoundsObserved++;
            float direction = botTeamWon ? -1f : 1f;
            float size = StepPerRound *
                (1f + Mathf.Clamp(Mathf.Abs(margin), 0, 5) * 0.12f);
            Rating = Mathf.Clamp(Rating + direction * size, -1f, 1f);
        }

        /// <summary>Apply rating to a cloned preset, interpolating
        /// coordination/error parameters toward the neighbouring
        /// tier's behaviour. Comm delay has a hard floor: adaptive
        /// never makes callouts instant.</summary>
        public void ApplyTo(AIDifficultyPreset authored,
            AIDifficultyPreset runtimeClone)
        {
            if (authored == null || runtimeClone == null) return;
            runtimeClone.CopyFrom(authored);
            if (!Enabled || Rating == 0f) return;
            float r = Rating;
            runtimeClone.CommDelaySeconds = Mathf.Max(0.15f,
                authored.CommDelaySeconds * (1f - 0.35f * r));
            runtimeClone.MistakeProbability = Mathf.Clamp01(
                authored.MistakeProbability * (1f - 0.5f * r));
            runtimeClone.TradeProbability = Mathf.Clamp01(
                authored.TradeProbability + 0.10f * r);
            runtimeClone.RetakeSyncProbability = Mathf.Clamp01(
                authored.RetakeSyncProbability + 0.12f * r);
            runtimeClone.QuietMovementProbability = Mathf.Clamp01(
                authored.QuietMovementProbability + 0.10f * r);
            runtimeClone.SyncErrorSeconds = Mathf.Max(0.2f,
                authored.SyncErrorSeconds * (1f - 0.4f * r));
            runtimeClone.PreAimErrorDegrees = Mathf.Max(1f,
                authored.PreAimErrorDegrees * (1f - 0.35f * r));
        }
    }
}
