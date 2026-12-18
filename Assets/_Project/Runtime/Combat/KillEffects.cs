using UnityEngine;
using UnityEngine.Rendering;

namespace FpsTraining
{
    /// <summary>
    /// The burst where a target died: a flash, an expanding ring and a
    /// handful of themed shards - red embers off the Vandal, hanging violet
    /// crystal off the Phantom, the Operator's big blue pulse, a quiet
    /// violet puff for the Ghost, gold geometry for the Sheriff, and a
    /// blue-white slash arc for the knife. Energy and fragments only,
    /// nothing bodily, and all of it meshes and one gradient texture
    /// generated here.
    ///
    /// A fixed pool of eight bursts built once at startup, sharing four meshes
    /// and two materials; a kill moves transforms and writes preallocated
    /// property blocks, and allocates, instantiates and destroys nothing.
    /// No shadows either way, no dynamic lights, no particles system to
    /// warm up: the most a burst can ever field is 48 small shards, two
    /// rings, a flash and a slash, and the graphics tier scales the shard
    /// count down from there. Everything is over inside about 0.7 s and the
    /// flash inside 0.14 s, because the next target is the point - the
    /// burst must never sit in front of it, and it never delays a collider,
    /// a score or a respawn: the weapon spawns it after the damage has
    /// already landed, from a position captured before it.
    /// </summary>
    public sealed class KillEffects : MonoBehaviour
    {
        public const int BurstCount = 8;

        private const float FlashSeconds = 0.14f;
        private const float SlashSeconds = 0.27f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        // The headshot signal in the world, the same red on every theme so
        // it is learned once: a second, faster ring inside the theme's.
        private static readonly Color HeadshotColour = new Color(1f, 0.22f, 0.10f);

        private sealed class Element
        {
            public Transform Transform;
            public Renderer Renderer;
            public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();

            public void SetColour(Color colour)
            {
                Block.SetColor(BaseColorId, colour);
                Renderer.SetPropertyBlock(Block);
            }

            public void Show(bool visible)
            {
                if (Transform.gameObject.activeSelf != visible)
                    Transform.gameObject.SetActive(visible);
            }
        }

        private sealed class Shard
        {
            public Element Element;
            public Vector3 Velocity;
            public Vector3 Axis;
            public Quaternion Start;
            public float Spin;
            public float Length;
            public float Life; // fraction of the burst
            public Color Colour;
        }

        private sealed class Burst
        {
            public bool Active;
            public KillTheme Theme;
            public KillThemeSpec Spec;
            public bool Headshot;
            public int Level;
            public bool Second;
            public float Age;
            public float Seconds;
            public float Scale;
            public Vector3 Origin;
            public Quaternion Facing;
            public int Shards;
            public Shard[] Pieces;
            public Element Flash;
            public Element Ring;
            public Element SecondRing;
            public Element Slash;
        }

        private Burst[] _bursts;
        private int _next;
        private uint _random = 0x2545F491u;
        private Material _fallback;

        /// <summary>The tracer material, only in case the URP Unlit shader
        /// is somehow not in the build: an opaque burst beats a magenta
        /// one, and the property blocks still colour it.</summary>
        public void Configure(Material fallback)
        {
            _fallback = fallback;
            EnsureBuilt();
        }

        // Not Awake: AddComponent runs Awake before the pool can hand over
        // the fallback material, and a burst built without it would have
        // nothing to fall back to.
        private void EnsureBuilt()
        {
            if (_bursts != null)
                return;
            Material plain = MakeMaterial(null);
            Material flash = MakeMaterial(MakeFlashTexture());
            Mesh shardMesh = MakeShardMesh();
            Mesh ringMesh = MakeRingMesh();
            Mesh quadMesh = MakeQuadMesh();
            Mesh slashMesh = MakeSlashMesh();

            _bursts = new Burst[BurstCount];
            for (int b = 0; b < BurstCount; b++)
            {
                Burst burst = new Burst();
                burst.Pieces = new Shard[KillEffectLogic.MaxShardsPerBurst];
                for (int i = 0; i < burst.Pieces.Length; i++)
                    burst.Pieces[i] = new Shard
                    {
                        Element = MakeElement("KillShard", shardMesh, plain)
                    };
                burst.Flash = MakeElement("KillFlash", quadMesh, flash);
                burst.Ring = MakeElement("KillRing", ringMesh, plain);
                burst.SecondRing = MakeElement("KillRing2", ringMesh, plain);
                burst.Slash = MakeElement("KillSlash", slashMesh, plain);
                _bursts[b] = burst;
            }
        }

