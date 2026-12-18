using System;
using FpsTraining.Maps;
using FpsTraining.Stage5;
using UnityEngine;
using UnityEngine.Rendering;

namespace FpsTraining
{
    /// <summary>
    /// Fixed round-robin pools for tracers, impact decals and one-shot audio.
    /// Everything is built once in Awake; firing allocates nothing. Sounds are
    /// synthesised here (filtered noise burst, short tones) - no sampled or
    /// third-party audio anywhere in the project.
    ///
    /// Stage 5D: the three private voice pools are gone. Clips are
    /// still synthesised and owned here, but every sound plays through
    /// AudioBus5 - one 40-voice pool, importance stealing (protected
    /// beeps/UI/near steps, impacts first out), code group gains,
    /// occlusion and the explosion duck. A kill is critical and fades
    /// older kill tails by tag, so a spray still cannot steal or bury
    /// the sound that says the target is down; own gun and hitmarker
    /// stay 2D and high, wall thocks stay low.
    /// </summary>
    public sealed class EffectsPool : MonoBehaviour
    {
        private const int TracerCount = 24;
        private const int DecalCount = 96;
        private const int ExitParticleCount = 160;
        private const float TracerLifetime = 0.045f;
        private static readonly int BaseColorId =
            Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId =
            Shader.PropertyToID("_Color");

        [SerializeField] private Material _tracerMaterial;
        [SerializeField] private Material _decalMaterial;

        private LineRenderer[] _tracers;
        private float[] _tracerExpiry;
        private Transform[] _decals;
        private Renderer[] _decalRenderers;
        private MaterialPropertyBlock[] _decalBlocks;
        // Exit particles: pooled quads with preallocated blocks,
        // KillEffects' shape - no ParticleSystem to warm up, a
        // wallbang moves transforms and writes colours only.
        private Transform[] _exitParticles;
        private Renderer[] _exitParticleRenderers;
        private MaterialPropertyBlock[] _exitParticleBlocks;
        private Vector3[] _exitParticleVelocity;
        private float[] _exitParticleExpiry;
        private float[] _exitParticleLife;
        private Color[] _exitParticleColor;
        private int _exitParticleIndex;
        // (theme * 2 + variant) * 5 + level - 1: the level is baked in
        private AudioClip[] _killClips;
        private AudioClip _knifeEquipClip;
        private AudioClip[] _knifeLightClips; // the two arcs
        private AudioClip _knifeHeavyClip;
        private AudioClip[] _knifeHitClips;   // light, heavy
        private KillEffects _killEffects;
        private AudioClip[] _shotClips; // indexed by WeaponSound
        private AudioClip _equipClip;
        private AudioClip _boltClip;
        private AudioClip _hitClip;
        private AudioClip _headshotClip;
        private AudioClip _reloadClip;
        private AudioClip _botShotClip;
        private AudioClip _beepClip;
        private AudioClip _goClip;
        private AudioClip _roundWinClip;
        private AudioClip _roundLoseClip;
        private AudioClip _impactClip;
        private int _tracerIndex;
        private int _decalIndex;
        private int _footstepIndex;

        public void Configure(Material tracerMaterial, Material decalMaterial)
        {
            _tracerMaterial = tracerMaterial;
            _decalMaterial = decalMaterial;
        }

