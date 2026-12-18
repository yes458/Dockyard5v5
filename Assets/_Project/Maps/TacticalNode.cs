using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining.Maps
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16: 80 Dockyard markers missing in saved scenes, Range level0 corrupted).
    /// <summary>
    /// A tactical node in the scene, Inspector-adjustable after the
    /// builder places it. Gizmo colour is by type, the line is the
    /// facing, and a PeekPosition also draws its exposed point and the
    /// step between the two. Editing a node here does not edit
    /// DockyardLayout; the layout stays the source the next build and
    /// the cloud checker read, so a good Inspector tweak has to be
    /// copied back deliberately.
    /// </summary>
    public sealed class TacticalNode : MonoBehaviour
    {
        public string Id = "";
        public TacticalNodeType Type;
        public MapRegion Region;
        public TeamId Team;
        public string Label = "";
        public float YawDegrees;
        public bool Hidden;
        [Tooltip("Exposed point of a PeekPosition, in map-local " +
                 "coordinates. Other types repeat their own position.")]
        public Vector3 LocalPeek;

        public static Color ColourFor(TacticalNodeType type)
        {
            switch (type)
            {
                case TacticalNodeType.HoldAngle: return new Color(0.3f, 0.65f, 1f);
                case TacticalNodeType.PeekPosition: return new Color(1f, 0.55f, 0.2f);
                case TacticalNodeType.PlantSpot: return new Color(1f, 0.85f, 0.2f);
                case TacticalNodeType.DefuseSpot: return new Color(0.4f, 1f, 0.55f);
                case TacticalNodeType.RotatePath: return new Color(0.85f, 0.85f, 0.9f);
                default: return new Color(0.8f, 0.45f, 1f);
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = ColourFor(Type);
            Vector3 at = transform.position;
            Gizmos.DrawWireSphere(at + Vector3.up * 0.5f, Hidden ? 0.22f : 0.3f);
            Gizmos.DrawLine(at, at + Vector3.up * 1.2f);
            Gizmos.DrawLine(at + Vector3.up * 1.2f,
                at + Vector3.up * 1.2f + transform.forward * 0.9f);
            if (Type == TacticalNodeType.PeekPosition && transform.parent != null)
            {
                // LocalPeek is map-local; the node root sits at the map
                // origin, so the grandparent chain is not assumed here:
                // the builder parents nodes two levels under the root
                // and both intermediate roots are at the origin.
                Vector3 peek = transform.parent.TransformPoint(LocalPeek);
                Gizmos.DrawLine(at + Vector3.up * 0.5f, peek + Vector3.up * 0.5f);
                Gizmos.DrawWireSphere(peek + Vector3.up * 0.5f, 0.2f);
            }
        }
    }
}
