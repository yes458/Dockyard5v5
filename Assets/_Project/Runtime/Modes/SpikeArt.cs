using System.Collections.Generic;
using FpsTraining.Stage5;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>Original procedural device: squared base, ribbed cylinder
    /// body, glowing ring, tilted display, carry handle and fins. One
    /// mesh, one vertex-colour material with emission (the project
    /// ViewmodelVertexColor shader), 800-2000 triangles by construction
    /// and by test. Nothing copied from any shipped game. The beep light
    /// is a pooled point light plus a material-property emission pulse,
    /// so the model itself stays one renderer / one material.</summary>
    public static class SpikeArt
    {
        private static Mesh _mesh;
        private static Material _material;
        public static int TriangleCount
        {
            get { return DeviceMesh().triangles.Length / 3; }
        }

        public static Material DeviceMaterial()
        {
            if (_material != null) return _material;
            Shader shader = Resources.Load<Shader>("Shaders/ViewmodelVertexColor")
                ?? Shader.Find("FpsTraining/ViewmodelVertexColor")
                ?? Shader.Find("Universal Render Pipeline/Lit");
            _material = new Material(shader) { name = "SpikeDevice" };
            if (_material.HasProperty("_EmissionColor"))
                _material.SetColor("_EmissionColor", new Color(0.10f, 0.02f, 0.01f));
            if (_material.HasProperty("_ViewmodelEmissionIntensity"))
                _material.SetFloat("_ViewmodelEmissionIntensity", 0.35f);
            return _material;
        }

        public static GameObject BuildDevice(string name)
        {
            GameObject go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = DeviceMesh();
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = DeviceMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go;
        }

        public static Mesh DeviceMesh()
        {
            if (_mesh != null) return _mesh;
            Builder b = new Builder();
            Color dark = new Color(0.13f, 0.15f, 0.18f);
            Color steel = new Color(0.42f, 0.47f, 0.53f);
            Color pale = new Color(0.72f, 0.76f, 0.80f);
            Color teal = new Color(0.05f, 0.55f, 0.52f);
            Color amber = new Color(1.0f, 0.55f, 0.10f);
            Color red = new Color(1.0f, 0.16f, 0.10f);
            Color screen = new Color(0.10f, 0.85f, 0.80f);
            // Square base with bevelled second step and corner feet.
            b.Box(new Vector3(0f, 0.035f, 0f), new Vector3(0.46f, 0.07f, 0.46f), dark);
            b.Box(new Vector3(0f, 0.095f, 0f), new Vector3(0.38f, 0.05f, 0.38f), steel);
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -0.19f : 0.19f;
                float z = i < 2 ? -0.19f : 0.19f;
                b.Box(new Vector3(x, 0.012f, z), new Vector3(0.08f, 0.024f, 0.08f), amber);
                b.Cylinder(new Vector3(x, 0.13f, z), 0.018f, 0.05f, 10, pale);
            }
            // Main cylinder, ribs, glowing ring, core cap.
            b.Cylinder(new Vector3(0f, 0.30f, 0f), 0.145f, 0.36f, 24, steel);
            b.Cylinder(new Vector3(0f, 0.145f, 0f), 0.165f, 0.05f, 24, dark);
            b.Cylinder(new Vector3(0f, 0.465f, 0f), 0.160f, 0.045f, 24, dark);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                Vector3 at = new Vector3(Mathf.Sin(a) * 0.152f, 0.30f, Mathf.Cos(a) * 0.152f);
                b.Box(at, new Vector3(0.022f, 0.30f, 0.022f), i % 3 == 0 ? teal : dark,
                    Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f));
            }
            b.Torus(new Vector3(0f, 0.36f, 0f), 0.168f, 0.020f, 24, 7, red);
            b.Torus(new Vector3(0f, 0.225f, 0f), 0.160f, 0.012f, 24, 5, amber);
            b.Cylinder(new Vector3(0f, 0.525f, 0f), 0.085f, 0.08f, 24, pale);
            b.Cylinder(new Vector3(0f, 0.585f, 0f), 0.045f, 0.05f, 20, red);
            // Tilted display on a stalk, bright screen face.
            b.Box(new Vector3(0f, 0.50f, -0.15f), new Vector3(0.04f, 0.14f, 0.03f), dark,
                Quaternion.Euler(-18f, 0f, 0f));
            Quaternion tilt = Quaternion.Euler(-24f, 0f, 0f);
            b.Box(new Vector3(0f, 0.60f, -0.185f), new Vector3(0.24f, 0.15f, 0.025f), dark, tilt);
            b.Box(new Vector3(0f, 0.603f, -0.200f), new Vector3(0.205f, 0.12f, 0.008f), screen, tilt);
            for (int i = 0; i < 5; i++)
                b.Box(new Vector3(-0.07f + i * 0.035f, 0.575f, -0.208f),
                    new Vector3(0.018f, 0.030f, 0.006f), i < 3 ? red : amber, tilt);
            // Carry handle and side fins.
            b.Torus(new Vector3(0f, 0.62f, 0.05f), 0.085f, 0.013f, 16, 5, dark,
                Quaternion.Euler(0f, 0f, 0f), true);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(new Vector3(s * 0.20f, 0.20f, 0f), new Vector3(0.02f, 0.20f, 0.24f), teal,
                    Quaternion.Euler(0f, 0f, s * 10f));
                b.Cylinder(new Vector3(s * 0.17f, 0.42f, 0.10f), 0.022f, 0.10f, 12, amber);
            }
            _mesh = b.ToMesh("SpikeDeviceOriginal");
            return _mesh;
        }

        private sealed class Builder
        {
            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<Vector3> _n = new List<Vector3>();
            private readonly List<Color> _c = new List<Color>();
            private readonly List<int> _t = new List<int>();

            private int Add(Vector3 v, Vector3 n, Color c)
            {
                _v.Add(v); _n.Add(n.normalized); _c.Add(c);
                return _v.Count - 1;
            }
            private void Tri(int a, int b, int c) { _t.Add(a); _t.Add(b); _t.Add(c); }
            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                int i0 = Add(a, n, col), i1 = Add(b, n, col),
                    i2 = Add(c, n, col), i3 = Add(d, n, col);
                Tri(i0, i1, i2); Tri(i0, i2, i3);
            }

            public void Box(Vector3 centre, Vector3 size, Color col)
            {
                Box(centre, size, col, Quaternion.identity);
            }

            public void Box(Vector3 centre, Vector3 size, Color col, Quaternion rot)
            {
                Vector3 h = size * 0.5f;
                Vector3[] p = new Vector3[8];
                int k = 0;
                for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                for (int x = -1; x <= 1; x += 2)
                    p[k++] = centre + rot * new Vector3(x * h.x, y * h.y, z * h.z);
                // p: 0(-,-,-) 1(+,-,-) 2(-,-,+) 3(+,-,+) 4(-,+,-) 5(+,+,-) 6(-,+,+) 7(+,+,+)
                Quad(p[4], p[5], p[7], p[6], col); // top
                Quad(p[0], p[2], p[3], p[1], col); // bottom
                Quad(p[0], p[1], p[5], p[4], col); // back
                Quad(p[2], p[6], p[7], p[3], col); // front
                Quad(p[0], p[4], p[6], p[2], col); // left
                Quad(p[1], p[3], p[7], p[5], col); // right
            }

            public void Cylinder(Vector3 centre, float radius, float height,
                int segments, Color col)
            {
                float y0 = centre.y - height * 0.5f, y1 = centre.y + height * 0.5f;
                for (int i = 0; i < segments; i++)
                {
                    float a0 = i * Mathf.PI * 2f / segments;
                    float a1 = (i + 1) * Mathf.PI * 2f / segments;
                    Vector3 d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                    Vector3 d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                    Vector3 b0 = centre + d0 * radius; b0.y = y0;
                    Vector3 b1 = centre + d1 * radius; b1.y = y0;
                    Vector3 t0 = b0; t0.y = y1;
                    Vector3 t1 = b1; t1.y = y1;
                    int i0 = Add(b0, d0, col), i1 = Add(b1, d1, col),
                        i2 = Add(t1, d1, col), i3 = Add(t0, d0, col);
                    Tri(i0, i1, i2); Tri(i0, i2, i3);
                    Vector3 top = centre; top.y = y1;
                    Vector3 bot = centre; bot.y = y0;
                    Tri(Add(top, Vector3.up, col), Add(t0, Vector3.up, col),
                        Add(t1, Vector3.up, col));
                    Tri(Add(bot, Vector3.down, col), Add(b1, Vector3.down, col),
                        Add(b0, Vector3.down, col));
                }
            }

            public void Torus(Vector3 centre, float radius, float tube,
                int segments, int sides, Color col)
            {
                Torus(centre, radius, tube, segments, sides, col,
                    Quaternion.identity, false);
            }

            public void Torus(Vector3 centre, float radius, float tube,
                int segments, int sides, Color col, Quaternion rot, bool vertical)
            {
                for (int i = 0; i < segments; i++)
                for (int j = 0; j < sides; j++)
                {
                    Vector3 a = Point(centre, radius, tube, i, j, segments, sides, vertical);
                    Vector3 b = Point(centre, radius, tube, i + 1, j, segments, sides, vertical);
                    Vector3 c = Point(centre, radius, tube, i + 1, j + 1, segments, sides, vertical);
                    Vector3 d = Point(centre, radius, tube, i, j + 1, segments, sides, vertical);
                    Quad(a, b, c, d, col);
                }
            }

            private static Vector3 Point(Vector3 centre, float radius, float tube,
                int i, int j, int segments, int sides, bool vertical)
            {
                float a = i * Mathf.PI * 2f / segments;
                float b = j * Mathf.PI * 2f / sides;
                if (vertical)
                    return centre + new Vector3(
                        Mathf.Cos(a) * (radius + tube * Mathf.Cos(b)),
                        Mathf.Sin(a) * (radius + tube * Mathf.Cos(b)),
                        tube * Mathf.Sin(b));
                return centre + new Vector3(
                    Mathf.Sin(a) * (radius + tube * Mathf.Cos(b)),
                    tube * Mathf.Sin(b),
                    Mathf.Cos(a) * (radius + tube * Mathf.Cos(b)));
            }

            public Mesh ToMesh(string name)
            {
                Mesh m = new Mesh { name = name };
                m.SetVertices(_v); m.SetNormals(_n); m.SetColors(_c);
                m.SetTriangles(_t, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }

    /// <summary>Original synthesized device audio, preloaded clips.
    /// Stage 5D: no private pool any more - every clip plays through
    /// AudioBus5 (Spike group, linear rolloff to the configured radius,
    /// beeps protected so the pool can never steal the countdown, the
    /// explosion ducks everything non-critical). The device's own
    /// volume knob and its SoundOcclusion config gate stay: occlusion
    /// here is opt-in per SpikeConfig, on top of the player's setting.
    /// Beep rhythm is SpikeController's four tiers, untouched.</summary>
    public sealed class SpikeAudio
    {
        private readonly AudioClip _beep, _plantCue, _defuseCue,
            _defuseHalfCue, _planted, _defused, _explosion, _pickup, _drop;
        public float Volume = 0.9f;
        public bool Occlusion;

        public SpikeAudio(Transform parent)
        {
            // parent kept for the old call sites; voices are the bus's.
            AudioBus5.Ensure();
            _beep = Tone("spike-beep", 1560f, 0.09f, 0.55f, 2);
            _plantCue = Sweep("spike-plant-cue", 320f, 640f, 0.28f, 0.7f);
            _defuseCue = Sweep("spike-defuse-cue", 520f, 780f, 0.24f, 0.7f);
            _defuseHalfCue = Sweep("spike-defuse-half", 760f, 1140f, 0.24f, 0.7f);
            _planted = Sweep("spike-planted", 220f, 880f, 0.7f, 0.85f);
            _defused = Sweep("spike-defused", 880f, 440f, 0.6f, 0.8f);
            _explosion = Noise("spike-explosion", 1.6f);
            _pickup = Tone("spike-pickup", 980f, 0.12f, 0.5f, 1);
            _drop = Tone("spike-drop", 180f, 0.16f, 0.7f, 1);
        }

        public void Beep(Vector3 at, float radius, int tier)
        {
            Play(_beep, at, radius, 1f + tier * 0.07f, AudioPriority5.Critical, true);
        }
        public void PlantCue(Vector3 at, float r) { Play(_plantCue, at, r, 1f, AudioPriority5.Critical, true); }
        public void DefuseCue(Vector3 at, float r, bool half)
        {
            Play(half ? _defuseHalfCue : _defuseCue, at, r, 1f,
                AudioPriority5.Critical, true);
        }
        public void Planted(Vector3 at, float r) { Play(_planted, at, r, 1f, AudioPriority5.Critical, true); }
        public void Defused(Vector3 at, float r) { Play(_defused, at, r, 1f, AudioPriority5.Critical, true); }
        public void Explosion(Vector3 at, float r)
        {
            AudioBus5.Ensure().NotifyExplosion(); // ducks the rest
            Play(_explosion, at, r, 1f, AudioPriority5.Critical, true,
                occludable: false);
        }
        public void Pickup(Vector3 at) { Play(_pickup, at, 12f, 1f, AudioPriority5.Normal, false); }
        public void Drop(Vector3 at) { Play(_drop, at, 16f, 1f, AudioPriority5.Normal, false); }

        private void Play(AudioClip clip, Vector3 at, float radius,
            float pitch, AudioPriority5 priority, bool protect,
            bool occludable = true)
        {
            AudioBus5.Ensure().Play3D(clip, at, AudioGroup5.Spike,
                priority, Volume, pitch, 2f, Mathf.Max(3f, radius),
                linear: true, protect: protect,
                occludable: occludable && Occlusion);
        }

        private static AudioClip Make(string name, float seconds,
            System.Func<float, float> sample)
        {
            int rate = 22050;
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds * rate));
            float[] data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(sample(i / (float)rate), -1f, 1f);
            AudioClip clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip Tone(string name, float hz, float seconds,
            float amp, int harmonics)
        {
            return Make(name, seconds, t =>
            {
                float env = Mathf.Exp(-t * 18f) * Mathf.Min(1f, t * 300f);
                float v = Mathf.Sin(2f * Mathf.PI * hz * t);
                if (harmonics > 1) v += 0.35f * Mathf.Sin(4f * Mathf.PI * hz * t);
                return v * amp * env;
            });
        }

        private static AudioClip Sweep(string name, float from, float to,
            float seconds, float amp)
        {
            return Make(name, seconds, t =>
            {
                float k = t / seconds;
                float phase = 2f * Mathf.PI * (from * t + (to - from) * t * t / (2f * seconds));
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k));
                return (Mathf.Sin(phase) + 0.3f * Mathf.Sin(phase * 2f)) * amp * env;
            });
        }

        private static AudioClip Noise(string name, float seconds)
        {
            System.Random rng = new System.Random(20261216);
            float low = 0f;
            return Make(name, seconds, t =>
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                low = low * 0.92f + white * 0.08f;
                float env = Mathf.Exp(-t * 3.2f) * Mathf.Min(1f, t * 120f);
                float thump = Mathf.Sin(2f * Mathf.PI * (58f - t * 18f) * t) * Mathf.Exp(-t * 5f);
                return (low * 2.4f + white * 0.25f * Mathf.Exp(-t * 9f) + thump * 0.7f) * env;
            });
        }
    }
}
