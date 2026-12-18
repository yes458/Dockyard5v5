using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Match
{
    /// <summary>Every stage-3 device number in one asset. Defaults are the
    /// user's specification, not a claim of public verification: see
    /// Tools/spike-rules-research-2026-12-16.md (public second-hand values
    /// differ for the 25 m core, 2 m defuse, 30 m sound and 8/s last beep
    /// tier). Seconds become whole ticks in exactly one place, here.</summary>
    [CreateAssetMenu(fileName = "SpikeConfig", menuName = "FpsTraining/Spike Config")]
    public sealed class SpikeConfig : ScriptableObject
    {
        [Header("Timers (user specification)")]
        public float PlantSeconds = 4.0f;
        public float DetonationSeconds = 45f;
        public float DefuseSeconds = 7.0f;
        public float DefuseCheckpointSeconds = 3.5f;
        [Tooltip("A plant channel may only start with at least this much round clock left. Exactly this much is allowed and completes on the timeout tick.")]
        public float MinRoundSecondsToPlant = 4.0f;
        [Tooltip("Same tick defuse completion vs detonation: defuse wins by default (project default, not publicly verified).")]
        public bool DefuseWinsSameTick = true;

        [Header("Beeps: elapsed tiers 0-25 / 25-35 / 35-40 / 40+")]
        public float[] BeepTierEndSeconds = { 25f, 35f, 40f };
        public float[] BeepRatesPerSecond = { 1f, 2f, 4f, 8f };

        [Header("Explosion (user values / project estimate)")]
        public float CoreRadiusMetres = 25f;
        public float OuterRadiusMetres = 35f;
        [Tooltip("Raw damage inside the core; lethal through 100 health + 50 armour under the 66 percent split. Linear to zero at the outer radius.")]
        public int CoreDamage = 300;
        public bool ExplosionBlockedByWalls = false;

        [Header("Interaction")]
        public float PickupRadiusMetres = 1.5f;
        public float DefuseRadiusMetres = 2.0f;
        public float ChannelSoundRadiusMetres = 30f;
        public float BeepSoundRadiusMetres = 30f;
        public bool AutoPickup = true;
        public bool AllowVoluntaryDrop = true;
        [Tooltip("Dropped device below this map-local height returns to attacker spawn.")]
        public float FallReturnLocalY = -4f;
        public float BotPickupSeekRadiusMetres = 45f;

        [Header("Presentation")]
        public bool ShowNumericCountdown = false;
        public bool EventPrompts = true;
        [Range(0f, 1f)] public float DeviceVolume = 0.9f;
        [Tooltip("0 low, 1 medium, 2 high pooled effect counts.")]
        [Range(0, 2)] public int EffectQuality = 2;
        public bool SoundOcclusion = false;
        public float EquipSeconds = 0.45f;

        public static SpikeConfig CreateDefault()
        {
            return CreateInstance<SpikeConfig>();
        }

        public int SecondsToTicks(float seconds, int ticksPerSecond)
        {
            return Mathf.RoundToInt(seconds * Mathf.Max(1, ticksPerSecond));
        }

        public List<string> Problems()
        {
            List<string> p = new List<string>();
            if (PlantSeconds <= 0f || DetonationSeconds <= 0f ||
                DefuseSeconds <= 0f)
                p.Add("spike timers must be positive");
            if (DefuseCheckpointSeconds <= 0f ||
                DefuseCheckpointSeconds >= DefuseSeconds)
                p.Add("defuse checkpoint must sit inside the defuse");
            if (MinRoundSecondsToPlant < 0f)
                p.Add("min round seconds to plant negative");
            if (CoreRadiusMetres <= 0f ||
                OuterRadiusMetres <= CoreRadiusMetres)
                p.Add("explosion radii out of order");
            if (CoreDamage <= 0 || PickupRadiusMetres <= 0f ||
                DefuseRadiusMetres <= 0f || ChannelSoundRadiusMetres <= 0f)
                p.Add("spike damage/radii must be positive");
            if (BeepRatesPerSecond == null || BeepTierEndSeconds == null ||
                BeepRatesPerSecond.Length != BeepTierEndSeconds.Length + 1)
                p.Add("beep rates must be tier ends + 1");
            else
            {
                for (int i = 0; i < BeepRatesPerSecond.Length; i++)
                    if (BeepRatesPerSecond[i] <= 0f)
                        p.Add("beep rate must be positive");
                for (int i = 1; i < BeepTierEndSeconds.Length; i++)
                    if (BeepTierEndSeconds[i] <= BeepTierEndSeconds[i - 1])
                        p.Add("beep tier ends must increase");
            }
            return p;
        }
    }
}
