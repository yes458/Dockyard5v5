using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// One piece of enemy information, and the fairness boundary of the
    /// whole AI: a position snapshot, a velocity ESTIMATED from
    /// consecutive snapshots, the observation tick, confidence, source
    /// and which own-team slot reported it. There is deliberately no
    /// enemy id, reference, health, weapon or facing field to leak -
    /// two contacts cannot even be proven to be the same person, which
    /// is why independent-contact counting is spatial, like a human
    /// callout. Do not add fields here without re-auditing stage 4.
    /// </summary>
    public struct EnemyContact
    {
        public Vector3 Position;
        public Vector3 EstimatedVelocity;
        public long Tick;
        public float Confidence;
        public ContactSource Source;
        public int ReporterSlot;

        public EnemyContact(Vector3 position, Vector3 estimatedVelocity,
            long tick, float confidence, ContactSource source, int reporterSlot)
        {
            Position = position;
            EstimatedVelocity = estimatedVelocity;
            Tick = tick;
            Confidence = Mathf.Clamp01(confidence);
            Source = source;
            ReporterSlot = reporterSlot;
        }
    }

    /// <summary>
    /// One team's shared picture. Fixed capacity, preallocated, no
    /// LINQ/strings/allocations after construction, safe on the 128 Hz
    /// path and in headless batch simulation.
    ///
    /// Flow: perception calls Report() with a delivery tick (observation
    /// + difficulty comm delay; the reporter itself may act on its own
    /// snapshot immediately, that copy never enters here early). Tick()
    /// delivers due reports and expires contacts whose decayed
    /// confidence fell under the floor. Confidence is never mutated in
    /// place - ConfidenceAt() decays from the observation tick, so a
    /// delayed report arrives already aged, and calling Tick() twice
    /// can never double-decay anything.
    ///
    /// All time here is simulation ticks - no Time.time anywhere, so
    /// headless manual-tick simulation and the exe agree. A report
    /// already queued or delivered stays valid if the reporter dies
    /// (the callout was made); the runtime must not cancel it, and it
    /// expires by the same half-life as everything else.
    ///
    /// Audit counters exist so probes can prove where every contact came
    /// from (source counts) and that nothing was delivered early.
    /// </summary>
    public sealed class TeamBlackboard
    {
        public const int ContactCapacity = 32;
        public const int PendingCapacity = 32;
        private const int SourceSlots = 8;

        private struct Pending
        {
            public EnemyContact Contact;
            public long DeliverTick;
        }

        private readonly EnemyContact[] _contacts = new EnemyContact[ContactCapacity];
        private readonly Pending[] _pending = new Pending[PendingCapacity];
        private readonly bool[] _claimed = new bool[ContactCapacity];
        private readonly int[] _bySource = new int[SourceSlots];
        private int _contactCount;
        private int _pendingCount;

        public readonly int TicksPerSecond;
        public float HalfLifeSeconds;
        public float MinConfidence;

        public int ReportsReceived { get; private set; }
        public int ReportsDelivered { get; private set; }
        public int ContactsMerged { get; private set; }
        public int ContactsExpired { get; private set; }
        public int DroppedOverflow { get; private set; }
        public long EarliestDeliveryTick { get; private set; }
        public long LastDeliveryTick { get; private set; }

        public TeamBlackboard(int ticksPerSecond = 128,
            float halfLifeSeconds = 8f, float minConfidence = 0.08f)
        {
            TicksPerSecond = ticksPerSecond > 0 ? ticksPerSecond : 128;
            HalfLifeSeconds = halfLifeSeconds > 0f ? halfLifeSeconds : 8f;
            MinConfidence = minConfidence;
            EarliestDeliveryTick = -1;
            LastDeliveryTick = -1;
        }

        public int ContactCount { get { return _contactCount; } }
        public int PendingCount { get { return _pendingCount; } }
        public int SourceCount(ContactSource source)
        {
            int i = (int)source;
            return i >= 0 && i < SourceSlots ? _bySource[i] : 0;
        }

        public EnemyContact GetContact(int index)
        {
            return index >= 0 && index < _contactCount
                ? _contacts[index] : new EnemyContact();
        }

        public void Clear()
        {
            _contactCount = 0;
            _pendingCount = 0;
            ReportsReceived = 0;
            ReportsDelivered = 0;
            ContactsMerged = 0;
            ContactsExpired = 0;
            DroppedOverflow = 0;
            EarliestDeliveryTick = -1;
            LastDeliveryTick = -1;
            for (int i = 0; i < SourceSlots; i++) _bySource[i] = 0;
        }

        /// <summary>Queue a report for delivery at deliverTick (usually
        /// contact.Tick + comm delay ticks). A full queue drops its
        /// lowest-confidence pending report, never blocks the caller.</summary>
        public void Report(EnemyContact contact, long deliverTick)
        {
            ReportsReceived++;
            int s = (int)contact.Source;
            if (s >= 0 && s < SourceSlots) _bySource[s]++;
            if (_pendingCount >= PendingCapacity)
            {
                int worst = 0;
                for (int i = 1; i < _pendingCount; i++)
                    if (_pending[i].Contact.Confidence <
                        _pending[worst].Contact.Confidence) worst = i;
                if (contact.Confidence <= _pending[worst].Contact.Confidence)
                {
                    DroppedOverflow++;
                    return;
                }
                RemovePending(worst);
                DroppedOverflow++;
            }
            _pending[_pendingCount].Contact = contact;
            _pending[_pendingCount].DeliverTick =
                deliverTick < contact.Tick ? contact.Tick : deliverTick;
            _pendingCount++;
        }

        /// <summary>Convenience: comm delay in seconds from a preset.</summary>
        public void Report(EnemyContact contact, float commDelaySeconds)
        {
            long delay = (long)Mathf.Round(
                Mathf.Max(0f, commDelaySeconds) * TicksPerSecond);
            Report(contact, contact.Tick + delay);
        }

        /// <summary>Deliver due reports, expire decayed contacts. Call
        /// once per sim tick (cheap: bounded 32+32 scan, no allocation).</summary>
        public void Tick(long tick)
        {
            for (int i = _pendingCount - 1; i >= 0; i--)
            {
                if (_pending[i].DeliverTick > tick) continue;
                EnemyContact contact = _pending[i].Contact;
                RemovePending(i);
                Insert(contact, tick);
                ReportsDelivered++;
                if (EarliestDeliveryTick < 0) EarliestDeliveryTick = tick;
                LastDeliveryTick = tick;
            }
            for (int i = _contactCount - 1; i >= 0; i--)
            {
                if (ConfidenceAt(_contacts[i], tick) >= MinConfidence) continue;
                RemoveContact(i);
                ContactsExpired++;
            }
        }

        public float ConfidenceAt(EnemyContact contact, long tick)
        {
            if (tick <= contact.Tick) return contact.Confidence;
            float age = (tick - contact.Tick) / (float)TicksPerSecond;
            return contact.Confidence *
                   Mathf.Pow(0.5f, age / HalfLifeSeconds);
        }

        /// <summary>Where the contact probably is now: snapshot plus
        /// estimated velocity, with extrapolation capped so an 8-second
        /// old sprint snapshot does not predict through two walls.</summary>
        public Vector3 PredictedPosition(EnemyContact contact, long tick,
            float maxExtrapolateSeconds = 2f)
        {
            float age = Mathf.Clamp(
                (tick - contact.Tick) / (float)TicksPerSecond,
                0f, maxExtrapolateSeconds);
            return contact.Position + contact.EstimatedVelocity * age;
        }

        public bool TryGetBest(long tick, out EnemyContact contact,
            out float confidence)
        {
            contact = new EnemyContact();
            confidence = 0f;
            bool found = false;
            for (int i = 0; i < _contactCount; i++)
            {
                float c = ConfidenceAt(_contacts[i], tick);
                if (c < MinConfidence || c <= confidence) continue;
                confidence = c;
                contact = _contacts[i];
                found = true;
            }
            return found;
        }

        /// <summary>How many separate enemies the evidence suggests:
        /// greedy spatial clustering of live contacts (strongest first
        /// would need a sort; insertion order plus the radius is enough
        /// for a rotation call and stays allocation-free).</summary>
        public int CountIndependent(long tick, float radiusMetres,
            float minConfidence = -1f)
        {
            float floor = minConfidence >= 0f ? minConfidence : MinConfidence;
            float radius2 = radiusMetres * radiusMetres;
            for (int i = 0; i < _contactCount; i++) _claimed[i] = false;
            int clusters = 0;
            for (int i = 0; i < _contactCount; i++)
            {
                if (_claimed[i] ||
                    ConfidenceAt(_contacts[i], tick) < floor) continue;
                clusters++;
                _claimed[i] = true;
                for (int j = i + 1; j < _contactCount; j++)
                {
                    if (_claimed[j]) continue;
                    Vector3 d = _contacts[j].Position - _contacts[i].Position;
                    d.y = 0f;
                    if (d.sqrMagnitude <= radius2) _claimed[j] = true;
                }
            }
            return clusters;
        }

        /// <summary>Live independent contacts within radius of a place
        /// (site pressure for rotation/retake calls).</summary>
        public int CountNear(Vector3 position, float radiusMetres, long tick)
        {
            float radius2 = radiusMetres * radiusMetres;
            int count = 0;
            for (int i = 0; i < _contactCount; i++)
            {
                if (ConfidenceAt(_contacts[i], tick) < MinConfidence) continue;
                Vector3 d = _contacts[i].Position - position;
                d.y = 0f;
                if (d.sqrMagnitude <= radius2) count++;
            }
            return count;
        }

        public float BestConfidenceNear(Vector3 position, float radiusMetres,
            long tick)
        {
            float radius2 = radiusMetres * radiusMetres;
            float best = 0f;
            for (int i = 0; i < _contactCount; i++)
            {
                Vector3 d = _contacts[i].Position - position;
                d.y = 0f;
                if (d.sqrMagnitude > radius2) continue;
                float c = ConfidenceAt(_contacts[i], tick);
                if (c > best) best = c;
            }
            return best;
        }

        private void Insert(EnemyContact contact, long tick)
        {
            // Same reporter, same source, same place, within a second:
            // that is one callout being refreshed, not a second enemy.
            for (int i = 0; i < _contactCount; i++)
            {
                EnemyContact old = _contacts[i];
                if (old.ReporterSlot != contact.ReporterSlot ||
                    old.Source != contact.Source) continue;
                if (contact.Tick - old.Tick > TicksPerSecond) continue;
                Vector3 d = contact.Position - old.Position;
                d.y = 0f;
                if (d.sqrMagnitude > 9f) continue;
                _contacts[i] = contact;
                ContactsMerged++;
                return;
            }
            if (_contactCount >= ContactCapacity)
            {
                int worst = 0;
                float worstConfidence = ConfidenceAt(_contacts[0], tick);
                for (int i = 1; i < _contactCount; i++)
                {
                    float c = ConfidenceAt(_contacts[i], tick);
                    if (c < worstConfidence) { worst = i; worstConfidence = c; }
                }
                if (ConfidenceAt(contact, tick) <= worstConfidence)
                {
                    DroppedOverflow++;
                    return;
                }
                RemoveContact(worst);
                DroppedOverflow++;
            }
            _contacts[_contactCount++] = contact;
        }

        private void RemoveContact(int index)
        {
            _contactCount--;
            if (index != _contactCount) _contacts[index] = _contacts[_contactCount];
        }

        private void RemovePending(int index)
        {
            _pendingCount--;
            if (index != _pendingCount) _pending[index] = _pending[_pendingCount];
        }
    }
}
