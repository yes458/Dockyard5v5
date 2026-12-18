using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining.Maps
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16: 80 Dockyard markers missing in saved scenes, Range level0 corrupted).
    /// <summary>Placeholder for the carried device start. No logic.</summary>
    public sealed class SpikeSpawn : MonoBehaviour
    {
        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.2f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.4f,
                new Vector3(0.5f, 0.8f, 0.5f));
        }
    }
}
