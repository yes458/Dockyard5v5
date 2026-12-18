using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// What Unity does with an imported Blender viewmodel mesh: decode the
    /// vertex-colour slots, count real triangles, report bounds. No mesh is
    /// generated in C# - the model is the FBX, and if the FBX is absent the
    /// builder says so instead of quietly substituting procedural geometry.
    ///
    /// Encoding, written by Tools/blender/build_viewmodels_bpy.py:
    /// colour = (slot / 7, shade, 0.5, 1), slots 0 Primary, 1 Secondary,
    /// 2 Accent, 3 Dark, 4 Light, 5 Emission, 6 Glove, 7 Cuff. Decoding at
    /// build time is what makes ViewmodelConfig's Inspector colours real.
    /// </summary>
    public static class ViewmodelMeshData
    {
        public const int SlotPrimary = 0;
        public const int SlotSecondary = 1;
        public const int SlotAccent = 2;
        public const int SlotDark = 3;
        public const int SlotLight = 4;
        public const int SlotEmission = 5;
        public const int SlotGlove = 6;
        public const int SlotCuff = 7;

        public struct Report
        {
            public string Name;
            public int Triangles;
            public int Renderers;
            public int Materials;
            public Bounds Bounds;
            public string[] Parts;
        }

        // Blender's FBX exporter writes vertex colours sRGB-encoded and
        // Unity imports them raw: measured 2026-12-16, the 0.5 marker
        // arrives near 0.735 and slot/shade are bent the same way, which
        // left every gun cyan/cream in the first real capture. Accept
        // both spellings and undo sRGB before reading slot or shade.
        public static bool IsEncoded(Color colour)
        {
            return (Mathf.Abs(colour.b - 0.5f) < 0.02f ||
                    Mathf.Abs(colour.b - 0.735f) < 0.03f) && colour.a > 0.98f;
        }

        public static Color Decode(Color encoded, Color[] palette)
        {
            if (palette == null || palette.Length == 0 || !IsEncoded(encoded))
                return encoded;
            if (encoded.b > 0.6f)
                encoded = encoded.linear;
            int slot = Mathf.Clamp(Mathf.RoundToInt(encoded.r * 7f), 0,
                palette.Length - 1);
            Color colour = palette[slot] * Mathf.Max(0f, encoded.g);
            colour.a = 1f;
            return colour;
        }

        /// <summary>A decoded copy; the imported mesh asset is never mutated,
        /// so a re-export or a colour change starts from the slots again.</summary>
        public static Mesh DecodedCopy(Mesh source, Color[] palette)
        {
            if (source == null)
                return null;
            Mesh mesh = Object.Instantiate(source);
            mesh.name = source.name;
            Color[] colours = mesh.colors;
            if (colours != null && colours.Length == mesh.vertexCount)
            {
                for (int i = 0; i < colours.Length; i++)
                    colours[i] = Decode(colours[i], palette);
                mesh.colors = colours;
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        public static int TriangleCount(Mesh mesh)
        {
            if (mesh == null)
                return 0;
            int total = 0;
            for (int i = 0; i < mesh.subMeshCount; i++)
                total += (int)mesh.GetIndexCount(i) / 3;
            return total;
        }

        public static Mesh MeshOf(Renderer renderer)
        {
            SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
            if (skinned != null)
                return skinned.sharedMesh;
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            return filter != null ? filter.sharedMesh : null;
        }

        /// <summary>Unity-side final count, from the renderers actually in
        /// the hierarchy. The cloud script-data count is the first check;
        /// this is the acceptance one, after import.</summary>
        public static Report Measure(Transform root)
        {
            Report report = new Report
            {
                Name = root != null ? root.name : "",
                Parts = new string[0]
            };
            if (root == null)
                return report;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            List<string> parts = new List<string>();
            HashSet<Material> materials = new HashSet<Material>();
            bool first = true;
            for (int i = 0; i < renderers.Length; i++)
            {
                Mesh mesh = MeshOf(renderers[i]);
                if (mesh == null)
                    continue;
                report.Triangles += TriangleCount(mesh);
                report.Renderers++;
                parts.Add(renderers[i].gameObject.name);
                Material[] shared = renderers[i].sharedMaterials;
                for (int m = 0; m < shared.Length; m++)
                    if (shared[m] != null)
                        materials.Add(shared[m]);
                Bounds bounds = mesh.bounds;
                bounds.center += root.InverseTransformPoint(
                    renderers[i].transform.position);
                if (first)
                {
                    report.Bounds = bounds;
                    first = false;
                }
                else
                    report.Bounds.Encapsulate(bounds);
            }
            report.Materials = materials.Count;
            report.Parts = parts.ToArray();
            return report;
        }

        public static Transform FindDeep(Transform root, string name)
        {
            return WeaponViewmodels.FindDeep(root, name);
        }

        public static bool InBudget(string id, int triangles)
        {
            if (id == "Knife")
                return triangles >= 2000 && triangles <= 4000;
            if (id == "GloveArms")
                return triangles >= 3000 && triangles <= 5000;
            if (id != null && id.EndsWith("_TP"))
                return triangles >= 500 && triangles <= 1500;
            return triangles >= 3000 && triangles <= 8000;
        }
    }
}
