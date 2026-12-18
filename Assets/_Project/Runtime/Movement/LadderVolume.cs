using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16, level0 corrupted).
    /// <summary>
    /// A climbable ladder, declared by the level. The volume is data, not a
    /// physics trigger the motor has to overlap-query: a centre line, an
    /// outward normal (the way the climber's back faces), a half width and
    /// the feet heights at the bottom and top, plus where the top exit
    /// puts the feet (the flip-over point). Registered while enabled;
    /// motors scan the short list directly, no allocation, no layers to
    /// keep in sync. Geometry (rails, rungs, colliders) is the level's
    /// business - keep rung colliders out of the motor's way or the
    /// climber will collide with its own ladder.
    /// </summary>
    public sealed class LadderVolume : MonoBehaviour
    {
        [Tooltip("Centre of the climb line at the bottom, feet height.")]
        public Vector3 Bottom;
        [Tooltip("Feet height at the top; reaching it flips over to TopExit.")]
        public float TopY;
        [Tooltip("Horizontal unit normal pointing away from the wall.")]
        public Vector3 Outward = Vector3.back;
        public float HalfWidth = 0.35f;
        [Tooltip("Feet position after climbing over the top.")]
        public Vector3 TopExit;

        private static readonly List<LadderVolume> Registered = new List<LadderVolume>();
        public static List<LadderVolume> All { get { return Registered; } }

        /// <summary>Configure in world space and register. Outward is
        /// flattened and normalised; TopExit defaults to one radius past
        /// the top, into the wall side, when left at zero.</summary>
        public void Configure(Vector3 bottom, float topY, Vector3 outward,
            float halfWidth, Vector3 topExit)
        {
            Bottom = bottom;
            TopY = topY;
            outward.y = 0f;
            Outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : Vector3.back;
            HalfWidth = Mathf.Max(0.05f, halfWidth);
            TopExit = topExit;
            Register();
        }

        private void OnEnable() { Register(); }
        private void OnDisable() { Registered.Remove(this); }

        private void Register()
        {
            if (!Registered.Contains(this))
                Registered.Add(this);
        }

        /// <summary>Sideways axis along the ladder face.</summary>
        public Vector3 Side
        {
            get { return new Vector3(Outward.z, 0f, -Outward.x); }
        }
    }
}