        /// <summary>Fire one burst. Round-robin, so the oldest is the one a
        /// ninth simultaneous kill takes - at these lifetimes that burst
        /// was a fade, not an event.</summary>
        public void Spawn(KillEvent kill, int graphicsQuality)
        {
            EnsureBuilt();
            Burst burst = _bursts[_next];
            _next = (_next + 1) % BurstCount;

            KillThemeSpec spec = KillThemes.Spec(kill.Theme);
            burst.Active = true;
            burst.Theme = kill.Theme;
            burst.Spec = spec;
            burst.Headshot = kill.Headshot;
            burst.Level = KillStreakLogic.ClampLevel(kill.Level);
            KillLevelSpec levelSpec = KillStreakLogic.SpecForLevel(burst.Level);
            burst.Age = 0f;
            // The streak level in the world too: bigger, longer, more
            // and faster shards at every step, five a third again over one.
            burst.Seconds = spec.BurstSeconds + (kill.Headshot ? 0.06f : 0f) +
                levelSpec.BurstSecondsBonus;
            burst.Scale = KillEffectLogic.BurstScale(kill.TargetHeight, kill.Distance) *
                levelSpec.BurstScaleMultiplier;
            burst.Origin = kill.Position;

            Vector3 forward = kill.Direction.sqrMagnitude > 0.0001f
                ? kill.Direction.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            right = right.sqrMagnitude > 0.0001f ? right.normalized : Vector3.right;
            Vector3 up = Vector3.Cross(forward, right);
            // Ring, flash and slash face the shooter. Oriented once, at the
            // kill: over a third of a second the player has not moved far
            // enough to want a billboard, and this needs no camera.
            burst.Facing = Quaternion.LookRotation(-forward, up);

            bool knife = kill.Theme == KillTheme.Knife;
            burst.Shards = KillEffectLogic.ShardCount(kill.Theme, graphicsQuality,
                kill.Headshot, burst.Level);
            for (int i = 0; i < burst.Pieces.Length; i++)
            {
                Shard shard = burst.Pieces[i];
                if (i >= burst.Shards)
                {
                    shard.Element.Show(false);
                    continue;
                }
                // Golden-angle spread with jitter: even coverage at any
                // shard count, no clumps and no spokes.
                float angle = i * 2.39996f + (NextFloat() - 0.5f) * 0.7f;
                Vector3 radial = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                float speed = spec.ShardSpeed * burst.Scale *
                    (kill.Headshot ? 1.18f : 1f) * levelSpec.ShardSpeedMultiplier;
                shard.Velocity = knife
                    // A swing throws things the way it was going.
                    ? radial * (speed * (0.30f + NextFloat() * 0.40f)) +
                      forward * (speed * (0.65f + NextFloat() * 0.65f)) +
                      up * (speed * 0.10f)
                    : radial * (speed * (0.45f + NextFloat() * 0.75f)) +
                      forward * (speed * (NextFloat() * 0.70f - 0.20f)) +
                      up * (speed * 0.15f);
                shard.Axis = (right * (NextFloat() - 0.5f) +
                              up * (NextFloat() - 0.5f) +
                              forward * (NextFloat() - 0.5f)).normalized;
                shard.Start = Quaternion.FromToRotation(Vector3.up,
                    shard.Velocity.normalized);
                shard.Spin = 220f + NextFloat() * 520f;
                shard.Length = spec.ShardLength * burst.Scale *
                    (0.7f + NextFloat() * 0.7f);
                shard.Life = 0.68f + NextFloat() * 0.32f;
                // Two parts theme, two parts accent, one part bright core.
                Color colour = i % 5 < 2 ? spec.Primary
                    : i % 5 < 4 ? spec.Accent : spec.Bright;
                shard.Colour = Boosted(colour, spec.GlowBoost, 1f);
                shard.Element.Transform.position = burst.Origin;
                shard.Element.Transform.rotation = shard.Start;
                shard.Element.Transform.localScale = ShardScale(shard.Length);
                shard.Element.SetColour(shard.Colour);
                shard.Element.Show(true);
            }

            Place(burst.Flash, burst, Boosted(spec.Bright, spec.GlowBoost, 0.85f));
            Place(burst.Ring, burst, Boosted(spec.Accent, spec.GlowBoost, 0.9f));
            // The second ring is the headshot's red one, the Operator's
            // trailing pulse, or from level four the theme's own - a plain
            // early body kill does not get one.
            burst.Second = kill.Headshot || kill.Theme == KillTheme.Operator ||
                burst.Level >= 4;
            burst.SecondRing.Show(burst.Second);
            if (burst.Second)
                Place(burst.SecondRing, burst, Boosted(
                    kill.Headshot ? HeadshotColour : spec.Primary, spec.GlowBoost, 0.9f));
            burst.Slash.Show(knife);
            if (knife)
                Place(burst.Slash, burst, Boosted(spec.Accent, spec.GlowBoost, 0.95f));
            Step(burst, 0f);
        }

