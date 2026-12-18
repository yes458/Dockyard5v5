using UnityEngine;

namespace FpsTraining.Maps
{
    /// <summary>How much to trust a penetration number. Maps carries
    /// its own copy because this assembly references nothing above it;
    /// Runtime's TuningConfidence is the same idea for weapon assets.
    /// Verified = the wallbang specification's stated value;
    /// Estimated = a project starting value to tune.</summary>
    public enum ConfidenceLevel
    {
        Unspecified = 0,
        Verified = 1,
        Estimated = 2
    }

    /// <summary>What a solid is made of, for bullet penetration only.
    /// Soft = Wood / Glass, Hard = Concrete, Metal = Metal /
    /// Container, Impenetrable = Ground (and spawn barriers, which
    /// never carry this component). The thickness a weapon tier may
    /// pass lives in Runtime's PenetrationConfig table, keyed by this
    /// class; the class itself is map data.</summary>
    public enum PenetrationMaterialClass
    {
        Soft = 0,
        Hard = 1,
        Metal = 2,
        Impenetrable = 3
    }

    /// <summary>How a solid's thickness along the shot is known.
    /// Measured: a reverse ray against the same collider finds the
    /// exit face (box / convex colliders; concave meshes read as
    /// their convex span). Fixed: the authored FixedThickness is the
    /// wall the bullet pays for, however deep the collider box is -
    /// a container is a solid 2.4 m box wearing a few centimetres of
    /// steel, and Fixed is how the map says so.</summary>
    public enum PenetrationThicknessMode
    {
        Measured = 0,
        Fixed = 1
    }

    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16: 80 Dockyard markers missing in saved scenes, Range level0 corrupted).
    /// <summary>
    /// One solid's penetration identity, attached beside its collider
    /// (the SurfaceTag convention). Where this component is absent the
    /// shot solver falls back to the SurfaceTag's SurfaceProfile
    /// defaults, so an unannotated Dockyard still wallbangs by
    /// material; where it is present it wins field for field, which is
    /// how a specific crate, door or container wall gets its own
    /// thickness. Penetrable=false is a hard stop whatever the class
    /// says. Spawn barriers never get one: the solver treats
    /// BarrierVolume as impenetrable outright.
    /// </summary>
    public sealed class PenetrationSurface : MonoBehaviour
    {
        [Tooltip("Soft = wood/glass, Hard = concrete, Metal = metal/" +
                 "container, Impenetrable = ground and anything a " +
                 "bullet must never pass.")]
        public PenetrationMaterialClass MaterialClass =
            PenetrationMaterialClass.Hard;
        [Tooltip("Measured reads the collider's real span along the " +
                 "shot; Fixed charges FixedThickness instead (thin " +
                 "walls wearing deep collider boxes: containers, " +
                 "glass panes).")]
        public PenetrationThicknessMode ThicknessMode =
            PenetrationThicknessMode.Measured;
        [Tooltip("Metres charged in Fixed mode. Estimated per piece.")]
        public float FixedThickness = 0.05f;
        [Tooltip("Off: no tier passes this solid, whatever its class.")]
        public bool Penetrable = true;
        [Tooltip("Optional presentation/defaults profile. The fields " +
                 "above still win; the profile supplies exit-particle " +
                 "colour and decal scale.")]
        public SurfaceProfile Profile;

        /// <summary>Builder-side wiring in one call, so map code sets
        /// a whole identity or none of it.</summary>
        public void Configure(PenetrationMaterialClass materialClass,
            PenetrationThicknessMode thicknessMode, float fixedThickness,
            bool penetrable, SurfaceProfile profile = null)
        {
            MaterialClass = materialClass;
            ThicknessMode = thicknessMode;
            FixedThickness = Mathf.Max(0f, fixedThickness);
            Penetrable = penetrable;
            Profile = profile;
        }
    }
}