        private void Awake()
        {
            _tracers = new LineRenderer[TracerCount];
            _tracerExpiry = new float[TracerCount];
            for (int i = 0; i < TracerCount; i++)
            {
                GameObject go = new GameObject("Tracer");
                go.transform.SetParent(transform, false);
                LineRenderer line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.startWidth = 0.014f;
                line.endWidth = 0.004f;
                line.sharedMaterial = _tracerMaterial;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                _tracers[i] = line;
            }

            _decals = new Transform[DecalCount];
            _decalRenderers = new Renderer[DecalCount];
            _decalBlocks = new MaterialPropertyBlock[DecalCount];
            for (int i = 0; i < DecalCount; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "ImpactDecal";
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                go.transform.localScale = new Vector3(0.07f, 0.07f, 1f);
                Renderer renderer = go.GetComponent<Renderer>();
                renderer.sharedMaterial = _decalMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                go.SetActive(false);
                _decals[i] = go.transform;
                _decalRenderers[i] = renderer;
                _decalBlocks[i] = new MaterialPropertyBlock();
            }

            _exitParticles = new Transform[ExitParticleCount];
            _exitParticleRenderers = new Renderer[ExitParticleCount];
            _exitParticleBlocks =
                new MaterialPropertyBlock[ExitParticleCount];
            _exitParticleVelocity = new Vector3[ExitParticleCount];
            _exitParticleExpiry = new float[ExitParticleCount];
            _exitParticleLife = new float[ExitParticleCount];
            _exitParticleColor = new Color[ExitParticleCount];
            for (int i = 0; i < ExitParticleCount; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "ExitParticle";
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                Renderer renderer = go.GetComponent<Renderer>();
                renderer.sharedMaterial = _decalMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                go.SetActive(false);
                _exitParticles[i] = go.transform;
                _exitParticleRenderers[i] = renderer;
                _exitParticleBlocks[i] = new MaterialPropertyBlock();
            }

            AudioBus5.Ensure(); // the one pool, clips preloaded there too

            GameObject bursts = new GameObject("KillEffects");
            bursts.transform.SetParent(transform, false);
            _killEffects = bursts.AddComponent<KillEffects>();
            _killEffects.Configure(_tracerMaterial);

            // One synthesised voice per weapon: the suppressed guns lose the
            // crack, the revolver and sniper get a longer, lower body, the
            // knife is filtered noise with no thump at all.
            _shotClips = new AudioClip[6];
            _shotClips[(int)WeaponSound.Rifle] =
                MakeShotClip("RifleShot", 12345, 0.13f, 220f, 45f, 85f, 0.35f, 0.7f, 0.5f);
            _shotClips[(int)WeaponSound.SuppressedRifle] =
                MakeShotClip("SuppressedRifleShot", 23456, 0.10f, 500f, 80f, 110f, 0.12f, 0.2f, 0.35f);
            _shotClips[(int)WeaponSound.Revolver] =
                MakeShotClip("RevolverShot", 34567, 0.22f, 160f, 28f, 65f, 0.4f, 0.85f, 0.7f);
            _shotClips[(int)WeaponSound.SuppressedPistol] =
                MakeShotClip("SuppressedPistolShot", 45678, 0.08f, 600f, 110f, 140f, 0.10f, 0.15f, 0.25f);
            _shotClips[(int)WeaponSound.Sniper] =
                MakeShotClip("SniperShot", 56789, 0.35f, 120f, 16f, 50f, 0.3f, 0.9f, 0.9f);
            _shotClips[(int)WeaponSound.Knife] = MakeWhooshClip();
            _equipClip = MakeToneClip("Equip", 520f, 0.05f, 0.18f);
            _boltClip = MakeToneClip("Bolt", 240f, 0.09f, 0.3f);
            _hitClip = MakeToneClip("Hit", 1500f, 0.05f, 0.35f);
            _headshotClip = MakeToneClip("Headshot", 2200f, 0.07f, 0.4f);
            _reloadClip = MakeToneClip("Reload", 300f, 0.08f, 0.3f);
            // Bots get their own duller rifle so incoming fire never sounds
            // like your own; the rest are plain session cues.
            _botShotClip =
                MakeShotClip("BotShot", 13579, 0.12f, 300f, 55f, 95f, 0.25f, 0.45f, 0.4f);
            _beepClip = MakeToneClip("Countdown", 660f, 0.09f, 0.3f);
            _goClip = MakeToneClip("Go", 990f, 0.16f, 0.35f);
            _roundWinClip = MakeToneClip("RoundWin", 1175f, 0.22f, 0.35f);
            _roundLoseClip = MakeToneClip("RoundLose", 220f, 0.25f, 0.35f);
            _impactClip = MakeImpactClip();
            // Footsteps per surface live in AudioClips5 (stage 5D).

            // Six themes, a headshot (or heavy-knife) variant each, five
            // streak levels each, all synthesised in KillSynth, plus
            // the knife's own draw, swings and hits. Rendered now, once:
            // a kill never waits on an oscillator, and sixty short mono
            // clips are a few megabytes.
            _killClips = new AudioClip[KillThemes.Count * 2 * KillStreakLogic.MaxLevel];
            for (int theme = 0; theme < KillThemes.Count; theme++)
                for (int variant = 0; variant < 2; variant++)
                    for (int level = 1; level <= KillStreakLogic.MaxLevel; level++)
                        _killClips[(theme * 2 + variant) * KillStreakLogic.MaxLevel +
                            level - 1] = MakeClip(
                            "Kill" + (KillTheme)theme +
                            (variant == 1 ? "Variant" : "") + level,
                            KillSynth.Render((KillTheme)theme, variant == 1, level));
            _knifeEquipClip = MakeClip("KnifeEquip", KnifeSynth.RenderEquip());
            _knifeLightClips = new[]
            {
                MakeClip("KnifeLightA", KnifeSynth.RenderLight(false)),
                MakeClip("KnifeLightB", KnifeSynth.RenderLight(true))
            };
            _knifeHeavyClip = MakeClip("KnifeHeavy", KnifeSynth.RenderHeavy());
            _knifeHitClips = new[]
            {
                MakeClip("KnifeHit", KnifeSynth.RenderHit(false)),
                MakeClip("KnifeHitHeavy", KnifeSynth.RenderHit(true))
            };

            // DSP / real-voice logging lives in AudioBus5 now.
        }

