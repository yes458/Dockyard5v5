using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Maps
{
    /// <summary>
    /// Every texture and material the art pass uses, generated here:
    /// no downloaded asset, no borrowed logo or lettering. The look
    /// is clean geometry rather than realism - precast concrete with
    /// seams and tie holes, corrugated containers with painted codes,
    /// shutter doors, recessed racking, an office facade, flat sea -
    /// in low-saturation colours with the contrast spent on edges,
    /// stripes and signs, because an enemy has to read against all of
    /// it. Textures are small (128-512), mipmapped, anisotropic for
    /// ground seen at a grazing angle, and seeded, so a rebuild is
    /// pixel-identical and screenshots compare. Total generation is
    /// about two and a half million pixels of cheap value noise,
    /// which is the lazy-build budget stated in the report; the entry
    /// times the whole build so the real number is measured, not this
    /// comment.
    ///
    /// One texture per material, in _BaseMap only: the Editor
    /// persistence remaps that slot, and a normal map would be a
    /// second reference to lose. Corrugation is painted shading plus
    /// real corner posts and rails, not displaced geometry - a rib
    /// that stands proud of a container collider is an air wall.
    /// Colours below are sRGB bytes; material tints go through
    /// Color.linear so a tint means what it looks like.
    /// </summary>
    internal sealed class DockyardArtKit
    {
        private readonly MapInstance _map;
        private readonly Dictionary<string, Material> _materials =
            new Dictionary<string, Material>();

        // Ground and wall tints over one texture each: warm attacker,
        // cool defender, A warm, B cool, lanes near neutral.
        public readonly Material GroundWarm, GroundA, GroundLane,
            GroundB, GroundCool, GroundTunnel, Apron;
        public readonly Material WallWarm, WallNeutral, WallCool,
            WarehouseWall, TunnelWall, Coping;
        public readonly Material[] ContainerSide = new Material[4];
        public readonly Material[] ContainerDoor = new Material[4];
        public readonly Material[] ContainerTop = new Material[4];
        public readonly Material Crate, MetalCrate, Column, Deck,
            Roof, Ceiling, Shutter, Racking, Office, Sea, Hazard,
            Drain, WindowGlow, LampGlow;
        public readonly Material SteelDark, Steel, SteelPale, White,
            Yellow, Orange, Blue, Teal, Red, ConcretePale, Hull;

        public DockyardArtKit(MapInstance map)
        {
            _map = map;
            Texture2D ground = GroundTexture();
            GroundWarm = Lit("Art Ground Warm", ground, C(208, 198, 184), 0.06f);
            GroundA = Lit("Art Ground A", ground, C(212, 198, 180), 0.06f);
            GroundLane = Lit("Art Ground Lane", ground, C(200, 199, 192), 0.06f);
            GroundB = Lit("Art Ground B", ground, C(192, 200, 208), 0.14f);
            GroundCool = Lit("Art Ground Cool", ground, C(194, 202, 210), 0.06f);
            GroundTunnel = Lit("Art Ground Tunnel", ground, C(180, 186, 192), 0.12f);
            Apron = Lit("Art Apron", ground, C(168, 170, 168), 0.05f);

            Texture2D wall = WallTexture();
            WallWarm = Lit("Art Wall Warm", wall, C(224, 216, 202), 0.07f);
            WallNeutral = Lit("Art Wall Neutral", wall, C(218, 218, 212), 0.07f);
            WallCool = Lit("Art Wall Cool", wall, C(206, 214, 224), 0.07f);
            WarehouseWall = Lit("Art Warehouse Wall", WarehouseTexture(),
                Color.white, 0.22f);
            TunnelWall = Lit("Art Tunnel Wall", TunnelTexture(),
                Color.white, 0.10f);
            Coping = Solid("Art Coping", C(74, 82, 92), 0.25f);

            // Four container liveries, each with its own painted code.
            // Low saturation, one warm pair and one cool pair; the
            // white code and roof stripe are the contrast.
            Color32[] hulls =
            {
                new Color32(154, 84, 62, 255), new Color32(66, 96, 128, 255),
                new Color32(74, 116, 102, 255), new Color32(150, 138, 116, 255)
            };
            string[] codes = { "DKU-2041", "HBR-1187", "NPT-5306", "QAY-0724" };
            string[] names = { "Rust", "Blue", "Green", "Sand" };
            for (int i = 0; i < 4; i++)
            {
                ContainerSide[i] = Lit("Art Container " + names[i],
                    ContainerSideTexture(hulls[i], codes[i], 700 + i * 31),
                    Color.white, 0.32f);
                ContainerDoor[i] = Lit("Art Container Door " + names[i],
                    ContainerDoorTexture(hulls[i], 760 + i * 31),
                    Color.white, 0.32f);
                ContainerTop[i] = Solid("Art Container Top " + names[i],
                    new Color(hulls[i].r / 255f * 0.86f,
                        hulls[i].g / 255f * 0.86f,
                        hulls[i].b / 255f * 0.86f, 1f).linear, 0.30f);
            }

            Crate = Lit("Art Crate", CrateTexture(), Color.white, 0.06f);
            MetalCrate = Lit("Art Metal Crate", MetalCrateTexture(),
                Color.white, 0.38f);
            Column = Lit("Art Column", ColumnTexture(), Color.white, 0.35f);
            Deck = Lit("Art Deck", DeckTexture(), Color.white, 0.42f);
            Roof = Lit("Art Roof", RoofTexture(), Color.white, 0.30f);
            // Faint self-light as fake bounce: r1 capture ceiling read
            // dead black under the three point lights.
            Ceiling = Emissive("Art Ceiling", C(196, 202, 208),
                new Color(0.30f, 0.32f, 0.35f));
            Shutter = Lit("Art Shutter", ShutterTexture(), Color.white, 0.40f);
            Racking = Lit("Art Racking", RackingTexture(), Color.white, 0.12f);
            Office = Lit("Art Office", OfficeTexture(), Color.white, 0.18f);
            Sea = Lit("Art Sea", SeaTexture(), Color.white, 0.55f);
            Hazard = Lit("Art Hazard", HazardTexture(), Color.white, 0.15f);
            Drain = Lit("Art Drain", DrainTexture(), Color.white, 0.30f);
            // Daylight panes and lamp diffusers are the only emissives,
            // pushed just past the bloom threshold of 1.0 the graphics
            // tiers set, so they glow a little in the exe and simply
            // read bright in a capture without post.
            WindowGlow = Emissive("Art Window Glow", C(178, 208, 228),
                new Color(0.55f, 0.72f, 0.90f) * 1.35f);
            LampGlow = Emissive("Art Lamp Glow", C(240, 236, 220),
                new Color(1f, 0.94f, 0.80f) * 1.7f);

            SteelDark = Solid("Art Steel Dark", C(56, 64, 76), 0.40f);
            Steel = Solid("Art Steel", C(96, 110, 126), 0.42f);
            SteelPale = Solid("Art Steel Pale", C(168, 178, 188), 0.38f);
            White = Solid("Art White", C(232, 234, 232), 0.20f);
            Yellow = Solid("Art Yellow", C(216, 172, 64), 0.25f);
            Orange = Solid("Art Orange", C(204, 110, 54), 0.25f);
            Blue = Solid("Art Blue", C(62, 102, 150), 0.25f);
            Teal = Solid("Art Teal", C(58, 128, 130), 0.25f);
            Red = Solid("Art Red", C(164, 66, 58), 0.25f);
            ConcretePale = Solid("Art Concrete Pale", C(196, 196, 188), 0.07f);
            Hull = Solid("Art Hull", C(48, 66, 86), 0.35f);
        }

        private static Color C(int r, int g, int b)
        {
            return new Color(r / 255f, g / 255f, b / 255f, 1f).linear;
        }

        private Material Lit(string key, Texture2D texture, Color tint,
            float smoothness)
        {
            Material material;
            if (_materials.TryGetValue(key, out material))
                return material;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            material = new Material(shader) { name = "Dockyard " + key };
            if (texture != null && material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", tint);
            material.color = tint;
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", 0f);
            _materials[key] = material;
            _map.GeneratedMaterials.Add(material);
            return material;
        }

        private Material Solid(string key, Color colour, float smoothness)
        {
            return Lit(key, null, colour, smoothness);
        }

        private Material Emissive(string key, Color colour, Color emission)
        {
            Material material = Lit(key, null, colour, 0.2f);
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission);
                material.globalIlluminationFlags =
                    MaterialGlobalIlluminationFlags.None;
            }
            return material;
        }

        // ---- canvas ----------------------------------------------------

        private sealed class Canvas
        {
            public readonly int W, H;
            public readonly Color32[] Pixels;
            public Canvas(int w, int h)
            {
                W = w; H = h; Pixels = new Color32[w * h];
            }
            public void Paint(Func<float, float, Color32> painter)
            {
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                        Pixels[y * W + x] =
                            painter((x + 0.5f) / W, (y + 0.5f) / H);
            }
            /// <summary>Rectangle in 0..1 texture space, v up.</summary>
            public void Rect(float u0, float v0, float u1, float v1,
                Color32 colour)
            {
                int x0 = Mathf.Max(0, Mathf.RoundToInt(u0 * W));
                int x1 = Mathf.Min(W, Mathf.RoundToInt(u1 * W));
                int y0 = Mathf.Max(0, Mathf.RoundToInt(v0 * H));
                int y1 = Mathf.Min(H, Mathf.RoundToInt(v1 * H));
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                        Pixels[y * W + x] = colour;
            }
            public Texture2D ToTexture(MapInstance map, string name,
                bool wrapV)
            {
                Texture2D texture = new Texture2D(W, H,
                    TextureFormat.RGBA32, true)
                {
                    name = "Dockyard " + name,
                    wrapModeU = TextureWrapMode.Repeat,
                    wrapModeV = wrapV ? TextureWrapMode.Repeat
                        : TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 8
                };
                texture.SetPixels32(Pixels);
                texture.Apply(true, false);
                map.GeneratedTextures.Add(texture);
                return texture;
            }
        }

        private static Color32 Rgb(int r, int g, int b)
        {
            return new Color32((byte)r, (byte)g, (byte)b, 255);
        }

        private static Color32 Shade(Color32 c, float f)
        {
            return new Color32(
                (byte)Mathf.Clamp(c.r * f, 0f, 255f),
                (byte)Mathf.Clamp(c.g * f, 0f, 255f),
                (byte)Mathf.Clamp(c.b * f, 0f, 255f), 255);
        }

        private static Color32 Mix(Color32 a, Color32 b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Color32(
                (byte)(a.r + (b.r - a.r) * t),
                (byte)(a.g + (b.g - a.g) * t),
                (byte)(a.b + (b.b - a.b) * t), 255);
        }

        private static float Hash(int seed, int x, int y)
        {
            int h = seed * 374761393 + x * 668265263 + y * 1274126177;
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }

        /// <summary>Wrapping value noise, period cells across the tile.</summary>
        private static float Noise(float u, float v, int px, int py, int seed)
        {
            float x = u * px, y = v * py;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash(seed, Mod(ix, px), Mod(iy, py));
            float b = Hash(seed, Mod(ix + 1, px), Mod(iy, py));
            float c = Hash(seed, Mod(ix, px), Mod(iy + 1, py));
            float d = Hash(seed, Mod(ix + 1, px), Mod(iy + 1, py));
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static int Mod(int a, int n)
        {
            int r = a % n;
            return r < 0 ? r + n : r;
        }

        private static float Seam(float t, int panels)
        {
            float f = t * panels - Mathf.Floor(t * panels);
            return Mathf.Min(f, 1f - f) / panels;
        }

        // ---- painted lettering (3x5, codes and stencils only) -----------

        private static readonly Dictionary<char, string> Glyphs =
            new Dictionary<char, string>
        {
            { '0', "111101101101111" }, { '1', "010110010010111" },
            { '2', "111001111100111" }, { '3', "111001111001111" },
            { '4', "101101111001001" }, { '5', "111100111001111" },
            { '6', "111100111101111" }, { '7', "111001010010010" },
            { '8', "111101111101111" }, { '9', "111101111001111" },
            { 'A', "010101111101101" }, { 'B', "110101110101110" },
            { 'C', "011100100100011" }, { 'D', "110101101101110" },
            { 'E', "111100110100111" }, { 'G', "011100101101011" },
            { 'H', "101101111101101" }, { 'I', "111010010010111" },
            { 'K', "101110100110101" }, { 'L', "100100100100111" },
            { 'M', "101111111101101" }, { 'N', "101111111111101" },
            { 'O', "010101101101010" }, { 'P', "110101110100100" },
            { 'Q', "010101101110011" }, { 'R', "110101110110101" },
            { 'S', "011100010001110" }, { 'T', "111010010010010" },
            { 'U', "101101101101111" }, { 'V', "101101101101010" },
            { 'W', "101101111111101" }, { 'X', "101101010101101" },
            { 'Y', "101101010010010" }, { '-', "000000111000000" },
            { ' ', "000000000000000" }
        };

        /// <summary>Paint text with its top-left at (u, v); cell is one
        /// font pixel in u units. Unknown letters paint as spaces.</summary>
        private static void PaintText(Canvas canvas, string text, float u,
            float v, float cell, Color32 colour)
        {
            float cellV = cell * canvas.W / canvas.H;
            for (int i = 0; i < text.Length; i++)
            {
                string glyph;
                if (!Glyphs.TryGetValue(text[i], out glyph))
                    glyph = Glyphs[' '];
                float x = u + i * cell * 4f;
                for (int row = 0; row < 5; row++)
                    for (int col = 0; col < 3; col++)
                        if (glyph[row * 3 + col] == '1')
                            canvas.Rect(x + col * cell,
                                v - (row + 1) * cellV,
                                x + (col + 1) * cell, v - row * cellV,
                                colour);
            }
        }

        // ---- textures ----------------------------------------------------

        /// <summary>Near-white concrete so region tints do the colour:
        /// two slabs to the tile (the tile is 6 m), saw-cut seams, a
        /// little mottling and faint tyre polish. Low contrast on
        /// purpose - the floor is what enemies stand on.</summary>
        private Texture2D GroundTexture()
        {
            Canvas canvas = new Canvas(512, 512);
            canvas.Paint(delegate(float u, float v)
            {
                float mottle = Noise(u, v, 6, 6, 11);
                float fine = Noise(u, v, 90, 90, 12);
                float stain = Noise(u, v, 3, 3, 13);
                float slab = Hash(14, Mathf.FloorToInt(u * 2f),
                    Mathf.FloorToInt(v * 2f));
                Color32 colour = Mix(Rgb(224, 224, 220), Rgb(244, 244, 240),
                    mottle);
                colour = Shade(colour, 0.96f + slab * 0.05f + fine * 0.05f);
                colour = Mix(colour, Rgb(196, 194, 188),
                    Mathf.Clamp01((stain - 0.62f) * 1.8f) * 0.5f);
                float seam = Mathf.Min(Seam(u, 2), Seam(v, 2));
                colour = Mix(Rgb(128, 128, 124), colour,
                    Mathf.Clamp01(seam * 90f));
                float joint = Mathf.Min(Seam(u, 1), Seam(v, 1));
                colour = Mix(Rgb(104, 104, 100), colour,
                    Mathf.Clamp01(joint * 130f));
                return colour;
            });
            return canvas.ToTexture(_map, "Art Ground", true);
        }

        /// <summary>Precast wall, one tile 6 m wide and the full 5 m
        /// high: dark plinth, three panels, a horizontal seam, tie
        /// holes, rain streaks, a pale top band under the coping.</summary>
        private Texture2D WallTexture()
        {
            Canvas canvas = new Canvas(512, 512);
            canvas.Paint(delegate(float u, float v)
            {
                float mottle = Noise(u, v, 7, 5, 21);
                float fine = Noise(u, v, 80, 60, 22);
                float streak = Noise(u, v, 40, 2, 23);
                Color32 colour = Mix(Rgb(226, 226, 222), Rgb(246, 246, 242),
                    mottle);
                colour = Shade(colour, 0.97f + fine * 0.05f);
                colour = Mix(colour, Rgb(198, 198, 192),
                    Mathf.Clamp01((streak - 0.58f) * 1.7f) * 0.45f *
                    Mathf.Clamp01(v * 2f));
                float seam = Mathf.Min(Seam(u, 3),
                    Mathf.Abs(v - 0.52f) * 0.7f);
                colour = Mix(Rgb(140, 140, 136), colour,
                    Mathf.Clamp01(seam * 80f));
                // Tie holes at panel quarters.
                float px = Mathf.Abs((u * 3f - Mathf.Floor(u * 3f)) - 0.5f);
                float py = Mathf.Min(Mathf.Abs(v - 0.30f),
                    Mathf.Abs(v - 0.74f));
                float d = Mathf.Sqrt(Mathf.Pow(Mathf.Abs(px - 0.25f) / 3f, 2f) +
                    py * py);
                colour = Mix(Rgb(150, 150, 146), colour,
                    Mathf.Clamp01((d - 0.006f) * 220f));
                if (v < 0.13f) // plinth, scuffed
                    colour = Mix(Rgb(118, 120, 122), Rgb(140, 142, 144),
                        mottle + fine * 0.4f);
                if (v > 0.94f)
                    colour = Rgb(206, 208, 206);
                return colour;
            });
            return canvas.ToTexture(_map, "Art Wall", false);
        }

        /// <summary>Warehouse inside: concrete wainscot to 1.2 m, pale
        /// blue-grey corrugation above, columns painted in the tile
        /// rhythm. Pale on purpose - the room has two point lights and
        /// no sun, and dark walls were the greybox complaint.</summary>
        private Texture2D WarehouseTexture()
        {
            Canvas canvas = new Canvas(512, 512);
            canvas.Paint(delegate(float u, float v)
            {
                float fine = Noise(u, v, 70, 50, 31);
                if (v < 0.24f)
                {
                    Color32 low = Mix(Rgb(150, 158, 166), Rgb(170, 178, 186),
                        Noise(u, v, 6, 3, 32));
                    low = Shade(low, 0.97f + fine * 0.05f);
                    if (v > 0.215f)
                        low = Rgb(62, 102, 150); // painted blue line
                    return low;
                }
                float rib = Mathf.Abs((u * 24f - Mathf.Floor(u * 24f)) - 0.5f);
                Color32 colour = Mix(Rgb(176, 188, 200), Rgb(204, 214, 224),
                    rib * 2f);
                colour = Shade(colour, 0.98f + fine * 0.04f);
                float seam = Seam(u, 3);
                colour = Mix(Rgb(120, 132, 146), colour,
                    Mathf.Clamp01(seam * 110f));
                if (Mathf.Abs(v - 0.62f) < 0.006f)
                    colour = Rgb(130, 142, 156);
                return colour;
            });
            return canvas.ToTexture(_map, "Art Warehouse Wall", false);
        }

        /// <summary>Tunnel concrete: dark scuffed base, teal wayfinding
        /// band above head height, panel seams, cable shadow line.</summary>
        private Texture2D TunnelTexture()
        {
            Canvas canvas = new Canvas(512, 512);
            canvas.Paint(delegate(float u, float v)
            {
                float mottle = Noise(u, v, 6, 5, 41);
                float fine = Noise(u, v, 80, 60, 42);
                Color32 colour = Mix(Rgb(178, 184, 188), Rgb(200, 206, 210),
                    mottle);
                colour = Shade(colour, 0.97f + fine * 0.05f);
                float seam = Mathf.Min(Seam(u, 3),
                    Mathf.Abs(v - 0.55f) * 0.7f);
                colour = Mix(Rgb(118, 124, 130), colour,
                    Mathf.Clamp01(seam * 80f));
                if (v < 0.16f)
                    colour = Mix(Rgb(96, 104, 112), Rgb(120, 128, 136),
                        mottle + fine * 0.4f);
                if (v > 0.50f && v < 0.565f)
                    colour = Rgb(58, 128, 130);
                if (v > 0.86f)
                    colour = Shade(colour, 0.86f);
                return colour;
            });
            return canvas.ToTexture(_map, "Art Tunnel Wall", false);
        }

        private Texture2D ContainerSideTexture(Color32 hull, string code,
            int seed)
        {
            Canvas canvas = new Canvas(512, 256);
            canvas.Paint(delegate(float u, float v)
            {
                float rib = Mathf.Abs((u * 20f - Mathf.Floor(u * 20f)) - 0.5f);
                Color32 colour = Shade(hull, 0.70f + rib * 0.58f);
                colour = Shade(colour,
                    0.97f + Noise(u, v, 30, 10, seed) * 0.06f);
                // Grime at the foot, sun-faded top rail.
                colour = Mix(Shade(hull, 0.55f), colour,
                    Mathf.Clamp01(v * 7f));
                if (v > 0.93f || v < 0.045f)
                    colour = Shade(hull, 0.68f);
                return colour;
            });
            Color32 paint = Rgb(236, 238, 236);
            canvas.Rect(0.03f, 0.80f, 0.97f, 0.845f, paint);
            PaintText(canvas, code, 0.06f, 0.76f, 0.011f, paint);
            PaintText(canvas, "DOCKYARD", 0.62f, 0.76f, 0.011f, paint);
            PaintText(canvas, "MAX 30480", 0.06f, 0.24f, 0.007f,
                Mix(hull, paint, 0.75f));
            return canvas.ToTexture(_map, "Art Container " + code, false);
        }

        private Texture2D ContainerDoorTexture(Color32 hull, int seed)
        {
            Canvas canvas = new Canvas(256, 256);
            canvas.Paint(delegate(float u, float v)
            {
                float rib = Mathf.Abs((u * 8f - Mathf.Floor(u * 8f)) - 0.5f);
                Color32 colour = Shade(hull, 0.68f + rib * 0.56f);
                colour = Shade(colour,
                    0.97f + Noise(u, v, 16, 16, seed) * 0.06f);
                colour = Mix(Shade(hull, 0.55f), colour,
                    Mathf.Clamp01(v * 7f));
                if (v > 0.93f || v < 0.045f)
                    colour = Shade(hull, 0.66f);
                if (Mathf.Abs(u - 0.5f) < 0.008f)
                    colour = Shade(hull, 0.45f);
                return colour;
            });
            // Four locking rods with handles and cams.
            Color32 rod = Rgb(196, 202, 208);
            Color32 dark = Rgb(70, 78, 88);
            float[] rods = { 0.14f, 0.38f, 0.62f, 0.86f };
            for (int i = 0; i < rods.Length; i++)
            {
                canvas.Rect(rods[i] - 0.016f, 0.05f, rods[i] + 0.016f,
                    0.95f, dark);
                canvas.Rect(rods[i] - 0.009f, 0.05f, rods[i] + 0.009f,
                    0.95f, rod);
                canvas.Rect(rods[i] - 0.045f, 0.40f, rods[i] + 0.045f,
                    0.45f, dark);
                canvas.Rect(rods[i] - 0.03f, 0.90f, rods[i] + 0.03f,
                    0.95f, dark);
                canvas.Rect(rods[i] - 0.03f, 0.05f, rods[i] + 0.03f,
                    0.10f, dark);
            }
            return canvas.ToTexture(_map, "Art Container Door " + seed, false);
        }

        private Texture2D CrateTexture()
        {
            Canvas canvas = new Canvas(256, 256);
            canvas.Paint(delegate(float u, float v)
            {
                float grain = Noise(u, v, 4, 60, 51);
                float plank = Hash(52, 0, Mathf.FloorToInt(v * 5f));
                Color32 colour = Mix(Rgb(168, 136, 96), Rgb(192, 160, 116),
                    grain);
                colour = Shade(colour, 0.94f + plank * 0.10f);
                float seam = Seam(v, 5);
                colour = Mix(Rgb(110, 88, 62), colour,
                    Mathf.Clamp01(seam * 90f));
                return colour;
            });
            Color32 batten = Rgb(132, 104, 72);
            canvas.Rect(0f, 0f, 0.09f, 1f, batten);
            canvas.Rect(0.91f, 0f, 1f, 1f, batten);
            canvas.Rect(0f, 0.92f, 1f, 1f, batten);
            canvas.Rect(0f, 0f, 1f, 0.08f, batten);
            canvas.Rect(0.455f, 0f, 0.545f, 1f, batten);
            PaintText(canvas, "DK-7", 0.16f, 0.78f, 0.02f, Rgb(92, 74, 54));
            return canvas.ToTexture(_map, "Art Crate", true);
        }

        private Texture2D MetalCrateTexture()
        {
            Canvas canvas = new Canvas(256, 256);
            canvas.Paint(delegate(float u, float v)
            {
                Color32 colour = Mix(Rgb(96, 112, 128), Rgb(116, 132, 148),
                    Noise(u, v, 8, 8, 61));
                colour = Shade(colour,
                    0.97f + Noise(u, v, 60, 60, 62) * 0.05f);
                return colour;
            });
            Color32 frame = Rgb(64, 78, 94);
            Color32 pale = Rgb(150, 166, 182);
            canvas.Rect(0f, 0f, 0.06f, 1f, frame);
            canvas.Rect(0.94f, 0f, 1f, 1f, frame);
            canvas.Rect(0f, 0.94f, 1f, 1f, frame);
            canvas.Rect(0f, 0f, 1f, 0.06f, frame);
            canvas.Rect(0.485f, 0f, 0.515f, 1f, frame);
            for (int i = 0; i < 6; i++) // vents
                canvas.Rect(0.14f, 0.66f + i * 0.04f, 0.40f,
                    0.685f + i * 0.04f, frame);
            canvas.Rect(0.58f, 0.44f, 0.86f, 0.50f, pale); // handle
            canvas.Rect(0.58f, 0.16f, 0.80f, 0.30f, Rgb(216, 172, 64));
            PaintText(canvas, "P-12", 0.14f, 0.36f, 0.018f, Rgb(226, 232, 238));
            return canvas.ToTexture(_map, "Art Metal Crate", true);
        }

        private Texture2D ColumnTexture()
        {
            Canvas canvas = new Canvas(128, 256);
            canvas.Paint(delegate(float u, float v)
            {
                Color32 colour = Mix(Rgb(84, 106, 132), Rgb(102, 126, 154),
                    Noise(u, v, 4, 20, 71));
                if (v < 0.20f) // hazard foot
                    colour = ((int)((u + v) * 14f) % 2 == 0)
                        ? Rgb(216, 172, 64) : Rgb(52, 58, 66);
                if (Mathf.Abs(u - 0.5f) < 0.05f && v >= 0.20f)
                    colour = Shade(colour, 0.82f);
                return colour;
            });
            return canvas.ToTexture(_map, "Art Column", false);
        }

        /// <summary>Steel deck plate: tread dots, plate seams, bolt
        /// heads. The A platform and ramp read as one structure.</summary>
        private Texture2D DeckTexture()
        {
            Canvas canvas = new Canvas(256, 256);
            canvas.Paint(delegate(float u, float v)
            {
                Color32 colour = Mix(Rgb(104, 116, 128), Rgb(126, 138, 150),
                    Noise(u, v, 7, 7, 81));
                float dx = Mathf.Abs((u * 16f - Mathf.Floor(u * 16f)) - 0.5f);
                float dy = Mathf.Abs((v * 16f - Mathf.Floor(v * 16f)) - 0.5f);
                if (dx < 0.16f && dy < 0.16f)
                    colour = Shade(colour, 1.14f);
                float seam = Mathf.Min(Seam(u, 2), Seam(v, 2));
                colour = Mix(Rgb(66, 76, 88), colour,
                    Mathf.Clamp01(seam * 90f));
                return colour;
            });
            return canvas.ToTexture(_map, "Art Deck", true);
        }

        private Texture2D RoofTexture()
        {
            Canvas canvas = new Canvas(256, 256);
            canvas.Paint(delegate(float u, float v)
            {
                float rib = Mathf.Abs((u * 12f - Mathf.Floor(u * 12f)) - 0.5f);
                Color32 colour = Mix(Rgb(96, 110, 126), Rgb(132, 146, 162),
                    rib * 2f);
                colour = Shade(colour,
                    0.97f + Noise(u, v, 10, 10, 91) * 0.06f);
                float seam = Seam(v, 2);
                colour = Mix(Rgb(72, 84, 98), colour,
                    Mathf.Clamp01(seam * 90f));
                return colour;
            });
            return canvas.ToTexture(_map, "Art Roof", true);
        }

        private Texture2D ShutterTexture()
        {
            Canvas canvas = new Canvas(256, 256);
            canvas.Paint(delegate(float u, float v)
            {
                float slat = v * 18f - Mathf.Floor(v * 18f);
                Color32 colour = Mix(Rgb(140, 154, 168), Rgb(184, 196, 208),
                    slat);
                if (slat < 0.12f)
                    colour = Rgb(92, 104, 118);
                colour = Shade(colour,
                    0.98f + Noise(u, v, 20, 8, 101) * 0.04f);
                if (v > 0.94f)
                    colour = Rgb(70, 82, 96); // roller housing shadow
                return colour;
            });
            canvas.Rect(0.42f, 0.06f, 0.58f, 0.10f, Rgb(60, 70, 82));
            canvas.Rect(0.04f, 0.80f, 0.20f, 0.90f, Rgb(216, 172, 64));
            PaintText(canvas, "B2", 0.07f, 0.885f, 0.012f, Rgb(52, 58, 66));
            return canvas.ToTexture(_map, "Art Shutter", false);
        }

        /// <summary>Recessed racking bay, painted flat on purpose: it
        /// sits in a dark frame 3 cm off the warehouse wall, so it
        /// reads as racking behind the wall line and never as cover a
        /// player could hide behind. Boxes stay low-contrast.</summary>
        private Texture2D RackingTexture()
        {
            Canvas canvas = new Canvas(512, 256);
            canvas.Paint(delegate(float u, float v)
            {
                return Mix(Rgb(66, 76, 88), Rgb(82, 94, 108),
                    Noise(u, v, 8, 4, 111));
            });
            Color32[] boxes =
            {
                Rgb(168, 140, 104), Rgb(150, 152, 148), Rgb(120, 138, 150),
                Rgb(176, 158, 128), Rgb(138, 128, 116)
            };
            Color32 upright = Rgb(58, 96, 140);
            Color32 beam = Rgb(198, 118, 60);
            for (int level = 0; level < 3; level++)
            {
                float v0 = 0.06f + level * 0.32f;
                for (int bay = 0; bay < 4; bay++)
                {
                    float u0 = 0.03f + bay * 0.25f;
                    int count = 2 + (int)(Hash(112, bay, level) * 2f);
                    for (int i = 0; i < count; i++)
                    {
                        float w = 0.20f / count;
                        float h = 0.17f + Hash(113, bay * 7 + i, level) * 0.07f;
                        Color32 box = boxes[(bay + level * 2 + i) % boxes.Length];
                        canvas.Rect(u0 + i * w + 0.004f, v0 + 0.03f,
                            u0 + (i + 1) * w - 0.004f, v0 + 0.03f + h, box);
                        canvas.Rect(u0 + i * w + 0.004f, v0 + 0.03f + h - 0.018f,
                            u0 + (i + 1) * w - 0.004f, v0 + 0.03f + h,
                            Shade(box, 0.82f));
                    }
                }
                canvas.Rect(0f, v0, 1f, v0 + 0.032f, beam);
            }
            for (int i = 0; i <= 4; i++)
                canvas.Rect(i * 0.25f - 0.008f, 0f, i * 0.25f + 0.008f, 1f,
                    upright);
            return canvas.ToTexture(_map, "Art Racking", false);
        }

        private Texture2D OfficeTexture()
        {
            Canvas canvas = new Canvas(512, 256);
            canvas.Paint(delegate(float u, float v)
            {
                Color32 colour = Mix(Rgb(204, 202, 194), Rgb(222, 220, 212),
                    Noise(u, v, 8, 4, 121));
                float seam = Mathf.Min(Seam(u, 6), Seam(v, 3));
                colour = Mix(Rgb(168, 166, 158), colour,
                    Mathf.Clamp01(seam * 90f));
                if (v > 0.95f)
                    colour = Rgb(84, 96, 110);
                return colour;
            });
            // Three floors of windows, some lit, blinds at random.
            for (int floor = 0; floor < 3; floor++)
                for (int i = 0; i < 8; i++)
                {
                    float u0 = 0.045f + i * 0.12f;
                    float v0 = 0.10f + floor * 0.30f;
                    canvas.Rect(u0 - 0.006f, v0 - 0.012f, u0 + 0.086f,
                        v0 + 0.20f, Rgb(70, 82, 96));
                    bool lit = Hash(122, i, floor) > 0.62f;
                    canvas.Rect(u0, v0, u0 + 0.08f, v0 + 0.188f,
                        lit ? Rgb(232, 214, 170) : Rgb(96, 128, 152));
                    canvas.Rect(u0, v0 + 0.12f + Hash(123, i, floor) * 0.05f,
                        u0 + 0.08f, v0 + 0.188f, Rgb(196, 198, 196));
                    canvas.Rect(u0 + 0.037f, v0, u0 + 0.043f, v0 + 0.188f,
                        Rgb(70, 82, 96));
                }
            canvas.Rect(0f, 0.885f, 1f, 0.925f, Rgb(58, 128, 130));
            return canvas.ToTexture(_map, "Art Office", false);
        }

        /// <summary>Flat opaque sea, painted swell lines. No planar
        /// reflection and no screen copy: a second render of the scene
        /// for a backdrop is not a trade this map makes.</summary>
        private Texture2D SeaTexture()
        {
            Canvas canvas = new Canvas(256, 256);
            canvas.Paint(delegate(float u, float v)
            {
                float swell = Noise(u, v, 5, 14, 131);
                float chop = Noise(u, v, 40, 40, 132);
                Color32 colour = Mix(Rgb(52, 96, 122), Rgb(82, 132, 156),
                    swell);
                colour = Mix(colour, Rgb(168, 200, 214),
                    Mathf.Clamp01((chop - 0.72f) * 3f) * 0.6f);
                return colour;
            });
            return canvas.ToTexture(_map, "Art Sea", true);
        }

        private Texture2D HazardTexture()
        {
            Canvas canvas = new Canvas(128, 128);
            canvas.Paint(delegate(float u, float v)
            {
                return ((int)((u + v) * 6f) % 2 == 0)
                    ? Rgb(216, 172, 64) : Rgb(52, 58, 66);
            });
            return canvas.ToTexture(_map, "Art Hazard", true);
        }

        private Texture2D DrainTexture()
        {
            Canvas canvas = new Canvas(128, 64);
            canvas.Paint(delegate(float u, float v)
            {
                if (v < 0.14f || v > 0.86f)
                    return Rgb(96, 104, 112);
                float bar = u * 8f - Mathf.Floor(u * 8f);
                return bar < 0.34f ? Rgb(110, 120, 130) : Rgb(38, 46, 56);
            });
            return canvas.ToTexture(_map, "Art Drain", true);
        }
    }
}
