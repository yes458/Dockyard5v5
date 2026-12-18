using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace FpsTraining.Maps
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16: 80 Dockyard markers missing in saved scenes, Range level0 corrupted).
    /// <summary>
    /// One named area. Mid is an S of container lanes, so a callout
    /// keeps the list of rects it was built from instead of pretending
    /// one bounding box is the area; ContainsLocal is exact, and the
    /// big map and minimap read names and anchors from here.
    /// </summary>
    public sealed class CalloutZone : MonoBehaviour
    {
        public MapRegion Region;
        public string DisplayName = "";
        public string DisplayNameChinese = "";
        public List<MapRect> LocalRects = new List<MapRect>();
        public Vector3 LocalAnchor;
        public float AnchorYawDegrees;

        public bool ContainsLocal(Vector3 local)
        {
            for (int i = 0; i < LocalRects.Count; i++)
                if (LocalRects[i].Contains(local.x, local.z))
                    return true;
            return false;
        }
    }
}