        private void Update()
        {
            float now = Time.time;
            for (int i = 0; i < _tracers.Length; i++)
            {
                if (_tracers[i].enabled && now >= _tracerExpiry[i])
                    _tracers[i].enabled = false;
            }
            // Exit particles: ballistic drift, gravity, fade, face
            // the camera. Only live ones cost anything.
            Camera cam = Camera.main;
            Quaternion facing = cam != null
                ? cam.transform.rotation : Quaternion.identity;
            float dt = Time.deltaTime;
            for (int i = 0; i < _exitParticles.Length; i++)
            {
                if (!_exitParticles[i].gameObject.activeSelf)
                    continue;
                if (now >= _exitParticleExpiry[i])
                {
                    _exitParticles[i].gameObject.SetActive(false);
                    continue;
                }
                _exitParticleVelocity[i] +=
                    Vector3.down * (3.5f * dt);
                _exitParticles[i].position +=
                    _exitParticleVelocity[i] * dt;
                _exitParticles[i].rotation = facing;
                float life = _exitParticleLife[i] > 0f
                    ? _exitParticleLife[i] : 1f;
                float fade = Mathf.Clamp01(
                    (_exitParticleExpiry[i] - now) / life);
                Color color = _exitParticleColor[i];
                color.a *= fade;
                _exitParticleBlocks[i].SetColor(BaseColorId, color);
                _exitParticleBlocks[i].SetColor(ColorId, color);
                _exitParticleRenderers[i].SetPropertyBlock(
                    _exitParticleBlocks[i]);
            }
            // Kill-tail fades live in AudioBus5 with the voices.
        }

        /// <summary>Tracers, decals and bursts all off, for a mode setup
        /// or the trip back to the menu. Scaled time freezes outside
        /// Playing, so without this a tracer or burst caught by a pause
        /// or a session end resumes in the next mode, and the last
        /// session's bullet holes are already on the walls at the
        /// countdown. Voices are left alone: a kill sound may finish.</summary>
        public void ClearFieldEffects()
        {
            if (_tracers != null)
                for (int i = 0; i < _tracers.Length; i++)
                    _tracers[i].enabled = false;
            if (_decals != null)
                for (int i = 0; i < _decals.Length; i++)
                    _decals[i].gameObject.SetActive(false);
            if (_exitParticles != null)
                for (int i = 0; i < _exitParticles.Length; i++)
                    _exitParticles[i].gameObject.SetActive(false);
            if (_killEffects != null)
                _killEffects.ClearAll();
        }

        public void SpawnTracer(Vector3 start, Vector3 end)
        {
            LineRenderer line = _tracers[_tracerIndex];
            _tracerExpiry[_tracerIndex] = Time.time + TracerLifetime;
            _tracerIndex = (_tracerIndex + 1) % TracerCount;
            line.SetPosition(0, start);
            line.SetPosition(1, end);
            line.enabled = true;
        }

        public void SpawnDecal(Vector3 point, Vector3 normal)
        {
            // The pre-wallbang shape: a stopped bullet's small
            // crater at the old 0.07 m read.
            SpawnDecal(point, normal, PenetrationDecalKind.Crater,
                0.55f, 1f, true);
        }

