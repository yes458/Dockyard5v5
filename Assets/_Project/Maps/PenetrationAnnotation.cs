using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Maps
{
    /// <summary>
    /// The Dockyard annotation table: which PenetrationSurface every
    /// built solid carries, and the audit that proves none was missed.
    /// The material-class mapping itself is SurfaceProfile.ClassFor
    /// (the specification's, Verified); this file owns the per-solid
    /// decisions the mapping alone would get wrong:
    ///
    /// - Generic perimeter/partition walls are Hard concrete measured
    ///   at their real 0.5 m: Medium tier stops (ceiling 0.40), High
    ///   passes at retention ~0.68. That is the Operator/Sheriff
    ///   corner wallbang, and it is deliberate.
    /// - Walls touching a spawn region or the map bounds are
    ///   Impenetrable, whatever they are made of. Without this the
    ///   High ceiling (0.90) leaks straight out of spawn and out of
    ///   the map; with it, spawn-to-spawn and out-of-bounds lines are
    ///   zero by construction and the Runtime forbidden-line check
    ///   (WallbangLines) proves it per sampled line.
    /// - Hollow covers charge a fixed shell: containers 0.08 Metal
    ///   (SurfaceProfile default), wood crates 0.25 Soft, tall metal
    ///   crates 0.10 Metal. Measured depth would make a 4 m container
    ///   the best cover on the map.
    /// - The two design panels (office partition, warehouse sheet)
    ///   are measured at their real thin depth, the A back wall is a
    ///   fixed 0.20 Hard panel inside its low-wall box.
    /// - Platform, ramp (the one non-convex MeshCollider), warehouse
    ///   pillars and every roof are Impenetrable. Floors are Ground
    ///   and already Impenetrable by profile.
    ///
    /// Spawn barriers carry no PenetrationSurface by the solver's
    /// contract (BarrierVolume is impenetrable outright); the audit
    /// exempts them and trigger volumes, and fails everything else
    /// that is missing a surface, has an undefined class, charges a
    /// non-positive fixed thickness, or is a penetrable non-convex
    /// MeshCollider (its measured span would be a lie).
    /// </summary>
    public static class PenetrationAnnotation
    {
        public struct Resolved
        {
            public PenetrationMaterialClass MaterialClass;
            public PenetrationThicknessMode ThicknessMode;
            public float FixedThickness;
            public bool Penetrable;
        }

        /// <summary>Annotation for one built solid. forbiddenWall is
        /// the builder's spawn/bounds classification for Wall_* runs
        /// (IsForbiddenWallRun); it only ever closes a wall.</summary>
        public static Resolved Resolve(string geometryId,
            SurfaceType surface, bool forbiddenWall)
        {
            Resolved r;
            r.MaterialClass = SurfaceProfile.ClassFor(surface);
            r.ThicknessMode = PenetrationThicknessMode.Measured;
            r.FixedThickness = 0.05f;
            r.Penetrable = r.MaterialClass !=
                           PenetrationMaterialClass.Impenetrable;

            switch (surface)
            {
                case SurfaceType.Container:
                    r.ThicknessMode = PenetrationThicknessMode.Fixed;
                    r.FixedThickness = 0.08f;
                    break;
                case SurfaceType.Glass:
                    r.ThicknessMode = PenetrationThicknessMode.Fixed;
                    r.FixedThickness = 0.02f;
                    break;
                case SurfaceType.Wood:
                    // Hollow crate boards. The office partition is
                    // wood too but a real panel; overridden below.
                    r.ThicknessMode = PenetrationThicknessMode.Fixed;
                    r.FixedThickness = 0.25f;
                    break;
            }

            if (string.IsNullOrEmpty(geometryId))
                return r;
            switch (geometryId)
            {
                case "SiteAOfficePartition":
                    r.MaterialClass = PenetrationMaterialClass.Soft;
                    r.ThicknessMode = PenetrationThicknessMode.Measured;
                    r.Penetrable = true;
                    break;
                case "SiteBWarehouseSheet":
                    r.MaterialClass = PenetrationMaterialClass.Metal;
                    r.ThicknessMode = PenetrationThicknessMode.Measured;
                    r.Penetrable = true;
                    break;
                case "SiteABackWall":
                    r.MaterialClass = PenetrationMaterialClass.Hard;
                    r.ThicknessMode = PenetrationThicknessMode.Fixed;
                    r.FixedThickness = 0.20f;
                    r.Penetrable = true;
                    break;
                case "SiteACrateTall":
                case "SiteBCrateTall":
                    r.MaterialClass = PenetrationMaterialClass.Metal;
                    r.ThicknessMode = PenetrationThicknessMode.Fixed;
                    r.FixedThickness = 0.10f;
                    r.Penetrable = true;
                    break;
                case "SiteAPlatform":
                case "SiteAPlatformRamp":
                case "SiteBPillarW":
                case "SiteBPillarE":
                    r.MaterialClass =
                        PenetrationMaterialClass.Impenetrable;
                    r.Penetrable = false;
                    break;
                default:
                    if (geometryId.EndsWith("Roof"))
                    {
                        r.MaterialClass =
                            PenetrationMaterialClass.Impenetrable;
                        r.Penetrable = false;
                    }
                    break;
            }

            if (forbiddenWall)
            {
                r.MaterialClass = PenetrationMaterialClass.Impenetrable;
                r.Penetrable = false;
            }
            return r;
        }

        /// <summary>Stamp the resolved annotation on a solid. The one
        /// builder write path, so a solid cannot be tagged without
        /// being annotated.</summary>
        public static PenetrationSurface Stamp(GameObject go,
            string geometryId, SurfaceType surface, bool forbiddenWall)
        {
            Resolved r = Resolve(geometryId, surface, forbiddenWall);
            PenetrationSurface pen =
                go.GetComponent<PenetrationSurface>();
            if (pen == null)
                pen = go.AddComponent<PenetrationSurface>();
            pen.Configure(r.MaterialClass, r.ThicknessMode,
                r.FixedThickness, r.Penetrable);
            return pen;
        }

        /// <summary>A merged wall run that must never be shot through:
        /// it touches the map bounds (the outer ring, within one wall
        /// thickness) or borders a spawn region. Adjacency is sampled
        /// just outside the run rectangle against the layout union,
        /// the same data the walls were generated from. A long run
        /// touching spawn at one end closes whole: conservative, and
        /// stated here so nobody "optimises" it back open.</summary>
        public static bool IsForbiddenWallRun(float x0, float z0,
            float x1, float z1)
        {
            const float slack = DockyardLayout.WallThickness + 0.01f;
            if (x0 <= DockyardLayout.BoundsX0 + slack ||
                x1 >= DockyardLayout.BoundsX1 - slack ||
                z0 <= DockyardLayout.BoundsZ0 + slack ||
                z1 >= DockyardLayout.BoundsZ1 - slack)
                return true;
            const float step = DockyardLayout.CellSize;
            const float outBy = 0.26f;
            for (float x = x0 + step * 0.5f; x < x1; x += step)
            {
                if (IsSpawnAt(x, z0 - outBy) || IsSpawnAt(x, z1 + outBy))
                    return true;
            }
            for (float z = z0 + step * 0.5f; z < z1; z += step)
            {
                if (IsSpawnAt(x0 - outBy, z) || IsSpawnAt(x1 + outBy, z))
                    return true;
            }
            return false;
        }

        private static bool IsSpawnAt(float x, float z)
        {
            MapRegion region;
            return DockyardLayout.TryRegion(x, z, out region) &&
                   (region == MapRegion.AtkSpawn ||
                    region == MapRegion.DefSpawn);
        }

        /// <summary>Per-cell wall classification, the builder's
        /// merge key: a wall cell is a penetrable interior partition
        /// only when walkable ground lies within 2.5 m on BOTH sides
        /// of an axis (two areas a bullet could legitimately cross
        /// between). Every other wall cell - the outer ring, walls
        /// facing void, spawn and bounds walls - is impenetrable.
        /// Without this, a High-tier shot through any 0.5 m Hard
        /// perimeter wall (ceiling 0.90) leaves the map, and the
        /// forbidden-line check measured exactly that leak
        /// (539/3600 sampled boundary rays in the cloud mirror)
        /// before this classification existed.</summary>
        public static bool IsInteriorWallCell(float centreX,
            float centreZ)
        {
            // Spawn and yard walls close whole: a diagonal shot
            // through the SiteA/DefYard partition otherwise exits
            // into the void west of the yard and out of the bounds
            // (the last of the 539 sampled leaks). Interior
            // partitions are lane/site/mid walls only.
            bool north = FightingGroundWithin(centreX, centreZ,
                0f, 1f);
            bool south = FightingGroundWithin(centreX, centreZ,
                0f, -1f);
            if (north && south)
                return true;
            bool east = FightingGroundWithin(centreX, centreZ,
                1f, 0f);
            bool west = FightingGroundWithin(centreX, centreZ,
                -1f, 0f);
            return east && west;
        }

        private static bool FightingGroundWithin(float x, float z,
            float dx, float dz)
        {
            // Sample cell centres outward: the adjacent cell, then
            // across the void gap and the far wall, to 2.5 m. The
            // first walkable region found decides; spawn/yard
            // ground does not count as a fighting area.
            for (float d = DockyardLayout.CellSize; d <= 2.5f;
                 d += DockyardLayout.CellSize)
            {
                MapRegion region;
                if (!DockyardLayout.TryRegion(x + dx * d, z + dz * d,
                        out region))
                    continue;
                return region != MapRegion.AtkSpawn &&
                       region != MapRegion.DefSpawn &&
                       region != MapRegion.AtkYard &&
                       region != MapRegion.DefYard;
            }
            return false;
        }

        public sealed class AuditResult
        {
            public int CollidersChecked;
            public int Annotated;
            public int Penetrable;
            public int Impenetrable;
            public int Exempt; // triggers + spawn barriers
            public readonly List<string> Problems = new List<string>();

            public bool Passed { get { return Problems.Count == 0; } }

            public string Summary()
            {
                return CollidersChecked + " colliders, " + Annotated +
                       " annotated (" + Penetrable + " penetrable, " +
                       Impenetrable + " impenetrable), " + Exempt +
                       " exempt (triggers/barriers), " +
                       Problems.Count + " problems";
            }
        }

        /// <summary>One-click audit over a built map (or any root):
        /// every non-trigger collider must carry a PenetrationSurface
        /// with a defined class; penetrable fixed-thickness surfaces
        /// must charge a positive thickness; a penetrable non-convex
        /// MeshCollider is an error (the solver measures a convex
        /// span, so its thickness would be invented). Missing surface
        /// is an error even though the solver has a profile fallback:
        /// the fallback is for foreign geometry, not for Dockyard
        /// shipping unannotated.</summary>
        public static AuditResult Audit(Transform root)
        {
            AuditResult result = new AuditResult();
            if (root == null)
            {
                result.Problems.Add("audit root is null");
                return result;
            }
            Collider[] colliders =
                root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                result.CollidersChecked++;
                if (collider.isTrigger ||
                    collider.GetComponent<BarrierVolume>() != null)
                {
                    result.Exempt++;
                    continue;
                }
                PenetrationSurface pen =
                    collider.GetComponent<PenetrationSurface>();
                string where = PathOf(collider.transform, root);
                if (pen == null)
                {
                    result.Problems.Add(where +
                        ": no PenetrationSurface (unannotated collider)");
                    continue;
                }
                result.Annotated++;
                if (!System.Enum.IsDefined(
                        typeof(PenetrationMaterialClass),
                        pen.MaterialClass))
                    result.Problems.Add(where +
                        ": undefined material class " +
                        (int)pen.MaterialClass);
                bool penetrable = pen.Penetrable &&
                    pen.MaterialClass !=
                        PenetrationMaterialClass.Impenetrable;
                if (penetrable)
                {
                    result.Penetrable++;
                    if (pen.ThicknessMode ==
                            PenetrationThicknessMode.Fixed &&
                        pen.FixedThickness <= 0f)
                        result.Problems.Add(where +
                            ": fixed-thickness penetrable surface " +
                            "charges " + pen.FixedThickness + " m");
                    MeshCollider mesh = collider as MeshCollider;
                    if (mesh != null && !mesh.convex)
                        result.Problems.Add(where +
                            ": penetrable non-convex MeshCollider " +
                            "(measured span would be invented); make " +
                            "it convex, fixed-thickness box, or " +
                            "impenetrable");
                }
                else
                {
                    result.Impenetrable++;
                }
            }
            return result;
        }

        private static string PathOf(Transform t, Transform root)
        {
            string path = t.name;
            Transform parent = t.parent;
            while (parent != null && parent != root)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }
            return path;
        }
    }
}
