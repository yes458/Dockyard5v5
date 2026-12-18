using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace FpsTraining
{
    /// <summary>
    /// Caps and scales for every viewmodel effect, serialisable so
    /// ViewmodelConfig can embed it verbatim. A count is a ceiling the
    /// pool is prewarmed to and never grows past; zero, or the settings
    /// switch, turns that effect off outright. Hard maxima live in
    /// ViewmodelEffects so a config typo cannot field a thousand cases.
    /// </summary>
    [Serializable]
    public struct ViewmodelEffectLimits
    {
        public int MuzzleFlashes;
        public int Casings;
        public int DroppedMagazines;
        public int KnifeTrails;
        /// <summary>Theme sparkle quads alive at once, all weapons.</summary>
        public int ThemeParticles;
        public float Intensity;
        public float DurationScale;
        public bool DroppedMagazinesEnabled;
        public bool CasingsEnabled;

        public static ViewmodelEffectLimits Default
        {
            get
            {
                return new ViewmodelEffectLimits
                {
                    MuzzleFlashes = 4,
                    Casings = 24,
                    DroppedMagazines = 4,
                    KnifeTrails = 4,
                    ThemeParticles = 32,
                    Intensity = 1f,
                    DurationScale = 1f,
                    DroppedMagazinesEnabled = true,
                    CasingsEnabled = true
                };
            }
        }
    }

    /// <summary>
    /// The viewmodel's own effects, pooled and prewarmed once: muzzle
    /// flash at the Muzzle socket, brass from EjectionPort, the optional
    /// dropped magazine from MagazineSocket, the claw knife's arc trail
    /// and a capped handful of theme sparkles. Tracers are not here -
    /// EffectsPool already owns the world pool, and
    /// WeaponViewmodels.CurrentMuzzle is the socket it is handed, so the
    /// line starts at the imported muzzle without a second pool.
    ///
    /// Everything lives in this transform's space (the viewmodel camera
    /// root), converted from the socket at spawn: a case therefore
    /// travels with the look the way viewmodel brass should, never
    /// collides, and is gone inside a second. Round-robin reuse, cached
    /// shader IDs, one MaterialPropertyBlock per element written at
    /// spawn - firing allocates, instantiates and destroys nothing.
    /// No ParticleSystem: the caps above are the particle budget, in
    /// plain quads a test can count. Presentation only; no effect can
    /// delay, move or confirm a shot.
    /// </summary>
    public sealed class ViewmodelEffects : MonoBehaviour
    {
        public const int MaxMuzzleFlashes = 8;
        public const int MaxCasings = 48;
        public const int MaxDroppedMagazines = 8;
        public const int MaxKnifeTrails = 8;
        public const int MaxThemeParticles = 64;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private sealed class Element
        {
            public Transform Transform;
            public Renderer Renderer;
            public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
            public bool Active;
            public float Age;
            public float Life;
            public Vector3 Velocity;
            public Vector3 Spin;
            public Vector3 StartScale;
            public Color Colour;

            public void Paint(float alpha)
            {
                Color c = Colour;
                c.a *= Mathf.Clamp01(alpha);
                Block.SetColor(BaseColorId, c);
                Renderer.SetPropertyBlock(Block);
            }

            public void Show(bool visible)
            {
                Active = visible;
                if (Transform.gameObject.activeSelf != visible)
                    Transform.gameObject.SetActive(visible);
            }
        }

        private ViewmodelEffectLimits _limits = ViewmodelEffectLimits.Default;
        private Element[] _flashes;
        private Element[] _casings;
        private Element[] _magazines;
        private Element[] _trails;
        private Element[] _particles;
        private int _flashNext, _casingNext, _magazineNext, _trailNext, _particleNext;
        private uint _random = 0x9E3779B9u;
        private Material _fallback;

        /// <summary>The settings switch. Off hides everything now and
        /// refuses every spawn until it is back on.</summary>
        public bool EffectsEnabled { get; private set; } = true;
        public bool ThemeEffectsEnabled { get; private set; } = true;
        /// <summary>The Viewer runs on unscaled time behind the menu.</summary>
        public bool UseUnscaledTime { get; set; }
        public ViewmodelEffectLimits Limits { get { return _limits; } }

        /// <summary>Prewarm every pool to its cap. Called by the rig once;
        /// a later call with different caps rebuilds to exactly those
        /// caps, and never during play by our own doing.</summary>
        public void Configure(ViewmodelEffectLimits limits, Material fallback = null)
        {
            _limits.MuzzleFlashes = Mathf.Clamp(limits.MuzzleFlashes, 0, MaxMuzzleFlashes);
            _limits.Casings = Mathf.Clamp(limits.Casings, 0, MaxCasings);
            _limits.DroppedMagazines = Mathf.Clamp(limits.DroppedMagazines, 0, MaxDroppedMagazines);
            _limits.KnifeTrails = Mathf.Clamp(limits.KnifeTrails, 0, MaxKnifeTrails);
            _limits.ThemeParticles = Mathf.Clamp(limits.ThemeParticles, 0, MaxThemeParticles);
            _limits.Intensity = Mathf.Clamp(limits.Intensity, 0f, 2f);
            _limits.DurationScale = Mathf.Clamp(limits.DurationScale, 0.25f, 3f);
            _limits.DroppedMagazinesEnabled = limits.DroppedMagazinesEnabled;
            _limits.CasingsEnabled = limits.CasingsEnabled;
            if (fallback != null)
                _fallback = fallback;
            EnsureBuilt();
        }

        public void SetEnabled(bool effects, bool theme)
        {
            EffectsEnabled = effects;
            ThemeEffectsEnabled = theme;
            if (!effects)
                ClearAll();
            else if (!theme && _particles != null)
                Hide(_particles);
        }

        public void ClearAll()
        {
            Hide(_flashes); Hide(_casings); Hide(_magazines);
            Hide(_trails); Hide(_particles);
        }

        private static void Hide(Element[] pool)
        {
            if (pool == null) return;
            for (int i = 0; i < pool.Length; i++)
                if (pool[i] != null) pool[i].Show(false);
        }

        /// <summary>Flash plus, for the theme weapons, a few sparkles.
        /// Suppressed guns get the small, short version the model implies.</summary>
        public void SpawnMuzzleFlash(Transform muzzle, Color colour,
            float strength, bool suppressed)
        {
            if (!Ready() || muzzle == null || _limits.Intensity <= 0f)
                return;
            Element e = Next(_flashes, ref _flashNext);
            if (e == null) return;
            e.Transform.localPosition = transform.InverseTransformPoint(muzzle.position);
            e.Transform.localRotation = Quaternion.Euler(0f, 0f, Range(0f, 360f));
            float size = (suppressed ? 0.055f : 0.11f) *
                Mathf.Clamp(strength, 0.4f, 2.4f) * _limits.Intensity;
            e.StartScale = new Vector3(size, size, 1f);
            e.Transform.localScale = e.StartScale;
            e.Colour = colour;
            e.Velocity = Vector3.zero;
            e.Spin = Vector3.zero;
            Begin(e, (suppressed ? 0.035f : 0.055f) * _limits.DurationScale);
        }

        public void SpawnCasing(Transform ejectionPort)
        {
            if (!Ready() || ejectionPort == null || !_limits.CasingsEnabled)
                return;
            Element e = Next(_casings, ref _casingNext);
            if (e == null) return;
            e.Transform.localPosition =
                transform.InverseTransformPoint(ejectionPort.position);
            // Out of the port, up and toward the eye's right, tumbling.
            Vector3 right = transform.InverseTransformDirection(ejectionPort.right);
            e.Velocity = right * Range(0.55f, 0.8f) +
                new Vector3(0f, Range(0.7f, 1.0f), Range(-0.25f, -0.05f));
            e.Spin = new Vector3(Range(600f, 1100f), Range(0f, 300f), 0f);
            e.StartScale = new Vector3(0.008f, 0.008f, 0.024f);
            e.Transform.localScale = e.StartScale;
            e.Colour = new Color(0.85f, 0.62f, 0.25f, 1f);
            Begin(e, 0.7f * _limits.DurationScale);
        }

        /// <summary>The spent magazine leaving the well, when the config
        /// wants it seen. Dark and plain on purpose: it is the old one.</summary>
        public void SpawnDroppedMagazine(Transform magazineSocket, Color colour)
        {
            if (!Ready() || magazineSocket == null ||
                !_limits.DroppedMagazinesEnabled)
                return;
            Element e = Next(_magazines, ref _magazineNext);
            if (e == null) return;
            e.Transform.localPosition =
                transform.InverseTransformPoint(magazineSocket.position);
            e.Transform.localRotation = Quaternion.identity;
            e.Velocity = new Vector3(Range(-0.05f, 0.05f), -0.15f, -0.05f);
            e.Spin = new Vector3(Range(60f, 140f), 0f, Range(-40f, 40f));
            e.StartScale = new Vector3(0.028f, 0.11f, 0.045f);
            e.Transform.localScale = e.StartScale;
            e.Colour = colour;
            Begin(e, 0.8f * _limits.DurationScale);
        }

        /// <summary>One arc quad through the swing, oriented by the caller
        /// from the blade sockets. Fades inside the swing's own seconds.</summary>
        public void SpawnKnifeTrail(Vector3 localCentre, float rollDegrees,
            bool heavy, Color colour)
        {
            if (!Ready() || _limits.Intensity <= 0f)
                return;
            Element e = Next(_trails, ref _trailNext);
            if (e == null) return;
            e.Transform.localPosition = localCentre;
            e.Transform.localRotation = Quaternion.Euler(0f, 0f, rollDegrees);
            float size = (heavy ? 0.42f : 0.34f) * _limits.Intensity;
            e.StartScale = new Vector3(size, size * 0.55f, 1f);
            e.Transform.localScale = e.StartScale;
            e.Colour = colour;
            e.Velocity = Vector3.zero;
            e.Spin = new Vector3(0f, 0f, heavy ? -260f : -420f);
            Begin(e, (heavy ? 0.22f : 0.15f) * _limits.DurationScale);
        }

        /// <summary>Theme sparkles, hard-capped by the pool whatever the
        /// caller asks for. Count is clamped here, not trusted.</summary>
        public void SpawnThemeParticles(Transform socket, Color colour, int count)
        {
            if (!Ready() || socket == null || !ThemeEffectsEnabled)
                return;
            count = Mathf.Clamp(count, 0, 8);
            Vector3 origin = transform.InverseTransformPoint(socket.position);
            for (int i = 0; i < count; i++)
            {
                Element e = Next(_particles, ref _particleNext);
                if (e == null) return;
                e.Transform.localPosition = origin + new Vector3(
                    Range(-0.03f, 0.03f), Range(-0.02f, 0.04f), Range(-0.02f, 0.02f));
                e.Transform.localRotation = Quaternion.Euler(0f, 0f, Range(0f, 360f));
                float size = Range(0.006f, 0.016f) * _limits.Intensity;
                e.StartScale = new Vector3(size, size, 1f);
                e.Transform.localScale = e.StartScale;
                e.Velocity = new Vector3(Range(-0.05f, 0.05f),
                    Range(0.02f, 0.09f), 0f);
                e.Spin = new Vector3(0f, 0f, Range(-240f, 240f));
                e.Colour = colour;
                Begin(e, Range(0.35f, 0.7f) * _limits.DurationScale);
            }
        }

        /// <summary>Alive counts, for tests and the capture report.</summary>
        public int AliveThemeParticles { get { return Alive(_particles); } }
        public int AliveCasings { get { return Alive(_casings); } }
        public int AliveMuzzleFlashes { get { return Alive(_flashes); } }
        public int AliveDroppedMagazines { get { return Alive(_magazines); } }
        public int AliveKnifeTrails { get { return Alive(_trails); } }

        private static int Alive(Element[] pool)
        {
            if (pool == null) return 0;
            int n = 0;
            for (int i = 0; i < pool.Length; i++)
                if (pool[i] != null && pool[i].Active) n++;
            return n;
        }

        private bool Ready()
        {
            if (!EffectsEnabled)
                return false;
            EnsureBuilt();
            return true; // an empty pool is Next's null, not an error
        }

        private static Element Next(Element[] pool, ref int next)
        {
            if (pool == null || pool.Length == 0) return null;
            Element e = pool[next % pool.Length];
            next = (next + 1) % pool.Length;
            return e;
        }

        private static void Begin(Element e, float life)
        {
            e.Age = 0f;
            e.Life = Mathf.Max(0.01f, life);
            e.Paint(1f);
            e.Show(true);
        }

        private void Update()
        {
            float dt = UseUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f)
                return;
            Step(_flashes, dt, 0f, true);
            Step(_casings, dt, -3.2f, false);
            Step(_magazines, dt, -2.6f, false);
            Step(_trails, dt, 0f, true);
            Step(_particles, dt, 0f, true);
        }

        private static void Step(Element[] pool, float dt, float gravity, bool fade)
        {
            if (pool == null) return;
            for (int i = 0; i < pool.Length; i++)
            {
                Element e = pool[i];
                if (e == null || !e.Active) continue;
                e.Age += dt;
                if (e.Age >= e.Life) { e.Show(false); continue; }
                e.Velocity.y += gravity * dt;
                e.Transform.localPosition += e.Velocity * dt;
                if (e.Spin.sqrMagnitude > 0f)
                    e.Transform.localRotation *=
                        Quaternion.Euler(e.Spin * dt);
                if (fade)
                    e.Paint(1f - e.Age / e.Life);
            }
        }

        private float Range(float min, float max)
        {
            // xorshift: deterministic enough, no UnityEngine.Random state
            // shared with anything that matters, no allocation.
            _random ^= _random << 13;
            _random ^= _random >> 17;
            _random ^= _random << 5;
            return min + (max - min) * ((_random >> 8) * (1f / 16777216f));
        }

        private void EnsureBuilt()
        {
            if (_flashes != null && _flashes.Length == _limits.MuzzleFlashes &&
                _casings.Length == _limits.Casings &&
                _magazines.Length == _limits.DroppedMagazines &&
                _trails.Length == _limits.KnifeTrails &&
                _particles.Length == _limits.ThemeParticles)
                return;
            if (_flashes != null)
            {
                // Limits changed after the first build: the caps are the
                // contract, so the old pools go rather than outliving them.
                for (int i = transform.childCount - 1; i >= 0; i--)
                {
                    GameObject child = transform.GetChild(i).gameObject;
                    if (Application.isPlaying) Destroy(child);
                    else DestroyImmediate(child);
                }
                _flashNext = _casingNext = _magazineNext = 0;
                _trailNext = _particleNext = 0;
            }
            Material soft = MakeMaterial(true);
            Material plain = MakeMaterial(false);
            Mesh quad = QuadMesh();
            Mesh arc = ArcMesh();
            Mesh box = BoxMesh();
            _flashes = Pool("MuzzleFlash", _limits.MuzzleFlashes, quad, soft);
            _casings = Pool("Casing", _limits.Casings, box, plain);
            _magazines = Pool("DroppedMagazine", _limits.DroppedMagazines, box, plain);
            _trails = Pool("KnifeTrail", _limits.KnifeTrails, arc, soft);
            _particles = Pool("ThemeParticle", _limits.ThemeParticles, quad, soft);
        }

        private Element[] Pool(string name, int count, Mesh mesh, Material material)
        {
            Element[] pool = new Element[Mathf.Max(0, count)];
            for (int i = 0; i < pool.Length; i++)
            {
                GameObject go = new GameObject(name);
                go.layer = GameLayers.Viewmodel;
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                go.SetActive(false);
                pool[i] = new Element { Transform = go.transform, Renderer = renderer };
            }
            return pool;
        }

        private Material MakeMaterial(bool softTexture)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return _fallback;
            Material material = new Material(shader);
            if (softTexture && material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", SoftTexture());
            material.SetColor("_BaseColor", Color.white);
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
            material.renderQueue = (int)RenderQueue.Transparent + 30;
            return material;
        }

        private static Texture2D SoftTexture()
        {
            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[size * size];
            float centre = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - centre) * (x - centre) +
                        (y - centre) * (y - centre)) / centre;
                    float a = Mathf.Clamp01(1f - d);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
                }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        private static Mesh QuadMesh()
        {
            Mesh mesh = new Mesh { name = "ViewmodelQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(1f, 1f), new Vector2(0f, 1f) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A crescent, not a disc: the knife trail reads as the
        /// path of an edge.</summary>
        private static Mesh ArcMesh()
        {
            const int segments = 14;
            Vector3[] vertices = new Vector3[(segments + 1) * 2];
            Vector2[] uv = new Vector2[vertices.Length];
            int[] triangles = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float angle = Mathf.Lerp(-70f, 70f, t) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
                vertices[i * 2] = dir * 0.30f;
                vertices[i * 2 + 1] = dir * 0.50f;
                uv[i * 2] = new Vector2(t, 0f);
                uv[i * 2 + 1] = new Vector2(t, 1f);
                if (i < segments)
                {
                    int v = i * 2, k = i * 6;
                    triangles[k] = v; triangles[k + 1] = v + 1; triangles[k + 2] = v + 2;
                    triangles[k + 3] = v + 1; triangles[k + 4] = v + 3; triangles[k + 5] = v + 2;
                }
            }
            Mesh mesh = new Mesh { name = "KnifeArc" };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BoxMesh()
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh mesh = cube.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Destroy(cube);
            else DestroyImmediate(cube);
            return mesh;
        }
    }
}
