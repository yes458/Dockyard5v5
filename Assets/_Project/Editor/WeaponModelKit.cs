using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Self-contained modelling kit for the rebuilt six
    /// viewmodels: chamfered low-poly geometry, procedural surface textures
    /// and shared URP Lit materials. Everything is generated here in the
    /// editor - no imported mesh, texture, logo, lettering or third-party
    /// art of any kind, and no reference image ever enters the project.
    /// The reference frames only set broad proportions, palette and finish;
    /// every panel, inlay and glowing strip below is an original layout.
    ///
    /// Generated assets are deterministic and GUID-stable. Textures are
    /// PNGs rewritten in place only when their bytes change (the .meta,
    /// and therefore the GUID, survives), materials are loaded and
    /// re-tuned in place, and meshes are cleared and refilled in place.
    /// Running Setup twice, or after a tuning change, never mints a second
    /// copy of an asset or leaves the scene pointing at a stale one.
    ///
    /// Materials live under Assets/_Project/Materials/WeaponViewmodels
    /// (textures in its Textures subfolder), meshes under
    /// Assets/_Project/Meshes/WeaponViewmodels. Nothing here edits the
    /// shared Stage3Assets materials, so the scene and bots keep their
    /// own palette.
    ///
    /// Finish, and why the metal is not fully metallic: a viewmodel on
    /// an overlay camera cannot count on a reflection probe being around
    /// it, and a metallic-1.0 gun with nothing to reflect renders as a
    /// black silhouette. Steel, silver and gold sit at 0.38-0.52 metallic
    /// (real Unity screenshots, 2026-12-15: at 0.74-0.88 with no reflection
    /// probe the silver rifle rendered black and the gold brown, so the
    /// 2026-12-15 rework only nudged each metal up by 0.06-0.08 and put
    /// the rest of the read into smoothness spread and the texture) with
    /// the brushed roughness map doing the work, polymer and rubber are
    /// dielectric and rough, enamel is glossy paint. That reads as metal
    /// against plastic in this lighting and still looks right if the
    /// arenas later gain reflections.
    ///
    /// The glowing parts emit above 1.0 so they are on the right side of
    /// the 1.0 bloom threshold, but note the viewmodel overlay camera
    /// currently renders with post-processing off (RangeSceneBuilder), so
    /// in the present scene they clip bright rather than actually bloom.
    /// The values are kept restrained for either case.
    /// </summary>
    internal static class WeaponModelKit
    {
        internal const string MaterialFolder = "Assets/_Project/Materials/WeaponViewmodels";
        internal const string TextureFolder = MaterialFolder + "/Textures";
        internal const string MeshFolder = "Assets/_Project/Meshes/WeaponViewmodels";

        // Material asset names. Validation can assert this list, load each
        // MaterialFolder + "/" + name + ".mat" after a setup, and check the
        // shader / metallic / emission split without building a scene.
        internal const string SteelBlackName = "VM_SteelBlack";
        internal const string SteelSatinName = "VM_SteelSatin";
        internal const string PolymerBlackName = "VM_PolymerBlack";
        internal const string GripRubberName = "VM_GripRubber";
        internal const string DarkInsetName = "VM_DarkInset";
        internal const string GoldName = "VM_Gold";
        internal const string GoldDarkName = "VM_GoldDark";
        internal const string RedEnamelName = "VM_RedEnamel";
        internal const string RedGlowName = "VM_RedGlow";
        internal const string VioletMetalName = "VM_VioletMetal";
        internal const string VioletDarkName = "VM_VioletDark";
        internal const string PurpleGlowName = "VM_PurpleGlow";
        internal const string PearlWhiteName = "VM_PearlWhite";
        internal const string SilverName = "VM_Silver";
        internal const string BlueGlowName = "VM_BlueGlow";
        internal const string AmethystName = "VM_Amethyst";
        internal const string WhiteEnamelName = "VM_WhiteEnamel";
        internal const string BlueCrystalName = "VM_BlueCrystal";
        internal const string ScopeLensName = "VM_ScopeLens";
        internal const string GoldGlowName = "VM_GoldGlow";
        internal const string SkinName = "VM_GloveBody";
        internal const string GloveBlackName = "VM_GloveBlack";
        internal const string SleeveDarkName = "VM_SleeveDark";
        internal const string GloveAccentName = "VM_GloveAccent";
        internal const string RoseEnamelName = "VM_RoseEnamel";

        internal static readonly string[] MaterialNames =
        {
            SteelBlackName, SteelSatinName, PolymerBlackName, GripRubberName,
            DarkInsetName, GoldName, GoldDarkName, RedEnamelName, RedGlowName,
            VioletMetalName, VioletDarkName, PurpleGlowName, PearlWhiteName,
            SilverName, BlueGlowName, AmethystName, WhiteEnamelName,
            BlueCrystalName, ScopeLensName, GoldGlowName,
            SkinName, GloveBlackName, SleeveDarkName, GloveAccentName,
            RoseEnamelName
        };

        // Five procedural surfaces, each a base / metallic-gloss / normal
        // trio in TextureFolder. Base maps are near-white micro detail, so
        // the material colour stays the palette and one surface can serve
        // black steel, gold and violet alike.
        internal static readonly string[] TextureNames =
        {
            "VM_BrushedMetal_Base", "VM_BrushedMetal_Mask", "VM_BrushedMetal_Normal",
            "VM_PolymerStipple_Base", "VM_PolymerStipple_Mask", "VM_PolymerStipple_Normal",
            "VM_GripCheckering_Base", "VM_GripCheckering_Mask", "VM_GripCheckering_Normal",
            "VM_FabricWeave_Base", "VM_FabricWeave_Mask", "VM_FabricWeave_Normal",
            "VM_SkinDetail_Base", "VM_SkinDetail_Mask", "VM_SkinDetail_Normal"
        };

        /// <summary>The shared palette. One material per finish, reused by
        /// every part that wants it, so a whole gun is a handful of SRP
        /// batches' worth of materials however many parts it has.</summary>
        internal sealed class Palette
        {
            public Material SteelBlack;
            public Material SteelSatin;
            public Material PolymerBlack;
            public Material GripRubber;
            public Material DarkInset;
            public Material Gold;
            public Material GoldDark;
            public Material RedEnamel;
            public Material RedGlow;
            public Material VioletMetal;
            public Material VioletDark;
            public Material PurpleGlow;
            public Material PearlWhite;
            public Material Silver;
            public Material BlueGlow;
            public Material Amethyst;
            public Material WhiteEnamel;
            public Material BlueCrystal;
            public Material ScopeLens;
            public Material GoldGlow;
            public Material GloveBody;
            public Material GloveBlack;
            public Material SleeveDark;
            public Material GloveAccent;
            public Material RoseEnamel;
        }

        private sealed class Surface
        {
            public Texture2D Base;
            public Texture2D Mask;
            public Texture2D Normal;
        }

        internal static Palette EnsurePalette()
        {
            EnsureFolders();
            Surface brushed = EnsureSurface("VM_BrushedMetal", BrushedHeight, 1.05f);
            Surface polymer = EnsureSurface("VM_PolymerStipple", PolymerHeight, 1.6f);
            Surface checkering = EnsureSurface("VM_GripCheckering", CheckeringHeight, 2.4f);
            Surface fabric = EnsureSurface("VM_FabricWeave", FabricHeight, 1.8f);
            Surface skinDetail = EnsureSurface("VM_SkinDetail", SkinHeight, 1.35f);

            return new Palette
            {
                // Blackened, lightly worn steel: receiver, slide furniture,
                // barrel. Charcoal rather than true black, or the part
                // boundaries vanish against a dark arena.
                SteelBlack = Lit(SteelBlackName, Srgb(0.165f, 0.175f, 0.195f),
                    0.46f, 0.66f, brushed, 0.65f, Color.black),
                SteelSatin = Lit(SteelSatinName, Srgb(0.430f, 0.465f, 0.510f),
                    0.50f, 0.74f, brushed, 0.48f, Color.black),
                PolymerBlack = Lit(PolymerBlackName, Srgb(0.110f, 0.115f, 0.125f),
                    0f, 0.30f, polymer, 0.85f, Color.black),
                GripRubber = Lit(GripRubberName, Srgb(0.085f, 0.090f, 0.095f),
                    0f, 0.24f, checkering, 1.15f, Color.black),
                // Ejection ports, vents, bores: near-black and matte, so a
                // shallow recess reads as depth instead of a painted stripe.
                DarkInset = Lit(DarkInsetName, Srgb(0.040f, 0.042f, 0.048f),
                    0.25f, 0.22f, polymer, 0.20f, Color.black),
                // Pale champagne gold, not saturated orange: the first
                // re-capture (2026-12-15) still read copper-brown on the
                // rifle inlays and claw blade under overlay lights with no
                // reflection probe, so the base is brighter, less red and
                // less metallic than a textbook gold swatch.
                // v7, 2026-12-15: the v6 claw still read mustard-
                // orange. The brushed base multiplies the colour
                // down by about a sixth and 0.42 metallic with no
                // reflection probe darkens it again, so the swatch
                // goes brighter and paler and the metallic drops -
                // bright gold is mostly a light colour here.
                Gold = Lit(GoldName, Srgb(1.000f, 0.880f, 0.580f),
                    0.22f, 0.82f, brushed, 0.38f, Color.black),
                GoldDark = Lit(GoldDarkName, Srgb(0.830f, 0.660f, 0.340f),
                    0.26f, 0.70f, brushed, 0.46f, Color.black),
                // Deep red painted metal, glossy enough to catch the sun.
                RedEnamel = Lit(RedEnamelName, Srgb(0.460f, 0.055f, 0.065f),
                    0.10f, 0.78f, brushed, 0.24f, Color.black),
                RedGlow = Lit(RedGlowName, Srgb(0.250f, 0.025f, 0.025f),
                    0f, 0.40f, null, 0f, new Color(1.55f, 0.07f, 0.045f, 1f)),
                // The Ghost's only reliable reference facts are a dark gun
                // and violet light, so the metal itself is a deep blue-
                // violet and the frame a shade darker; see ViewmodelBuilder.
                VioletMetal = Lit(VioletMetalName, Srgb(0.240f, 0.170f, 0.440f),
                    0.42f, 0.76f, brushed, 0.42f, Color.black),
                VioletDark = Lit(VioletDarkName, Srgb(0.140f, 0.110f, 0.240f),
                    0.24f, 0.54f, polymer, 0.30f, Color.black),
                PurpleGlow = Lit(PurpleGlowName, Srgb(0.120f, 0.050f, 0.250f),
                    0f, 0.40f, null, 0f, new Color(0.70f, 0.22f, 1.5f, 1f)),
                PearlWhite = Lit(PearlWhiteName, Srgb(0.800f, 0.805f, 0.785f),
                    0.05f, 0.58f, polymer, 0.34f, Color.black),
                Silver = Lit(SilverName, Srgb(0.700f, 0.740f, 0.790f),
                    0.52f, 0.84f, brushed, 0.35f, Color.black),
                BlueGlow = Lit(BlueGlowName, Srgb(0.100f, 0.180f, 0.300f),
                    0f, 0.40f, null, 0f, new Color(0.25f, 0.70f, 1.4f, 1f)),
                // Polished violet crystal for the Phantom's magazine and
                // stock: glossy dielectric with a faint inner glow kept
                // under the bloom threshold, so the bright strips beside
                // it stay the only things that flare.
                Amethyst = Lit(AmethystName, Srgb(0.340f, 0.200f, 0.560f),
                    0.06f, 0.90f, brushed, 0.16f, new Color(0.16f, 0.05f, 0.34f, 1f)),
                // Glossy painted shell, not moulded polymer: the brushed
                // map at a whisper, a little metallic under the paint, so
                // chamfers and facet edges carry a highlight. PearlWhite
                // stays the softer polymer white.
                WhiteEnamel = Lit(WhiteEnamelName, Srgb(0.820f, 0.835f, 0.855f),
                    0.12f, 0.82f, brushed, 0.22f, Color.black),
                // Lit blue window core: glossy dielectric with inner glow
                // under the bloom threshold, like the amethyst.
                BlueCrystal = Lit(BlueCrystalName, Srgb(0.120f, 0.300f, 0.600f),
                    0.06f, 0.92f, brushed, 0.13f, new Color(0.05f, 0.22f, 0.55f, 1f)),
                // Coated scope glass: near-black blue, very smooth, faint
                // blue return so the eyepiece never reads as a flat cap.
                ScopeLens = Lit(ScopeLensName, Srgb(0.045f, 0.090f, 0.180f),
                    0.30f, 0.96f, null, 0f, new Color(0.01f, 0.05f, 0.14f, 1f)),
                GoldGlow = Lit(GoldGlowName, Srgb(0.340f, 0.200f, 0.045f),
                    0f, 0.42f, null, 0f, new Color(1.5f, 0.90f, 0.25f, 1f)),
                // Hands. Base colours run a little bright because the
                // near-white micro map multiplies them down by roughly a
                // sixth. Skin borrows the polymer stipple at a whisper -
                // pores, not moulding - and stays matte with just enough
                // smoothness for a knuckle to catch the key light; a
                // glossy hand reads as plastic faster than any gun part.
                // Brighter and less saturated than the first pass,
                // which the overlay lights rendered flat brown; the
                // micro map still multiplies it down about a sixth.
                // 2026-12-15 22:35: its own skin field (fine crease
                // network, pores, soft mottling), not the polymer
                // stipple at a whisper - v26 screenshots showed a flat
                // brown slab because a 0.06 bump is no texture at all.
                // Paler and less saturated; the field is centred high
                // so the albedo map does not drag it brown again.
                // Full glove body (2026-12-16): mid charcoal-blue woven
                // fabric, a clear step lighter than the dark panels so
                // fingers separate from grips; no skin, no nails.
                GloveBody = Lit(SkinName, Srgb(0.400f, 0.430f, 0.480f),
                    0f, 0.30f, fabric, 0.60f, Color.black),
                // Woven glove back and cuff: real weave in the normal,
                // dark but never true black, or fingers merge into the
                // grip they are wrapped around.
                GloveBlack = Lit(GloveBlackName, Srgb(0.320f, 0.340f, 0.380f),
                    0f, 0.34f, fabric, 0.55f, Color.black),
                // Light grey-blue cloth sleeve (2026-12-15 20:57: the
                // old value rendered as a near-black pipe under the
                // overlay lights, with no cloth or cuff to read), a
                // clear step lighter and bluer than the glove.
                SleeveDark = Lit(SleeveDarkName, Srgb(0.430f, 0.470f, 0.540f),
                    0f, 0.14f, fabric, 0.85f, Color.black), // r1 capture: pale smooth tube
                // Dark red-brown leather for glove palms, straps and
                // knuckle trim: polymer grain as hide, smoother than the
                // weave so the two glove materials split under one light.
                GloveAccent = Lit(GloveAccentName, Srgb(0.340f, 0.150f, 0.105f),
                    0f, 0.48f, polymer, 0.35f, Color.black),
                // Glossy rose enamel for the Phantom's low charm: painted,
                // not lit - the violet strips beside it are the glow, and
                // an emissive head would blow out to a pink blob with no
                // ears in it. A whisper of inner colour only, well under
                // any bloom threshold.
                RoseEnamel = Lit(RoseEnamelName, Srgb(0.740f, 0.400f, 0.600f),
                    0.05f, 0.55f, brushed, 0.14f, new Color(0.14f, 0.03f, 0.09f, 1f))
            };
        }

        private static Color Srgb(float r, float g, float b)
        {
            // Palette values above are picked as display colours; the
            // project is linear, so convert instead of shipping them raw
            // and washing every finish out.
            return new Color(r, g, b, 1f).linear;
        }

        private static Material Lit(string name, Color baseColor, float metallic,
            float smoothness, Surface surface, float bumpScale, Color emission)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException(
                    "Shader not found: Universal Render Pipeline/Lit. Is the URP package imported?");
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            // Re-tuned on every setup, like Stage4Build's glow colours: a
            // machine that built an earlier tuning must not keep it.
            material.shader = shader;
            material.SetColor("_BaseColor", baseColor);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_SmoothnessTextureChannel", 1f); // albedo alpha
            material.SetFloat("_SpecularHighlights", 1f);
            material.SetFloat("_EnvironmentReflections", 1f);

            if (surface != null)
            {
                material.SetTexture("_BaseMap", surface.Base);
                // No metallic-gloss map on purpose: URP Lit takes metallic
                // straight from that map's red channel and ignores the
                // _Metallic scalar, so one shared surface would make
                // polymer and grip rubber fully metallic. Smoothness
                // variation rides in the base map's alpha instead, which
                // URP does multiply by _Smoothness; the Mask textures are
                // still generated beside the others but not bound.
                material.SetTexture("_MetallicGlossMap", null);
                material.SetTexture("_BumpMap", surface.Normal);
                material.SetFloat("_BumpScale", bumpScale);
                material.DisableKeyword("_METALLICSPECGLOSSMAP");
                material.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                material.EnableKeyword("_NORMALMAP");
            }
            else
            {
                material.SetTexture("_BaseMap", null);
                material.SetTexture("_MetallicGlossMap", null);
                material.SetTexture("_BumpMap", null);
                material.DisableKeyword("_METALLICSPECGLOSSMAP");
                material.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                material.DisableKeyword("_NORMALMAP");
            }

            bool glowing = emission.maxColorComponent > 0f;
            material.SetColor("_EmissionColor", glowing ? emission : Color.black);
            material.SetTexture("_EmissionMap", null);
            if (glowing)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                material.DisableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---- Procedural surfaces ------------------------------------------------
        //
        // One tileable height field per finish drives all three maps, so the
        // darkening, the roughness and the normal agree: a checkering groove
        // is darker, rougher and lower, a brushed ridge is brighter and
        // smoother. 1024 px (raised from 512 in the 2026-12-15 anti-plastic
        // rework, with the height fields given finer cells and sparser,
        // clearer wear rather than just more pixels of the same blur),
        // repeated roughly every 12.5 cm by the mesh UVs, which puts
        // stipple under half a millimetre, weave threads near 1 mm and
        // checkering diamonds near 6 mm - slightly coarse on purpose, a
        // viewmodel is read at arm's length in motion, not inspected.

        private const int TextureSize = 1024;

        private static Surface EnsureSurface(string name, Func<int, int, float> height,
            float normalStrength)
        {
            Color32[] basePixels = new Color32[TextureSize * TextureSize];
            Color32[] maskPixels = new Color32[TextureSize * TextureSize];
            Color32[] normalPixels = new Color32[TextureSize * TextureSize];

            // The field once, not five times per pixel for the gradient:
            // at 1024 px that keeps setup about as fast as 512 px was, and
            // the normal now differentiates the same clamped heights the
            // albedo shows instead of the unclamped field beside them.
            float[] heights = new float[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
                for (int x = 0; x < TextureSize; x++)
                    heights[y * TextureSize + x] = Mathf.Clamp01(height(x, y));

            // Neighbour gradients shrink as resolution grows; scale them
            // back to the 512 px slope the strengths were tuned against,
            // so doubling the texture sharpens the normal instead of
            // quietly flattening it.
            float gradientScale = TextureSize / 512f;
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    int i = y * TextureSize + x;
                    float h = heights[i];
                    // Wider spread than the first pass (172-255), but the
                    // fields are centred near 0.6 with the extremes kept
                    // sparse, so pits and grooves darken without dragging
                    // the whole finish grey.
                    byte shade = (byte)Mathf.RoundToInt(Mathf.Lerp(158f, 255f, h));
                    // Smoothness variation in the base alpha (see Lit):
                    // URP multiplies it by _Smoothness, while a metallic
                    // map would override the metallic scalar outright.
                    byte gloss = (byte)Mathf.RoundToInt(Mathf.Lerp(100f, 255f, h));
                    basePixels[i] = new Color32(shade, shade, shade, gloss);
                    maskPixels[i] = new Color32(255, 0, 0, gloss);

                    float dx = (heights[y * TextureSize + Wrap(x + 1)] -
                                heights[y * TextureSize + Wrap(x - 1)]) * gradientScale;
                    float dy = (heights[Wrap(y + 1) * TextureSize + x] -
                                heights[Wrap(y - 1) * TextureSize + x]) * gradientScale;
                    Vector3 n = new Vector3(-dx * normalStrength, -dy * normalStrength, 1f).normalized;
                    normalPixels[i] = new Color32(
                        (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 255);
                }
            }

            return new Surface
            {
                Base = EnsureTexture(name + "_Base", basePixels, TextureImporterType.Default, true),
                Mask = EnsureTexture(name + "_Mask", maskPixels, TextureImporterType.Default, false),
                Normal = EnsureTexture(name + "_Normal", normalPixels, TextureImporterType.NormalMap, false)
            };
        }

        private static int Wrap(int v)
        {
            return ((v % TextureSize) + TextureSize) % TextureSize;
        }

        /// <summary>Lengthwise brushing: fine lines across V (the mesh UVs
        /// run U along a gun's length), polished wear blotches, sparse
        /// bright and dark scratches, and etched pits. Worn, not dirty:
        /// the field sits near 0.6 and only the sparse features reach the
        /// ends, so the finish keeps its colour. One field drives albedo,
        /// smoothness and normal, so a polished high spot is brighter and
        /// smoother and a pit darker, rougher and lower - never a uniform
        /// plastic sheen.</summary>
        private static float BrushedHeight(int x, int y)
        {
            float lines = TileNoise(x, y, 4, 256, 11);
            float grain = TileNoise(x, y, 32, 128, 23);
            float wear = TileNoise(x, y, 6, 6, 37);
            float blotch = TileNoise(x, y, 16, 14, 41);
            float micro = TileNoise(x, y, 96, 192, 43);
            float h = 0.28f + 0.22f * lines + 0.12f * grain + 0.16f * wear +
                      0.10f * blotch + 0.06f * micro;
            // Handling polish where the broad wear already runs high.
            h += 0.12f * Smooth((wear - 0.62f) / 0.20f);
            // A few dozen scratches per tile, bright ones where the finish
            // is cut through, fewer dark ones still holding grime.
            h += 0.30f * ScratchField(x, y, 51, 0.994f);
            h -= 0.18f * ScratchField(x, y, 131, 0.997f);
            // Etched pits and the odd single pinprick.
            h -= 0.28f * Smooth((TileNoise(x, y, 192, 192, 57) - 0.78f) / 0.14f);
            if (Hash01(x, y, 59) > 0.9992f)
                h -= 0.16f;
            return h;
        }

        /// <summary>One sparse family of lengthwise scratches, 0-1. Rows
        /// are two pixels tall (a one-pixel line at 1024 px mips away
        /// before it reaches the screen) and split into sixteen 64 px
        /// segments, so the pattern tiles exactly; a hash gate picks the
        /// few segments that carry a scratch, further hashes where inside
        /// the segment it starts and ends, and the ends fade instead of
        /// stopping like a printed stripe.</summary>
        private static float ScratchField(int x, int y, int seed, float threshold)
        {
            int row = y / 2;
            int segment = x / 64;
            if (Hash01(row, segment, seed) <= threshold)
                return 0f;
            float t = (x % 64) / 63f;
            float start = Hash01(segment, row, seed + 1) * 0.30f;
            float end = 0.70f + Hash01(row, segment, seed + 2) * 0.30f;
            if (t < start || t > end)
                return 0f;
            float fade = Mathf.Min((t - start) / 0.10f, (end - t) / 0.10f);
            float broken = Hash01(x, row, seed + 3) > 0.10f ? 1f : 0.30f;
            return Smooth(fade) * broken;
        }

        /// <summary>Moulded polymer: dense fine stipple with raised grains
        /// and sparse pores over soft blotches. Also the skin and leather
        /// grain at much lower bump scales.</summary>
        private static float PolymerHeight(int x, int y)
        {
            float stipple = TileNoise(x, y, 288, 288, 61);
            float fine = Hash01(x, y, 67);
            float blotch = TileNoise(x, y, 7, 7, 71);
            float mould = TileNoise(x, y, 19, 17, 73);
            float grain = TileNoise(x, y, 128, 128, 75);
            float h = 0.24f + 0.32f * stipple + 0.07f * fine + 0.14f * blotch +
                      0.10f * mould + 0.06f * grain;
            h += 0.10f * Smooth((stipple - 0.72f) / 0.18f);
            h -= 0.26f * Smooth((TileNoise(x, y, 224, 224, 79) - 0.80f) / 0.12f);
            return h;
        }

        /// <summary>Cut diamond checkering for grips: pyramids between two
        /// families of diagonal grooves, with stipple on top so it is not
        /// machine-perfect.</summary>
        private static float CheckeringHeight(int x, int y)
        {
            float period = TextureSize / 20f; // px per diamond family; tiles
            float a = Mathf.Abs(Mathf.Repeat((x + y) / period, 1f) - 0.5f) * 2f;
            float b = Mathf.Abs(Mathf.Repeat((x - y + TextureSize) / period, 1f) - 0.5f) * 2f;
            float diamond = Mathf.Min(a, b);
            float h = Mathf.Pow(diamond, 0.75f);
            return 0.08f + 0.78f * h + 0.14f * TileNoise(x, y, 192, 192, 83);
        }

        /// <summary>Plain weave for gloves and sleeves: 8 px threads
        /// alternating warp over weft, each thread round in cross-section,
        /// with fibre noise and uneven yarn over the top so it does not
        /// read as a printed grid. 1024 divides by 8, so it tiles.</summary>
        private static float FabricHeight(int x, int y)
        {
            float u = ((x % 8) + 0.5f) / 8f;
            float v = ((y % 8) + 0.5f) / 8f;
            bool warp = ((x / 8 + y / 8) & 1) == 0;
            float thread = warp ? Mathf.Sin(Mathf.PI * v) : Mathf.Sin(Mathf.PI * u);
            float fibre = TileNoise(x, y, 256, 256, 97);
            float slub = TileNoise(x, y, 24, 24, 101);
            float blotch = TileNoise(x, y, 6, 6, 103);
            return 0.14f + 0.46f * Mathf.Pow(Mathf.Max(thread, 0f), 0.8f) +
                   0.12f * fibre + 0.10f * slub + 0.08f * blotch;
        }

        /// <summary>Skin: a fine polygonal crease network (ridged
        /// value noise at two scales, the grooves where the field
        /// crosses its middle), sparse pores and soft mottling.
        /// Centred high (about 0.78) with only the creases and pores
        /// dipping, so the albedo map stays pale and the detail is
        /// carried by the normal, not by darkening the hand. At the
        /// meshes' 12.5 cm tile the coarse creases sit near 2 mm and
        /// the fine ones under 1 mm.</summary>
        private static float SkinHeight(int x, int y)
        {
            float coarse = Mathf.Abs(TileNoise(x, y, 64, 64, 107) - 0.5f) * 2f;
            float fine = Mathf.Abs(TileNoise(x, y, 160, 160, 109) - 0.5f) * 2f;
            float mottle = TileNoise(x, y, 9, 9, 113);
            float h = 0.66f + 0.14f * Smooth(coarse / 0.35f) +
                      0.07f * Smooth(fine / 0.30f) + 0.08f * mottle;
            h -= 0.16f * Smooth((TileNoise(x, y, 256, 256, 127) - 0.82f) / 0.10f);
            return h;
        }

        /// <summary>Tileable value noise. Integer hash only - no Random, so
        /// the PNG bytes are identical on every machine and every run.</summary>
        private static float TileNoise(int x, int y, int cellsX, int cellsY, int seed)
        {
            float gx = (float)x / TextureSize * cellsX;
            float gy = (float)y / TextureSize * cellsY;
            int x0 = Mathf.FloorToInt(gx);
            int y0 = Mathf.FloorToInt(gy);
            float fx = Smooth(gx - x0);
            float fy = Smooth(gy - y0);
            float top = Mathf.Lerp(
                Hash01(Mod(x0, cellsX), Mod(y0, cellsY), seed),
                Hash01(Mod(x0 + 1, cellsX), Mod(y0, cellsY), seed), fx);
            float bottom = Mathf.Lerp(
                Hash01(Mod(x0, cellsX), Mod(y0 + 1, cellsY), seed),
                Hash01(Mod(x0 + 1, cellsX), Mod(y0 + 1, cellsY), seed), fx);
            return Mathf.Lerp(top, bottom, fy);
        }

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private static int Mod(int v, int m)
        {
            return ((v % m) + m) % m;
        }

        private static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0x1000000;
            }
        }

        private static Texture2D EnsureTexture(string name, Color32[] pixels,
            TextureImporterType type, bool srgb)
        {
            string path = TextureFolder + "/" + name + ".png";
            Texture2D scratch = new Texture2D(TextureSize, TextureSize,
                TextureFormat.RGBA32, false, !srgb);
            scratch.SetPixels32(pixels);
            scratch.Apply(false, false);
            byte[] png = scratch.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(scratch);

            // Overwrite in place only on a real change: the .meta beside the
            // PNG keeps the GUID, and an unchanged setup imports nothing.
            bool changed = !File.Exists(path) || !BytesEqual(File.ReadAllBytes(path), png);
            if (changed)
            {
                File.WriteAllBytes(path, png);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && (importer.textureType != type || importer.sRGBTexture != srgb ||
                                     importer.wrapMode != TextureWrapMode.Repeat ||
                                     !importer.mipmapEnabled ||
                                     importer.textureCompression != TextureImporterCompression.Uncompressed ||
                                     importer.alphaSource != TextureImporterAlphaSource.FromInput ||
                                     importer.alphaIsTransparency ||
                                     importer.filterMode != FilterMode.Trilinear ||
                                     importer.anisoLevel != 8 ||
                                     importer.maxTextureSize < TextureSize))
            {
                importer.textureType = type;
                importer.sRGBTexture = srgb;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.mipmapEnabled = true;
                // 1024 px of micro detail: compression artefacts would be
                // the most visible thing on the gun. Uncompressed with mips
                // is about 5 MB a map and only the eight bound maps ship,
                // which a desktop viewmodel can afford.
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                // An importer left at 512 from the first pass must not
                // quietly downscale the new maps back to where they were.
                if (importer.maxTextureSize < TextureSize)
                    importer.maxTextureSize = TextureSize;
                importer.SaveAndReimport();
            }

            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
                throw new InvalidOperationException("Procedural texture failed to import: " + path);
            return texture;
        }

        private static bool BytesEqual(byte[] a, byte[] b)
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

        // ---- Parts and mesh assets ----------------------------------------------

        /// <summary>One logical part (a receiver, a set of rail teeth, both
        /// side panels) as one GameObject, one mesh asset, one shared
        /// material. Geometry is baked in weapon-root space and the
        /// transform stays at the origin: the only animated transforms in
        /// the rig are the root and the muzzle, and neither is a part.</summary>
        internal static GameObject CreatePart(Transform parent, string meshKey, string name,
            Material material, WeaponMeshBuilder builder)
        {
            EnsureFolders();
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = builder.SaveMesh(meshKey);
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }

        /// <summary>Rendered parts under a viewmodel root. The muzzle is an
        /// empty, so this is exactly the part count validation asserts.</summary>
        internal static int CountParts(Transform root)
        {
            return root.GetComponentsInChildren<MeshRenderer>(true).Length;
        }

        private static void EnsureFolders()
        {
            string[] folders =
            {
                "Assets/_Project/Materials", MaterialFolder, TextureFolder,
                "Assets/_Project/Meshes", MeshFolder
            };
            foreach (string folder in folders)
            {
                if (AssetDatabase.IsValidFolder(folder))
                    continue;
                int slash = folder.LastIndexOf('/');
                AssetDatabase.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
            }
        }

        internal static Mesh SaveMeshAsset(string meshKey, List<Vector3> vertices,
            List<Vector3> normals, List<Vector2> uvs, List<int> triangles)
        {
            ValidateMeshData(meshKey, vertices, normals, uvs, triangles);
            EnsureFolders();
            string path = MeshFolder + "/" + meshKey + ".asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = meshKey };
                AssetDatabase.CreateAsset(mesh, path);
            }
            // Refilled in place: same GUID, current geometry, every setup.
            mesh.Clear();
            mesh.name = meshKey;
            mesh.indexFormat = vertices.Count > 65000
                ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            // Same belt as the runtime MeshBuilder: a fan triangle with
            // collinear UVs must not leave a NaN or zero tangent for the
            // normal map to light from.
            Vector4[] tangents = mesh.tangents;
            for (int i = 0; i < tangents.Length; i++)
            {
                Vector4 t = tangents[i];
                if (float.IsNaN(t.x) || float.IsNaN(t.y) || float.IsNaN(t.z) ||
                    t.x * t.x + t.y * t.y + t.z * t.z < 0.001f)
                    tangents[i] = new Vector4(1f, 0f, 0f, 1f);
            }
            mesh.tangents = tangents;
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>
        /// Every viewmodel mesh, checked as data before it is saved - the
        /// gap a code review pointed at: part counts and sight lines were
        /// asserted, the geometry itself never was. Finite vertices, UVs
        /// and normals, normals near unit, one normal and UV per vertex,
        /// indices in range and distinct per triangle, no degenerate
        /// triangle (AddFace drops fan slivers at the source), and winding
        /// that agrees with the shading normals. That last one is stated
        /// loosely on purpose: a smooth quad's triangle is flatter than
        /// its corner normals and a lofted station change twists it, so
        /// equality would false-alarm on good geometry (the claw blade's
        /// tip triangle, where spine and edge meet, measures +0.03) - but
        /// a flipped face is negative, and a concave
        /// profile whose fan turns a triangle inside out is caught too.
        /// Throws with the part name, so setup fails loudly instead of
        /// shipping a hole nobody sees until they hold the gun.
        /// </summary>
        private static void ValidateMeshData(string meshKey, List<Vector3> vertices,
            List<Vector3> normals, List<Vector2> uvs, List<int> triangles)
        {
            if (vertices.Count == 0 || normals.Count != vertices.Count ||
                uvs.Count != vertices.Count || triangles.Count == 0 ||
                triangles.Count % 3 != 0)
            {
                throw new InvalidOperationException(meshKey + " mesh counts: " +
                    vertices.Count + " vertices, " + normals.Count + " normals, " +
                    uvs.Count + " UVs, " + triangles.Count + " indices.");
            }
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 v = vertices[i];
                Vector3 n = normals[i];
                Vector2 uv = uvs[i];
                if (!Finite(v.x) || !Finite(v.y) || !Finite(v.z) ||
                    !Finite(n.x) || !Finite(n.y) || !Finite(n.z) ||
                    !Finite(uv.x) || !Finite(uv.y))
                    throw new InvalidOperationException(
                        meshKey + " vertex " + i + " is not finite: " + v + " / " + n + " / " + uv);
                if (Mathf.Abs(n.magnitude - 1f) > 0.01f)
                    throw new InvalidOperationException(
                        meshKey + " normal " + i + " is not near unit: " + n);
            }
            for (int i = 0; i < triangles.Count; i += 3)
            {
                int a = triangles[i];
                int b = triangles[i + 1];
                int c = triangles[i + 2];
                if (a < 0 || b < 0 || c < 0 || a >= vertices.Count ||
                    b >= vertices.Count || c >= vertices.Count ||
                    a == b || b == c || a == c)
                    throw new InvalidOperationException(
                        meshKey + " triangle " + i / 3 + " indices " + a + "," + b + "," + c +
                        " for " + vertices.Count + " vertices.");
                Vector3 geometric = Vector3.Cross(
                    vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (geometric.magnitude < 5e-10f)
                    throw new InvalidOperationException(
                        meshKey + " triangle " + i / 3 + " is degenerate.");
                Vector3 shading = normals[a] + normals[b] + normals[c];
                float agreement = shading.sqrMagnitude < 1e-8f ? 0f
                    : Vector3.Dot(geometric / geometric.magnitude, shading.normalized);
                if (agreement <= 0f)
                    throw new InvalidOperationException(
                        meshKey + " triangle " + i / 3 + " winding disagrees with its " +
                        "normals (dot " + agreement + ").");
            }
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    /// <summary>
    /// Low-poly mesh builder in weapon-root space (+Z toward the muzzle,
    /// +Y up, metres). Boxes are chamfered on every edge - that chamfer
    /// catching the sun is most of the difference between machined metal
    /// and a plastic cube - cylinders and rings are smooth-shaded with
    /// modest segment counts, and profiles can be extruded across X for
    /// panels and blade flats. A whole gun stays in the low thousands of
    /// triangles; only one viewmodel is ever active.
    ///
    /// Winding is never trusted from the caller: every face is handed its
    /// outward direction and flipped to match, so a profile listed in
    /// either order still renders outside-out.
    /// </summary>
    internal sealed class WeaponMeshBuilder
    {
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<int> _triangles = new List<int>();
        private Matrix4x4 _matrix = Matrix4x4.identity;

        /// <summary>Texture repeats per metre. 8 puts one 1024 px surface
        /// over 12.5 cm of gun, in physical metres on every primitive.</summary>
        public float UvScale = 8f;

        public int TriangleCount { get { return _triangles.Count / 3; } }

        public Mesh SaveMesh(string meshKey)
        {
            if (_triangles.Count == 0)
                throw new InvalidOperationException("Empty viewmodel part: " + meshKey);
            // Tight sweep bends (fingers curled round a handle) can fold
            // a few inside triangles; flip those to agree with their
            // shading normals instead of failing the whole setup.
            for (int i = 0; i + 2 < _triangles.Count; i += 3)
            {
                Vector3 a = _vertices[_triangles[i]];
                Vector3 b = _vertices[_triangles[i + 1]];
                Vector3 c = _vertices[_triangles[i + 2]];
                Vector3 n = _normals[_triangles[i]] + _normals[_triangles[i + 1]] +
                            _normals[_triangles[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f)
                {
                    int tmp = _triangles[i + 1];
                    _triangles[i + 1] = _triangles[i + 2];
                    _triangles[i + 2] = tmp;
                }
            }
            return WeaponModelKit.SaveMeshAsset(meshKey, _vertices, _normals, _uvs, _triangles);
        }

        // ---- Shapes ---------------------------------------------------------------

        public WeaponMeshBuilder Box(Vector3 center, Vector3 size)
        {
            return Box(center, size, Vector3.zero, -1f);
        }

        public WeaponMeshBuilder Box(Vector3 center, Vector3 size, Vector3 euler)
        {
            return Box(center, size, euler, -1f);
        }

        /// <summary>Chamfered box. A negative bevel picks one from the
        /// thinnest dimension, capped so a receiver gets a machined edge
        /// and a 4 mm panel does not become a pillow.</summary>
        public WeaponMeshBuilder Box(Vector3 center, Vector3 size, Vector3 euler, float bevel)
        {
            _matrix = Matrix4x4.TRS(center, Quaternion.Euler(euler), Vector3.one);
            Vector3 h = size * 0.5f;
            float thinnest = Mathf.Min(h.x, Mathf.Min(h.y, h.z));
            float b = bevel < 0f ? Mathf.Min(0.0032f, thinnest * 0.34f) : bevel;
            b = Mathf.Clamp(b, 0.0002f, thinnest * 0.48f);

            // Six inset faces.
            for (int axis = 0; axis < 3; axis++)
            {
                int u = (axis + 1) % 3;
                int v = (axis + 2) % 3;
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3[] quad = new Vector3[4];
                    int[] su = { -1, 1, 1, -1 };
                    int[] sv = { -1, -1, 1, 1 };
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 p = Vector3.zero;
                        p[axis] = s * h[axis];
                        p[u] = su[i] * (h[u] - b);
                        p[v] = sv[i] * (h[v] - b);
                        quad[i] = p;
                    }
                    Vector3 outward = Vector3.zero;
                    outward[axis] = s;
                    AddFace(quad, outward, null, null);
                }
            }

            // Twelve edge chamfers.
            int[][] pairs = { new[] { 0, 1 }, new[] { 0, 2 }, new[] { 1, 2 } };
            foreach (int[] pair in pairs)
            {
                int a = pair[0];
                int c = pair[1];
                int along = 3 - a - c;
                for (int sa = -1; sa <= 1; sa += 2)
                for (int sc = -1; sc <= 1; sc += 2)
                {
                    Vector3[] quad = new Vector3[4];
                    for (int i = 0; i < 4; i++)
                    {
                        // 0/1 on the a-face edge, 2/3 on the c-face edge.
                        bool onA = i < 2;
                        int end = (i == 0 || i == 3) ? -1 : 1;
                        Vector3 p = Vector3.zero;
                        p[a] = sa * (onA ? h[a] : h[a] - b);
                        p[c] = sc * (onA ? h[c] - b : h[c]);
                        p[along] = end * (h[along] - b);
                        quad[i] = p;
                    }
                    Vector3 outward = Vector3.zero;
                    outward[a] = sa;
                    outward[c] = sc;
                    AddFace(quad, outward, null, null);
                }
            }

            // Eight corner triangles.
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3[] tri =
                {
                    new Vector3(sx * h.x, sy * (h.y - b), sz * (h.z - b)),
                    new Vector3(sx * (h.x - b), sy * h.y, sz * (h.z - b)),
                    new Vector3(sx * (h.x - b), sy * (h.y - b), sz * h.z)
                };
                AddFace(tri, new Vector3(sx, sy, sz), null, null);
            }

            _matrix = Matrix4x4.identity;
            return this;
        }

        public WeaponMeshBuilder Cylinder(Vector3 center, float radius, float length)
        {
            return Cylinder(center, radius, length, Vector3.zero, 18);
        }

        /// <summary>Smooth tube along local +Z, ends chamfered. Rotate
        /// (0,90,0) for a cross pin along X, (90,0,0) for one along Y.</summary>
        public WeaponMeshBuilder Cylinder(Vector3 center, float radius, float length,
            Vector3 euler, int segments)
        {
            return CylinderCore(center, radius, length, Quaternion.Euler(euler), segments);
        }

        private WeaponMeshBuilder CylinderCore(Vector3 center, float radius, float length,
            Quaternion rotation, int segments)
        {
            segments = Mathf.Max(8, segments);
            _matrix = Matrix4x4.TRS(center, rotation, Vector3.one);
            float bev = Mathf.Min(0.0035f, Mathf.Min(length * 0.16f, radius * 0.38f));
            float[] ringZ = { -length * 0.5f, -length * 0.5f + bev, length * 0.5f - bev, length * 0.5f };
            float[] ringR = { radius * 0.92f, radius, radius, radius * 0.92f };

            for (int ring = 0; ring < 3; ring++)
            {
                for (int i = 0; i < segments; i++)
                {
                    float a0 = (float)i / segments * Mathf.PI * 2f;
                    float a1 = (float)(i + 1) / segments * Mathf.PI * 2f;
                    Vector3 n0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f);
                    Vector3 n1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f);
                    Vector3[] quad =
                    {
                        n0 * ringR[ring] + new Vector3(0f, 0f, ringZ[ring]),
                        n1 * ringR[ring] + new Vector3(0f, 0f, ringZ[ring]),
                        n1 * ringR[ring + 1] + new Vector3(0f, 0f, ringZ[ring + 1]),
                        n0 * ringR[ring + 1] + new Vector3(0f, 0f, ringZ[ring + 1])
                    };
                    Vector3[] normals = { n0, n1, n1, n0 };
                    // U along the tube so brushing runs lengthwise here too.
                    Vector2[] uvs =
                    {
                        new Vector2(ringZ[ring] * UvScale, (float)i / segments * 2f * Mathf.PI * radius * UvScale),
                        new Vector2(ringZ[ring] * UvScale, (float)(i + 1) / segments * 2f * Mathf.PI * radius * UvScale),
                        new Vector2(ringZ[ring + 1] * UvScale, (float)(i + 1) / segments * 2f * Mathf.PI * radius * UvScale),
                        new Vector2(ringZ[ring + 1] * UvScale, (float)i / segments * 2f * Mathf.PI * radius * UvScale)
                    };
                    AddFace(quad, n0 + n1, normals, uvs);
                }
            }

            for (int end = 0; end < 2; end++)
            {
                int ring = end == 0 ? 0 : 3;
                Vector3[] cap = new Vector3[segments];
                for (int i = 0; i < segments; i++)
                {
                    float a = (float)i / segments * Mathf.PI * 2f;
                    cap[i] = new Vector3(Mathf.Cos(a) * ringR[ring],
                        Mathf.Sin(a) * ringR[ring], ringZ[ring]);
                }
                AddFace(cap, new Vector3(0f, 0f, end == 0 ? -1f : 1f), null, null);
            }

            _matrix = Matrix4x4.identity;
            return this;
        }

        /// <summary>Smooth ring in local XY, axis +Z: a rear aperture as
        /// it stands, a knife finger ring rotated (0,90,0).</summary>
        public WeaponMeshBuilder Torus(Vector3 center, float major, float minor,
            Vector3 euler, int segments, int sides)
        {
            segments = Mathf.Max(12, segments);
            sides = Mathf.Max(6, sides);
            _matrix = Matrix4x4.TRS(center, Quaternion.Euler(euler), Vector3.one);

            for (int i = 0; i < segments; i++)
            {
                float a0 = (float)i / segments * Mathf.PI * 2f;
                float a1 = (float)(i + 1) / segments * Mathf.PI * 2f;
                for (int j = 0; j < sides; j++)
                {
                    float b0 = (float)j / sides * Mathf.PI * 2f;
                    float b1 = (float)(j + 1) / sides * Mathf.PI * 2f;
                    Vector3[] quad =
                    {
                        TorusPoint(a0, b0, major, minor), TorusPoint(a1, b0, major, minor),
                        TorusPoint(a1, b1, major, minor), TorusPoint(a0, b1, major, minor)
                    };
                    Vector3[] normals =
                    {
                        TorusNormal(a0, b0), TorusNormal(a1, b0),
                        TorusNormal(a1, b1), TorusNormal(a0, b1)
                    };
                    Vector2[] uvs =
                    {
                        new Vector2((float)i / segments * 2f * Mathf.PI * major * UvScale,
                            (float)j / sides * 2f * Mathf.PI * minor * UvScale),
                        new Vector2((float)(i + 1) / segments * 2f * Mathf.PI * major * UvScale,
                            (float)j / sides * 2f * Mathf.PI * minor * UvScale),
                        new Vector2((float)(i + 1) / segments * 2f * Mathf.PI * major * UvScale,
                            (float)(j + 1) / sides * 2f * Mathf.PI * minor * UvScale),
                        new Vector2((float)i / segments * 2f * Mathf.PI * major * UvScale,
                            (float)(j + 1) / sides * 2f * Mathf.PI * minor * UvScale)
                    };
                    AddFace(quad, normals[0] + normals[2], normals, uvs);
                }
            }

            _matrix = Matrix4x4.identity;
            return this;
        }

        private static Vector3 TorusPoint(float a, float b, float major, float minor)
        {
            float ring = major + minor * Mathf.Cos(b);
            return new Vector3(ring * Mathf.Cos(a), ring * Mathf.Sin(a), minor * Mathf.Sin(b));
        }

        private static Vector3 TorusNormal(float a, float b)
        {
            return new Vector3(Mathf.Cos(b) * Mathf.Cos(a),
                Mathf.Cos(b) * Mathf.Sin(a), Mathf.Sin(b));
        }

        /// <summary>A flat bar between two points in a YZ plane (same X):
        /// trigger guards, glowing veins, spine trim. Thickness is across
        /// X, width is the bar's face in the plane.</summary>
        public WeaponMeshBuilder BarYZ(Vector3 from, Vector3 to, float thickness, float width)
        {
            Vector3 d = to - from;
            float length = new Vector2(d.y, d.z).magnitude + width * 0.6f;
            // Local +Z must land on the run: Euler X turns +Z toward -Y.
            float pitch = -Mathf.Atan2(d.y, d.z) * Mathf.Rad2Deg;
            return Box((from + to) * 0.5f, new Vector3(thickness, width, length),
                new Vector3(pitch, 0f, 0f));
        }

        /// <summary>Profile in the ZY plane (Vector2.x is Z, .y is Y)
        /// extruded across X: blade flats, side inlays, a trigger. Meant
        /// for convex or near-convex outlines.</summary>
        public WeaponMeshBuilder ExtrudeYZ(Vector2[] profile, float thickness, float centerX)
        {
            float half = thickness * 0.5f;
            Vector2 centroid = Vector2.zero;
            foreach (Vector2 p in profile)
                centroid += p;
            centroid /= profile.Length;

            for (int s = -1; s <= 1; s += 2)
            {
                Vector3[] face = new Vector3[profile.Length];
                for (int i = 0; i < profile.Length; i++)
                    face[i] = new Vector3(centerX + s * half, profile[i].y, profile[i].x);
                AddFace(face, new Vector3(s, 0f, 0f), null, null);
            }

            for (int i = 0; i < profile.Length; i++)
            {
                Vector2 p0 = profile[i];
                Vector2 p1 = profile[(i + 1) % profile.Length];
                Vector3[] quad =
                {
                    new Vector3(centerX - half, p0.y, p0.x),
                    new Vector3(centerX + half, p0.y, p0.x),
                    new Vector3(centerX + half, p1.y, p1.x),
                    new Vector3(centerX - half, p1.y, p1.x)
                };
                Vector2 edge = p1 - p0;
                Vector3 outward = new Vector3(0f, edge.x, -edge.y);
                Vector2 mid = (p0 + p1) * 0.5f - centroid;
                if (outward.y * mid.y + outward.z * mid.x < 0f)
                    outward = -outward;
                AddFace(quad, outward, null, null);
            }
            return this;
        }

        /// <summary>A flat plate through 3D profile points, given a
        /// real thickness across its own normal: swept fins and wings
        /// that lie in no axis plane, cat ears, tapered shoulders. The
        /// profile should be planar or near it (the normal is the
        /// polygon's Newell normal, so a point a millimetre out still
        /// plates cleanly) and may be concave - AddFace ear-clips the
        /// caps. Never a double-sided sheet: both caps and every edge
        /// strip are real, so it reads from the hip, from behind and in
        /// profile, and a swing cannot show a missing back.</summary>
        public WeaponMeshBuilder Plate(Vector3[] profile, float thickness)
        {
            if (profile == null || profile.Length < 3 || thickness <= 0f)
                throw new InvalidOperationException(
                    "Plate needs at least three points and a thickness.");
            _matrix = Matrix4x4.identity;
            Vector3 normal = Vector3.zero;
            Vector3 centroid = Vector3.zero;
            for (int i = 0; i < profile.Length; i++)
            {
                Vector3 a = profile[i];
                Vector3 b = profile[(i + 1) % profile.Length];
                normal += new Vector3(
                    (a.y - b.y) * (a.z + b.z),
                    (a.z - b.z) * (a.x + b.x),
                    (a.x - b.x) * (a.y + b.y));
                centroid += a;
            }
            if (normal.sqrMagnitude < 1e-14f)
                throw new InvalidOperationException("Plate profile has no area.");
            normal = normal / normal.magnitude;
            centroid /= profile.Length;
            Vector3 half = normal * (thickness * 0.5f);

            for (int s = -1; s <= 1; s += 2)
            {
                Vector3[] face = new Vector3[profile.Length];
                for (int i = 0; i < profile.Length; i++)
                    face[i] = profile[i] + half * s;
                AddFace(face, normal * s, null, null);
            }
            for (int i = 0; i < profile.Length; i++)
            {
                Vector3 p0 = profile[i];
                Vector3 p1 = profile[(i + 1) % profile.Length];
                Vector3 outward = Vector3.Cross(p1 - p0, normal);
                if (Vector3.Dot(outward, (p0 + p1) * 0.5f - centroid) < 0f)
                    outward = -outward;
                AddFace(new[]
                {
                    p0 - half, p0 + half, p1 + half, p1 - half
                }, outward, null, null);
            }
            return this;
        }

        /// <summary>A blade-like ribbon between a spine and an edge, thick
        /// at the spine and thin at the edge, so the flat is a real bevel
        /// that catches light differently from the spine. Stations carry
        /// Y and Z; X is ignored.</summary>
        public WeaponMeshBuilder RibbonYZ(Vector3[] spine, Vector3[] edge,
            float spineThickness, float edgeThickness)
        {
            float hs = spineThickness * 0.5f;
            float he = edgeThickness * 0.5f;
            for (int i = 0; i < spine.Length - 1; i++)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3[] flat =
                    {
                        new Vector3(s * hs, spine[i].y, spine[i].z),
                        new Vector3(s * hs, spine[i + 1].y, spine[i + 1].z),
                        new Vector3(s * he, edge[i + 1].y, edge[i + 1].z),
                        new Vector3(s * he, edge[i].y, edge[i].z)
                    };
                    AddFace(flat, new Vector3(s, 0f, 0f), null, null);
                }
                Vector3[] spineStrip =
                {
                    new Vector3(-hs, spine[i].y, spine[i].z),
                    new Vector3(hs, spine[i].y, spine[i].z),
                    new Vector3(hs, spine[i + 1].y, spine[i + 1].z),
                    new Vector3(-hs, spine[i + 1].y, spine[i + 1].z)
                };
                AddFace(spineStrip, Vector3.up, null, null);
                Vector3[] edgeStrip =
                {
                    new Vector3(-he, edge[i].y, edge[i].z),
                    new Vector3(he, edge[i].y, edge[i].z),
                    new Vector3(he, edge[i + 1].y, edge[i + 1].z),
                    new Vector3(-he, edge[i + 1].y, edge[i + 1].z)
                };
                AddFace(edgeStrip, Vector3.down, null, null);
            }

            // Root and tip caps.
            int last = spine.Length - 1;
            AddFace(new[]
            {
                new Vector3(-hs, spine[0].y, spine[0].z), new Vector3(hs, spine[0].y, spine[0].z),
                new Vector3(he, edge[0].y, edge[0].z), new Vector3(-he, edge[0].y, edge[0].z)
            }, Vector3.back, null, null);
            AddFace(new[]
            {
                new Vector3(-hs, spine[last].y, spine[last].z),
                new Vector3(hs, spine[last].y, spine[last].z),
                new Vector3(he, edge[last].y, edge[last].z),
                new Vector3(-he, edge[last].y, edge[last].z)
            }, Vector3.forward, null, null);
            return this;
        }



        /// <summary>
        /// One hard-edged band of a ground blade, between two lines in
        /// the YZ plane with a half-thickness per station on each line.
        /// Adjacent bands share their line and thicknesses, so a spine
        /// flat, a primary grind and a secondary edge bevel can be three
        /// materials with no overlap and no painted-on bevel: every quad
        /// keeps its own flat normal (AddFace is given none to smooth),
        /// which is what makes the grind lines catch light as edges.
        /// closeFrom / closeTo add the thin strip across X on that line
        /// (the spine's top, the cutting edge itself); internal lines
        /// between bands need none. The last stations may meet at a tip:
        /// the fan drops its sliver and the collinear tip cap drops
        /// itself, leaving a point instead of a degenerate triangle.
        /// Edge half-thicknesses stay at or above about 0.05 mm, far
        /// above mesh validation's degenerate floor for centimetre-long
        /// segments, so the edge is a real closed strip, never a
        /// double-sided sheet.
        /// </summary>
        public WeaponMeshBuilder BladeBandYZ(Vector3[] from, Vector3[] to,
            float[] fromHalf, float[] toHalf, bool closeFrom, bool closeTo)
        {
            if (from == null || to == null || fromHalf == null || toHalf == null ||
                from.Length < 2 || to.Length != from.Length ||
                fromHalf.Length != from.Length || toHalf.Length != from.Length)
                throw new InvalidOperationException(
                    "BladeBandYZ needs two lines and a half-thickness per station.");
            _matrix = Matrix4x4.identity;
            for (int i = 0; i < from.Length - 1; i++)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    AddFace(new[]
                    {
                        new Vector3(s * fromHalf[i], from[i].y, from[i].z),
                        new Vector3(s * fromHalf[i + 1], from[i + 1].y, from[i + 1].z),
                        new Vector3(s * toHalf[i + 1], to[i + 1].y, to[i + 1].z),
                        new Vector3(s * toHalf[i], to[i].y, to[i].z)
                    }, new Vector3(s, 0f, 0f), null, null);
                }
                if (closeFrom)
                    BladeStrip(from, to, fromHalf, i);
                if (closeTo)
                    BladeStrip(to, from, toHalf, i);
            }
            int last = from.Length - 1;
            AddFace(new[]
            {
                new Vector3(-fromHalf[0], from[0].y, from[0].z),
                new Vector3(fromHalf[0], from[0].y, from[0].z),
                new Vector3(toHalf[0], to[0].y, to[0].z),
                new Vector3(-toHalf[0], to[0].y, to[0].z)
            }, BladeOutward(from[0] - from[1]), null, null);
            AddFace(new[]
            {
                new Vector3(-fromHalf[last], from[last].y, from[last].z),
                new Vector3(fromHalf[last], from[last].y, from[last].z),
                new Vector3(toHalf[last], to[last].y, to[last].z),
                new Vector3(-toHalf[last], to[last].y, to[last].z)
            }, BladeOutward(from[last] - from[last - 1]), null, null);
            return this;
        }

        private void BladeStrip(Vector3[] line, Vector3[] other,
            float[] half, int i)
        {
            Vector3 outward = BladeOutward(
                line[i] + line[i + 1] - other[i] - other[i + 1]);
            AddFace(new[]
            {
                new Vector3(-half[i], line[i].y, line[i].z),
                new Vector3(half[i], line[i].y, line[i].z),
                new Vector3(half[i + 1], line[i + 1].y, line[i + 1].z),
                new Vector3(-half[i + 1], line[i + 1].y, line[i + 1].z)
            }, outward, null, null);
        }

        private static Vector3 BladeOutward(Vector3 direction)
        {
            direction.x = 0f;
            return direction.sqrMagnitude < 1e-12f ? Vector3.up : direction;
        }

        /// <summary>
        /// A body lofted through rounded-rectangle stations along Z: each
        /// Vector4 is (z, centreY, width, height). This is the primitive
        /// that keeps a receiver, handguard or stock from reading as a
        /// stack of slabs - width, height and centreline all move
        /// together, the corners are real curved surfaces with smooth
        /// normals, and a station can be dropped in wherever a shoulder,
        /// waist or flare is wanted. Roundness is the superellipse
        /// exponent: about 0.5 for machined metal with broad flats and
        /// tight corners, 0.8-1.0 for a streamlined shell. Stations must
        /// run in increasing Z; both ends are capped.
        /// </summary>
        public WeaponMeshBuilder Loft(Vector4[] stations, float roundness)
        {
            return Loft(stations, roundness, Vector3.zero, Vector3.zero);
        }

        /// <summary>Loft placed by a transform, so the same stations can
        /// run down a grip or a magazine instead of along the bore.</summary>
        public WeaponMeshBuilder Loft(Vector4[] stations, float roundness,
            Vector3 center, Vector3 euler)
        {
            _matrix = Matrix4x4.TRS(center, Quaternion.Euler(euler), Vector3.one);
            // 28 around: at 20 the broad flats of a receiver still showed
            // facet steps in the highlight where the superellipse turns.
            const int segments = 28;
            Vector3[][] rings = new Vector3[stations.Length][];
            Vector3[][] ringNormals = new Vector3[stations.Length][];
            for (int s = 0; s < stations.Length; s++)
            {
                rings[s] = new Vector3[segments];
                ringNormals[s] = new Vector3[segments];
                float hw = stations[s].z * 0.5f;
                float hh = stations[s].w * 0.5f;
                for (int i = 0; i < segments; i++)
                {
                    float a = (float)i / segments * Mathf.PI * 2f;
                    float c = Mathf.Cos(a);
                    float n = Mathf.Sin(a);
                    float x = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), roundness) * hw;
                    float y = Mathf.Sign(n) * Mathf.Pow(Mathf.Abs(n), roundness) * hh;
                    rings[s][i] = new Vector3(x, stations[s].y + y, stations[s].x);
                    ringNormals[s][i] =
                        new Vector3(c / Mathf.Max(hw, 0.0001f),
                                    n / Mathf.Max(hh, 0.0001f), 0f).normalized;
                }
            }

            for (int s = 0; s < stations.Length - 1; s++)
            {
                // V is the mean perimeter in metres, so the surface grain
                // is the same physical size on a slim barrel shroud and a
                // broad receiver instead of stretching round the big one.
                float perimeter = (stations[s].z + stations[s].w +
                                   stations[s + 1].z + stations[s + 1].w) * 0.8f;
                for (int i = 0; i < segments; i++)
                {
                    int j = (i + 1) % segments;
                    Vector3[] quad =
                    {
                        rings[s][i], rings[s][j], rings[s + 1][j], rings[s + 1][i]
                    };
                    Vector3[] normals =
                    {
                        ringNormals[s][i], ringNormals[s][j],
                        ringNormals[s + 1][j], ringNormals[s + 1][i]
                    };
                    float v0 = (float)i / segments * perimeter * UvScale;
                    float v1 = (float)(i + 1) / segments * perimeter * UvScale;
                    Vector2[] uvs =
                    {
                        new Vector2(stations[s].x * UvScale, v0),
                        new Vector2(stations[s].x * UvScale, v1),
                        new Vector2(stations[s + 1].x * UvScale, v1),
                        new Vector2(stations[s + 1].x * UvScale, v0)
                    };
                    AddFace(quad, normals[0] + normals[2], normals, uvs);
                }
            }
            AddFace((Vector3[])rings[0].Clone(), Vector3.back, null, null);
            AddFace((Vector3[])rings[stations.Length - 1].Clone(),
                Vector3.forward, null, null);
            _matrix = Matrix4x4.identity;
            return this;
        }

        /// <summary>Smooth ellipsoid: bolt knobs, energy cores, grip
        /// swells and lens domes - the parts a box or a capped tube makes
        /// look moulded. Radii are half-extents in metres.</summary>
        public WeaponMeshBuilder Ellipsoid(Vector3 center, Vector3 radii, Vector3 euler)
        {
            return Ellipsoid(center, radii, euler, 24, 14);
        }

        /// <summary>Ellipsoid at a chosen density: the default 24x14 for
        /// knobs and cores, more for a palm or a lens dome that fills the
        /// screen, less for a pinhead.</summary>
        public WeaponMeshBuilder Ellipsoid(Vector3 center, Vector3 radii, Vector3 euler,
            int longitude, int latitude)
        {
            int lon = Mathf.Clamp(longitude, 8, 48);
            int lat = Mathf.Clamp(latitude, 6, 32);
            _matrix = Matrix4x4.TRS(center, Quaternion.Euler(euler), Vector3.one);
            for (int j = 0; j < lat; j++)
            {
                float p0 = (float)j / lat * Mathf.PI;
                float p1 = (float)(j + 1) / lat * Mathf.PI;
                for (int i = 0; i < lon; i++)
                {
                    float a0 = (float)i / lon * Mathf.PI * 2f;
                    float a1 = (float)(i + 1) / lon * Mathf.PI * 2f;
                    Vector3[] quad =
                    {
                        EllipsoidPoint(p0, a0, radii), EllipsoidPoint(p0, a1, radii),
                        EllipsoidPoint(p1, a1, radii), EllipsoidPoint(p1, a0, radii)
                    };
                    Vector3[] normals = new Vector3[4];
                    for (int k = 0; k < 4; k++)
                    {
                        normals[k] = new Vector3(
                            quad[k].x / (radii.x * radii.x),
                            quad[k].y / (radii.y * radii.y),
                            quad[k].z / (radii.z * radii.z)).normalized;
                    }
                    float around = 2f * Mathf.PI * (radii.x + radii.z) * 0.5f * UvScale;
                    float over = Mathf.PI * radii.y * UvScale;
                    Vector2[] uvs =
                    {
                        new Vector2((float)i / lon * around, (float)j / lat * over),
                        new Vector2((float)(i + 1) / lon * around, (float)j / lat * over),
                        new Vector2((float)(i + 1) / lon * around, (float)(j + 1) / lat * over),
                        new Vector2((float)i / lon * around, (float)(j + 1) / lat * over)
                    };
                    AddFace(quad, normals[0] + normals[1] + normals[2] + normals[3],
                        normals, uvs);
                }
            }
            _matrix = Matrix4x4.identity;
            return this;
        }

        private static Vector3 EllipsoidPoint(float polar, float azimuth, Vector3 radii)
        {
            float ring = Mathf.Sin(polar);
            return new Vector3(ring * Mathf.Cos(azimuth) * radii.x,
                Mathf.Cos(polar) * radii.y, ring * Mathf.Sin(azimuth) * radii.z);
        }

        /// <summary>Round bar between two arbitrary points: bolt handles,
        /// guard runs and trim that leaves the YZ plane.</summary>
        public WeaponMeshBuilder Tube(Vector3 from, Vector3 to, float radius, int segments)
        {
            Vector3 d = to - from;
            float length = d.magnitude;
            if (length < 0.0001f)
                return this;
            Quaternion rotation = Quaternion.FromToRotation(Vector3.forward, d / length);
            return CylinderCore((from + to) * 0.5f, radius, length, rotation, segments);
        }

        private sealed class SweepStation
        {
            public Vector3 Center;
            public Vector3 Tangent;
            public Vector3 Side;
            public Vector3 Up;
            public float Radius;
        }

        /// <summary>
        /// A tube swept along a polyline with a radius per point and an
        /// elliptical section: fingers, thumbs, wrists and sleeves, the
        /// parts a capped cylinder makes look like pipe. Flatten scales
        /// the up-ish section axis (1 is round, 0.8 a finger wider than it
        /// is thick); the first frame keeps that axis as close to world up
        /// as the run allows and later frames are parallel-transported -
        /// rotated by each change of direction, never re-derived from a
        /// world axis - so a finger curling through vertical does not
        /// twist or flip its flat side at the joint. Joint tangents bisect
        /// the runs either side, duplicate consecutive points collapse
        /// (the later radius wins), and both ends close with three
        /// shrinking rings and a flat cap about 0.88 radii beyond the end
        /// point, so a fingertip point is the last full ring, not the tip
        /// itself. Normals are the true ellipse normals tilted by the
        /// taper, UVs are centreline metres by section perimeter.
        /// Reasonable inputs only: a single joint past roughly 70 degrees
        /// with its neighbours closer than a radius will crease on the
        /// inside - give a hard curl an intermediate point.
        /// </summary>
        public WeaponMeshBuilder Sweep(Vector3[] points, float[] radii,
            float flatten, int segments)
        {
            return Sweep(points, radii, flatten, segments, true, true);
        }

        /// <summary>Sweep with a choice of ends. A fingertip wants the
        /// rounded cap; a glove sleeve or a shirt cuff wants a flat cut
        /// at its exact station, because the rounded cap's shrinking
        /// rings are precisely the swollen bead a half-finger glove must
        /// not end in. Flat ends are still capped, never open tubes.</summary>
        public WeaponMeshBuilder Sweep(Vector3[] points, float[] radii,
            float flatten, int segments, bool roundStart, bool roundEnd)
        {
            if (points == null || radii == null || points.Length != radii.Length ||
                points.Length < 2)
                throw new InvalidOperationException(
                    "Sweep needs a radius per point and at least two points.");
            segments = Mathf.Clamp(segments, 8, 32);
            flatten = Mathf.Clamp(flatten, 0.2f, 2f);
            _matrix = Matrix4x4.identity;

            List<Vector3> centers = new List<Vector3>();
            List<float> kept = new List<float>();
            for (int i = 0; i < points.Length; i++)
            {
                float radius = Mathf.Max(radii[i], 0.0005f);
                if (centers.Count > 0 &&
                    Vector3.Distance(centers[centers.Count - 1], points[i]) < 0.00001f)
                {
                    kept[kept.Count - 1] = radius;
                    continue;
                }
                centers.Add(points[i]);
                kept.Add(radius);
            }
            if (centers.Count < 2)
                throw new InvalidOperationException("Sweep points all coincide.");


            Vector3[] runs = new Vector3[centers.Count - 1];
            for (int i = 0; i < runs.Length; i++)
            {
                Vector3 d = centers[i + 1] - centers[i];
                runs[i] = d / d.magnitude;
            }

            List<SweepStation> stations = new List<SweepStation>();
            for (int i = 0; i < centers.Count; i++)
            {
                Vector3 tangent;
                if (i == 0)
                    tangent = runs[0];
                else if (i == centers.Count - 1)
                    tangent = runs[runs.Length - 1];
                else
                {
                    Vector3 sum = runs[i - 1] + runs[i];
                    // A hairpin sums to nothing; leave along the new run.
                    tangent = sum.sqrMagnitude < 1e-8f ? runs[i] : sum / sum.magnitude;
                }

                Vector3 side;
                if (i == 0)
                {
                    side = InitialSweepSide(tangent);
                }
                else
                {
                    SweepStation before = stations[i - 1];
                    side = Quaternion.FromToRotation(before.Tangent, tangent) * before.Side;
                    side -= tangent * Vector3.Dot(side, tangent);
                    side = side.sqrMagnitude < 1e-8f
                        ? InitialSweepSide(tangent) : side / side.magnitude;
                }
                stations.Add(new SweepStation
                {
                    Center = centers[i],
                    Tangent = tangent,
                    Side = side,
                    Up = Vector3.Cross(tangent, side),
                    Radius = kept[i]
                });
            }

            // Rounded caps: rings a sphere of the end radius would have,
            // near enough, ending small enough that the flat cap inside
            // the last one is a fingertip pad rather than a cut face.
            float[] capAlong = { 0.38f, 0.68f, 0.88f };
            float[] capScale = { 0.90f, 0.70f, 0.38f };
            List<SweepStation> all = new List<SweepStation>();
            if (roundStart)
                for (int i = capAlong.Length - 1; i >= 0; i--)
                    all.Add(OffsetStation(stations[0], -capAlong[i], capScale[i]));
            all.AddRange(stations);
            if (roundEnd)
                for (int i = 0; i < capAlong.Length; i++)
                    all.Add(OffsetStation(stations[stations.Count - 1],
                        capAlong[i], capScale[i]));

            Vector3[][] rings = new Vector3[all.Count][];
            Vector3[][] ringNormals = new Vector3[all.Count][];
            float[] arc = new float[all.Count];
            float[] perimeters = new float[all.Count];
            for (int s = 0; s < all.Count; s++)
            {
                if (s > 0)
                    arc[s] = arc[s - 1] + Vector3.Distance(all[s - 1].Center, all[s].Center);
                // Taper slope, so a shrinking fingertip shades as a dome
                // instead of a tube that happens to end. Clamped: the cap
                // rings taper faster than any real run and an unclamped
                // normal there leans past the surface it shades.
                int prev = Mathf.Max(0, s - 1);
                int next = Mathf.Min(all.Count - 1, s + 1);
                float span = Vector3.Distance(all[prev].Center, all[next].Center);
                float slope = span > 1e-6f
                    ? Mathf.Clamp((all[next].Radius - all[prev].Radius) / span, -1.2f, 1.2f)
                    : 0f;
                float r = all[s].Radius;
                perimeters[s] = 2f * Mathf.PI *
                    Mathf.Sqrt((r * r + r * flatten * r * flatten) * 0.5f);
                rings[s] = new Vector3[segments];
                ringNormals[s] = new Vector3[segments];
                for (int i = 0; i < segments; i++)
                {
                    float a = (float)i / segments * Mathf.PI * 2f;
                    float c = Mathf.Cos(a);
                    float n = Mathf.Sin(a);
                    rings[s][i] = all[s].Center + all[s].Side * (c * r) +
                                  all[s].Up * (n * r * flatten);
                    // Ellipse normal, not the radial direction: the flat
                    // side of a finger must light flat.
                    Vector3 radial = (all[s].Side * c +
                                      all[s].Up * (n / flatten)).normalized;
                    float extent = Mathf.Sqrt(c * c + flatten * flatten * n * n);
                    ringNormals[s][i] =
                        (radial - all[s].Tangent * (slope * extent)).normalized;
                }
            }

            for (int s = 0; s < all.Count - 1; s++)
            {
                for (int i = 0; i < segments; i++)
                {
                    int j = (i + 1) % segments;
                    Vector3[] quad =
                    {
                        rings[s][i], rings[s][j], rings[s + 1][j], rings[s + 1][i]
                    };
                    Vector3[] normals =
                    {
                        ringNormals[s][i], ringNormals[s][j],
                        ringNormals[s + 1][j], ringNormals[s + 1][i]
                    };
                    float v0 = (float)i / segments * perimeters[s] * UvScale;
                    float v1 = (float)(i + 1) / segments * perimeters[s] * UvScale;
                    float w0 = (float)i / segments * perimeters[s + 1] * UvScale;
                    float w1 = (float)(i + 1) / segments * perimeters[s + 1] * UvScale;
                    Vector2[] uvs =
                    {
                        new Vector2(arc[s] * UvScale, v0),
                        new Vector2(arc[s] * UvScale, v1),
                        new Vector2(arc[s + 1] * UvScale, w1),
                        new Vector2(arc[s + 1] * UvScale, w0)
                    };
                    AddFace(quad, normals[0] + normals[2], normals, uvs);
                }
            }
            AddFace((Vector3[])rings[0].Clone(), -all[0].Tangent, null, null);
            AddFace((Vector3[])rings[all.Count - 1].Clone(),
                all[all.Count - 1].Tangent, null, null);
            return this;
        }

        private static SweepStation OffsetStation(SweepStation station,
            float along, float scale)
        {
            return new SweepStation
            {
                Center = station.Center + station.Tangent * (along * station.Radius),
                Tangent = station.Tangent,
                Side = station.Side,
                Up = station.Up,
                Radius = station.Radius * scale
            };
        }

        private static Vector3 InitialSweepSide(Vector3 tangent)
        {
            // Side horizontal where the run allows it, so flatten takes
            // thickness out of the vertical; a run already vertical
            // flattens front-to-back instead of dividing by nothing.
            Vector3 reference = Mathf.Abs(tangent.y) < 0.85f
                ? Vector3.up : Vector3.forward;
            Vector3 side = Vector3.Cross(reference, tangent);
            return side / side.magnitude;
        }

        // ---- Faces ----------------------------------------------------------------

        private void AddFace(Vector3[] points, Vector3 outward, Vector3[] normals, Vector2[] uvs)
        {
            // Winding: a polygon's Newell normal (its first corner can be
            // reflex), a triangle or quad's largest corner cross product.
            // Largest, not first-past-a-floor: a small ellipsoid's bottom
            // pole quad has its real triangle first and its degenerate one
            // second, and a floor test let the second overwrite the first
            // and dropped the whole pole (found by simulating 24x14 at
            // 4 mm, 2026-12-15).
            Vector3 geometric = Vector3.zero;
            if (points.Length > 4)
            {
                for (int i = 0; i < points.Length; i++)
                {
                    Vector3 a = points[i];
                    Vector3 b = points[(i + 1) % points.Length];
                    geometric += new Vector3(
                        (a.y - b.y) * (a.z + b.z),
                        (a.z - b.z) * (a.x + b.x),
                        (a.x - b.x) * (a.y + b.y));
                }
            }
            else
            {
                for (int i = 1; i < points.Length - 1; i++)
                {
                    Vector3 candidate =
                        Vector3.Cross(points[i] - points[0], points[i + 1] - points[0]);
                    if (candidate.sqrMagnitude > geometric.sqrMagnitude)
                        geometric = candidate;
                }
            }
            // 1e-16, not 1e-12: a fingertip cap quad or a dense ellipsoid
            // pole triangle has a cross product near 1e-7, and the old
            // floor silently dropped real faces at exactly the sizes the
            // hands are built at. Truly collinear points still land at 0.
            if (geometric.sqrMagnitude < 1e-16f)
                return; // degenerate sliver, nothing to draw

            if (Vector3.Dot(geometric, outward) < 0f)
            {
                Array.Reverse(points);
                if (normals != null)
                    Array.Reverse(normals);
                if (uvs != null)
                    Array.Reverse(uvs);
                geometric = -geometric;
            }

            int start = _vertices.Count;
            // By hand, not .normalized: Unity returns zero under 1e-5,
            // and a chamfer corner's cross product is about 1e-5 - which
            // is how small boxes shipped zero normals until mesh
            // validation caught one (Vandal_ReceiverLower, 2026-12-15).
            Vector3 flat = geometric / geometric.magnitude;
            for (int i = 0; i < points.Length; i++)
            {
                _vertices.Add(_matrix.MultiplyPoint3x4(points[i]));
                Vector3 n = normals != null ? normals[i] : flat;
                _normals.Add(_matrix.MultiplyVector(n).normalized);
                _uvs.Add(uvs != null ? uvs[i] : PlanarUv(points[i], outward));
            }
            if (points.Length > 4)
            {
                AddPolygonTriangles(points, flat, start);
                return;
            }
            for (int i = 1; i < points.Length - 1; i++)
            {
                // Drop the fan's own slivers (an ellipsoid pole quad has
                // two corners in one place), so a saved mesh contains no
                // degenerate triangle for validation to make excuses for.
                // The matrix is rotation plus translation, so local area
                // is world area; the smallest real triangle here is
                // orders of magnitude above this floor.
                if (Vector3.Cross(points[i] - points[0],
                        points[i + 1] - points[0]).sqrMagnitude < 1e-18f)
                    continue;
                _triangles.Add(start);
                _triangles.Add(start + i);
                _triangles.Add(start + i + 1);
            }
        }

        /// <summary>
        /// Ear clipping for planar polygons: extruded side shells are
        /// concave (a shell over a window waist dips in the middle), and
        /// a fan from the first corner turns some of their triangles
        /// inside out - invisible in a double-sided cloud preview, a hole
        /// under Unity backface culling, and caught by mesh validation on
        /// Operator_ReceiverShells (2026-12-15). Caps are convex and clip
        /// the same way. Triangles and quads keep the fan: a lofted quad
        /// is twisted, not planar, and its diagonal is already right.
        /// Editor only, a few dozen polygons per setup.
        /// </summary>
        private void AddPolygonTriangles(Vector3[] points, Vector3 flat, int start)
        {
            Vector3 helper = Mathf.Abs(flat.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 u = Vector3.Cross(helper, flat);
            u /= u.magnitude;
            Vector3 v = Vector3.Cross(flat, u);
            Vector2[] plane = new Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
                plane[i] = new Vector2(Vector3.Dot(points[i], u), Vector3.Dot(points[i], v));

            List<int> order = new List<int>();
            float area = 0f;
            for (int i = 0; i < points.Length; i++)
            {
                order.Add(i);
                Vector2 a = plane[i];
                Vector2 b = plane[(i + 1) % points.Length];
                area += a.x * b.y - b.x * a.y;
            }
            if (area < 0f)
                order.Reverse();

            int guard = points.Length * points.Length + 16;
            while (order.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                for (int i = 0; i < order.Count; i++)
                {
                    int a = order[(i + order.Count - 1) % order.Count];
                    int b = order[i];
                    int c = order[(i + 1) % order.Count];
                    if (Cross2(plane[a], plane[b], plane[c]) <= 1e-10f)
                        continue; // reflex or straight: not an ear
                    bool empty = true;
                    for (int j = 0; j < order.Count && empty; j++)
                    {
                        int q = order[j];
                        if (q != a && q != b && q != c &&
                            Cross2(plane[a], plane[b], plane[q]) > 1e-10f &&
                            Cross2(plane[b], plane[c], plane[q]) > 1e-10f &&
                            Cross2(plane[c], plane[a], plane[q]) > 1e-10f)
                            empty = false;
                    }
                    if (!empty)
                        continue;
                    AddPolygonTriangle(points, flat, start, a, b, c);
                    order.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped)
                    break;
            }
            if (order.Count != 3)
                throw new InvalidOperationException(
                    "Viewmodel polygon of " + points.Length + " points would not triangulate.");
            AddPolygonTriangle(points, flat, start, order[0], order[1], order[2]);
        }

        private void AddPolygonTriangle(Vector3[] points, Vector3 flat, int start,
            int a, int b, int c)
        {
            Vector3 geometric = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
            if (geometric.sqrMagnitude < 1e-18f)
                return;
            if (Vector3.Dot(geometric, flat) < 0f)
            {
                int swap = b;
                b = c;
                c = swap;
            }
            _triangles.Add(start + a);
            _triangles.Add(start + b);
            _triangles.Add(start + c);
        }

        private static float Cross2(Vector2 a, Vector2 b, Vector2 c)
        {
            return (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
        }

        /// <summary>Planar UVs from the face's dominant axis, in metres
        /// times UvScale. U runs along Z wherever Z is in the plane, so
        /// brushing follows the gun instead of crossing it.</summary>
        private Vector2 PlanarUv(Vector3 p, Vector3 outward)
        {
            float ax = Mathf.Abs(outward.x);
            float ay = Mathf.Abs(outward.y);
            float az = Mathf.Abs(outward.z);
            if (ax >= ay && ax >= az)
                return new Vector2(p.z, p.y) * UvScale;
            if (ay >= az)
                return new Vector2(p.z, p.x) * UvScale;
            return new Vector2(p.x, p.y) * UvScale;
        }
    }
}