        private static void Place(Element element, Burst burst, Color colour)
        {
            element.Transform.position = burst.Origin;
            element.Transform.rotation = burst.Facing;
            element.SetColour(colour);
            element.Show(true);
        }

        /// <summary>Every burst off now. Mode setup and the trip back to
        /// the menu call this through the pool: time is frozen outside
        /// Playing, so a burst caught mid-air by a pause or a session end
        /// would otherwise resume, seconds later, in front of the next
        /// mode's countdown.</summary>
        public void ClearAll()
        {
            if (_bursts == null)
                return;
            for (int i = 0; i < _bursts.Length; i++)
            {
                Burst burst = _bursts[i];
                burst.Active = false;
                burst.Flash.Show(false);
                burst.Ring.Show(false);
                burst.SecondRing.Show(false);
                burst.Slash.Show(false);
                for (int p = 0; p < burst.Pieces.Length; p++)
                    burst.Pieces[p].Element.Show(false);
            }
        }

        private void Update()
        {
            if (_bursts == null)
                return;
            // Scaled time: a pause freezes a burst mid-air like everything
            // else, and a long frame cannot teleport shards through a wall.
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f)
                return;
            for (int i = 0; i < _bursts.Length; i++)
                if (_bursts[i].Active)
                    Step(_bursts[i], dt);
        }

