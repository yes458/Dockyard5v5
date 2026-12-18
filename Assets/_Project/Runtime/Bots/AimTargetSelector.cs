using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>Patch v2 aim parts. Heights are authored-humanoid
    /// metres (2.00 m figure) and are always multiplied by the
    /// target's CURRENT height scale (ActorScale(capsule height),
    /// through the crouch transition), never a standing constant.</summary>
    public enum AimBodyPart
    {
        Head = 0,
        Chest = 1,
        Abdomen = 2,
        Pelvis = 3,
        Legs = 4
    }

    /// <summary>Which parts a perception snapshot actually saw.
    /// None means "caller supplied no mask" (legacy callers); combat
    /// treats that as All so old call sites keep working, while the
    /// real sensors always write a real mask. A part bit is only set
    /// from a snapshot ray, never from the live body at fire time.</summary>
    [Flags]
    public enum AimPartVisibility
    {
        None = 0,
        Head = 1 << 0,
        Chest = 1 << 1,
        Abdomen = 1 << 2,
        Pelvis = 1 << 3,
        Legs = 1 << 4,
        All = Head | Chest | Abdomen | Pelvis | Legs
    }

    public enum AimMissReason
    {
        Unknown = 0,
        AimOrSpreadError = 1, // ray passed the body, nothing in the way
        BlockedByWorld = 2,   // geometry nearer than any body
        OutOfRange = 3
    }

    /// <summary>
    /// Patch v2 aim instrumentation. Plain int counters: recording a
    /// shot/hit/miss is a few increments, no allocation, no strings,
    /// so it stays on in batch runs and in game. Batch code reads a
    /// snapshot via <see cref="Snapshot"/> / the rate properties and
    /// calls <see cref="Reset"/> between runs. Settlement code (the
    /// only place that knows hit/miss) records outcomes; combat
    /// records the part it intended. Nothing here feeds back into AI
    /// decisions, so the fairness boundary is untouched.
    /// </summary>
    public static class AimDiagnostics
    {
        public const int PartCount = 5;
        public const int ZoneCount = 3; // HitZone Head/Body/Legs
        public const int MissReasonCount = 4;

        private static readonly int[] Aimed = new int[PartCount];
        private static readonly int[] HitZones = new int[ZoneCount];
        private static readonly int[] Misses = new int[MissReasonCount];

        public static int Shots { get; private set; }
        public static int Hits { get; private set; }
        public static int HeadHits { get { return HitZones[0]; } }

        public static void Reset()
        {
            Array.Clear(Aimed, 0, Aimed.Length);
            Array.Clear(HitZones, 0, HitZones.Length);
            Array.Clear(Misses, 0, Misses.Length);
            Shots = 0;
            Hits = 0;
        }

        public static void RecordAim(AimBodyPart part)
        {
            Shots++;
            int i = (int)part;
            if (i >= 0 && i < PartCount) Aimed[i]++;
        }

        public static void RecordHit(HitZone zone)
        {
            Hits++;
            int i = (int)zone;
            if (i >= 0 && i < ZoneCount) HitZones[i]++;
        }

        public static void RecordMiss(AimMissReason reason)
        {
            int i = (int)reason;
            if (i >= 0 && i < MissReasonCount) Misses[i]++;
        }

        public static int AimedAt(AimBodyPart part)
        {
            int i = (int)part;
            return i >= 0 && i < PartCount ? Aimed[i] : 0;
        }

        public static int HitsIn(HitZone zone)
        {
            int i = (int)zone;
            return i >= 0 && i < ZoneCount ? HitZones[i] : 0;
        }

        public static int MissesFor(AimMissReason reason)
        {
            int i = (int)reason;
            return i >= 0 && i < MissReasonCount ? Misses[i] : 0;
        }

        /// <summary>Head hits over all hits (the patch v2 band
        /// definition), 0 when nothing has hit yet.</summary>
        public static float HeadshotRate
        {
            get { return Hits > 0 ? HeadHits / (float)Hits : 0f; }
        }

        public static float HitRate
        {
            get { return Shots > 0 ? Hits / (float)Shots : 0f; }
        }

        public struct SnapshotData
        {
            public int Shots;
            public int Hits;
            public int HeadHits;
            public float HeadshotRate;
            public float HitRate;
            public int[] AimedByPart;
            public int[] HitsByZone;
            public int[] MissesByReason;
        }

        /// <summary>Copy for batch reporting (allocates; call it at
        /// run end, never per tick).</summary>
        public static SnapshotData Snapshot()
        {
            return new SnapshotData
            {
                Shots = Shots,
                Hits = Hits,
                HeadHits = HeadHits,
                HeadshotRate = HeadshotRate,
                HitRate = HitRate,
                AimedByPart = (int[])Aimed.Clone(),
                HitsByZone = (int[])HitZones.Clone(),
                MissesByReason = (int[])Misses.Clone()
            };
        }
    }

    /// <summary>
    /// Patch v2 aim-point selection. One intent draw per acquisition
    /// (never per shot): with probability HeadIntent the bot goes for
    /// the head, otherwise it picks an upper-body-biased part. The
    /// chosen part is then clamped to what the perception snapshot
    /// can actually see - head-only exposure aims at the head,
    /// legs-only at the legs - without re-drawing, so a target
    /// ducking behind cover does not reshuffle the bot's intent.
    /// </summary>
    public static class AimTargetSelector
    {
        /// <summary>Authored heights (2.00 m figure). Chest sits
        /// above the torso box centre (1.26) as upper-chest; the
        /// default upper-body centre is chest/abdomen between.</summary>
        public static float AuthoredHeight(AimBodyPart part)
        {
            switch (part)
            {
                case AimBodyPart.Head: return HumanoidHitboxes.HeadPosition.y; // 1.82
                case AimBodyPart.Chest: return 1.50f;
                case AimBodyPart.Abdomen: return 1.15f;
                case AimBodyPart.Pelvis: return 0.92f;
                default: return 0.45f; // Legs, leg-box centre
            }
        }

        public static AimPartVisibility Bit(AimBodyPart part)
        {
            return (AimPartVisibility)(1 << (int)part);
        }

        public static Vector3 Point(Vector3 root, float heightScale,
            AimBodyPart part)
        {
            float scale = heightScale > 0f ? heightScale : 1f;
            return new Vector3(root.x,
                root.y + AuthoredHeight(part) * scale, root.z);
        }

        /// <summary>All five sample points, in AimBodyPart order,
        /// at the target's current height scale. Sensors raycast
        /// these to build the visibility mask.</summary>
        public static void SamplePoints(Vector3 root, float heightScale,
            Vector3[] into)
        {
            for (int i = 0; i < AimDiagnostics.PartCount && i < into.Length; i++)
                into[i] = Point(root, heightScale, (AimBodyPart)i);
        }

        /// <summary>
        /// The one intent draw of an acquisition. headRoll and
        /// partRoll are two independent [0,1) draws supplied by the
        /// caller so RNG stream accounting stays in BotCombatState.
        /// Non-head weights slide from centre-mass (low intent =
        /// weaker bot aims lower) to upper-chest as head intent
        /// grows; that slide is what keeps Easy's accidental
        /// headshots inside its 5-8% band (see diagnosis report).
        /// </summary>
        public static AimBodyPart DrawIntent(float headIntent,
            float headRoll, float partRoll)
        {
            if (headRoll < Mathf.Clamp01(headIntent))
                return AimBodyPart.Head;
            float t = Mathf.Clamp01(headIntent / 0.36f);
            float chest = 0.30f + 0.35f * t;
            float abdomen = 0.40f - 0.15f * t;
            float pelvis = 0.20f - 0.13f * t;
            float r = Mathf.Clamp01(partRoll);
            if (r < chest) return AimBodyPart.Chest;
            if (r < chest + abdomen) return AimBodyPart.Abdomen;
            if (r < chest + abdomen + pelvis) return AimBodyPart.Pelvis;
            return AimBodyPart.Legs;
        }

        /// <summary>
        /// Clamp an intent part to the snapshot's visible mask: the
        /// intent itself when visible, else the visible part nearest
        /// it in height (head-only exposure therefore aims head,
        /// legs-only aims legs). None mask = legacy caller, intent
        /// passes through. Empty-but-real masks never reach here:
        /// no visible part means not visible at all.
        /// </summary>
        public static AimBodyPart ResolveVisible(AimBodyPart intent,
            AimPartVisibility visible)
        {
            if (visible == AimPartVisibility.None ||
                (visible & Bit(intent)) != 0)
                return intent;
            for (int d = 1; d < AimDiagnostics.PartCount; d++)
            {
                int up = (int)intent - d;   // toward the head
                if (up >= 0 && (visible & Bit((AimBodyPart)up)) != 0)
                    return (AimBodyPart)up;
                int down = (int)intent + d; // toward the legs
                if (down < AimDiagnostics.PartCount &&
                    (visible & Bit((AimBodyPart)down)) != 0)
                    return (AimBodyPart)down;
            }
            return intent;
        }

        /// <summary>True when any part is visible: the engagement
        /// gate. Seeing only legs is seeing the target.</summary>
        public static bool AnyVisible(AimPartVisibility visible)
        {
            return visible != AimPartVisibility.None;
        }

        /// <summary>
        /// Gaussian angular error, degrees, sigma per axis
        /// (Box-Muller on the caller's stream, two draws). Replaces
        /// the old uniform-disc noise: most shots cluster near the
        /// intended part, a tail wanders - the distribution the
        /// headshot bands were calibrated against.
        /// </summary>
        public static Vector2 GaussianDegrees(SeededRandom rng,
            float sigmaDegrees)
        {
            if (rng == null || sigmaDegrees <= 0f)
                return Vector2.zero;
            float u1 = Mathf.Max(1e-6f, rng.NextFloat());
            float u2 = rng.NextFloat();
            float r = Mathf.Sqrt(-2f * Mathf.Log(u1)) * sigmaDegrees;
            float a = u2 * Mathf.PI * 2f;
            return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        }

        /// <summary>
        /// Effective aim sigma for one moment: first-shot or
        /// tracking base, grown by target speed, distance past the
        /// 10 m calibration point and the shooter's own movement.
        /// All factors Estimated; the base sigmas are the preset's.
        /// </summary>
        public static float EffectiveSigmaDegrees(float baseSigma,
            float targetSpeed, float distanceMetres, float ownSpeed)
        {
            float sigma = Mathf.Max(0f, baseSigma);
            sigma *= 1f + 0.10f * Mathf.Max(0f, targetSpeed);
            if (distanceMetres > 10f)
                sigma *= Mathf.Pow(distanceMetres / 10f, 0.25f);
            sigma *= 1f + 0.25f * Mathf.Max(0f, ownSpeed);
            return sigma;
        }
    }
}
