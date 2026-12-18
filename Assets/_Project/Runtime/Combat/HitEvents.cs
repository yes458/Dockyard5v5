using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// One landed hit, everything about it decided in the tick it landed:
    /// which weapon, which zone, the real camera-to-surface distance, the
    /// staircase step that distance fell on, the whole-number damage and
    /// how armour split it, and what the target had left. The damage
    /// numbers, the debug panel and any later accumulation all read this
    /// one struct, so none of them can recompute a hit differently from
    /// the hit that actually happened.
    ///
    /// Captured around ApplyDamage, never after it alone: the bounds and
    /// distinct-head facts are read before, because a Damaged handler may
    /// move or reset the target inside that call, and the split and
    /// remainders come back from ApplyDamage itself rather than from
    /// looking at the target afterwards. A plain struct in a preallocated
    /// ring; WeaponName is the asset's own string, referenced, never
    /// built, so a hit allocates nothing.
    /// </summary>
    public struct HitEvent
    {
        /// <summary>Assigned by <see cref="HitEventBuffer.Add"/>, from 1,
        /// never reset.</summary>
        public long Sequence;
        /// <summary>Index into the weapon controller's weapon array.</summary>
        public int WeaponIndex;
        /// <summary>The asset's DisplayName, by reference.</summary>
        public string WeaponName;
        public HitZone Zone;
        /// <summary>Camera ray origin to the collision point, metres -
        /// the distance the damage was actually read at, not a range
        /// sign's nominal distance to a target's root.</summary>
        public float Distance;
        public Vector3 Point;
        /// <summary>Staircase step used, or -1 for the knife, whose
        /// damage is flat and has no step to report (both bounds 0).</summary>
        public int RangeIndex;
        /// <summary>Previous step's MaxDistance (0 on the first step):
        /// the step covers distances above this, up to
        /// <see cref="RangeMaxDistance"/> inclusive.</summary>
        public float RangeLowerExclusive;
        public float RangeMaxDistance;
        /// <summary>The weapon's whole-number damage, unscaled.</summary>
        public int Damage;
        public int ArmorDamage;
        public int HealthDamage;
        /// <summary>Target health after the hit, clamped at 0. Float
        /// because target health is (the tracking sphere sits on a
        /// million); the damage that moved it is int.</summary>
        public float RemainingHealth;
        public int RemainingArmor;
        public bool Killed;
        public bool Melee;
        /// <summary>The knife's heavy attack.</summary>
        public bool Heavy;
        /// <summary>A knife hit from behind, already doubled in
        /// Damage before armour. Never true on a gun.</summary>
        public bool Backstab;
        /// <summary>The bullet came through at least one wall layer:
        /// the same fact tagging reads, reported by the solver that
        /// traced the shot, never guessed by the panel.</summary>
        public bool ThroughWall;
        /// <summary>Layers passed before this hit (0 = direct).</summary>
        public int Penetrations;
        /// <summary>Damage fraction the layers left (1 = direct);
        /// Damage above is already scaled by it.</summary>
        public float DamageMultiplier;
        /// <summary>The target had a head zone and a body to miss it with,
        /// read before the damage landed. A real headshot is this and
        /// Zone == Head together; the clicking sphere is all head zone
        /// and is not one.</summary>
        public bool DistinctHead;
        /// <summary>Simulation time of the hit (Time.fixedTimeAsDouble),
        /// the 128 Hz tick it landed on.</summary>
        public double Time;
        /// <summary>Cone half-angle this shot was drawn from, degrees.</summary>
        public float SpreadDegrees;
        /// <summary>Shots already fired in the burst before this one.</summary>
        public int BurstIndex;
    }

    /// <summary>
    /// One gun shot, hit or miss, decided in the tick it fired: the cone
    /// it was drawn from taken apart, the offset actually drawn, the
    /// recoil the camera carried, where the ray ended and what zone it
    /// met (-1 for a wall or nothing). History's per-shot detail and the
    /// calibration wall both read this ring, so a recorded spray is the
    /// spray that happened, never a re-simulation. A plain struct; the
    /// name is the asset's own string by reference.
    /// </summary>
    public struct ShotEvent
    {
        public long Sequence;
        public int WeaponIndex;
        public string WeaponName;
        public int BurstIndex;
        public float BaseSpread;
        public float MovementSpread;
        public float SpraySpread;
        public float SpreadDegrees;
        public Vector2 SpreadOffset;
        public Vector2 RecoilOffset;
        public Vector3 Origin;
        public Vector3 Direction;
        public Vector3 Point;
        public bool HasHit;
        /// <summary>HitZone value, or -1 when no target was met.</summary>
        public int Zone;
        public float Distance;
        public bool Aiming;
        public double Time;
        /// <summary>Wall layers this shot passed, hit or miss.</summary>
        public int Penetrations;
        /// <summary>It reached a target through at least one layer.</summary>
        public bool ThroughWallHit;
    }

    /// <summary>The last shots in a fixed ring, the hit ring's shape.
    /// 256 deep, so a calibration poll once a frame cannot lose a spray
    /// to a slow frame.</summary>
    public sealed class ShotEventBuffer
    {
        public const int Capacity = 256;
        private readonly ShotEvent[] _events = new ShotEvent[Capacity];
        public long LatestSequence { get; private set; }

        public long Add(ShotEvent shot)
        {
            LatestSequence++;
            shot.Sequence = LatestSequence;
            _events[(int)((LatestSequence - 1) % Capacity)] = shot;
            return LatestSequence;
        }

        public bool TryGet(long sequence, out ShotEvent shot)
        {
            shot = default(ShotEvent);
            if (sequence < 1 || sequence > LatestSequence)
                return false;
            ShotEvent stored = _events[(int)((sequence - 1) % Capacity)];
            if (stored.Sequence != sequence)
                return false;
            shot = stored;
            return true;
        }
    }

    /// <summary>
    /// The last few hits, in a fixed ring, the same shape as the kill
    /// ring: the HUD polls once a frame and a slow frame can hold several
    /// 128 Hz ticks, so a single "last hit" field would drop hits. 64
    /// deep is far past any frame this game renders; older than that,
    /// TryGet simply says no. Sequences are long and never reset, so a
    /// poller can never mistake a new mode's first hit for one it already
    /// showed.
    /// </summary>
    public sealed class HitEventBuffer
    {
        public const int Capacity = 64;

        private readonly HitEvent[] _events = new HitEvent[Capacity];

        /// <summary>Sequence of the newest hit, 0 before the first.</summary>
        public long LatestSequence { get; private set; }

        /// <summary>Store a hit, assigning its sequence.
        /// <returns>The sequence assigned.</returns></summary>
        public long Add(HitEvent hit)
        {
            LatestSequence++;
            hit.Sequence = LatestSequence;
            _events[(int)((LatestSequence - 1) % Capacity)] = hit;
            return LatestSequence;
        }

        public bool TryGet(long sequence, out HitEvent hit)
        {
            hit = default(HitEvent);
            if (sequence < 1 || sequence > LatestSequence)
                return false;
            HitEvent stored = _events[(int)((sequence - 1) % Capacity)];
            if (stored.Sequence != sequence)
                return false; // overwritten by a newer lap of the ring
            hit = stored;
            return true;
        }
    }
}
