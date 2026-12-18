using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining.Maps
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16: 80 Dockyard markers missing in saved scenes, Range level0 corrupted).
    public sealed class PlantZone : MonoBehaviour
    {
        public SiteId Site;
        public MapRect LocalRect;

        /// <summary>Inside test through the trigger collider itself,
        /// not a remembered rectangle, so a zone moved in the Inspector
        /// is judged where it actually is. ClosestPoint returns the
        /// point unchanged only when it is inside.</summary>
        public bool ContainsWorld(Vector3 world)
        {
            Collider box = GetComponent<Collider>();
            if (box == null)
                return false;
            Vector3 closest = box.ClosestPoint(world);
            return (closest - world).sqrMagnitude < 0.0001f;
        }
    }
}
