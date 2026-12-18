using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining.Maps
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16: 80 Dockyard markers missing in saved scenes, Range level0 corrupted).
    public sealed class SpawnPoint : MonoBehaviour
    {
        public TeamId Team;
        public int Index;
        public float YawDegrees;

        private void OnDrawGizmos()
        {
            Gizmos.color = Team == TeamId.Attack
                ? new Color(1f, 0.55f, 0.2f)
                : new Color(0.3f, 0.65f, 1f);
            Vector3 at = transform.position;
            Gizmos.DrawWireSphere(at + Vector3.up * 0.9f, 0.35f);
            Gizmos.DrawLine(at + Vector3.up * 0.9f,
                at + Vector3.up * 0.9f + transform.forward * 1.2f);
        }
    }
}
