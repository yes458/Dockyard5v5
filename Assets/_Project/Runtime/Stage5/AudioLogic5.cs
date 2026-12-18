using System;
using System.Collections.Generic;
using FpsTraining.Maps;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Stage-5D mix structure, as code groups instead of an AudioMixer
    /// asset. The requested tree is kept exactly as data:
    ///
    ///   Master (AudioListener.volume, owned by GameSettings)
    ///   +- SFX: Weapons / Footsteps / Spike / Player / UI
    ///   +- Ambience
    ///   +- Music
    ///   +- Cues
    ///
    /// Deviation, stated plainly: there is no hand-written .mixer YAML
    /// and no Editor-generated AudioMixer. A cloud-written mixer asset
    /// cannot be opened or verified here, the project synthesises every
    /// clip at runtime, and the only mixer features this stage needs
    /// (group gain, a ducking envelope, per-voice low-pass) are plain
    /// arithmetic below plus AudioLowPassFilter on the pooled sources.
    /// What is lost is the Mixer window and snapshot blending; what is
    /// gained is that every gain in the game is unit-testable. Stage5
    /// settings only carry Master/Sfx/Ambience/Music/Ui sliders, so the
    /// SFX children share SfxVolume (UI has its own slider, footsteps
    /// have FootstepBoost) and Cues ride SfxVolume too - no invented
    /// settings fields.
    ///
    /// HARD BOUNDARY (plan review 2026-12-17): everything in this file
    /// and in AudioBus5 is PRESENTATION, below the authoritative sound
    /// event. Bot hearing (TacticalSensor.TryHear) reads the event
    /// layer only; it never sees voice stealing, group volume, the
    /// duck envelope or the occlusion filter, so muting the game,
    /// filling the pool or standing behind a wall cannot change AI or
    /// balance. Hearing radii and tactical numbers are untouched.
    /// </summary>
    public enum AudioGroup5
    {
        Weapons = 0,
        Footsteps = 1,
        Spike = 2,
        Player = 3,
        Ui = 4,
        Ambience = 5,
        Music = 6,
        Cues = 7
    }

    /// <summary>Importance, higher wins. Not Unity's AudioSource.priority
    /// (0 = highest there); AudioBus5 maps between the two in one place.</summary>
    public enum AudioPriority5
    {
        Ambience = 0,
        Low = 1,        // wall impacts, far layers
        Normal = 2,     // remote reloads, equips, distant steps
        High = 3,       // own gun, near footsteps, hitmarkers
        Critical = 4    // device beeps, explosion, UI, kills, cues
    }

    public enum ReverbSpace5 { Open = 0, Corridor = 1, Warehouse = 2 }

    public static class AudioTuning5
    {
        /// <summary>Simultaneous voices, the whole game: one pool of 40
        /// AudioSources including the two ambience loops. 40 sources is
        /// NOT 40 real voices - Unity's AudioManager Real Voice Count
        /// (commonly 32 by default) decides how many actually sound,
        /// the rest are virtualised by AudioSource.priority. The cloud
        /// project has no ProjectSettings/AudioManager.asset to read, so
        /// the real count must be checked on the real machine (the bus
        /// logs AudioConfiguration.numRealVoices at startup, and
        /// Editor/AudioStage5Setup can raise it to 40).</summary>
        public const int MaxVoices = 40;

        /// <summary>A voice younger than this is never stolen by an
        /// equal-priority sound, so a burst cannot machine-gun its own
        /// attacks into clicks. Estimate.</summary>
        public const float MinVoiceSeconds = 0.05f;

        // Hearing radii, copied as PRESENTATION gates from the tactical
        // emitters so what the player can hear matches what bots are
        // told about. The AI numbers themselves stay where they were
        // (TacticalOrders / TacticalAiRuntime); if they ever change,
        // these must follow, and a test pins the footstep value.
        public const float FootstepHearingMetres = 20f;
        public const float ReloadHearingMetres = 13f;

        // Occlusion presentation (estimates): a wall takes the top off
        // and most of the level, but a running enemy behind one stays
        // a cue, not a position readout.
        public const float OccludedCutoffHz = 700f;
        public const float OpenCutoffHz = 22000f;
        public const float OccludedGain = 0.35f;
        /// <summary>Per-source occlusion re-check interval: staggered
        /// NonAlloc rays, roughly 12 Hz per long sound, never every
        /// source every frame.</summary>
        public const float OcclusionPollSeconds = 0.08f;

        // Explosion duck (estimates): non-critical groups drop fast,
        // hold briefly, then recover on a fixed curve. Device, UI and
        // cues are never ducked.
        public const float DuckGain = 0.25f;
        public const float DuckAttackSeconds = 0.03f;
        public const float DuckHoldSeconds = 0.45f;
        public const float DuckRecoverSeconds = 1.2f;

        // Near/far gun layers (estimates): inside NearOnly the crack
        // alone, past FarOnly the dull body alone, crossfaded between.
        public const float GunNearOnlyMetres = 12f;
        public const float GunFarOnlyMetres = 35f;

        // Port ambience is a bed under footsteps, never over them.
        public const float WindVolume = 0.10f;
        public const float MachineryVolume = 0.06f;
        public const float GullVolume = 0.08f;

        /// <summary>Group gain from the stage-5 settings, WITHOUT master:
        /// master is AudioListener.volume, applied once by the settings
        /// owner, and multiplying it here too would square it.</summary>
        public static float GroupGain(AudioGroup5 group, Stage5Settings s)
        {
            if (s == null) return 1f;
            switch (group)
            {
                case AudioGroup5.Ui: return Mathf.Clamp01(s.UiVolume);
                case AudioGroup5.Ambience: return Mathf.Clamp01(s.AmbienceVolume);
                case AudioGroup5.Music: return Mathf.Clamp01(s.MusicVolume);
                case AudioGroup5.Footsteps:
                    // Boost is 0..1 on top of the built mix, up to +80%.
                    return Mathf.Clamp01(s.SfxVolume) *
                           (1f + Mathf.Clamp01(s.FootstepBoost) * 0.8f);
                default: return Mathf.Clamp01(s.SfxVolume);
            }
        }

        public static bool DuckedByExplosion(AudioGroup5 group)
        {
            return group != AudioGroup5.Spike && group != AudioGroup5.Ui &&
                   group != AudioGroup5.Cues;
        }

        /// <summary>Duck envelope as a pure function of seconds since the
        /// explosion: 1 before, fast attack to DuckGain, hold, smooth
        /// recovery back to exactly 1. No state, so a test can walk it
        /// and the bus can evaluate it per frame for live voices.</summary>
        public static float DuckEnvelope(float secondsSinceExplosion)
        {
            float t = secondsSinceExplosion;
            if (t < 0f) return 1f;
            if (t < DuckAttackSeconds)
                return Mathf.Lerp(1f, DuckGain, t / DuckAttackSeconds);
            t -= DuckAttackSeconds;
            if (t < DuckHoldSeconds) return DuckGain;
            t -= DuckHoldSeconds;
            if (t >= DuckRecoverSeconds) return 1f;
            float k = t / DuckRecoverSeconds;
            return Mathf.Lerp(DuckGain, 1f, k * k * (3f - 2f * k));
        }

        /// <summary>Occlusion gain/cutoff. The switch is the player's
        /// AudioOcclusion setting; off means presentation ignores walls
        /// entirely (AI hearing has its own wall rule and never reads
        /// this).</summary>
        public static float OcclusionGain(bool enabled, bool occluded)
        {
            return enabled && occluded ? OccludedGain : 1f;
        }

        public static float OcclusionCutoff(bool enabled, bool occluded)
        {
            return enabled && occluded ? OccludedCutoffHz : OpenCutoffHz;
        }

        /// <summary>Near/far layer weights for a remote gunshot. Both are
        /// zero nowhere: a shot is never silent because of the crossfade.</summary>
        public static void GunLayers(float distance, out float near, out float far)
        {
            if (distance <= GunNearOnlyMetres) { near = 1f; far = 0f; return; }
            if (distance >= GunFarOnlyMetres) { near = 0f; far = 1f; return; }
            float k = (distance - GunNearOnlyMetres) /
                      (GunFarOnlyMetres - GunNearOnlyMetres);
            near = 1f - k;
            far = k;
        }

        /// <summary>Which of the three reverb spaces a Dockyard callout is.
        /// The B tunnel and the mid link are the enclosed lanes, the B
        /// site is the warehouse, everything else is open yard. A map
        /// fact, kept here so a test can pin it; unknown regions are
        /// open, never a surprise cave.</summary>
        public static ReverbSpace5 SpaceFor(MapRegion region)
        {
            switch (region)
            {
                case MapRegion.BTunnel:
                case MapRegion.MidLink:
                    return ReverbSpace5.Corridor;
                case MapRegion.SiteB:
                    return ReverbSpace5.Warehouse;
                default:
                    return ReverbSpace5.Open;
            }
        }

        public static AudioReverbPreset PresetFor(ReverbSpace5 space)
        {
            switch (space)
            {
                case ReverbSpace5.Corridor: return AudioReverbPreset.StoneCorridor;
                case ReverbSpace5.Warehouse: return AudioReverbPreset.Hangar;
                default: return AudioReverbPreset.City;
            }
        }

        /// <summary>
        /// Spatial-mode parameters. Honest label: this is NOT HRTF.
        /// Unity 2022.3 ships no built-in HRTF spatializer - its manual
        /// says spatialization plug-ins come from third-party SDKs
        /// (Steam Audio, Resonance, Meta XR, Microsoft), none of which
        /// is in this project and none of which gets blind-installed
        /// without a licence check. Built-in 3D is distance + pan.
        /// Headphones mode is the tightest version of that (full 3D,
        /// point source); Speakers widens the spread so hard pans stop
        /// jumping between cabinets; Stereo pulls the blend in for
        /// plain two-channel output. If a verified HRTF plug-in is
        /// adopted later, this is the one place that learns about it.
        /// </summary>
        public static void SpatialParameters(SpatialAudioMode mode,
            out float spatialBlend, out float spreadDegrees)
        {
            switch (mode)
            {
                case SpatialAudioMode.Speakers:
                    spatialBlend = 0.85f; spreadDegrees = 50f; return;
                case SpatialAudioMode.Stereo:
                    spatialBlend = 0.7f; spreadDegrees = 20f; return;
                default: // Headphones
                    spatialBlend = 1f; spreadDegrees = 0f; return;
            }
        }

        /// <summary>Unity AudioSource.priority (0 highest, 256 lowest)
        /// for our importance, so if Real Voice Count virtualises
        /// anything it is ambience and wall thocks first.</summary>
        public static int UnityPriority(AudioPriority5 priority)
        {
            switch (priority)
            {
                case AudioPriority5.Critical: return 0;
                case AudioPriority5.High: return 64;
                case AudioPriority5.Normal: return 128;
                case AudioPriority5.Low: return 192;
                default: return 240;
            }
        }
    }

    /// <summary>
    /// The voice allocator as pure logic: 40 slots, who is playing, how
    /// important, since when, and whether they may be stolen. AudioBus5
    /// owns the actual AudioSources and mirrors isPlaying into here;
    /// tests drive this with plain floats and no scene.
    ///
    /// Rules (plan review): a free slot first; when full, the lowest
    /// importance voice goes, oldest on a tie; protected voices (device
    /// beeps, UI, ambience loops, a near footstep) are never stolen; an
    /// equal-importance voice younger than MinVoiceSeconds is not
    /// stolen either; a sound less important than everything playing
    /// is refused rather than cutting something that matters more.
    /// Refusal is presentation only - the gameplay event already
    /// happened and bot hearing already ate it.
    /// </summary>
    public sealed class VoiceAllocator5
    {
        public struct Slot
        {
            public bool Busy;
            public AudioPriority5 Priority;
            public float StartedAt;
            public bool Protected;
        }

        private readonly Slot[] _slots;

        public VoiceAllocator5(int capacity)
        {
            _slots = new Slot[Mathf.Max(1, capacity)];
        }

        public int Capacity { get { return _slots.Length; } }

        public int BusyCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _slots.Length; i++)
                    if (_slots[i].Busy) n++;
                return n;
            }
        }

        public Slot Get(int index) { return _slots[index]; }

        public void Release(int index)
        {
            if (index >= 0 && index < _slots.Length)
                _slots[index] = new Slot();
        }

        public void ReleaseAll()
        {
            for (int i = 0; i < _slots.Length; i++) _slots[i] = new Slot();
        }

        /// <summary>Claim a slot, or -1 when the sound is refused. The
        /// caller stops whatever the slot was playing.</summary>
        public int Acquire(AudioPriority5 priority, bool protect, float now)
        {
            for (int i = 0; i < _slots.Length; i++)
                if (!_slots[i].Busy) return Claim(i, priority, protect, now);

            int victim = -1;
            for (int i = 0; i < _slots.Length; i++)
            {
                Slot s = _slots[i];
                if (s.Protected) continue;
                if (s.Priority > priority) continue;
                if (s.Priority == priority &&
                    now - s.StartedAt < AudioTuning5.MinVoiceSeconds) continue;
                if (victim < 0 || s.Priority < _slots[victim].Priority ||
                    (s.Priority == _slots[victim].Priority &&
                     s.StartedAt < _slots[victim].StartedAt))
                    victim = i;
            }
            return victim < 0 ? -1 : Claim(victim, priority, protect, now);
        }

        private int Claim(int index, AudioPriority5 priority, bool protect,
            float now)
        {
            _slots[index] = new Slot
            {
                Busy = true, Priority = priority,
                StartedAt = now, Protected = protect
            };
            return index;
        }
    }

    /// <summary>One authoritative gameplay sound, above presentation:
    /// where, how far it carries, what kind, whose. This is the layer
    /// bot hearing eats. It deliberately has no volume, no clip, no
    /// occlusion result and no "did a voice play" - those cannot leak
    /// into AI because they do not exist here.</summary>
    public struct AudioGameEvent5
    {
        public Vector3 Position;
        public float RadiusMetres;
        public ContactSource Source;
        /// <summary>MatchTeam of the emitter, -1 for the device.</summary>
        public int OriginTeam;
        public bool EnemyContact;
    }

    /// <summary>
    /// The event layer. TacticalAiRuntime.EmitSound builds one event
    /// and publishes it here with its own bot dispatch as the
    /// authoritative handler, which runs FIRST and synchronously with
    /// exactly the numbers it always had - the review's conservative
    /// route: AI input is not re-registered, re-ordered or re-timed,
    /// it is the same code called through the bus. Presentation
    /// subscribers (visual audio cues, debug) run after, each fenced so
    /// a throwing subscriber can never take hearing down with it, and
    /// they receive the event whether or not any voice ever played.
    /// </summary>
    public static class AudioEventBus5
    {
        // Explicit subscriber list with a cached snapshot:
        // GetInvocationList allocated a Delegate[] on every gunshot
        // and footstep (review 2026-12-17). The snapshot is rebuilt
        // only when the list changes; a subscriber added or removed
        // during dispatch takes effect from the next event.
        private static readonly List<Action<AudioGameEvent5>> Subscribers =
            new List<Action<AudioGameEvent5>>();
        private static Action<AudioGameEvent5>[] _snapshot =
            new Action<AudioGameEvent5>[0];

        public static event Action<AudioGameEvent5> Gameplay
        {
            add
            {
                if (value == null || Subscribers.Contains(value)) return;
                Subscribers.Add(value);
                _snapshot = Subscribers.ToArray();
            }
            remove
            {
                if (Subscribers.Remove(value))
                    _snapshot = Subscribers.ToArray();
            }
        }

        public static void Publish(AudioGameEvent5 sound,
            Action<AudioGameEvent5> authoritative)
        {
            if (authoritative != null) authoritative(sound);
            Action<AudioGameEvent5>[] list = _snapshot;
            for (int i = 0; i < list.Length; i++)
            {
                try { list[i](sound); }
                catch (Exception e)
                {
                    Debug.LogWarning("[Stage5] audio subscriber threw: " +
                                     e.Message);
                }
            }
        }

        /// <summary>Tests only: static events outlive a test case.</summary>
        public static void ClearSubscribersForTests()
        {
            Subscribers.Clear();
            _snapshot = new Action<AudioGameEvent5>[0];
        }
    }
}