        private void Step(Burst burst, float dt)
        {
            burst.Age += dt;
            if (burst.Age >= burst.Seconds)
            {
                burst.Active = false;
                burst.Flash.Show(false);
                burst.Ring.Show(false);
                burst.SecondRing.Show(false);
                burst.Slash.Show(false);
                for (int i = 0; i < burst.Pieces.Length; i++)
                    burst.Pieces[i].Element.Show(false);
                return;
            }

            KillThemeSpec spec = burst.Spec;
            float u = burst.Age / burst.Seconds;

            // Flash: bright, brief, gone before it can hide anything.
            float flash = burst.Age / FlashSeconds;
            burst.Flash.Show(flash < 1f);
            if (flash < 1f)
            {
                float size = spec.FlashSize * burst.Scale * (0.55f + flash * 0.65f) *
                    (burst.Headshot ? 1.15f : 1f) *
                    (burst.Level == KillStreakLogic.MaxLevel ? 1.2f : 1f);
                burst.Flash.Transform.localScale = new Vector3(size, size, 1f);
                burst.Flash.SetColour(Boosted(spec.Bright, spec.GlowBoost,
                    (1f - flash) * (1f - flash) * 0.85f));
            }

            StepRing(burst.Ring, burst, 0f, spec.Accent, 1f);
            if (burst.Second) // not activeSelf: it starts hidden, on its delay
                StepRing(burst.SecondRing, burst, 0.07f,
                    burst.Headshot ? HeadshotColour : spec.Primary,
                    burst.Headshot ? 0.78f
                        : burst.Level == KillStreakLogic.MaxLevel ? 1.38f : 1.18f);

            if (burst.Theme == KillTheme.Knife)
            {
                float slash = burst.Age / SlashSeconds;
                burst.Slash.Show(slash < 1f);
                if (slash < 1f)
                {
                    // The arc sweeps as it grows: a swing, not a sticker.
                    float ease = 1f - (1f - slash) * (1f - slash);
                    burst.Slash.Transform.rotation = burst.Facing *
                        Quaternion.Euler(0f, 0f, Mathf.Lerp(38f, -30f, ease));
                    float size = burst.Scale * (0.8f + ease * 0.75f);
                    burst.Slash.Transform.localScale = new Vector3(size, size, 1f);
                    burst.Slash.SetColour(Boosted(spec.Accent, spec.GlowBoost,
                        (1f - slash) * 0.95f));
                }
            }

            float drag = Mathf.Exp(-2.6f * dt);
            for (int i = 0; i < burst.Shards; i++)
            {
                Shard shard = burst.Pieces[i];
                float life = u / shard.Life;
                if (life >= 1f)
                {
                    shard.Element.Show(false);
                    continue;
                }
                shard.Velocity = shard.Velocity * drag +
                    Vector3.up * (spec.ShardGravity * burst.Scale * dt);
                Transform piece = shard.Element.Transform;
                piece.position += shard.Velocity * dt;
                piece.rotation = Quaternion.AngleAxis(shard.Spin * burst.Age,
                    shard.Axis) * shard.Start;
                // Full size and colour for the first half, then shrink and
                // fade together so nothing pops out.
                float fade = life < 0.5f ? 1f : 1f - (life - 0.5f) * 2f;
                piece.localScale = ShardScale(shard.Length * (0.25f + fade * 0.75f));
                Color colour = shard.Colour;
                colour.a = fade;
                shard.Element.SetColour(colour);
            }
        }

        private static void StepRing(Element ring, Burst burst, float delay,
            Color colour, float radiusScale)
        {
            float seconds = burst.Theme == KillTheme.Operator ? 0.5f : 0.38f;
            float u = (burst.Age - delay) / seconds;
            if (u < 0f || u >= 1f)
            {
                ring.Show(false);
                return;
            }
            ring.Show(true);
            float ease = 1f - (1f - u) * (1f - u) * (1f - u);
            float radius = burst.Spec.RingRadius * burst.Scale * radiusScale *
                (0.10f + ease * 0.90f);
            ring.Transform.localScale = new Vector3(radius, radius, 1f);
            ring.SetColour(Boosted(colour, burst.Spec.GlowBoost, (1f - u) * 0.9f));
        }

        private static Vector3 ShardScale(float length)
        {
            return new Vector3(length, length, length);
        }

        /// <summary>Colour pushed past the bloom threshold, alpha kept
        /// where it was put (Color * float would scale that too).</summary>
        private static Color Boosted(Color colour, float boost, float alpha)
        {
            return new Color(colour.r * boost, colour.g * boost, colour.b * boost,
                Mathf.Clamp01(alpha));
        }

        private float NextFloat()
        {
            // Our own xorshift, not UnityEngine.Random: a kill must never
            // move the stream the modes place targets and pick gaps from.
            _random ^= _random << 13;
            _random ^= _random >> 17;
            _random ^= _random << 5;
            return (_random >> 8) * (1f / 16777216f);
        }

        // ---- Built once ---------------------------------------------------------

