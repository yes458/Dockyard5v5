using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining.Maps
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16: 80 Dockyard markers missing in saved scenes, Range level0 corrupted).
    /// <summary>
    /// What a solid is, attached to every piece of map geometry by the
    /// builder. This is also the NavMesh whitelist and the sightline
    /// occluder list: bake and validator ask these flags instead of
    /// guessing from layers the map does not own, so a roof or a marker
    /// can never wander into the bake because somebody reused a layer.
    /// </summary>
    public sealed class SurfaceTag : MonoBehaviour
    {
        public SurfaceType Surface = SurfaceType.Concrete;
        public string GeometryId = "";
        [Tooltip("Floors, ramp, platform and every blocking solid. " +
                 "Roofs, glass, signs and markers stay out of the bake.")]
        public bool IncludeInNavMesh;
        [Tooltip("Walls, covers, platform and ramp solids. Floors and " +
                 "roofs are not eye-height occluders.")]
        public bool BlocksSight;
    }
}