        /// <summary>One impact mark, kind decided by the solver from
        /// the weapon tier and thickness: a small dark bullet hole
        /// where the bullet went through, a paler crater where it
        /// stopped. Size and alpha are the config's (the settings
        /// surface), scaled per segment and per surface profile.
        /// The thock rides the entry decal only - an exit mark is
        /// the same bullet leaving, not a second impact to hear.</summary>
        public void SpawnDecal(Vector3 point, Vector3 normal,
            PenetrationDecalKind kind, float scale, float profileScale,
            bool playImpact)
        {
            PenetrationConfig config = PenetrationConfig.Current;
            float size;
            float alpha;
            PenetrationLogic.DecalPresentation(config, kind, scale,
                profileScale, out size, out alpha);
            int index = _decalIndex;
            _decalIndex = (_decalIndex + 1) % DecalCount;
            Transform decal = _decals[index];
            decal.position = point + normal * 0.01f;
            // Unity's Quad front face looks down -Z, so aim -Z
            // along the surface normal or the mark is backface-
            // culled from the side the shooter stands on (b22
            // capture: decals invisible at the crosshair).
            decal.rotation = Quaternion.LookRotation(-normal);
            decal.localScale = new Vector3(size, size, 1f);
            Color color = kind == PenetrationDecalKind.BulletHole
                ? new Color(0.03f, 0.03f, 0.04f, alpha)
                : new Color(0.32f, 0.29f, 0.26f, alpha);
            _decalBlocks[index].SetColor(BaseColorId, color);
            _decalBlocks[index].SetColor(ColorId, color);
            _decalRenderers[index].SetPropertyBlock(_decalBlocks[index]);
            decal.gameObject.SetActive(true);
            if (playImpact)
                PlaySpatial(_impactClip, point,
                    SpatialAudio.ImpactVolume, 1f,
                    SpatialAudio.ImpactMinDistance,
                    SpatialAudio.ImpactMaxDistance,
                    AudioPriority5.Low);
        }

        /// <summary>Debris off an exit face, along the bullet's
        /// travel with a deterministic spread (no Random state to
        /// disturb a seeded spray). Count, speed, life and size are
        /// the config's; colour is the surface profile's.</summary>
        public void SpawnExitParticles(Vector3 point, Vector3 direction,
            Color color)
        {
            PenetrationConfig config = PenetrationConfig.Current;
            int count = Mathf.Clamp(config.ExitParticleCount, 0, 32);
            float now = Time.time;
            for (int n = 0; n < count; n++)
            {
                int i = _exitParticleIndex;
                _exitParticleIndex =
                    (_exitParticleIndex + 1) % ExitParticleCount;
                // Golden-angle cone around the travel direction.
                float angle = n * 2.39996f;
                float spread = 0.18f + 0.30f *
                    ((n * 37 % 10) / 10f);
                Vector3 side = Vector3.Cross(direction, Vector3.up);
                if (side.sqrMagnitude < 0.001f)
                    side = Vector3.right;
                side.Normalize();
                Vector3 up = Vector3.Cross(side, direction);
                Vector3 velocity = (direction +
                    (side * Mathf.Cos(angle) +
                     up * Mathf.Sin(angle)) * spread).normalized *
                    config.ExitParticleSpeed *
                    (0.55f + 0.45f * ((n * 53 % 10) / 10f));
                _exitParticles[i].position = point + direction * 0.02f;
                float size = config.ExitParticleSize *
                    (0.7f + 0.6f * ((n * 29 % 10) / 10f));
                _exitParticles[i].localScale =
                    new Vector3(size, size, 1f);
                _exitParticleVelocity[i] = velocity;
                _exitParticleLife[i] = config.ExitParticleLifetime;
                _exitParticleExpiry[i] = now + config.ExitParticleLifetime;
                _exitParticleColor[i] = color;
                _exitParticles[i].gameObject.SetActive(true);
            }
        }