        private Element MakeElement(string name, Mesh mesh, Material material)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.SetActive(false);
            return new Element { Transform = go.transform, Renderer = renderer };
        }

        /// <summary>URP Unlit, transparent, no depth write, both faces -
        /// the same setup the editor's cloud material uses, done at runtime
        /// because the burst has no asset and wants none.</summary>
        private Material MakeMaterial(Texture2D texture)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return _fallback;
            Material material = new Material(shader);
            if (texture != null && material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.color = Color.white;
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_AlphaClip", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.SetOverrideTag("RenderType", "Transparent");
            // After the arenas' transparents, before nothing in particular:
            // a burst is the nearest thing that matters where it happens.
            material.renderQueue = (int)RenderQueue.Transparent + 20;
            return material;
        }

        private static Texture2D MakeFlashTexture()
        {
            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[size * size];
            float centre = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Sqrt((x - centre) * (x - centre) +
                        (y - centre) * (y - centre)) / centre;
                    // Hot core, long soft shoulder, exactly nothing at the
                    // edge so the quad itself is never seen.
                    float alpha = Mathf.Clamp01(1f - distance);
                    pixels[y * size + x] = new Color(1f, 1f, 1f,
                        alpha * alpha * (0.35f + alpha * 0.65f));
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>An elongated octahedron, a metre long on Y and scaled
        /// down per shard: crystal, ember and gold fragment in one mesh,
        /// told apart by colour and motion.</summary>
        private static Mesh MakeShardMesh()
        {
            const float w = 0.16f;
            Vector3[] vertices =
            {
                new Vector3(0f, 0.5f, 0f), new Vector3(0f, -0.5f, 0f),
                new Vector3(w, 0f, 0f), new Vector3(-w, 0f, 0f),
                new Vector3(0f, 0f, w), new Vector3(0f, 0f, -w)
            };
            int[] triangles =
            {
                0, 4, 2, 0, 2, 5, 0, 5, 3, 0, 3, 4,
                1, 2, 4, 1, 5, 2, 1, 3, 5, 1, 4, 3
            };
            Mesh mesh = new Mesh { name = "KillShard", vertices = vertices,
                triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Unit annulus in XY, thin enough to stay a ring when it
        /// is a metre across.</summary>
        private static Mesh MakeRingMesh()
        {
            const int segments = 48;
            Vector3[] vertices = new Vector3[segments * 2];
            int[] triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                vertices[i * 2] = new Vector3(cos * 0.90f, sin * 0.90f, 0f);
                vertices[i * 2 + 1] = new Vector3(cos, sin, 0f);
                int next = (i + 1) % segments;
                int t = i * 6;
                triangles[t] = i * 2;
                triangles[t + 1] = i * 2 + 1;
                triangles[t + 2] = next * 2 + 1;
                triangles[t + 3] = next * 2 + 1;
                triangles[t + 4] = next * 2;
                triangles[t + 5] = i * 2;
            }
            Mesh mesh = new Mesh { name = "KillRing", vertices = vertices,
                triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh MakeQuadMesh()
        {
            Mesh mesh = new Mesh
            {
                name = "KillFlash",
                vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
                    new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f)
                },
                uv = new[]
                {
                    new Vector2(0f, 0f), new Vector2(0f, 1f),
                    new Vector2(1f, 1f), new Vector2(1f, 0f)
                },
                triangles = new[] { 0, 1, 2, 2, 3, 0 }
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The knife's arc: a tapered band sweeping through 190
        /// degrees, thick in the middle and pointed at both ends, which is
        /// what a swing leaves behind.</summary>
        private static Mesh MakeSlashMesh()
        {
            const int segments = 28;
            Vector3[] vertices = new Vector3[(segments + 1) * 2];
            int[] triangles = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                float angle = Mathf.Lerp(-125f, 65f, u) * Mathf.Deg2Rad;
                float width = 0.02f + Mathf.Sin(u * Mathf.PI) * 0.13f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                vertices[i * 2] = new Vector3(cos * (0.62f - width),
                    sin * (0.62f - width), 0f);
                vertices[i * 2 + 1] = new Vector3(cos * 0.62f, sin * 0.62f, 0f);
                if (i == segments)
                    continue;
                int t = i * 6;
                triangles[t] = i * 2;
                triangles[t + 1] = i * 2 + 1;
                triangles[t + 2] = i * 2 + 3;
                triangles[t + 3] = i * 2 + 3;
                triangles[t + 4] = i * 2 + 2;
                triangles[t + 5] = i * 2;
            }
            Mesh mesh = new Mesh { name = "KillSlash", vertices = vertices,
                triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
