using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining.Maps
{
    /// <summary>
    /// Runtime NavMesh for one built map, through the built-in
    /// UnityEngine.AI.NavMeshBuilder. The project has no AI Navigation
    /// package, so there is no NavMeshSurface to lean on and none is
    /// added here.
    ///
    /// Sources are collected by hand from the SurfaceTag whitelist
    /// under the map root, after Physics.SyncTransforms, rather than by
    /// NavMeshBuilder.CollectSources: that overload takes layers and
    /// geometry kinds, and this map shares a scene with a shooting
    /// range and owns no layers, so a layer filter would be a guess.
    /// The whitelist is exact instead: floors, ramp, platform and every
    /// blocking solid in; roofs, glass, signs, markers, triggers and
    /// the barrier obstacles themselves out. Blocking solids must be
    /// in, or the bake paths through containers.
    ///
    /// One owner, one NavMeshDataInstance: Bake removes any previous
    /// data this object held before adding new, Remove is idempotent,
    /// and entering the map three times with a cached instance adds
    /// nothing. Drop and jump links are explicitly off, so the A
    /// platform edge cannot become a baked shortcut that flatters the
    /// route times; the ramp is the only way up or down.
    ///
    /// This code has not run in Unity yet when written (cloud, no
    /// editor). The 2022.3 probe on the laptop - bake, print source
    /// count and settings, path a doorway, toggle a barrier, re-enter
    /// three times - is the evidence, not this comment.
    /// </summary>
    public sealed class MapNavMesh : IDisposable
    {
        /// <summary>Frames to wait after switching a carving obstacle
        /// before a path query means anything. Carving is asynchronous
        /// and usually lands within a frame or two.</summary>
        public const int CarvingSettleFrames = 2;

        private NavMeshData _data;
        private NavMeshDataInstance _instance;
        private bool _added;

        public bool IsBaked { get { return _added; } }
        public int SourceCount { get; private set; }
        public string SettingsSummary { get; private set; }
        public Bounds WorldBounds { get; private set; }

        private MapNavMesh()
        {
            SettingsSummary = "";
        }

        /// <summary>
        /// Bake the map under root. The bounds come from the root's
        /// own world position, never from a remembered offset: the
        /// builder writes the offset into localPosition, so a parent
        /// with a transform would put the geometry one place and
        /// offset-derived bounds another, and bake empty space with a
        /// healthy source count. The offset parameter stays as the
        /// caller's statement of intent and is not trusted for
        /// geometry. Contract, enforced: the root's world rotation
        /// and scale must be identity - the layout, the bounds and
        /// every local/world conversion in the module are axis-aligned
        /// metres, and a rotated or scaled parent is refused loudly
        /// rather than baked wrong.
        /// </summary>
        public static MapNavMesh Bake(Transform root, Vector3 offset)
        {
            MapNavMesh navMesh = new MapNavMesh();
            navMesh.Rebake(root, offset);
            return navMesh;
        }

        public void Rebake(Transform root, Vector3 offset)
        {
            Remove();
            if (root == null)
                throw new ArgumentNullException("root");
            Physics.SyncTransforms();
            if (Quaternion.Angle(root.rotation, Quaternion.identity) > 0.01f ||
                (root.lossyScale - Vector3.one).sqrMagnitude > 0.000001f)
                throw new InvalidOperationException(
                    "Dockyard root must be unrotated and unscaled in " +
                    "world space (rotation " + root.rotation.eulerAngles +
                    ", scale " + root.lossyScale + "); the layout and " +
                    "bake bounds are axis-aligned metres. Give the map " +
                    "an identity parent or none.");
            Vector3 origin = root.position;

            List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
            SurfaceTag[] tags = root.GetComponentsInChildren<SurfaceTag>(true);
            for (int i = 0; i < tags.Length; i++)
            {
                if (!tags[i].IncludeInNavMesh)
                    continue;
                MeshFilter filter = tags[i].GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                    continue;
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Mesh,
                    sourceObject = filter.sharedMesh,
                    transform = filter.transform.localToWorldMatrix,
                    area = 0
                });
            }
            SourceCount = sources.Count;

            NavMeshBuildSettings settings = Settings();
            SettingsSummary =
                "agentType " + settings.agentTypeID +
                ", radius " + settings.agentRadius +
                ", height " + settings.agentHeight +
                ", climb " + settings.agentClimb +
                ", slope " + settings.agentSlope +
                ", ledgeDrop " + settings.ledgeDropHeight +
                ", jump " + settings.maxJumpAcrossDistance +
                ", voxel " + settings.voxelSize +
                ", tile " + settings.tileSize +
                ", minRegion " + settings.minRegionArea;

            // Layout footprint plus wall and roof margin, tall enough
            // for the platform and walls, in world space. Position and
            // rotation stay identity so source world matrices and these
            // bounds are plainly the same space.
            Vector3 centre = origin + new Vector3(
                (DockyardLayout.BoundsX0 + DockyardLayout.BoundsX1) * 0.5f,
                DockyardLayout.WallHeight * 0.5f,
                (DockyardLayout.BoundsZ0 + DockyardLayout.BoundsZ1) * 0.5f);
            Vector3 size = new Vector3(
                DockyardLayout.BoundsX1 - DockyardLayout.BoundsX0 + 4f,
                DockyardLayout.WallHeight + 4f,
                DockyardLayout.BoundsZ1 - DockyardLayout.BoundsZ0 + 4f);
            WorldBounds = new Bounds(centre, size);

            _data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                WorldBounds, Vector3.zero, Quaternion.identity);
            if (_data == null)
                return;
            _instance = NavMesh.AddNavMeshData(_data);
            _added = _instance.valid;
        }

        private static NavMeshBuildSettings Settings()
        {
            // Start from the project's first agent type when there is
            // one, then set every field that matters explicitly: a
            // default struct is all zeroes and a project default is
            // somebody else's capsule.
            NavMeshBuildSettings settings = NavMesh.GetSettingsCount() > 0
                ? NavMesh.GetSettingsByIndex(0)
                : new NavMeshBuildSettings { agentTypeID = 0 };
            settings.agentRadius = DockyardLayout.AgentRadius;
            settings.agentHeight = DockyardLayout.AgentHeight;
            settings.agentClimb = DockyardLayout.AgentClimb;
            settings.agentSlope = DockyardLayout.AgentSlopeDegrees;
            settings.ledgeDropHeight = 0f;
            settings.maxJumpAcrossDistance = 0f;
            settings.minRegionArea = 2f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.1f;
            settings.overrideTileSize = true;
            settings.tileSize = 256;
            // 2022.3 NavMeshBuildSettings has no accuratePlacement
            // (verified on the laptop compiler 2026-12-16).
            settings.preserveTilesOutsideBounds = false;
            return settings;
        }

        public void Remove()
        {
            if (_added)
                _instance.Remove();
            _added = false;
            // The data is a Unity object this bake created; dropping
            // the reference alone leaves an orphan per rebake until
            // the scene unloads.
            if (_data != null)
            {
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(_data);
                else
                    UnityEngine.Object.DestroyImmediate(_data);
                _data = null;
            }
        }

        public void Dispose()
        {
            Remove();
        }

        public static void SetBarriersEnabled(MapInstance map, bool enabled)
        {
            if (map != null)
                map.SetBarriersEnabled(enabled);
        }

        /// <summary>Switch the barriers and wait out the carving update.
        /// The caller runs this as a coroutine; a path query made in the
        /// same frame as the switch is measuring the old map.</summary>
        public static IEnumerator SetBarriersAndSettle(MapInstance map,
            bool enabled)
        {
            SetBarriersEnabled(map, enabled);
            for (int i = 0; i < CarvingSettleFrames; i++)
                yield return null;
        }

        /// <summary>
        /// Snap a world point to the NavMesh, strictly: the sample must
        /// land within the tolerance and at nearly the same height, so
        /// a platform node cannot quietly snap to the ground below it
        /// and pass as reachable.
        /// </summary>
        public bool TrySnap(Vector3 world, float tolerance, out Vector3 snapped)
        {
            snapped = world;
            if (!_added)
                return false;
            NavMeshHit hit;
            if (!NavMesh.SamplePosition(world, out hit, tolerance, NavMesh.AllAreas))
                return false;
            if (Vector3.Distance(hit.position, world) > tolerance)
                return false;
            if (Mathf.Abs(hit.position.y - world.y) > 0.5f)
                return false;
            snapped = hit.position;
            return true;
        }

        /// <summary>
        /// Path length in metres, or false. Only a complete path
        /// counts: CalculatePath happily returns a partial path to
        /// somewhere near a sealed room, and treating that as reachable
        /// is the oldest validator lie there is.
        /// </summary>
        public bool TryPathLength(Vector3 fromWorld, Vector3 toWorld,
            out float length, float snapTolerance = 0.35f)
        {
            length = 0f;
            Vector3 from, to;
            if (!TrySnap(fromWorld, snapTolerance, out from) ||
                !TrySnap(toWorld, snapTolerance, out to))
                return false;
            NavMeshPath path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path))
                return false;
            if (path.status != NavMeshPathStatus.PathComplete)
                return false;
            Vector3[] corners = path.corners;
            for (int i = 1; i < corners.Length; i++)
                length += Vector3.Distance(corners[i - 1], corners[i]);
            return true;
        }

        public bool IsReachable(Vector3 fromWorld, Vector3 toWorld,
            float snapTolerance = 0.35f)
        {
            float length;
            return TryPathLength(fromWorld, toWorld, out length, snapTolerance);
        }

        /// <summary>One named route from the layout table, forced
        /// through its via point when it has one.</summary>
        public bool TryRouteLength(MapInstance map, RouteDef route,
            out float length, float snapTolerance = 0.35f)
        {
            length = 0f;
            if (map == null)
                return false;
            Vector3 from = map.ToWorld(DockyardLayout.Point(route.FromId).Local);
            Vector3 to = map.ToWorld(DockyardLayout.Point(route.ToId).Local);
            if (string.IsNullOrEmpty(route.ViaId))
                return TryPathLength(from, to, out length, snapTolerance);
            Vector3 via = map.ToWorld(DockyardLayout.Point(route.ViaId).Local);
            float first, second;
            if (!TryPathLength(from, via, out first, snapTolerance) ||
                !TryPathLength(via, to, out second, snapTolerance))
                return false;
            length = first + second;
            return true;
        }
    }
}