        /// <summary>Every mark one traced bullet earns: an entry
        /// decal per surface (hole through, crater stopped), an
        /// exit decal and debris per layer passed. The tracer is
        /// the caller's single muzzle-to-end segment and is never
        /// broken at a wall.</summary>
        public void SpawnPenetrationFeedback(PenetrationTrace trace,
            Vector3 direction)
        {
            if (trace == null)
                return;
            for (int i = 0; i < trace.SegmentCount; i++)
            {
                PenetrationSegment segment = trace.Segments[i];
                SpawnDecal(segment.EntryPoint, segment.EntryNormal,
                    segment.DecalKind, segment.DecalScale,
                    segment.DecalProfileScale, true);
                if (!segment.Penetrated)
                    continue;
                SpawnDecal(segment.ExitPoint, segment.ExitNormal,
                    PenetrationDecalKind.BulletHole, 1f,
                    segment.DecalProfileScale, false);
                SpawnExitParticles(segment.ExitPoint, direction,
                    segment.ExitColor);
            }
        }

        public void PlayShot(WeaponSound sound, float volume, float pitch)
        {
            Play(_shotClips[(int)sound], volume, pitch,
                AudioGroup5.Weapons, AudioPriority5.High);
        }

        public void PlayReload()
        {
            Play(_reloadClip, 0.6f, 1f, AudioGroup5.Weapons,
                AudioPriority5.Normal);
        }

        /// <summary>Empty trigger (stage 5D): a dry mechanical tick.
        /// Auto-reload normally beats the player to it; this is the
        /// sound for the click that lands anyway.</summary>
        public void PlayDryClick()
        {
            AudioBus5 b = AudioBus5.Ensure();
            b.Play2D(b.Clips.DryClick, AudioGroup5.Weapons,
                AudioPriority5.High, 0.8f);
        }
        /// <summary>A gun's plain equip tick, or the knife's whole draw -
        /// whip, ring friction through the turn, snap - pre-composed on
        /// the animation's beats.</summary>
        public void PlayEquip(bool knife = false)
        {
            if (knife && _knifeEquipClip != null)
                Play(_knifeEquipClip, 0.9f, 1f, AudioGroup5.Weapons,
                    AudioPriority5.Normal);
            else
                Play(_equipClip, 0.6f, 1f, AudioGroup5.Weapons,
                    AudioPriority5.Normal);
        }

        /// <summary>The swing's air, matched to the arc in flight. Its
        /// whoosh sits on the slash, a tenth of a second in; the hit or
        /// kill confirmation is its own clip and lands on the tick.</summary>
        public void PlayKnifeSwing(bool heavy, bool second, float volume)
        {
            Play(heavy ? _knifeHeavyClip : _knifeLightClips[second ? 1 : 0],
                Mathf.Clamp01(volume + 0.3f), 1f, AudioGroup5.Weapons,
                AudioPriority5.High);
        }

        public void PlayKnifeHit(bool heavy)
        {
            Play(_knifeHitClips[heavy ? 1 : 0], 0.9f, 1f,
                AudioGroup5.Player, AudioPriority5.High);
        }
        public void PlayBolt()
        {
            Play(_boltClip, 0.7f, 1f, AudioGroup5.Weapons,
                AudioPriority5.Normal);
        }

        /// <summary>A bot's shot from its muzzle. Distance and direction
        /// come from the listener now, not from a volume the caller worked
        /// out - which is the difference between "a bot is firing" and
        /// "a bot is firing from the left". Bots only fire with line of
        /// sight, so this never reports one through a wall.</summary>
        public void PlayBotShot(Vector3 position)
        {
            PlayRemoteShot(_botShotClip, WeaponSound.Rifle, position, 0.92f);
        }

        /// <summary>Stage 5D: the actual gun, near and far layers.
        /// Inside 12 m the crack alone, past 35 m the dull body alone,
        /// crossfaded between (AudioTuning5.GunLayers); occlusion and
        /// the callout reverb come from the bus. Bots in a match can
        /// fire out of the player's sight (fake shots, other lanes),
        /// which is exactly what the far layer and the wall filter are
        /// for - a direction and a distance, not a position readout.
        /// Presentation only: bot hearing ate the 48 m event already.</summary>
        public void PlayBotShot(Vector3 position, WeaponSound sound)
        {
            PlayRemoteShot(_shotClips[(int)sound], sound, position, 1f);
        }

