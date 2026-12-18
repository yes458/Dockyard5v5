using System.Collections.Generic;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>One surface a bullet met: where it entered, where it
    /// left (or would have), what it was made of, how thick the shot
    /// found it, and whether it passed. Decal kind/scale are decided
    /// here from the weapon tier and thickness, so presentation
    /// never re-judges a wall.</summary>
    public struct PenetrationSegment
    {
        public Vector3 EntryPoint;
        public Vector3 EntryNormal;
        /// <summary>Real exit face when the reverse ray found one;
        /// the projected exit (entry + direction * thickness) when
        /// it did not. HasExit says which.</summary>
        public Vector3 ExitPoint;
        public Vector3 ExitNormal;
        public bool HasExit;
        public PenetrationMaterialClass MaterialClass;
        public float Thickness;
        public float Ceiling;
        /// <summary>Damage fraction this layer kept; 0 when stopped.</summary>
        public float Retention;
        public bool Penetrated;
        public PenetrationDecalKind DecalKind;
        public float DecalScale;
        public float DecalProfileScale;
        public Color ExitColor;
    }

    /// <summary>One player/target a bullet reached, with the damage
    /// multiplier the layers before it left and whether any layer
    /// was passed at all. Collider hits carry their Hitbox;
    /// Analytic hits are the human's code-tested body, which has no
    /// collider to carry.</summary>
    public struct PenetrationActorHit
    {
        public Collider Collider;
        public Hitbox Hitbox;
        public bool Analytic;
        public HitZone Zone;
        public Vector3 Point;
        /// <summary>Total travel from the shot origin, metres: the
        /// distance the damage staircase is read at.</summary>
        public float Distance;
        public float DamageMultiplier;
        public int Penetrations;
        public bool ThroughWall;
    }

    /// <summary>
    /// One shot's whole path, in preallocated arrays a caller owns
    /// and reuses: every surface met in order, every actor reached,
    /// where the bullet finally stopped. The solver fills it; the
    /// caller presents decals/particles/tracer from it and applies
    /// damage per actor hit. Nothing here allocates after
    /// construction, so a spray reuses the same trace.
    /// </summary>
    public sealed class PenetrationTrace
    {
        public const int MaxSegments = 16;
        public const int MaxActorHits = 8;

        public readonly PenetrationSegment[] Segments =
            new PenetrationSegment[MaxSegments];
        public readonly PenetrationActorHit[] ActorHits =
            new PenetrationActorHit[MaxActorHits];
        public int SegmentCount;
        public int ActorHitCount;
        /// <summary>Layers actually passed.</summary>
        public int PenetrationCount;
        /// <summary>Where the bullet stopped: a surface entry, an
        /// actor, or the end of its range. The tracer runs muzzle
        /// to here in one unbroken segment, through walls included.</summary>
        public Vector3 EndPoint;
        public bool StoppedBySurface;
        /// <summary>Fail-closed stop: the iteration/overlap budget
        /// ran out in pathological clutter, so the bullet stopped
        /// instead of guessing past geometry it could not enumerate
        /// (review P0, 2026-12-18). Normal shots never set this.</summary>
        public bool OverflowStopped;
        /// <summary>Running multiplier after the last layer passed
        /// (1 for a direct shot).</summary>
        public float FinalMultiplier = 1f;

        public void Reset()
        {
            SegmentCount = 0;
            ActorHitCount = 0;
            PenetrationCount = 0;
            EndPoint = Vector3.zero;
            StoppedBySurface = false;
            OverflowStopped = false;
            FinalMultiplier = 1f;
        }
    }

    /// <summary>
    /// The hitscan loop every shooter shares - player, match bots,
    /// training bots: same weapon data, same config, same rules, so
    /// a wall that stops the player's Vandal stops a bot's.
    ///
    /// Each iteration casts ONE Physics.Raycast from the current
    /// cursor: PhysX returns the true closest hit, so no
    /// RaycastNonAlloc buffer can silently truncate the near wall
    /// away in clutter (review P0, 2026-12-18 - a full NonAlloc
    /// buffer drops hits in BVH order, not distance order, and
    /// sorting cannot recover them). Hits the bullet must ignore -
    /// the shooter's own root, the layer just exited, a team-mate's
    /// hitbox while friendly fire is off - are stepped over by
    /// advancing the cursor just past their entry face (a ray
    /// starting inside a convex collider does not re-hit it), which
    /// costs no layer and no retention. An analytic body candidate
    /// (the human, who has no shootable collider) competes on
    /// distance with the collider hits. A
    /// surface's thickness is measured by a reverse ray against the
    /// same collider only - collider.Raycast, box/convex span, never
    /// per-triangle - or charged at its authored fixed thickness;
    /// the ray resumes ExitOffset past the exit and the retention
    /// multiplies in. Spawn barriers and untagged geometry are
    /// impenetrable; a PenetrationSurface component wins over the
    /// SurfaceTag profile fallback field for field.
    ///
    /// Overlapping/adjacent Measured colliders of one material are
    /// ONE layer charged at their combined span (review P0): a wall
    /// authored as two boxes seam-to-seam, or offset so the resume
    /// point lands inside the second box, must not eat two layers
    /// or let the overlap span through free. The resume point is
    /// probed with a small OverlapSphere; a Measured solid still
    /// containing it extends the layer (same material) or starts
    /// the next (different material, charged from the cursor -
    /// the overlap already paid the first material). Fixed-thickness
    /// solids are exempt from the inside probe: their thin-wall
    /// fiction (container shell) is charged once at entry and the
    /// resume point legitimately sits inside the solid box.
    ///
    /// Hot path: preallocated buffers, a collider-to-resolution
    /// cache dictionary (GetComponent only on a collider's first
    /// ever hit), no LINQ, no strings, no allocation. The cache is
    /// keyed by instance id and verified against the stored
    /// collider, so a destroyed collider's recycled id re-resolves
    /// instead of inheriting a dead wall's identity.
    /// </summary>
    public static class PenetrationSolver
    {
        /// <summary>skipTeam value: no actor is skipped for team
        /// (friendly fire on, or no teams here).</summary>
        public const int SkipTeamNone = -1;
        /// <summary>skipTeam value: every actor hitbox is skipped
        /// (map line evaluation - bodies are not map geometry and
        /// must neither block nor inform the line).</summary>
        public const int SkipTeamAll = -2;
        /// <summary>Entry-to-previous-exit gap still counted as one
        /// seamed wall when the material matches, metres. The
        /// resume offset alone accounts for ~0.01 of it.</summary>
        private const float MergeGapMetres = 0.04f;
        private static readonly Collider[] OverlapBuffer =
            new Collider[16];

        private sealed class CacheEntry
        {
            public Collider Collider;
            public PenetrationSurface Surface;
            public Hitbox Hitbox;
            public MatchActorTag ActorTag;
            public SurfaceTag Tag;
            public bool IsBarrier;
            public SurfaceProfile Profile;
            public PenetrationConfig ProfileConfig;
        }

        private static readonly Dictionary<int, CacheEntry> Cache =
            new Dictionary<int, CacheEntry>();

        /// <summary>Drop every cached resolution. Scene teardown
        /// does not require it (entries verify their collider), but
        /// a map rebuild that re-annotates live colliders does.</summary>
        public static void ClearCache()
        {
            Cache.Clear();
        }

        public static int CachedColliderCount
        {
            get { return Cache.Count; }
        }

        private static CacheEntry Resolve(Collider collider)
        {
            int id = collider.GetInstanceID();
            CacheEntry entry;
            if (Cache.TryGetValue(id, out entry) &&
                entry.Collider == collider)
                return entry;
            entry = new CacheEntry
            {
                Collider = collider,
                Surface = collider.GetComponent<PenetrationSurface>(),
                Hitbox = collider.GetComponent<Hitbox>(),
                ActorTag = collider
                    .GetComponentInParent<MatchActorTag>(),
                Tag = collider.GetComponent<SurfaceTag>(),
                IsBarrier = collider.GetComponent<BarrierVolume>() != null
            };
            if (entry.Surface == null && collider.transform.parent != null)
                entry.Surface = collider.GetComponentInParent<
                    PenetrationSurface>();
            Cache[id] = entry;
            return entry;
        }

        /// <summary>
        /// Trace one bullet. Direction must be normalized; range is
        /// the weapon's. ignoreRoot excludes the shooter's own
        /// colliders (a bot never shoots itself). analyticDistance
        /// is a code-tested body's entry distance from the origin
        /// (float.MaxValue for none) with its zone; it is settled
        /// in distance order against the collider hits, including
        /// inside a penetrated layer. The trace is the caller's to
        /// present and apply; this method decides no damage number
        /// beyond the multiplier each actor hit carries.
        /// </summary>
        public static void Trace(PenetrationTrace trace, Vector3 origin,
            Vector3 direction, float range, WeaponData weapon,
            PenetrationConfig config, Transform ignoreRoot,
            float analyticDistance, HitZone analyticZone)
        {
            Trace(trace, origin, direction, range, weapon, config,
                ignoreRoot, analyticDistance, analyticZone,
                SkipTeamNone);
        }

        /// <summary>skipTeam: (int)MatchTeam whose hitboxes the
        /// bullet steps over at no layer/retention cost (friendly
        /// fire off - a team-mate neither eats the layer budget nor
        /// stops the shot, review P0), SkipTeamAll for map-line
        /// evaluation, SkipTeamNone otherwise. The damage gate
        /// still refuses friendly damage; this only stops the body
        /// from acting as a wall the rules say is not there.</summary>
        public static void Trace(PenetrationTrace trace, Vector3 origin,
            Vector3 direction, float range, WeaponData weapon,
            PenetrationConfig config, Transform ignoreRoot,
            float analyticDistance, HitZone analyticZone, int skipTeam)
        {
            trace.Reset();
            if (config == null)
                config = PenetrationConfig.Current;
            PenetrationTier tier = weapon != null
                ? weapon.PenetrationTier : PenetrationTier.None;
            float exitOffset = Mathf.Max(0.001f, config.ExitOffset);
            float traveled = 0f;
            float multiplier = 1f;
            int penetrations = 0;
            bool analyticUsed = false;
            Collider lastExited = null;
            trace.EndPoint = origin + direction * range;
            // Interval-merge state for the last penetrated layer.
            bool mergeValid = false;
            float lastEntryAlong = 0f;
            float lastChargedExitAlong = 0f;
            float lastChargedThickness = 0f;
            float lastLayerMultiplier = 1f;
            int lastSegmentIndex = -1;
            PenetrationMaterialClass lastMaterial =
                PenetrationMaterialClass.Impenetrable;

            bool budgetSpent = true;
            for (int iteration = 0; iteration < 96; iteration++)
            {
                float remaining = range - traveled;
                if (remaining <= 0f)
                {
                    budgetSpent = false;
                    break;
                }
                Vector3 cursor = origin + direction * traveled;
                RaycastHit surfaceHit;
                bool hasHit = Physics.Raycast(cursor, direction,
                    out surfaceHit, remaining, GameLayers.WorldMask,
                    QueryTriggerInteraction.Ignore);
                float colliderAlong = hasHit
                    ? traveled + surfaceHit.distance : float.MaxValue;

                // The analytic body, in distance order. No lower
                // bound (Opus P1-1): a body hugging the far side
                // of a penetrated wall has its entry inside the
                // wall or within the exit offset, so traveled has
                // already jumped past it - record it at the exit
                // with the current multiplier instead of flying
                // through the person. A stopping wall still
                // returns before this can leak through it.
                if (!analyticUsed && analyticDistance >= 0f &&
                    analyticDistance <= range &&
                    (analyticDistance < traveled ||
                        analyticDistance < colliderAlong))
                {
                    analyticUsed = true;
                    float recordAlong = Mathf.Max(analyticDistance,
                        traveled - exitOffset);
                    RecordActor(trace, null, null, true, analyticZone,
                        origin + direction * recordAlong,
                        recordAlong, multiplier, penetrations);
                    if (config.StopsAtPlayer)
                    {
                        trace.EndPoint =
                            origin + direction * recordAlong;
                        Finish(trace, penetrations, multiplier);
                        return;
                    }
                    mergeValid = false;
                    traveled = Mathf.Max(traveled,
                        analyticDistance + exitOffset);
                    continue;
                }

                if (!hasHit)
                {
                    budgetSpent = false;
                    break; // flew the whole range
                }
                float entryAlong = colliderAlong;
                CacheEntry entry = Resolve(surfaceHit.collider);
                // Opus P1-2: the point-blank exemption belongs to
                // the shooter's own body only. A wall (or enemy)
                // 5 mm from the muzzle is a real hit, not a free
                // pass through the first surface.
                bool ownBody = ignoreRoot != null &&
                    surfaceHit.collider.transform
                        .IsChildOf(ignoreRoot);
                float minimum = iteration == 0 ? 0.01f : 0.001f;
                bool skip = (ownBody &&
                        surfaceHit.distance < minimum) ||
                    (surfaceHit.collider == lastExited &&
                        surfaceHit.distance < 0.02f) ||
                    ownBody ||
                    IsSkippedActor(entry, skipTeam);
                if (skip)
                {
                    // Step just past the entry face; a ray starting
                    // inside a convex collider does not re-hit it.
                    // No layer, no retention, no segment.
                    float next = entryAlong + 0.005f;
                    traveled = next > traveled + 0.002f
                        ? next : traveled + 0.002f;
                    continue;
                }

                // An actor collider: stops the bullet, or is passed
                // at no retention cost when StopsAtPlayer is off.
                if (entry.Hitbox != null && entry.Hitbox.Target != null)
                {
                    RecordActor(trace, surfaceHit.collider, entry.Hitbox,
                        false, entry.Hitbox.Zone, surfaceHit.point,
                        entryAlong, multiplier, penetrations);
                    if (config.StopsAtPlayer)
                    {
                        trace.EndPoint = surfaceHit.point;
                        Finish(trace, penetrations, multiplier);
                        return;
                    }
                    float bodyExit;
                    Vector3 exitPoint;
                    Vector3 exitNormal;
                    bool hasExit = MeasureExit(surfaceHit.collider,
                        surfaceHit.point, direction, 1f,
                        out exitPoint, out exitNormal, out bodyExit);
                    float resume = hasExit
                        ? entryAlong + bodyExit + exitOffset
                        : entryAlong + 0.4f;
                    lastExited = surfaceHit.collider;
                    mergeValid = false;
                    traveled = resume;
                    continue;
                }

                // A surface: identity, thickness, verdict.
                PenetrationMaterialClass material;
                bool penetrable;
                PenetrationThicknessMode mode;
                float fixedThickness;
                SurfaceProfile profile;
                ResolveSurface(entry, config, out material,
                    out penetrable, out mode, out fixedThickness,
                    out profile);
                float ceiling = config.MaxThickness(material, tier);
                float thickness;
                Vector3 segExit;
                Vector3 segExitNormal;
                bool segHasExit;
                float resumeAlong;
                if (mode == PenetrationThicknessMode.Fixed)
                {
                    thickness = Mathf.Max(0f, fixedThickness);
                    float measured;
                    segHasExit = MeasureExit(surfaceHit.collider,
                        surfaceHit.point, direction,
                        Mathf.Max(thickness,
                            config.FixedExitProbeDistance),
                        out segExit, out segExitNormal, out measured);
                    if (!segHasExit)
                    {
                        segExit = surfaceHit.point +
                            direction * thickness;
                        segExitNormal = direction;
                    }
                    resumeAlong = entryAlong + thickness + exitOffset;
                }
                else
                {
                    float probe = ceiling > 0f
                        ? ceiling * config.CraterThicknessRatio + 0.5f
                        : 0.5f;
                    float measured;
                    segHasExit = MeasureExit(surfaceHit.collider,
                        surfaceHit.point, direction, probe,
                        out segExit, out segExitNormal, out measured);
                    thickness = segHasExit ? measured : probe;
                    if (!segHasExit)
                    {
                        segExit = surfaceHit.point +
                            direction * thickness;
                        segExitNormal = direction;
                    }
                    resumeAlong = entryAlong + thickness + exitOffset;
                }
                // A back face first (origin inside the solid, or a
                // grazing exit side) is never a clean entry.
                bool backFace = Vector3.Dot(surfaceHit.normal,
                    direction) > 0.5f;
                // Seamed second box of the same Measured material:
                // one layer at the combined span.
                bool merge = mergeValid &&
                    mode == PenetrationThicknessMode.Measured &&
                    material == lastMaterial &&
                    entryAlong - lastChargedExitAlong <=
                        MergeGapMetres &&
                    entryAlong >= lastChargedExitAlong - 0.001f;
                // Merged charge is material summed; an air seam
                // between the boxes is not wall.
                float chargedThickness = merge
                    ? lastChargedThickness + thickness
                    : thickness;
                bool canPass = penetrable && !backFace &&
                    (merge || penetrations < config.MaxPenetrations) &&
                    (merge || trace.SegmentCount <
                        PenetrationTrace.MaxSegments) &&
                    PenetrationLogic.CanPass(config, tier, material,
                        chargedThickness);
                if (merge && !canPass && penetrable && !backFace)
                {
                    // Combined span over the ceiling: the bullet
                    // never really left the first box. Amend that
                    // segment to the crater it always was.
                    AmendSegmentStopped(trace, lastSegmentIndex,
                        config, tier, material, chargedThickness);
                    if (lastLayerMultiplier > 0f)
                        multiplier /= lastLayerMultiplier;
                    penetrations--;
                    trace.EndPoint = origin + direction * lastEntryAlong;
                    trace.StoppedBySurface = true;
                    Finish(trace, penetrations, multiplier);
                    return;
                }
                float decalScale;
                PenetrationDecalKind decalKind = PenetrationLogic.DecalFor(
                    config, tier, material, chargedThickness, canPass,
                    out decalScale);
                float retention = canPass
                    ? PenetrationLogic.Retention(config,
                        chargedThickness, ceiling)
                    : 0f;
                if (merge && canPass)
                {
                    float layerMultiplier =
                        PenetrationLogic.LayerMultiplier(config, weapon,
                            chargedThickness, ceiling);
                    if (lastLayerMultiplier > 0f)
                        multiplier = multiplier / lastLayerMultiplier *
                            layerMultiplier;
                    lastLayerMultiplier = layerMultiplier;
                    lastChargedExitAlong = entryAlong + thickness;
                    lastChargedThickness = chargedThickness;
                    if (lastSegmentIndex >= 0)
                    {
                        PenetrationSegment amended =
                            trace.Segments[lastSegmentIndex];
                        amended.Thickness = chargedThickness;
                        amended.Retention = retention;
                        amended.ExitPoint = segExit;
                        amended.ExitNormal = segExitNormal;
                        amended.HasExit = segHasExit;
                        amended.DecalKind = decalKind;
                        amended.DecalScale = decalScale;
                        trace.Segments[lastSegmentIndex] = amended;
                    }
                }
                else
                {
                    if (trace.SegmentCount <
                            PenetrationTrace.MaxSegments)
                    {
                        trace.Segments[trace.SegmentCount++] =
                            new PenetrationSegment
                            {
                                EntryPoint = surfaceHit.point,
                                EntryNormal = surfaceHit.normal,
                                ExitPoint = segExit,
                                ExitNormal = segExitNormal,
                                HasExit = segHasExit,
                                MaterialClass = material,
                                Thickness = thickness,
                                Ceiling = ceiling,
                                Retention = retention,
                                Penetrated = canPass,
                                DecalKind = decalKind,
                                DecalScale = decalScale,
                                DecalProfileScale = profile != null
                                    ? profile.DecalScale : 1f,
                                ExitColor = profile != null
                                    ? profile.ExitParticleColor
                                    : new Color(0.75f, 0.72f, 0.68f)
                            };
                    }
                    if (!canPass)
                    {
                        trace.EndPoint = surfaceHit.point;
                        trace.StoppedBySurface = true;
                        Finish(trace, penetrations, multiplier);
                        return;
                    }
                    lastLayerMultiplier =
                        PenetrationLogic.LayerMultiplier(config, weapon,
                            thickness, ceiling);
                    multiplier *= lastLayerMultiplier;
                    penetrations++;
                    mergeValid =
                        mode == PenetrationThicknessMode.Measured;
                    lastEntryAlong = entryAlong;
                    lastChargedExitAlong = entryAlong + thickness;
                    lastChargedThickness = thickness;
                    lastMaterial = material;
                    lastSegmentIndex = trace.SegmentCount - 1;
                }
                lastExited = surfaceHit.collider;

                // Inside-overlap extension: the resume point may
                // still sit inside another Measured solid (offset
                // overlapping boxes). Extend/charge it instead of
                // letting that span through free.
                for (int ext = 0; ext < 4; ext++)
                {
                    Vector3 resumePoint = origin + direction * resumeAlong;
                    int overlapCount = Physics.OverlapSphereNonAlloc(
                        resumePoint, 0.003f, OverlapBuffer,
                        GameLayers.WorldMask,
                        QueryTriggerInteraction.Ignore);
                    if (overlapCount >= OverlapBuffer.Length)
                    {
                        trace.OverflowStopped = true;
                        trace.EndPoint = origin + direction *
                            lastChargedExitAlong;
                        trace.StoppedBySurface = true;
                        Finish(trace, penetrations, multiplier);
                        return;
                    }
                    Collider candidate = null;
                    PenetrationMaterialClass candMaterial =
                        PenetrationMaterialClass.Impenetrable;
                    bool candPenetrable = false;
                    for (int i = 0; i < overlapCount; i++)
                    {
                        Collider other = OverlapBuffer[i];
                        if (other == null || other == lastExited)
                            continue;
                        if (ignoreRoot != null &&
                            other.transform.IsChildOf(ignoreRoot))
                            continue;
                        // Must actually contain the resume point,
                        // not merely pass within the probe radius.
                        if ((other.ClosestPoint(resumePoint) -
                                resumePoint).sqrMagnitude > 0.000001f)
                            continue;
                        CacheEntry otherEntry = Resolve(other);
                        if (otherEntry.Hitbox != null)
                            continue; // bodies are not wall span
                        PenetrationThicknessMode candMode;
                        float candFixed;
                        SurfaceProfile candProfile;
                        ResolveSurface(otherEntry, config,
                            out candMaterial, out candPenetrable,
                            out candMode, out candFixed,
                            out candProfile);
                        if (candMode ==
                                PenetrationThicknessMode.Fixed)
                            continue; // thin-wall fiction, see class
                        candidate = other;
                        break;
                    }
                    if (candidate == null)
                        break;
                    float candCeiling = config.MaxThickness(
                        candMaterial, tier);
                    if (!candPenetrable)
                    {
                        trace.EndPoint = origin + direction *
                            lastChargedExitAlong;
                        trace.StoppedBySurface = true;
                        Finish(trace, penetrations, multiplier);
                        return;
                    }
                    float probe = candCeiling > 0f
                        ? candCeiling * config.CraterThicknessRatio +
                            0.5f
                        : 0.5f;
                    Vector3 candExit;
                    Vector3 candExitNormal;
                    float span;
                    bool candHasExit = MeasureExit(candidate,
                        resumePoint, direction, probe,
                        out candExit, out candExitNormal, out span);
                    if (!candHasExit)
                        span = probe;
                    float candExitAlong = resumeAlong + span;
                    if (mergeValid && candMaterial == lastMaterial)
                    {
                        float combined = candExitAlong - lastEntryAlong;
                        if (!PenetrationLogic.CanPass(config, tier,
                                candMaterial, combined))
                        {
                            AmendSegmentStopped(trace,
                                lastSegmentIndex, config, tier,
                                candMaterial, combined);
                            if (lastLayerMultiplier > 0f)
                                multiplier /= lastLayerMultiplier;
                            penetrations--;
                            trace.EndPoint = origin + direction *
                                lastEntryAlong;
                            trace.StoppedBySurface = true;
                            Finish(trace, penetrations, multiplier);
                            return;
                        }
                        float layerMultiplier =
                            PenetrationLogic.LayerMultiplier(config,
                                weapon, combined, candCeiling);
                        if (lastLayerMultiplier > 0f)
                            multiplier = multiplier /
                                lastLayerMultiplier * layerMultiplier;
                        lastLayerMultiplier = layerMultiplier;
                        lastChargedExitAlong = candExitAlong;
                        lastChargedThickness = combined;
                        if (lastSegmentIndex >= 0)
                        {
                            PenetrationSegment amended =
                                trace.Segments[lastSegmentIndex];
                            amended.Thickness = combined;
                            amended.Retention =
                                PenetrationLogic.Retention(config,
                                    combined, candCeiling);
                            amended.ExitPoint = candExit;
                            amended.ExitNormal = candExitNormal;
                            amended.HasExit = candHasExit;
                            trace.Segments[lastSegmentIndex] = amended;
                        }
                    }
                    else
                    {
                        // Different material overlapping the exit:
                        // a new layer charged from the cursor.
                        if (penetrations >= config.MaxPenetrations ||
                            trace.SegmentCount >=
                                PenetrationTrace.MaxSegments ||
                            !PenetrationLogic.CanPass(config, tier,
                                candMaterial, span))
                        {
                            trace.EndPoint = origin + direction *
                                lastChargedExitAlong;
                            trace.StoppedBySurface = true;
                            Finish(trace, penetrations, multiplier);
                            return;
                        }
                        float layerMultiplier =
                            PenetrationLogic.LayerMultiplier(config,
                                weapon, span, candCeiling);
                        multiplier *= layerMultiplier;
                        penetrations++;
                        float candDecalScale;
                        PenetrationDecalKind candDecal =
                            PenetrationLogic.DecalFor(config, tier,
                                candMaterial, span, true,
                                out candDecalScale);
                        trace.Segments[trace.SegmentCount++] =
                            new PenetrationSegment
                            {
                                EntryPoint = resumePoint,
                                EntryNormal = -direction,
                                ExitPoint = candExit,
                                ExitNormal = candExitNormal,
                                HasExit = candHasExit,
                                MaterialClass = candMaterial,
                                Thickness = span,
                                Ceiling = candCeiling,
                                Retention =
                                    PenetrationLogic.Retention(config,
                                        span, candCeiling),
                                Penetrated = true,
                                DecalKind = candDecal,
                                DecalScale = candDecalScale,
                                DecalProfileScale = 1f,
                                ExitColor =
                                    new Color(0.75f, 0.72f, 0.68f)
                            };
                        mergeValid = true;
                        lastEntryAlong = resumeAlong;
                        lastChargedExitAlong = candExitAlong;
                        lastChargedThickness = span;
                        lastMaterial = candMaterial;
                        lastLayerMultiplier = layerMultiplier;
                        lastSegmentIndex = trace.SegmentCount - 1;
                    }
                    lastExited = candidate;
                    resumeAlong = candExitAlong + exitOffset;
                    if (ext == 3)
                    {
                        trace.OverflowStopped = true;
                        trace.EndPoint = origin + direction *
                            lastChargedExitAlong;
                        trace.StoppedBySurface = true;
                        Finish(trace, penetrations, multiplier);
                        return;
                    }
                }

                // A body inside this layer (a container's occupant)
                // is met after the layer's retention, before the
                // ray resumes past it.
                float exitAlong = resumeAlong - exitOffset;
                if (!analyticUsed && analyticDistance >= 0f &&
                    analyticDistance <= range &&
                    analyticDistance >= entryAlong &&
                    analyticDistance <= exitAlong)
                {
                    analyticUsed = true;
                    RecordActor(trace, null, null, true, analyticZone,
                        origin + direction * analyticDistance,
                        analyticDistance, multiplier, penetrations);
                    if (config.StopsAtPlayer)
                    {
                        trace.EndPoint =
                            origin + direction * analyticDistance;
                        Finish(trace, penetrations, multiplier);
                        return;
                    }
                    mergeValid = false;
                }
                // Opus P1-1, collider half: an enemy hugging the
                // far side has the resume point inside their
                // capsule, where a fresh ray cannot hit them.
                // Probe containment at the resume point and settle
                // that body at the exit instead.
                {
                    Vector3 resumePoint =
                        origin + direction * resumeAlong;
                    int bodyCount = Physics.OverlapSphereNonAlloc(
                        resumePoint, 0.003f, OverlapBuffer,
                        GameLayers.WorldMask,
                        QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < bodyCount; i++)
                    {
                        Collider other = OverlapBuffer[i];
                        if (other == null || other == lastExited)
                            continue;
                        if (ignoreRoot != null &&
                            other.transform.IsChildOf(ignoreRoot))
                            continue;
                        if ((other.ClosestPoint(resumePoint) -
                                resumePoint).sqrMagnitude > 0.000001f)
                            continue;
                        CacheEntry bodyEntry = Resolve(other);
                        if (bodyEntry.Hitbox == null ||
                            bodyEntry.Hitbox.Target == null ||
                            IsSkippedActor(bodyEntry, skipTeam))
                            continue;
                        RecordActor(trace, other, bodyEntry.Hitbox,
                            false, bodyEntry.Hitbox.Zone,
                            origin + direction * exitAlong,
                            exitAlong, multiplier, penetrations);
                        if (config.StopsAtPlayer)
                        {
                            trace.EndPoint =
                                origin + direction * exitAlong;
                            Finish(trace, penetrations, multiplier);
                            return;
                        }
                        lastExited = other;
                        mergeValid = false;
                        break;
                    }
                }
                traveled = resumeAlong;
            }
            if (budgetSpent && traveled < range)
            {
                // Iteration budget spent stepping over clutter:
                // stop honestly instead of flying on unexamined.
                trace.OverflowStopped = true;
                trace.EndPoint = origin + direction *
                    Mathf.Min(traveled, range);
                trace.StoppedBySurface = true;
            }
            Finish(trace, penetrations, multiplier);
        }

        private static bool IsSkippedActor(CacheEntry entry,
            int skipTeam)
        {
            if (entry.Hitbox == null || skipTeam == SkipTeamNone)
                return false;
            if (skipTeam == SkipTeamAll)
                return true;
            return entry.ActorTag != null &&
                (int)entry.ActorTag.Team == skipTeam;
        }

        /// <summary>Retroactively stop a penetrated segment whose
        /// merged span turned out over the ceiling: crater decal,
        /// no retention, not penetrated.</summary>
        private static void AmendSegmentStopped(PenetrationTrace trace,
            int segmentIndex, PenetrationConfig config,
            PenetrationTier tier, PenetrationMaterialClass material,
            float combinedThickness)
        {
            if (segmentIndex < 0 ||
                segmentIndex >= trace.SegmentCount)
                return;
            float scale;
            PenetrationSegment segment = trace.Segments[segmentIndex];
            segment.Thickness = combinedThickness;
            segment.Retention = 0f;
            segment.Penetrated = false;
            segment.DecalKind = PenetrationLogic.DecalFor(config, tier,
                material, combinedThickness, false, out scale);
            segment.DecalScale = scale;
            trace.Segments[segmentIndex] = segment;
        }

        private static void Finish(PenetrationTrace trace,
            int penetrations, float multiplier)
        {
            trace.PenetrationCount = penetrations;
            trace.FinalMultiplier = multiplier;
        }

        private static void RecordActor(PenetrationTrace trace,
            Collider collider, Hitbox hitbox, bool analytic,
            HitZone zone, Vector3 point, float distance,
            float multiplier, int penetrations)
        {
            if (trace.ActorHitCount >= PenetrationTrace.MaxActorHits)
                return;
            trace.ActorHits[trace.ActorHitCount++] =
                new PenetrationActorHit
                {
                    Collider = collider,
                    Hitbox = hitbox,
                    Analytic = analytic,
                    Zone = zone,
                    Point = point,
                    Distance = distance,
                    DamageMultiplier = multiplier,
                    Penetrations = penetrations,
                    ThroughWall = penetrations > 0
                };
        }

        /// <summary>Reverse ray against the one collider: from a
        /// probe point past the entry, back along the shot. The
        /// first face met is the exit; thickness is its span along
        /// the direction. No hit means the solid runs past the
        /// probe (or the probe is still inside it).</summary>
        private static bool MeasureExit(Collider collider,
            Vector3 entryPoint, Vector3 direction, float probe,
            out Vector3 exitPoint, out Vector3 exitNormal,
            out float thickness)
        {
            exitPoint = entryPoint;
            exitNormal = direction;
            thickness = 0f;
            if (probe <= 0f)
                return false;
            Ray reverse = new Ray(entryPoint + direction * probe,
                -direction);
            RaycastHit back;
            if (!collider.Raycast(reverse, out back, probe))
                return false;
            thickness = Vector3.Dot(back.point - entryPoint, direction);
            if (thickness < -0.001f)
                return false;
            thickness = Mathf.Max(0f, thickness);
            exitPoint = back.point;
            exitNormal = back.normal;
            return true;
        }

        /// <summary>One collider's penetration identity: component
        /// first, barrier always impenetrable, SurfaceTag profile
        /// fallback, untagged impenetrable. Profile presentation
        /// (exit colour, decal scale) follows the same order.</summary>
        private static void ResolveSurface(CacheEntry entry,
            PenetrationConfig config,
            out PenetrationMaterialClass material, out bool penetrable,
            out PenetrationThicknessMode mode, out float fixedThickness,
            out SurfaceProfile profile)
        {
            profile = null;
            if (entry.Tag != null)
            {
                if (entry.Profile == null ||
                    entry.ProfileConfig != config)
                {
                    entry.Profile = config.ProfileFor(entry.Tag.Surface);
                    entry.ProfileConfig = config;
                }
                profile = entry.Profile;
            }
            // A spawn barrier is impenetrable outright, even if map
            // annotation also hung a PenetrationSurface on it.
            if (entry.IsBarrier)
            {
                material = PenetrationMaterialClass.Impenetrable;
                penetrable = false;
                mode = PenetrationThicknessMode.Measured;
                fixedThickness = 0f;
                return;
            }
            if (entry.Surface != null)
            {
                material = entry.Surface.MaterialClass;
                penetrable = entry.Surface.Penetrable;
                mode = entry.Surface.ThicknessMode;
                fixedThickness = entry.Surface.FixedThickness;
                if (entry.Surface.Profile != null)
                    profile = entry.Surface.Profile;
                return;
            }
            if (profile == null)
            {
                material = PenetrationMaterialClass.Impenetrable;
                penetrable = false;
                mode = PenetrationThicknessMode.Measured;
                fixedThickness = 0f;
                return;
            }
            material = profile.MaterialClass;
            penetrable = profile.Penetrable;
            mode = profile.ThicknessMode;
            fixedThickness = profile.FixedThickness;
        }
    }
}
