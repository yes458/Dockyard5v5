using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining.Maps
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16: 80 Dockyard markers missing in saved scenes, Range level0 corrupted).
    /// <summary>
    /// The striped wall that seals a spawn before a round. Visual,
    /// physical collider and NavMesh obstacle switch together in one
    /// method, because any two of the three disagreeing is a bug a
    /// player finds before a test does. Carving is asynchronous: after
    /// switching, wait MapNavMesh.CarvingSettleFrames frames before
    /// trusting a path query. If a player is standing inside the volume
    /// when it closes, moving them out is the host's job;
    /// ContainsWorldPoint is how the host asks.
    /// </summary>
    public sealed class BarrierVolume : MonoBehaviour
    {
        public TeamId Team;
        public bool BarrierEnabled;

        private Renderer _renderer;
        private Collider _collider;
        private NavMeshObstacle _obstacle;

        public void Bind(Renderer barrierRenderer, Collider barrierCollider,
            NavMeshObstacle obstacle)
        {
            _renderer = barrierRenderer;
            _collider = barrierCollider;
            _obstacle = obstacle;
            Apply();
        }

        public void SetBarrierEnabled(bool enabled)
        {
            BarrierEnabled = enabled;
            Apply();
        }

        private void Apply()
        {
            if (_renderer != null)
                _renderer.enabled = BarrierEnabled;
            if (_collider != null)
                _collider.enabled = BarrierEnabled;
            if (_obstacle != null)
                _obstacle.enabled = BarrierEnabled;
        }

        public bool ContainsWorldPoint(Vector3 world)
        {
            return _collider != null && _collider.bounds.Contains(world);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.7f);
            if (_collider != null)
                Gizmos.DrawWireCube(_collider.bounds.center, _collider.bounds.size);
        }
    }
}
