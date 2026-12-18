using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Feel_Test training area (spec F 2026-12-17), built inside the
    /// Movement_Range's free north-west floor: jump-peek covers at
    /// 1.0 / 1.2 / 1.5 m (crouch-cover, chest-cover, near-head-cover),
    /// a peek lane with 5 m marks, and a silent-jump-peek landing pad.
    /// Original boxes only; heights are the contract, names carry them
    /// so probes can assert geometry without a scene file.
    /// </summary>
    public static class FeelTestRange
    {
        public static readonly float[] CoverHeights = { 1.0f, 1.2f, 1.5f };
        public static readonly float[] CoverX = { -21f, -15f, -9f };
        public const float CoverZ = 22f;
        public const float CoverWidth = 3.2f;
        public const float CoverDepth = 0.6f;
        public const float LaneZ = 19f;

        public static void Build(Transform parent)
        {
            GameObject root = new GameObject("Feel_Test");
            root.transform.SetParent(parent, false);

            Material cover = Lit(new Color(0.16f, 0.42f, 0.46f));
            Material pad = Lit(new Color(0.85f, 0.55f, 0.16f));
            Material paint = Lit(new Color(0.92f, 0.94f, 0.96f));

            for (int i = 0; i < CoverHeights.Length; i++)
            {
                float h = CoverHeights[i];
                Box(root.transform,
                    "FeelTestCover_" + h.ToString("0.0") + "m",
                    new Vector3(CoverX[i], h * 0.5f, CoverZ),
                    new Vector3(CoverWidth, h, CoverDepth), cover, true);
                // Landing pad behind each cover (silent jump-peek).
                Box(root.transform, "FeelTestPad_" + h.ToString("0.0") + "m",
                    new Vector3(CoverX[i], 0.015f, CoverZ + 1.6f),
                    new Vector3(CoverWidth, 0.03f, 1.6f), pad, false);
            }

            // Peek lane south of the covers with 5 m marks.
            Box(root.transform, "FeelTestLane",
                new Vector3(-15f, 0.012f, LaneZ),
                new Vector3(18f, 0.024f, 2.4f), paint, false);
            for (int m = 0; m <= 3; m++)
                Box(root.transform, "FeelTestMark_" + (m * 5) + "m",
                    new Vector3(-22.5f + m * 5f, 0.03f, LaneZ),
                    new Vector3(0.12f, 0.02f, 2.4f), pad, false);
        }

        private static Material Lit(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            Material material = new Material(shader);
            material.color = color;
            return material;
        }

        private static void Box(Transform parent, string name,
            Vector3 centre, Vector3 size, Material material, bool solid)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = centre;
            go.transform.localScale = size;
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = material;
            if (solid)
            {
                SurfaceTag tag = go.AddComponent<SurfaceTag>();
                tag.Surface = SurfaceType.Concrete;
            }
            else
            {
                Collider collider = go.GetComponent<Collider>();
                if (collider != null) Object.Destroy(collider);
            }
        }
    }
}