        private void PlayRemoteShot(AudioClip nearClip, WeaponSound sound,
            Vector3 position, float pitch)
        {
            AudioBus5 bus = AudioBus5.Ensure();
            float distance = Camera.main != null
                ? Vector3.Distance(Camera.main.transform.position, position)
                : 0f;
            float near, far;
            AudioTuning5.GunLayers(distance, out near, out far);
            if (near > 0.01f)
                bus.Play3D(nearClip, position, AudioGroup5.Weapons,
                    AudioPriority5.High, SpatialAudio.BotShotVolume * near,
                    pitch, SpatialAudio.BotShotMinDistance,
                    SpatialAudio.BotShotMaxDistance);
            if (far > 0.01f)
                bus.Play3D(bus.Clips.FarShots[(int)sound], position,
                    AudioGroup5.Weapons, AudioPriority5.Normal,
                    SpatialAudio.BotShotVolume * far, pitch,
                    SpatialAudio.BotShotMinDistance,
                    SpatialAudio.BotShotMaxDistance);
        }

        /// <summary>One of the player's own steps, 2D and quiet: it is under
        /// the camera, so panning it would say nothing. The motor decides
        /// when (see <see cref="FootstepLogic"/>); walking and crouching
        /// never reach here. A landing is the same step, heavier.</summary>
        public void PlayFootstep(bool landing)
        {
            PlayFootstep(landing, SurfaceType.Concrete);
        }

        /// <summary>Stage 5D: the surface the motor actually stood on
        /// (FootstepEvent.Surface), two feet per surface. Still only
        /// running and audible landings ever reach here.</summary>
        public void PlayFootstep(bool landing, SurfaceType surface)
        {
            AudioBus5 bus = AudioBus5.Ensure();
            AudioClip clip = bus.Clips.Footstep(surface, _footstepIndex);
            _footstepIndex = (_footstepIndex + 1) % 2;
            bus.Play2D(clip, AudioGroup5.Footsteps, AudioPriority5.High,
                landing ? 0.85f : 0.55f, landing ? 0.82f : 1f);
        }
        public void PlayCountdown(bool final)
        {
            AudioBus5.Ensure().Play2D(final ? _goClip : _beepClip,
                AudioGroup5.Cues, AudioPriority5.Critical, 0.8f, 1f,
                protect: true);
        }

        public void PlayRoundEnd(bool won)
        {
            Play(won ? _roundWinClip : _roundLoseClip, 0.9f, 1f,
                AudioGroup5.Cues, AudioPriority5.Critical);
        }

        /// <summary>Hitmarker for a hit that did not kill, 2D and
        /// unchanged. It carries no hit point, and it should not: it is
        /// confirmation, and a far headshot must confirm as clearly as a
        /// close one. A kill goes through <see cref="PlayKill"/> instead,
        /// so the two never stack into mush.</summary>
        public void PlayHit(bool headshot)
        {
            PlayHit(headshot, false);
        }

        /// <summary>Stage 5D: body, head and armour are three sounds.
        /// Armour means the split actually sent damage into armour
        /// (the caller's result, not a guess); a headshot through
        /// armour still says head first.</summary>
        public void PlayHit(bool headshot, bool armor)
        {
            if (armor && !headshot)
            {
                AudioBus5 b = AudioBus5.Ensure();
                b.Play2D(b.Clips.ArmorHit, AudioGroup5.Player,
                    AudioPriority5.High, 0.85f);
                return;
            }
            Play(headshot ? _headshotClip : _hitClip, 0.8f, 1f,
                AudioGroup5.Player, AudioPriority5.High);
        }

        /// <summary>
        /// A kill: the theme's clip for this exact level, and the burst
        /// where the target died. The settings ride
        /// in as plain values because this pool has no business finding the
        /// settings object; the weapon already holds it. 2D and immediate -
        /// called from the shot itself, on dedicated top-priority voices,
        /// so the confirmation is as late as the tracer and no later.
        /// </summary>
        public void PlayKill(KillEvent kill, float soundVolume, bool burstEnabled,
            int graphicsQuality)
        {
            if (soundVolume > 0.001f && _killClips != null)
            {
                bool variant = kill.Headshot || kill.Heavy;
                int level = KillStreakLogic.ClampLevel(kill.Level);
                PlayKillVoice(_killClips[((int)kill.Theme * 2 + (variant ? 1 : 0)) *
                        KillStreakLogic.MaxLevel + level - 1],
                    Mathf.Clamp01(soundVolume));
            }
            if (burstEnabled && _killEffects != null)
                _killEffects.Spawn(kill, graphicsQuality);
        }

