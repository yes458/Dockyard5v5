using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining.Maps
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16: 80 Dockyard markers missing in saved scenes, Range level0 corrupted).
    public sealed class BuyZone : MonoBehaviour
    {
        public TeamId Team;
        public MapRect LocalRect;

        public bool ContainsLocal(Vector3 local)
        {
            return LocalRect.Contains(local.x, local.z);
        }
    }
}
