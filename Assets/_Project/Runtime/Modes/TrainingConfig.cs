using System;
using UnityEngine;

namespace FpsTraining
{
    public enum TrainingModeId
    {
        Range,
        Clicking,
        Tracking,
        Peek,
        Duel,
        FreePractice
    }

    public enum TrainingDifficulty
    {
        Easy = 0,
        Normal = 1,
        Hard = 2
    }

    /// <summary>Where a training session is. The legal moves between these
    /// live in <see cref="ModeSession"/> and nowhere else.</summary>
    public enum ModePhase
    {
        Menu,
        Playing,
        Paused,
        Results
    }

    /// <summary>
    /// One difficulty, complete. Every number a bot or a target uses to be
    /// harder or easier is here, so the three profiles can be checked for a
    /// sane order at setup time (harder = faster reaction, more damage,
    /// smaller targets) and tuned in one inspector afterwards.
    /// </summary>
    [Serializable]
    public sealed class DifficultyProfile
    {
        public string DisplayName = "普通";

        [Header("Bots")]
        [Tooltip("Seconds a bot must see you before its first shot.")]
        public float BotReactionTime = 0.60f;
        [Tooltip("Plus or minus this many seconds, rolled once per sighting.")]
        public float BotReactionVariance = 0.15f;
        [Tooltip("Seconds between bot shots once it has reacted.")]
        public float BotFireInterval = 0.38f;
        [Tooltip("Damage of one bot hit that lands, before the mode's scale.")]
        public float BotDamage = 12f;
        [Tooltip("Chance one bot shot lands on a stationary player at 15 m.")]
        public float BotHitChance = 0.50f;
        [Tooltip("Bot strafe / reposition speed, m/s.")]
        public float BotMoveSpeed = 4.2f;

        [Header("Targets")]
        [Tooltip("Scales the range dummies' strafe speed.")]
        public float MovingTargetSpeedScale = 1f;
        [Tooltip("Clicking target diameter, metres. A head is about 0.36.")]
        public float ClickTargetDiameter = 0.38f;
        public float TrackingTargetDiameter = 0.75f;
        [Tooltip("Top speed of the tracking target, m/s.")]
        public float TrackingSpeed = 4.2f;
    }

    /// <summary>
    /// All stage-3 tuning in one generated asset: the three difficulties,
    /// session lengths, bot damage scales per mode and the free-practice
    /// limits. Mode code reads this and hard-codes no balance numbers.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Training Config", fileName = "TrainingConfig")]
    public sealed class TrainingConfig : ScriptableObject
    {
        public DifficultyProfile[] Difficulties =
        {
            new DifficultyProfile
            {
                DisplayName = "简单",
                BotReactionTime = 0.85f, BotReactionVariance = 0.20f,
                BotFireInterval = 0.55f, BotDamage = 8f, BotHitChance = 0.35f,
                BotMoveSpeed = 3.2f, MovingTargetSpeedScale = 0.75f,
                ClickTargetDiameter = 0.46f, TrackingTargetDiameter = 0.90f,
                TrackingSpeed = 3.0f
            },
            new DifficultyProfile
            {
                DisplayName = "普通",
                BotReactionTime = 0.60f, BotReactionVariance = 0.15f,
                BotFireInterval = 0.38f, BotDamage = 12f, BotHitChance = 0.50f,
                BotMoveSpeed = 4.2f, MovingTargetSpeedScale = 1f,
                ClickTargetDiameter = 0.38f, TrackingTargetDiameter = 0.75f,
                TrackingSpeed = 4.2f
            },
            new DifficultyProfile
            {
                DisplayName = "困难",
                BotReactionTime = 0.38f, BotReactionVariance = 0.10f,
                BotFireInterval = 0.26f, BotDamage = 16f, BotHitChance = 0.68f,
                BotMoveSpeed = 5.2f, MovingTargetSpeedScale = 1.3f,
                ClickTargetDiameter = 0.32f, TrackingTargetDiameter = 0.62f,
                TrackingSpeed = 5.4f
            }
        };

        [Header("Sessions")]
        [Tooltip("Short locked 'get ready' beat at a mode or round start.")]
        public float CountdownSeconds = 0.8f;
        public float ClickingSeconds = 30f;
        public int ClickingTargetsAtOnce = 3;
        public float TrackingSeconds = 45f;
        [Tooltip("How many corner peeks one peek session runs.")]
        public int PeekAttempts = 20;
        [Tooltip("Seconds an exposed peek bot waits before it gives up and retreats.")]
        public float PeekExposeTimeout = 3f;
        public int DuelRoundsToWin = 3;
        public float DuelRoundSeconds = 45f;

        [Header("Player and bots")]
        // The settings page's damage-test health and armour are what a
        // session actually hands out (dummies, bots and the player where
        // the mode enables health; see ModeManager). These three are the
        // same 100 the page defaults to, kept as the fallback for a
        // manager built without settings and for the difficulty checks
        // that reason about bot damage against a plain player.
        public float PlayerMaxHealth = 100f;
        public float BotMaxHealth = 100f;
        public float DummyMaxHealth = 100f;
        public float DummyRespawnSeconds = 2f;
        public float BotRespawnSeconds = 3f;
        public float PeekBotDamageScale = 1f;
        public float DuelBotDamageScale = 1f;

        [Header("Free practice")]
        public int FreeMaxTargets = 12;

        public DifficultyProfile ProfileFor(TrainingDifficulty difficulty)
        {
            if (Difficulties == null || Difficulties.Length == 0)
                return new DifficultyProfile();
            int index = Mathf.Clamp((int)difficulty, 0, Difficulties.Length - 1);
            return Difficulties[index];
        }
    }
}
