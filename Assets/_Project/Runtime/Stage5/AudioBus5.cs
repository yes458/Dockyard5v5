using System.Collections.Generic;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Stage-5D presentation bus: the one pool every sound in the game
    /// plays through. 40 AudioSources built once (the old EffectsPool
    /// 12+16+8 and SpikeAudio 10 are gone), each with its own low-pass
    /// for occlusion, allocated by <see cref="VoiceAllocator5"/>
    /// (lowest importance stolen first, protected voices never), gained
    /// by code groups (see AudioLogic5 for the tree and why there is no
    /// .mixer asset), ducked as one envelope when the device goes off,
    /// plus the port bed and the three callout reverb spaces.
    ///
    /// This class is below the event layer and knows nothing about AI:
    /// no bot, no blackboard, no hearing radius decision. Refusing or
    /// stealing a voice here changes what the player hears and nothing
    /// else. Batch/probe runs suppress presentation at their callers
    /// exactly as before, so a 200-match sim does not raycast occlusion
    /// for an audience of nobody.
    ///
    /// Settings: defaults until the stage-5 integrator calls
    /// ApplySettings with the loaded Stage5Settings (this class never
    /// reads a save file itself - a probe must not touch a human save,
    /// and the settings owner is the one who knows the isolated path).
    /// Master stays AudioListener.volume.
    /// </summary>
    public sealed class AudioBus5 : MonoBehaviour
    {
        private const int TagNone = 0;
        private const int TagKill = 1;

        private sealed class Voice
        {
            public AudioSource Source;
            public AudioLowPassFilter Filter;
            public AudioGroup5 Group;
            public float RequestedVolume;
            public bool Spatial;
            public bool Occludable;
            public bool Occluded;
            public float OcclusionGain = 1f;
            public float NextOcclusionPoll;
            public int Tag;
            public float Fade = 1f;
            public float FadeTarget = 1f;
        }

        public static AudioBus5 Instance { get; private set; }

        private readonly VoiceAllocator5 _allocator =
            new VoiceAllocator5(AudioTuning5.MaxVoices);
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        private readonly System.Random _gullRng = new System.Random(20261217);
        private Voice[] _voices;
        private Stage5Settings _settings = new Stage5Settings();
        private float _explosionAt = -1000f;
        private int _foot;
        private int _windSlot = -1, _machinerySlot = -1;
        private bool _ambience;
        private float _nextGull;
        private IList<CalloutZone> _callouts;
        private Transform _mapRoot;
        private AudioReverbZone _reverb;
        private ReverbSpace5 _space = ReverbSpace5.Open;
        private float _nextSpacePoll;

        public AudioClips5 Clips { get; private set; }
        public Stage5Settings Settings { get { return _settings; } }
        public int ActiveVoices { get { return _allocator.BusyCount; } }
        public ReverbSpace5 CurrentSpace { get { return _space; } }

        public static AudioBus5 Ensure()
        {
            if (Instance != null) return Instance;
            GameObject go = new GameObject("AudioBus5");
            DontDestroyOnLoad(go);
            return go.AddComponent<AudioBus5>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Clips = new AudioClips5(); // preloaded, once
            _voices = new Voice[AudioTuning5.MaxVoices];
            for (int i = 0; i < _voices.Length; i++)
            {
                GameObject go = new GameObject("Voice5_" + i);
                go.transform.SetParent(transform, false);
                AudioSource source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.dopplerLevel = 0f; // nothing moves fast enough
                source.spatialize = false; // no HRTF plug-in in project
                AudioLowPassFilter filter =
                    go.AddComponent<AudioLowPassFilter>();
                filter.cutoffFrequency = AudioTuning5.OpenCutoffHz;
                filter.enabled = false;
                _voices[i] = new Voice { Source = source, Filter = filter };
            }
            GameObject zone = new GameObject("Reverb5");
            zone.transform.SetParent(transform, false);
            _reverb = zone.AddComponent<AudioReverbZone>();
            _reverb.minDistance = 30f;
            _reverb.maxDistance = 60f;
            _reverb.reverbPreset = AudioReverbPreset.City;
            _reverb.enabled = false; // match map only, see RegisterCallouts

            // One log line for the real machine: requested DSP is 256
            // (Stage4Build, best latency; not lowered further here - a
            // smaller buffer than the device floor crackles, and the
            // granted size is Unity's to report), and Real Voice Count
            // is what decides whether 40 sources are 40 real voices.
            AudioConfiguration c = AudioSettings.GetConfiguration();
            Debug.Log("[Stage5] Audio: pool " + AudioTuning5.MaxVoices +
                " sources, DSP buffer " + c.dspBufferSize + " at " +
                AudioSettings.outputSampleRate + " Hz, real voices " +
                c.numRealVoices + ", virtual " + c.numVirtualVoices +
                (c.numRealVoices < AudioTuning5.MaxVoices
                    ? " (WARNING: real < pool, lowest priority will be " +
                      "virtualised; run Editor AudioStage5Setup)" : "") +
                ".");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>The integrator's one call after loading (and after
        /// every settings change). Live voices pick group gains up next
        /// frame because Update re-derives volume, never bakes it.</summary>
        public void ApplySettings(Stage5Settings settings)
        {
            if (settings == null) return;
            _settings = settings;
            AudioListener.volume = Mathf.Clamp01(settings.MasterVolume);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (_settings != null && _settings.MuteInBackground)
                AudioListener.volume = focused
                    ? Mathf.Clamp01(_settings.MasterVolume) : 0f;
        }

        // ---- playing -----------------------------------------------------

        public bool Play2D(AudioClip clip, AudioGroup5 group,
            AudioPriority5 priority, float volume, float pitch = 1f,
            bool protect = false)
        {
            return Play(clip, group, priority, volume, pitch, protect,
                false, Vector3.zero, 1f, 1f, false, false, TagNone, false) >= 0;
        }

        /// <summary>3D with per-sound distances. Linear rolloff sounds
        /// (footsteps, device) are hard-gated at maxDistance: Unity's
        /// logarithmic curve never reaches zero, and a footstep the
        /// player can hear past the 20 m bot-hearing radius would be a
        /// fairness lie in the player's favour.</summary>
        public bool Play3D(AudioClip clip, Vector3 position,
            AudioGroup5 group, AudioPriority5 priority, float volume,
            float pitch, float minDistance, float maxDistance,
            bool linear = false, bool protect = false,
            bool occludable = true)
        {
            if (linear && Camera.main != null &&
                Vector3.Distance(Camera.main.transform.position, position) >
                    maxDistance)
                return false;
            return Play(clip, group, priority, volume, pitch, protect,
                true, position, minDistance, maxDistance, linear,
                occludable, TagNone, false) >= 0;
        }

        /// <summary>A kill confirmation: critical, 2D, and every older
        /// kill tail fades to 12% over 25 ms instead of being cut - the
        /// exact behaviour the dedicated kill pool had, kept as a tag
        /// now that the pool is one.</summary>
        public void PlayKillClip(AudioClip clip, float volume)
        {
            for (int i = 0; i < _voices.Length; i++)
                if (_allocator.Get(i).Busy && _voices[i].Tag == TagKill)
                    _voices[i].FadeTarget =
                        Mathf.Min(_voices[i].FadeTarget, 0.12f);
            Play(clip, AudioGroup5.Cues, AudioPriority5.Critical, volume,
                1f, false, false, Vector3.zero, 1f, 1f, false, false,
                TagKill, false);
        }

        private int Play(AudioClip clip, AudioGroup5 group,
            AudioPriority5 priority, float volume, float pitch,
            bool protect, bool spatial, Vector3 position,
            float minDistance, float maxDistance, bool linear,
            bool occludable, int tag, bool loop)
        {
            if (clip == null || volume <= 0.0001f || _voices == null)
                return -1;
            Reap();
            int slot = _allocator.Acquire(priority, protect,
                Time.unscaledTime);
            if (slot < 0) return -1; // refused: presentation only
            Voice v = _voices[slot];
            AudioSource s = v.Source;
            s.Stop();
            v.Group = group;
            v.RequestedVolume = volume;
            v.Spatial = spatial;
            v.Occludable = spatial && occludable;
            v.Tag = tag;
            v.Fade = 1f;
            v.FadeTarget = 1f;
            v.Occluded = v.Occludable && IsOccluded(position);
            v.OcclusionGain = AudioTuning5.OcclusionGain(
                _settings.AudioOcclusion, v.Occluded);
            v.NextOcclusionPoll = Time.unscaledTime +
                AudioTuning5.OcclusionPollSeconds + slot * 0.002f;
            s.transform.position = position;
            s.clip = clip;
            s.pitch = pitch;
            s.loop = loop;
            s.priority = AudioTuning5.UnityPriority(priority);
            if (spatial)
            {
                float blend, spread;
                AudioTuning5.SpatialParameters(_settings.SpatialMode,
                    out blend, out spread);
                s.spatialBlend = blend;
                s.spread = spread;
                s.rolloffMode = linear ? AudioRolloffMode.Linear
                    : AudioRolloffMode.Logarithmic;
                s.minDistance = Mathf.Max(0.1f, minDistance);
                s.maxDistance = Mathf.Max(s.minDistance + 0.1f, maxDistance);
            }
            else
            {
                s.spatialBlend = 0f;
                s.spread = 0f;
            }
            // UI, cues and the bed never enter the room; guns and steps do.
            s.reverbZoneMix = group == AudioGroup5.Ui ||
                group == AudioGroup5.Cues || group == AudioGroup5.Ambience ||
                group == AudioGroup5.Music ? 0f : 0.7f;
            ApplyVoiceVolume(v);
            s.Play();
            return slot;
        }

        private void Reap()
        {
            if (_voices == null) return;
            for (int i = 0; i < _voices.Length; i++)
                if (_allocator.Get(i).Busy && !_voices[i].Source.isPlaying)
                {
                    _allocator.Release(i);
                    _voices[i].Tag = TagNone;
                    _voices[i].Filter.enabled = false;
                    if (i == _windSlot) _windSlot = -1;
                    if (i == _machinerySlot) _machinerySlot = -1;
                }
        }

        private void ApplyVoiceVolume(Voice v)
        {
            float gain = v.RequestedVolume *
                AudioTuning5.GroupGain(v.Group, _settings) *
                v.OcclusionGain * v.Fade;
            if (AudioTuning5.DuckedByExplosion(v.Group))
                gain *= AudioTuning5.DuckEnvelope(
                    Time.unscaledTime - _explosionAt);
            v.Source.volume = Mathf.Clamp01(gain);
            float cutoff = AudioTuning5.OcclusionCutoff(
                _settings.AudioOcclusion, v.Occluded && v.Occludable);
            v.Filter.cutoffFrequency = cutoff;
            v.Filter.enabled = cutoff < AudioTuning5.OpenCutoffHz;
        }

        /// <summary>One NonAlloc ray, world geometry with a SurfaceTag
        /// only: a body, a decal or a marker never muffles a shot.
        /// Presentation only - bot hearing keeps its own wall rule in
        /// TacticalSensor and never reads this.</summary>
        private bool IsOccluded(Vector3 at)
        {
            if (!_settings.AudioOcclusion || Camera.main == null)
                return false;
            Vector3 eye = Camera.main.transform.position;
            Vector3 to = at + Vector3.up * 0.4f - eye;
            float d = to.magnitude;
            if (d < 1.2f) return false;
            int n = Physics.RaycastNonAlloc(eye, to / d, _hits, d - 0.35f,
                GameLayers.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (_hits[i].distance <= 0.3f) continue;
                if (_hits[i].collider.GetComponentInParent<SurfaceTag>() != null)
                    return true;
            }
            return false;
        }

        // ---- named sounds ------------------------------------------------

        /// <summary>Somebody else's running step or landing. The motor
        /// only raises these for running and audible landings, so quiet
        /// walk and crouch are silent by construction, and the 20 m
        /// linear gate is the bot-hearing radius to the metre.</summary>
        public void PlayRemoteFootstep(FootstepEvent step)
        {
            float distance = Camera.main != null
                ? Vector3.Distance(Camera.main.transform.position,
                    step.Position) : 0f;
            bool near = distance < 8f;
            Play3D(Clips.Footstep(step.Surface, _foot++), step.Position,
                AudioGroup5.Footsteps,
                near ? AudioPriority5.High : AudioPriority5.Normal,
                step.Landing ? 0.95f : 0.8f, step.Landing ? 0.82f : 1f,
                2.5f, AudioTuning5.FootstepHearingMetres,
                linear: true, protect: near);
        }

        public void PlayRemoteReload(Vector3 at)
        {
            Play3D(Clips.RemoteReload, at, AudioGroup5.Weapons,
                AudioPriority5.Normal, 0.7f, 1f, 1.5f,
                AudioTuning5.ReloadHearingMetres, linear: true);
        }

        public void NotifyExplosion() { _explosionAt = Time.unscaledTime; }

        public static void UiClick()
        {
            AudioBus5 b = Ensure();
            b.Play2D(b.Clips.UiClick, AudioGroup5.Ui,
                AudioPriority5.Critical, 0.8f, 1f, protect: true);
        }

        public static void UiBuy(bool success)
        {
            AudioBus5 b = Ensure();
            b.Play2D(success ? b.Clips.UiBuy : b.Clips.UiRefuse,
                AudioGroup5.Ui, AudioPriority5.Critical, 0.9f, 1f,
                protect: true);
        }

        public static void RoundCue(int kind) // 0 start, 1 win, 2 lose
        {
            AudioBus5 b = Ensure();
            b.Play2D(kind == 0 ? b.Clips.RoundStart
                    : kind == 1 ? b.Clips.RoundWin : b.Clips.RoundLose,
                AudioGroup5.Cues, AudioPriority5.Critical, 0.9f, 1f,
                protect: true);
        }

        // ---- ambience and reverb ------------------------------------------

        /// <summary>The Dockyard bed: wind and distant machinery loops
        /// (two of the 40 voices, protected, lowest importance) and an
        /// occasional gull. Levels sit far under a footstep on purpose;
        /// AmbienceVolume is the player's knob. No music track ships in
        /// this stage - the Music group and slider exist and gain
        /// correctly, and inventing a loop nobody asked to hear all
        /// match would be worse than saying so.</summary>
        public void SetPortAmbience(bool on)
        {
            if (on == _ambience) return;
            _ambience = on;
            if (on)
            {
                _windSlot = Play(Clips.Wind, AudioGroup5.Ambience,
                    AudioPriority5.Ambience, AudioTuning5.WindVolume, 1f,
                    true, false, Vector3.zero, 1f, 1f, false, false,
                    TagNone, true);
                _machinerySlot = Play(Clips.Machinery, AudioGroup5.Ambience,
                    AudioPriority5.Ambience, AudioTuning5.MachineryVolume,
                    1f, true, false, Vector3.zero, 1f, 1f, false, false,
                    TagNone, true);
                _nextGull = Time.unscaledTime + 6f;
                if (_callouts != null) _reverb.enabled = true;
            }
            else
            {
                StopSlot(ref _windSlot);
                StopSlot(ref _machinerySlot);
                _reverb.enabled = false;
            }
        }

        private void StopSlot(ref int slot)
        {
            if (slot >= 0 && _voices != null)
            {
                _voices[slot].Source.Stop();
                _allocator.Release(slot);
            }
            slot = -1;
        }

        /// <summary>Callout zones of the live map, for the reverb space.
        /// The zone object follows the listener and only its preset
        /// changes: Unity reverb zones are listener-side, so one moving
        /// zone is the honest version of "the room you are in".</summary>
        public void RegisterCallouts(IList<CalloutZone> callouts,
            Transform mapRoot)
        {
            _callouts = callouts;
            _mapRoot = mapRoot;
            if (_reverb != null)
                _reverb.enabled = _ambience && callouts != null;
        }

        private void PollSpace()
        {
            if (_callouts == null || _mapRoot == null || Camera.main == null)
                return;
            Vector3 local = _mapRoot.InverseTransformPoint(
                Camera.main.transform.position);
            ReverbSpace5 space = ReverbSpace5.Open;
            for (int i = 0; i < _callouts.Count; i++)
                if (_callouts[i] != null && _callouts[i].ContainsLocal(local))
                {
                    space = AudioTuning5.SpaceFor(_callouts[i].Region);
                    break;
                }
            if (space != _space)
            {
                _space = space;
                _reverb.reverbPreset = AudioTuning5.PresetFor(space);
            }
        }

        private void Update()
        {
            if (_voices == null) return;
            float now = Time.unscaledTime;
            Reap();
            for (int i = 0; i < _voices.Length; i++)
            {
                if (!_allocator.Get(i).Busy) continue;
                Voice v = _voices[i];
                // Kill-tail fade, 25 ms to target, unscaled: audio
                // keeps playing through a pause, so its fade must too.
                if (v.Fade > v.FadeTarget)
                    v.Fade = Mathf.Max(v.FadeTarget,
                        v.Fade - Time.unscaledDeltaTime / 0.025f);
                if (v.Occludable && now >= v.NextOcclusionPoll)
                {
                    v.NextOcclusionPoll = now +
                        AudioTuning5.OcclusionPollSeconds;
                    v.Occluded = IsOccluded(v.Source.transform.position);
                }
                float target = AudioTuning5.OcclusionGain(
                    _settings.AudioOcclusion, v.Occluded && v.Occludable);
                v.OcclusionGain = Mathf.MoveTowards(v.OcclusionGain,
                    target, Time.unscaledDeltaTime * 6f);
                ApplyVoiceVolume(v);
            }
            if (_ambience && Camera.main != null)
            {
                _reverb.transform.position =
                    Camera.main.transform.position;
                if (now >= _nextSpacePoll)
                {
                    _nextSpacePoll = now + 0.25f;
                    PollSpace();
                }
                if (now >= _nextGull)
                {
                    _nextGull = now + 7f + (float)_gullRng.NextDouble() * 9f;
                    Vector3 at = Camera.main.transform.position +
                        new Vector3((float)(_gullRng.NextDouble() * 30.0 - 15.0),
                            9f, (float)(_gullRng.NextDouble() * 30.0 - 15.0));
                    Play3D(Clips.Gull, at, AudioGroup5.Ambience,
                        AudioPriority5.Ambience, AudioTuning5.GullVolume,
                        1f, 6f, 45f, occludable: false);
                }
            }
        }
    }
}
