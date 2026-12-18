using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Every surface on the range, generated: grass, gravel, precast
    /// concrete, berm earth, planks, ballistic rubber, sandbag canvas,
    /// worn paint, galvanised steel, bark, leaves, mountain rock, and the
    /// camouflage, nylon, skin and polymer the people wear. Each is an
    /// albedo map, a normal map derived from the same height field, and a
    /// metallic/smoothness map, because flat colour with one smoothness
    /// for a whole wall is exactly what reads as plastic.
    ///
    /// All of it is seeded value noise, cellular stones and painted seams -
    /// no downloaded textures, no photographs, nobody's art - and it is
    /// deterministic: the same bytes on every machine. PNGs are rewritten
    /// only when they change, in place, so their .meta files and GUIDs
    /// survive; materials are dressed on every setup, because the laptop
    /// already has Floor and Wall from an earlier stage and would otherwise
    /// keep the flat colours it was created with.
    ///
    /// Tiles wrap in both axes (the noise lattice wraps), and their real
    /// size is set by the UVs, in SurfaceScale. Colours here are sRGB, as
    /// a PNG should be; note that makes them lighter on paper than the old
    /// script colours, which Unity read as linear.
    /// </summary>
    internal static class SceneTextures
    {
        public static void Apply(Stage3Assets a)
        {
            Dress(a.Grass, "Grass", Make(512, Grass), 1.4f, Color.white);
            Dress(a.Floor, "Gravel", Make(512, Gravel), 2.2f, Color.white);
            Dress(a.Wall, "Concrete", Make(512, Concrete), 1.6f, Color.white);
            Dress(a.Earth, "Earth", Make(512, Earth), 1.8f, Color.white);
            Dress(a.Crate, "WoodPlanks", Make(512, Wood), 1.8f, Color.white);
            Dress(a.Rubber, "RubberPanels", Make(256, Rubber), 1.5f, Color.white);
            Dress(a.Sandbag, "SandbagCanvas", Make(256, Sandbag), 1.2f, Color.white);
            Dress(a.Accent, "OrangePaint", Make(256, (u, v) => Paint(u, v, 501,
                C(196, 92, 34), C(222, 122, 48))), 1.0f, Color.white);
            Dress(a.WhitePaint, "WhitePaint", Make(256, (u, v) => Paint(u, v, 502,
                C(206, 204, 194), C(228, 226, 216))), 1.0f, Color.white);
            Dress(a.Steel, "GalvanisedSteel", Make(256, Steel), 1.1f, Color.white);
            Dress(a.Bark, "Bark", Make(256, Bark), 2.6f, Color.white);
            Dress(a.Foliage, "Foliage", Make(512, Foliage), 2.4f, Color.white);
            Dress(a.Mountain, "MountainRock", Make(512, Mountain), 1.6f, Color.white);

            // People. The tint is under white on purpose: TargetHealth
            // flashes a hit by setting the base colour to white, which on
            // a textured material at white would be no flash at all. These
            // are authored a little light to pay for it.
            Color person = new Color(0.76f, 0.76f, 0.76f, 1f);
            Dress(a.BotBody, "CamoUniform", Make(512, Camo), 1.0f, person);
            Dress(a.Vest, "DarkNylon", Make(256, (u, v) => Cloth(u, v, 601,
                C(58, 60, 66), C(78, 80, 88), 0.24f)), 1.0f, person);
            Dress(a.TargetBody, "RustCanvas", Make(256, (u, v) => Cloth(u, v, 602,
                C(158, 74, 52), C(186, 98, 68), 0.20f)), 1.0f, person);
            Dress(a.TargetHead, "PaleCanvas", Make(256, (u, v) => Cloth(u, v, 603,
                C(188, 176, 152), C(212, 200, 176), 0.20f)), 1.0f, person);
            Dress(a.Skin, "Skin", Make(128, Skin), 0.5f, person);
            Dress(a.HardGear, "MattePolymer", Make(256, Polymer), 1.0f, person);
            Clouds(a.Clouds);
        }

        /// <summary>
        /// Unity's procedural skybox, tuned for a clear late morning: blue
        /// overhead, pale haze at the horizon for the ridges to sit in, and
        /// a sun disc that follows the directional light, so it can never
        /// disagree with the shadows. The generated cloud dome goes over it.
        /// </summary>
        public static Material Skybox()
        {
            string path = Stage4Build.Root + "/Materials/Skybox.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("Skybox/Procedural");
                if (shader == null)
                {
                    Debug.LogWarning("[Stage4] Skybox/Procedural not found; " +
                                     "the camera's clear colour will show.");
                    return null;
                }
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            if (material.HasProperty("_SunSize"))
                material.SetFloat("_SunSize", 0.035f);
            if (material.HasProperty("_SunSizeConvergence"))
                material.SetFloat("_SunSizeConvergence", 6f);
            if (material.HasProperty("_AtmosphereThickness"))
                material.SetFloat("_AtmosphereThickness", 0.85f);
            if (material.HasProperty("_SkyTint"))
                material.SetColor("_SkyTint", new Color(0.42f, 0.50f, 0.62f).linear);
            if (material.HasProperty("_GroundColor"))
                material.SetColor("_GroundColor", new Color(0.36f, 0.38f, 0.30f).linear);
            if (material.HasProperty("_Exposure"))
                material.SetFloat("_Exposure", 1.12f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void Clouds(Material material)
        {
            if (material == null)
                return;
            const int width = 1024;
            const int height = 256;
            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float v = (y + 0.5f) / height;
                    // Stretched in u, because the dome is four times as
                    // wide round as it is tall; two scales, so there are
                    // banks and the billows on them.
                    float banks = Fbm(u, v, 6, 3, 3, 801);
                    float billows = Fbm(u, v, 28, 10, 4, 802);
                    float density = banks * 0.68f + billows * 0.42f - 0.18f;
                    float alpha = Mathf.Clamp01((density - 0.42f) * 3.2f);
                    // Thin at the horizon, where the haze is, and overhead,
                    // where the dome's texture pinches together.
                    alpha *= Mathf.Clamp01(v * 5f) * Mathf.Clamp01((1f - v) * 4f + 0.25f);
                    Color colour = Color.Lerp(C(196, 204, 216), C(255, 253, 248),
                        Mathf.Clamp01(density * 1.5f - 0.25f));
                    pixels[y * width + x] = new Color32(
                        (byte)(colour.r * 255f), (byte)(colour.g * 255f),
                        (byte)(colour.b * 255f), (byte)(alpha * 235f));
                }
            }
            Texture2D texture = Write("Clouds", width, height, pixels,
                TextureImporterType.Default, true, false);
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.color = Color.white;
            // URP Unlit, transparent, seen from inside the dome.
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Front);
            material.SetFloat("_AlphaClip", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent - 100;
            EditorUtility.SetDirty(material);
        }

        // ---- The surfaces -------------------------------------------------------

        private static Sample Grass(float u, float v)
        {
            float patches = Fbm(u, v, 5, 5, 4, 101);
            float dry = Fbm(u, v, 3, 3, 3, 102);
            float blades = Fbm(u, v, 90, 26, 2, 103);
            float clumps = Fbm(u, v, 26, 26, 3, 104);
            Color colour = Color.Lerp(C(62, 84, 44), C(96, 118, 62), patches);
            colour = Color.Lerp(colour, C(128, 124, 78), Mathf.Clamp01((dry - 0.58f) * 2.2f));
            colour = Shade(colour, 0.72f + blades * 0.55f + clumps * 0.18f);
            return new Sample(colour, clumps * 0.6f + blades * 0.4f, 0.06f + patches * 0.05f);
        }

        private static Sample Gravel(float u, float v)
        {
            float id;
            float distance = Cells(u, v, 34, 201, out id);
            float fine = Fbm(u, v, 60, 60, 3, 202);
            float dirt = Fbm(u, v, 4, 4, 4, 203);
            // Each stone its own grey or tan, domed, with packed earth
            // between them and traffic dirt over the lot.
            Color stone = Color.Lerp(C(118, 110, 100), C(172, 162, 146), id);
            if (id > 0.82f)
                stone = C(150, 128, 104);
            float dome = Mathf.Clamp01(1f - distance * 1.7f);
            Color colour = Color.Lerp(C(110, 100, 86), stone, Mathf.Clamp01(dome * 1.6f));
            colour = Color.Lerp(colour, C(124, 108, 88), Mathf.Clamp01((dirt - 0.45f) * 1.2f));
            colour = Shade(colour, 0.87f + dome * 0.17f + fine * 0.10f);
            return new Sample(colour, dome, 0.10f + dome * 0.12f);
        }

        private static Sample Concrete(float u, float v)
        {
            // Two precast panels to the 4 m tile, form ties, pitting, and
            // rain streaks running down from the seams. v is up a wall.
            float seamU = Seam(u, 2);
            float seamV = Seam(v, 2);
            float seam = Mathf.Min(seamU, seamV);
            float mottle = Fbm(u, v, 6, 6, 4, 301);
            float fine = Fbm(u, v, 80, 80, 2, 302);
            float streaks = Fbm(u, v, 46, 3, 3, 303);
            float panel = Hash(304, Mathf.FloorToInt(u * 2f), Mathf.FloorToInt(v * 2f));
            Color colour = Color.Lerp(C(158, 156, 148), C(184, 182, 172), mottle);
            colour = Shade(colour, 0.94f + panel * 0.10f + fine * 0.10f);
            colour = Color.Lerp(colour, C(122, 120, 112),
                Mathf.Clamp01((streaks - 0.55f) * 1.6f) * 0.55f);
            colour = Color.Lerp(C(88, 87, 82), colour, Mathf.Clamp01(seam * 26f));
            float tie = Tie(u, v);
            colour = Color.Lerp(C(96, 94, 90), colour, tie);
            float height = 0.55f + mottle * 0.2f + fine * 0.15f;
            height = Mathf.Lerp(0.05f, height, Mathf.Clamp01(seam * 26f));
            return new Sample(colour, Mathf.Lerp(0.15f, height, tie),
                0.14f + mottle * 0.10f);
        }

        /// <summary>Distance to the nearest seam, in tile units.</summary>
        private static float Seam(float t, int panels)
        {
            float f = t * panels - Mathf.Floor(t * panels);
            return Mathf.Min(f, 1f - f) / panels;
        }

        private static float Tie(float u, float v)
        {
            // Form-tie holes at the quarters of each panel.
            float x = Mathf.Abs((u * 2f - Mathf.Floor(u * 2f)) - 0.5f);
            float y = Mathf.Abs((v * 2f - Mathf.Floor(v * 2f)) - 0.5f);
            float d = Mathf.Sqrt(Mathf.Pow(Mathf.Abs(x - 0.25f), 2f) +
                                 Mathf.Pow(Mathf.Abs(y - 0.25f), 2f));
            return Mathf.Clamp01((d - 0.012f) * 60f);
        }

        private static Sample Earth(float u, float v)
        {
            float grass = Fbm(u, v, 6, 6, 4, 401);
            float clumps = Fbm(u, v, 30, 30, 3, 402);
            float fine = Fbm(u, v, 80, 30, 2, 403);
            Color colour = Color.Lerp(C(112, 94, 70), C(84, 104, 58),
                Mathf.Clamp01((grass - 0.32f) * 2.4f));
            colour = Color.Lerp(colour, C(130, 126, 84),
                Mathf.Clamp01((clumps - 0.62f) * 2f) * 0.6f);
            colour = Shade(colour, 0.74f + fine * 0.4f + clumps * 0.2f);
            return new Sample(colour, clumps * 0.7f + fine * 0.3f, 0.07f);
        }

        private static Sample Wood(float u, float v)
        {
            // Five weathered planks, grain along u, a knot now and then.
            int plank = Mathf.Min(4, Mathf.FloorToInt(v * 5f));
            float inPlank = v * 5f - plank;
            float tone = Hash(451, plank, 0);
            float grain = Fbm(u, v + tone * 0.37f, 4, 90, 3, 452);
            float fine = Fbm(u, v, 30, 160, 2, 453);
            Color colour = Color.Lerp(C(128, 102, 74), C(166, 138, 102), tone);
            colour = Color.Lerp(colour, C(150, 146, 132), 0.22f); // silvered by weather
            colour = Shade(colour, 0.78f + grain * 0.34f + fine * 0.12f);
            float knotU = Hash(454, plank, 1);
            float d = Mathf.Sqrt(Mathf.Pow((u - knotU) * 3f, 2f) +
                                 Mathf.Pow(inPlank - 0.5f, 2f));
            colour = Color.Lerp(C(86, 66, 46), colour, Mathf.Clamp01((d - 0.05f) * 7f));
            float seam = Mathf.Clamp01(Mathf.Min(inPlank, 1f - inPlank) * 22f);
            colour = Color.Lerp(C(62, 50, 38), colour, seam);
            return new Sample(colour, Mathf.Lerp(0.1f, 0.5f + grain * 0.35f, seam),
                0.16f + grain * 0.10f);
        }

        private static Sample Rubber(float u, float v)
        {
            float seam = Mathf.Min(Seam(u, 2), Seam(v, 2));
            float grain = Fbm(u, v, 90, 90, 2, 471);
            float dust = Fbm(u, v, 5, 5, 3, 472);
            float id;
            float pocks = Cells(u, v, 26, 473, out id);
            Color colour = Color.Lerp(C(46, 48, 52), C(68, 70, 76), dust);
            colour = Shade(colour, 0.82f + grain * 0.36f);
            // Old impacts, which is what a ballistic panel is for.
            float hit = id > 0.55f ? Mathf.Clamp01((pocks - 0.05f) * 9f) : 1f;
            colour = Color.Lerp(C(28, 28, 30), colour, hit);
            colour = Color.Lerp(C(24, 24, 26), colour, Mathf.Clamp01(seam * 30f));
            return new Sample(colour,
                Mathf.Lerp(0.1f, 0.5f + grain * 0.3f, Mathf.Min(hit, Mathf.Clamp01(seam * 30f))),
                0.22f + grain * 0.12f);
        }

        private static Sample Sandbag(float u, float v)
        {
            Sample cloth = Cloth(u, v, 481, C(146, 132, 100), C(176, 162, 126), 0.10f);
            float dirt = Fbm(u, v, 5, 5, 4, 482);
            cloth.Colour = Color.Lerp(cloth.Colour, C(118, 102, 78),
                Mathf.Clamp01((dirt - 0.5f) * 1.6f) * 0.7f);
            return cloth;
        }

        private static Sample Paint(float u, float v, int seed, Color dark, Color light)
        {
            float fade = Fbm(u, v, 5, 5, 4, seed);
            float chips = Fbm(u, v, 44, 44, 3, seed + 1);
            float scuffs = Fbm(u, v, 8, 70, 2, seed + 2);
            Color colour = Color.Lerp(dark, light, fade);
            colour = Shade(colour, 0.90f + scuffs * 0.16f);
            float bare = Mathf.Clamp01((chips - 0.70f) * 9f);
            colour = Color.Lerp(colour, C(128, 126, 120), bare);
            return new Sample(colour, 0.55f + fade * 0.2f - bare * 0.3f,
                0.38f + fade * 0.18f - bare * 0.15f);
        }

        private static Sample Steel(float u, float v)
        {
            float id;
            float spangle = Cells(u, v, 18, 521, out id);
            float grime = Fbm(u, v, 5, 5, 4, 522);
            float rust = Fbm(u, v, 30, 6, 3, 523);
            Color colour = Color.Lerp(C(138, 146, 152), C(176, 184, 190), id);
            colour = Shade(colour, 0.86f + grime * 0.22f - spangle * 0.08f);
            float rusty = Mathf.Clamp01((rust - 0.68f) * 5f);
            colour = Color.Lerp(colour, C(138, 94, 66), rusty * 0.8f);
            return new Sample(colour, 0.5f + id * 0.15f + rusty * 0.2f,
                0.52f - rusty * 0.3f + grime * 0.1f, 0.88f - rusty * 0.6f);
        }

        private static Sample Bark(float u, float v)
        {
            // Ridges running up the trunk (v), cracked across.
            float ridges = Fbm(u, v, 34, 4, 3, 541);
            float cracks = Fbm(u, v, 60, 22, 3, 542);
            float tone = Fbm(u, v, 5, 5, 3, 543);
            Color colour = Color.Lerp(C(74, 62, 50), C(118, 102, 84), tone);
            colour = Shade(colour, 0.55f + ridges * 0.75f);
            colour = Color.Lerp(C(48, 40, 34), colour,
                Mathf.Clamp01((cracks - 0.28f) * 3f));
            return new Sample(colour, ridges, 0.10f);
        }

        private static Sample Foliage(float u, float v)
        {
            float id;
            float distance = Cells(u, v, 40, 561, out id);
            float clusters = Fbm(u, v, 7, 7, 4, 562);
            float fine = Fbm(u, v, 90, 90, 2, 563);
            // Leaves in clusters with shadow between them. Deep green, and
            // deliberately not the grass's green, so a treeline separates
            // from the field it stands in.
            Color leaf = Color.Lerp(C(46, 70, 40), C(92, 118, 64), id);
            if (id > 0.86f)
                leaf = C(126, 140, 82);
            float dome = Mathf.Clamp01(1f - distance * 1.5f);
            Color colour = Color.Lerp(C(38, 54, 34), leaf, Mathf.Clamp01(dome * 1.7f));
            colour = Shade(colour, 0.68f + clusters * 0.5f + fine * 0.2f);
            return new Sample(colour, dome * 0.8f + clusters * 0.2f, 0.12f + id * 0.10f);
        }

        private static Sample Mountain(float u, float v)
        {
            float rock = Fbm(u, v, 9, 9, 5, 581);
            float strata = Fbm(u, v, 3, 34, 3, 582);
            float green = Fbm(u, v, 5, 5, 4, 583);
            float fine = Fbm(u, v, 60, 60, 2, 584);
            Color colour = Color.Lerp(C(104, 110, 116), C(150, 152, 150), rock);
            colour = Color.Lerp(colour, C(82, 100, 72),
                Mathf.Clamp01((green - 0.38f) * 2f) * 0.75f);
            colour = Shade(colour, 0.78f + strata * 0.3f + fine * 0.14f);
            return new Sample(colour, rock, 0.10f);
        }

        /// <summary>An original charcoal-slate camouflage: broad shapes, a
        /// second scale over them, and small pale flecks, all under a weave.
        /// Grey-blue rather than green, so a bot never matches the grass or
        /// the trees behind him.</summary>
        private static Sample Camo(float u, float v)
        {
            float broad = Fbm(u, v, 4, 4, 4, 621);
            float middle = Fbm(u, v, 9, 9, 4, 622);
            float flecks = Fbm(u, v, 22, 22, 3, 623);
            Color colour = C(86, 92, 102);
            colour = Color.Lerp(colour, C(58, 62, 72), Mathf.Clamp01((broad - 0.46f) * 7f));
            colour = Color.Lerp(colour, C(112, 118, 126),
                Mathf.Clamp01((0.40f - broad) * 7f));
            colour = Color.Lerp(colour, C(74, 80, 76), Mathf.Clamp01((middle - 0.56f) * 8f));
            colour = Color.Lerp(colour, C(46, 48, 56), Mathf.Clamp01((middle - 0.70f) * 10f));
            colour = Color.Lerp(colour, C(140, 138, 126),
                Mathf.Clamp01((flecks - 0.74f) * 12f));
            float weave = Weave(u, v, 150f);
            return new Sample(Shade(colour, 0.92f + weave * 0.14f),
                0.5f + weave * 0.25f, 0.16f);
        }

        private static Sample Cloth(float u, float v, int seed, Color dark, Color light,
            float smoothness)
        {
            float fade = Fbm(u, v, 5, 5, 4, seed);
            float weave = Weave(u, v, 130f);
            Color colour = Shade(Color.Lerp(dark, light, fade), 0.90f + weave * 0.18f);
            return new Sample(colour, 0.5f + weave * 0.3f, smoothness + fade * 0.06f);
        }

        private static Sample Skin(float u, float v)
        {
            float tone = Fbm(u, v, 6, 6, 3, 641);
            float fine = Fbm(u, v, 60, 60, 2, 642);
            Color colour = Shade(Color.Lerp(C(196, 152, 124), C(222, 182, 152), tone),
                0.94f + fine * 0.10f);
            return new Sample(colour, 0.5f + fine * 0.1f, 0.34f);
        }

        private static Sample Polymer(float u, float v)
        {
            float speckle = Fbm(u, v, 110, 110, 2, 661);
            float wear = Fbm(u, v, 6, 6, 3, 662);
            Color colour = Shade(Color.Lerp(C(56, 58, 64), C(80, 83, 90), wear),
                0.86f + speckle * 0.28f);
            return new Sample(colour, 0.5f + speckle * 0.25f, 0.34f + wear * 0.14f, 0.12f);
        }

        private static float Weave(float u, float v, float threads)
        {
            float x = Mathf.Abs(Mathf.Sin(u * threads * Mathf.PI));
            float y = Mathf.Abs(Mathf.Sin(v * threads * Mathf.PI));
            return (x + y) * 0.5f;
        }

        // ---- Noise ------------------------------------------------------------------

        private struct Sample
        {
            public Color Colour;
            public float Height;
            public float Smoothness;
            public float Metallic;

            public Sample(Color colour, float height, float smoothness)
                : this(colour, height, smoothness, 0f)
            {
            }

            public Sample(Color colour, float height, float smoothness, float metallic)
            {
                Colour = colour;
                Height = height;
                Smoothness = smoothness;
                Metallic = metallic;
            }
        }

        private sealed class Surface
        {
            public int Size;
            public Color[] Albedo;
            public float[] Height;
            public float[] Smoothness;
            public float[] Metallic;
        }

        private delegate Sample Painter(float u, float v);

        private static Surface Make(int size, Painter paint)
        {
            Surface surface = new Surface
            {
                Size = size,
                Albedo = new Color[size * size],
                Height = new float[size * size],
                Smoothness = new float[size * size],
                Metallic = new float[size * size]
            };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Sample sample = paint((x + 0.5f) / size, (y + 0.5f) / size);
                    int i = y * size + x;
                    surface.Albedo[i] = sample.Colour;
                    surface.Height[i] = sample.Height;
                    surface.Smoothness[i] = Mathf.Clamp01(sample.Smoothness);
                    surface.Metallic[i] = Mathf.Clamp01(sample.Metallic);
                }
            }
            return surface;
        }

        private static Color C(int r, int g, int b)
        {
            return new Color(r / 255f, g / 255f, b / 255f, 1f);
        }

        private static Color Shade(Color colour, float factor)
        {
            return new Color(Mathf.Clamp01(colour.r * factor),
                Mathf.Clamp01(colour.g * factor), Mathf.Clamp01(colour.b * factor), 1f);
        }

        private static float Hash(int seed, int x, int y)
        {
            uint h = (uint)(seed * 374761393 + x * 668265263 + y * 1442695041 +
                            1013904223);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
        }

        /// <summary>Wrapping value noise: period cells across the tile, so
        /// every texture tiles by construction rather than by inspection.</summary>
        private static float Noise(float u, float v, int periodX, int periodY, int seed)
        {
            float x = u * periodX;
            float y = v * periodY;
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float tx = Smooth(x - x0);
            float ty = Smooth(y - y0);
            float a = Lattice(seed, x0, y0, periodX, periodY);
            float b = Lattice(seed, x0 + 1, y0, periodX, periodY);
            float c = Lattice(seed, x0, y0 + 1, periodX, periodY);
            float d = Lattice(seed, x0 + 1, y0 + 1, periodX, periodY);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        private static float Lattice(int seed, int x, int y, int periodX, int periodY)
        {
            return Hash(seed, ((x % periodX) + periodX) % periodX,
                ((y % periodY) + periodY) % periodY);
        }

        private static float Smooth(float t)
        {
            return t * t * (3f - 2f * t);
        }

        private static float Fbm(float u, float v, int periodX, int periodY, int octaves,
            int seed)
        {
            float total = 0f;
            float amplitude = 0.5f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                total += Noise(u, v, periodX, periodY, seed + i * 37) * amplitude;
                norm += amplitude;
                periodX *= 2;
                periodY *= 2;
                amplitude *= 0.5f;
            }
            return total / norm;
        }

        /// <summary>Distance to the nearest seeded point, in cell units,
        /// and that cell's identity: stones, leaves, galvanised spangle.</summary>
        private static float Cells(float u, float v, int cells, int seed, out float id)
        {
            float x = u * cells;
            float y = v * cells;
            int cellX = Mathf.FloorToInt(x);
            int cellY = Mathf.FloorToInt(y);
            float best = 10f;
            id = 0f;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = cellX + dx;
                    int cy = cellY + dy;
                    int wrappedX = ((cx % cells) + cells) % cells;
                    int wrappedY = ((cy % cells) + cells) % cells;
                    float px = cx + 0.15f + Hash(seed, wrappedX, wrappedY) * 0.7f;
                    float py = cy + 0.15f + Hash(seed + 9, wrappedX, wrappedY) * 0.7f;
                    float distance = Mathf.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                    if (distance < best)
                    {
                        best = distance;
                        id = Hash(seed + 18, wrappedX, wrappedY);
                    }
                }
            }
            return best;
        }

        // ---- Assets -------------------------------------------------------------------

        private static void Dress(Material material, string name, Surface surface,
            float normalStrength, Color tint)
        {
            if (material == null)
                return;
            int size = surface.Size;
            Color32[] albedo = new Color32[size * size];
            Color32[] gloss = new Color32[size * size];
            for (int i = 0; i < albedo.Length; i++)
            {
                Color c = surface.Albedo[i];
                albedo[i] = new Color32((byte)(Mathf.Clamp01(c.r) * 255f),
                    (byte)(Mathf.Clamp01(c.g) * 255f), (byte)(Mathf.Clamp01(c.b) * 255f), 255);
                // URP Lit: metallic in red, smoothness in alpha.
                gloss[i] = new Color32((byte)(surface.Metallic[i] * 255f), 0, 0,
                    (byte)(surface.Smoothness[i] * 255f));
            }
            material.SetTexture("_BaseMap", Write(name, size, size, albedo,
                TextureImporterType.Default, true, true));
            material.SetTexture("_BumpMap", Write(name + "Normal", size, size,
                NormalMap(surface, normalStrength), TextureImporterType.NormalMap,
                false, true));
            material.SetTexture("_MetallicGlossMap", Write(name + "Gloss", size, size,
                gloss, TextureImporterType.Default, false, true));
            material.EnableKeyword("_NORMALMAP");
            // URP Lit's keyword, not built-in Standard's _METALLICGLOSSMAP:
            // with the wrong one the map is never sampled and the scalars
            // below (both 1) would make every surface smooth chrome.
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.DisableKeyword("_METALLICGLOSSMAP");
            material.SetFloat("_BumpScale", 1f);
            // The maps carry both; these are their multipliers.
            material.SetFloat("_Metallic", 1f);
            material.SetFloat("_Smoothness", 1f);
            material.SetColor("_BaseColor", tint);
            material.color = tint;
            EditorUtility.SetDirty(material);
        }

        private static Color32[] NormalMap(Surface surface, float strength)
        {
            int size = surface.Size;
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float left = surface.Height[y * size + (x - 1 + size) % size];
                    float right = surface.Height[y * size + (x + 1) % size];
                    float down = surface.Height[((y - 1 + size) % size) * size + x];
                    float up = surface.Height[((y + 1) % size) * size + x];
                    Vector3 normal = new Vector3((left - right) * strength,
                        (down - up) * strength, 1f).normalized;
                    pixels[y * size + x] = new Color32(
                        (byte)((normal.x * 0.5f + 0.5f) * 255f),
                        (byte)((normal.y * 0.5f + 0.5f) * 255f),
                        (byte)((normal.z * 0.5f + 0.5f) * 255f), 255);
                }
            }
            return pixels;
        }

        /// <summary>
        /// A PNG under Assets, rewritten in place only when its bytes
        /// change, so the .meta and GUID a material points at are stable
        /// across setups and machines. Import settings are stated rather
        /// than inherited: sRGB only for albedo, alpha kept (it is the
        /// smoothness), mipmaps, anisotropy for gravel seen at a grazing
        /// angle, and wrapping, because the UVs run past 1 on purpose.
        /// </summary>
        private static Texture2D Write(string name, int width, int height, Color32[] pixels,
            TextureImporterType type, bool srgb, bool wrapV)
        {
            string path = Stage4Build.Root + "/Textures/" + name + ".png";
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            byte[] png = texture.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(texture);

            string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", path));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            if (!File.Exists(full) || !Same(File.ReadAllBytes(full), png))
            {
                File.WriteAllBytes(full, png);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && (importer.textureType != type ||
                    importer.sRGBTexture != srgb || !importer.mipmapEnabled ||
                    importer.anisoLevel != 8 ||
                    importer.wrapModeU != TextureWrapMode.Repeat ||
                    importer.wrapModeV != (wrapV ? TextureWrapMode.Repeat : TextureWrapMode.Clamp) ||
                    importer.alphaSource != TextureImporterAlphaSource.FromInput ||
                    importer.alphaIsTransparency))
            {
                importer.textureType = type;
                importer.sRGBTexture = srgb;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.wrapModeU = TextureWrapMode.Repeat;
                importer.wrapModeV = wrapV ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }
            Texture2D loaded = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (loaded == null)
                throw new InvalidOperationException("Generated texture did not import: " + path);
            return loaded;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }
    }
}
