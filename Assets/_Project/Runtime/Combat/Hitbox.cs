using UnityEngine;

namespace FpsTraining
{
    public enum HitZone
    {
        Head,
        Body,
        Legs
    }

    /// <summary>Marks one collider of a target as head, body or legs.</summary>
    [RequireComponent(typeof(Collider))]
    public sealed class Hitbox : MonoBehaviour
    {
        [SerializeField] private TargetHealth _target;
        [SerializeField] private HitZone _zone;

        public TargetHealth Target { get { return _target; } }
        public HitZone Zone { get { return _zone; } }

        public void Configure(TargetHealth target, HitZone zone)
        {
            _target = target;
            _zone = zone;
        }
    }
}
