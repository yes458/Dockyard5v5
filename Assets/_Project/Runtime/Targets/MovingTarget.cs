using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Strafes a target back and forth on the simulation tick, so hitscan
    /// always tests the position the simulation believes in.
    /// </summary>
    public sealed class MovingTarget : MonoBehaviour
    {
        [SerializeField] private Vector3 _axis = Vector3.right;
        [SerializeField] private float _amplitude = 2.5f;
        [SerializeField] private float _angularSpeed = 1.1f; // radians/second
        [SerializeField] private float _phase;

        private Vector3 _start;
        private float _elapsed;

        public void Configure(Vector3 axis, float amplitude, float angularSpeed, float phase)
        {
            _axis = axis.normalized;
            _amplitude = amplitude;
            _angularSpeed = angularSpeed;
            _phase = phase;
        }

        private void Awake()
        {
            _start = transform.position;
        }

        private void FixedUpdate()
        {
            if (GameState.IsPaused)
                return;
            _elapsed += Time.fixedDeltaTime;
            float offset = Mathf.Sin(_elapsed * _angularSpeed + _phase) * _amplitude;
            transform.position = _start + _axis * offset;
        }
    }
}