        /// <summary>One voice per kill, round-robin, at pitch 1 - the
        /// ladder is in the clip. Every older voice still sounding is
        /// faded to a fraction of what it started at over 25 ms (Update),
        /// so a fast run's tails cannot pile up over the newest kill or
        /// sum past it, and nothing is gated, stopped or swallowed.</summary>
        private void PlayKillVoice(AudioClip clip, float volume)
        {
            AudioBus5.Ensure().PlayKillClip(clip, volume);
        }

        private static AudioClip MakeClip(string name, float[] samples)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1,
                KillSynth.SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void Play(AudioClip clip, float volume, float pitch,
            AudioGroup5 group, AudioPriority5 priority)
        {
            AudioBus5.Ensure().Play2D(clip, group, priority, volume, pitch);
        }

        /// <summary>3D through the one pool: importance stealing,
        /// occlusion and reverb are the bus's job. No retrigger gate on
        /// top - every caller is already cadence-limited (fire
        /// intervals, stride distance, one kill per shot).</summary>
        private void PlaySpatial(AudioClip clip, Vector3 position, float volume,
            float pitch, float minDistance, float maxDistance,
            AudioPriority5 priority)
        {
            AudioBus5.Ensure().Play3D(clip, position, AudioGroup5.Weapons,
                priority, volume, pitch, minDistance, maxDistance);
        }

        // ---- Procedural clips, generated once --------------------------------

        private static AudioClip MakeShotClip(string name, int seed, float seconds,
            float crackDecay, float bodyDecay, float thumpFrequency, float filter,
            float crackLevel, float thumpLevel)
        {
            const int sampleRate = 44100;
            int length = (int)(sampleRate * seconds);
            float[] samples = new float[length];
            System.Random random = new System.Random(seed);
            float lowPass = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)sampleRate;
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                lowPass += (noise - lowPass) * filter; // crude one-pole filter
                float crack = noise * Mathf.Exp(-t * crackDecay);
                float body = lowPass * Mathf.Exp(-t * bodyDecay);
                float thump = Mathf.Sin(2f * Mathf.PI * thumpFrequency * t) *
                    Mathf.Exp(-t * bodyDecay * 0.8f);
                samples[i] = Mathf.Clamp(crack * crackLevel + body * 0.8f +
                    thump * thumpLevel, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create(name, length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip MakeWhooshClip()
        {
            const int sampleRate = 44100;
            int length = (int)(sampleRate * 0.16f);
            float[] samples = new float[length];
            System.Random random = new System.Random(67890);
            float lowPass = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)length;
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                // The filter opens then closes, which is what makes it a swing.
                lowPass += (noise - lowPass) * (0.03f + Mathf.Sin(t * Mathf.PI) * 0.25f);
                samples[i] = lowPass * Mathf.Sin(t * Mathf.PI) * 0.9f;
            }
            AudioClip clip = AudioClip.Create("KnifeSwing", length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>A bullet into a wall: drier and shorter than a step, with
        /// enough top left in it to be placed by ear.</summary>
        private static AudioClip MakeImpactClip()
        {
            const int sampleRate = 44100;
            int length = (int)(sampleRate * 0.07f);
            float[] samples = new float[length];
            System.Random random = new System.Random(97531);
            float lowPass = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)sampleRate;
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                lowPass += (noise - lowPass) * 0.35f;
                float body = lowPass * Mathf.Exp(-t * 90f);
                float tick = Mathf.Sin(2f * Mathf.PI * 190f * t) * Mathf.Exp(-t * 120f);
                samples[i] = Mathf.Clamp(body * 0.8f + tick * 0.25f, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("WallImpact", length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip MakeToneClip(string name, float frequency, float seconds, float amplitude)
        {
            const int sampleRate = 44100;
            int length = Math.Max(1, (int)(sampleRate * seconds));
            float[] samples = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)sampleRate;
                float envelope = Mathf.Exp(-t * 30f);
                samples[i] = Mathf.Sin(2f * Mathf.PI * frequency * t) * envelope * amplitude;
            }
            AudioClip clip = AudioClip.Create(name, length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
