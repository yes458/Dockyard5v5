using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Team-brain tier (patch v2 item 3). Deliberately separate from
    /// BotDifficultyChoice (aim/reaction, owned by BotConfig): gun skill
    /// and tactical skill are picked independently, so Master/Apex brains
    /// exist here without inventing aim tiers. Values 0..3 line up with
    /// BotDifficultyChoice Easy..Expert and with the tactical index the
    /// match settings store; 4/5 are Master/Apex in that same index
    /// space (settings clamp/UI widening is a wiring item, see
    /// Tools/patch-v2-belief.md). A harder brain only communicates and
    /// coordinates better; it never sees more than the sensors gave it.
    /// </summary>
    public enum TacticalDifficultyTier
    {
        Easy = 0,
        Medium = 1,
        Hard = 2,
        Expert = 3,
        Master = 4,
        Apex = 5
    }

    // Own file, class name = file name.
    /// <summary>
    /// Team-brain difficulty, separate from BotDifficultyPreset (aim and
    /// reaction). Shipped table (design estimates): comm delay
    /// 1.2/0.9/0.6/0.4/0.30/0.20 s, arrival (execute sync) error +/-
    /// 5/3/1.5/0.7/0.5/0.3 s, mistake 25/15/7/3/1.5/0.5 %, rotation
    /// confirmation threshold low/medium/higher/high/very high/highest
    /// (Master/Apex wait for real confirmation, not faked by one sound),
    /// trade 40/60/80/92/95/98 %, quiet movement 20/45/70/90/95/98 %,
    /// retake synchronisation 15/40/70/90/95/98 %, plus save-call
    /// accuracy. Patch v2 adds belief/pre-aim/human-like parameters on
    /// the same ladder; each is a probability or an error size, never
    /// extra information.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/AI Difficulty Preset",
        fileName = "AIDifficulty")]
    public sealed class AIDifficultyPreset : ScriptableObject
    {
        public string Id = "Medium";
        public string DisplayName = "Medium";
        /// <summary>Aim-tier mirror for legacy lookups. Master/Apex
        /// brains carry Expert here: gun skill is whatever aim tier was
        /// picked separately, never implied by the brain.</summary>
        public BotDifficultyChoice Choice = BotDifficultyChoice.Medium;
        public TacticalDifficultyTier Tier = TacticalDifficultyTier.Medium;

        [Header("Communication and synchronisation (estimates)")]
        [Tooltip("Seconds before a reported contact reaches team-mates. " +
                 "Player callouts use the same delay and error.")]
        public float CommDelaySeconds = 0.9f;
        [Tooltip("Arrival deviation: execute timing error is uniform " +
                 "within +/- this many seconds.")]
        public float SyncErrorSeconds = 3f;
        [Range(0f, 1f)]
        [Tooltip("Chance a discrete decision is simply the wrong one.")]
        public float MistakeProbability = 0.15f;

        [Header("Rotation (estimates)")]
        [Tooltip("Evidence score needed before rotating (TacticalLogic.RotateEvidence). " +
                 "Low = rotates on one sound and gets faked out; high = waits for confirmation.")]
        public float RotateConfirmationThreshold = 0.55f;
        [Tooltip("Extra hesitation after confirmation, seconds.")]
        public float RotateDelaySeconds = 1.5f;

        [Header("Coordination probabilities (estimates)")]
        [Range(0f, 1f)] public float TradeProbability = 0.60f;
        [Range(0f, 1f)] public float QuietMovementProbability = 0.45f;
        [Range(0f, 1f)] public float RetakeSyncProbability = 0.40f;
        [Tooltip("Chance the save/retake call is the correct one.")]
        [Range(0f, 1f)] public float SaveAccuracy = 0.65f;
        [Range(0f, 1f)] public float FakeDefuseProbability = 0.15f;
        [Tooltip("Chance a bot actually checks a Clear step's angle instead of running past.")]
        [Range(0f, 1f)] public float ClearCheckProbability = 0.70f;

        [Header("Belief map, pre-aim and human-like behaviour (patch v2 estimates)")]
        [Tooltip("Crosshair placement error around the chosen pre-aim " +
                 "angle, degrees either way. Placement only; the angle " +
                 "itself comes from belief, never from an enemy body.")]
        public float PreAimErrorDegrees = 6f;
        [Tooltip("Belief mass (expected enemies) at a node before " +
                 "pre-fire through the angle is even considered.")]
        public float PrefireBeliefThreshold = 0.85f;
        [Range(0f, 1f)]
        [Tooltip("Chance an eligible pre-fire window is actually taken.")]
        public float PrefireProbability = 0.10f;
        [Range(0f, 1f)]
        [Tooltip("Chance two holders set a real crossfire instead of " +
                 "watching the same angle.")]
        public float CrossfireProbability = 0.35f;
        [Range(0f, 1f)]
        [Tooltip("Chance a multi-man swing goes together (simultaneous " +
                 "peek) instead of feeding one by one.")]
        public float SimultaneousSwingProbability = 0.30f;
        [Range(0f, 1f)]
        [Tooltip("Chance a lone survivor isolates 1v1s (clutch) instead " +
                 "of taking the grouped fight.")]
        public float ClutchIsolateProbability = 0.35f;
        [Range(0f, 1f)]
        [Tooltip("Chance a heard enemy reload is punished with an " +
                 "immediate swing (hearing only, via EmitSound).")]
        public float ReloadPunishProbability = 0.15f;
        [Range(0f, 1f)]
        [Tooltip("Chance a bot changes position after a kill instead " +
                 "of holding the angle it just revealed.")]
        public float RepositionAfterKillProbability = 0.30f;
        [Range(0f, 1f)]
        [Tooltip("Chance a fake (noise without commitment) is read as " +
                 "a fake and does not pull a rotation. The rotation " +
                 "threshold is the main gate; this is the residual.")]
        public float FakeResistanceProbability = 0.25f;
        [Tooltip("Mean extra hesitation before a discretionary order, " +
                 "seconds; rolled with random spread per bot/decision.")]
        public float HesitationSeconds = 0.45f;
        [Range(0f, 1f)]
        [Tooltip("Chance a low-health bot in a man disadvantage falls " +
                 "back to save/crossfire instead of dry-peeking.")]
        public float LowHealthRetreatProbability = 0.35f;
        [Range(0f, 1f)]
        [Tooltip("Chance a holder uses jiggle/shoulder bait peeks " +
                 "instead of a static wide hold.")]
        public float BaitPeekProbability = 0.25f;
        [Tooltip("Seconds a bot settles its crosshair placement after " +
                 "arriving at a hold before it counts as set (estimate).")]
        public float PlacementSettleSeconds = 1.6f;
        [Range(0f, 1f)]
        [Tooltip("Magazine fraction at or below which a bot reloads " +
                 "when nothing is seen and no alert is fresh.")]
        public float ReloadMagazineFraction = 0.25f;
        [Range(0f, 1f)]
        [Tooltip("Estimated (b19): chance per cooldown roll that an " +
                 "arrived holding/peeking bot jump-peeks (b21 base " +
                 "for all jump kinds). Easy .02 Medium .05 Hard .08 " +
                 "Expert .11 Master .13 Apex .16; Medium is the " +
                 "default match tier and must not be 0.")]
        public float JumpPeekProbability = 0f;
        [Range(0f, 1f)]
        [Tooltip("wallbangSkill: chance an eligible wallbang window " +
                 "(legal evidence, belief, tier, retention, ammo, " +
                 "cooldown - BotWallbangLogic) is actually taken. " +
                 "Specification ladder Easy 0 / Medium .10 / Hard " +
                 ".30 / Expert .55 / Master .70 / Apex .85. Easy " +
                 "never shoots through a wall.")]
        public float WallbangSkillProbability = 0.10f;

        /// <summary>Runtime copy so adaptive difficulty (opt-in, off by
        /// default) can nudge one team's brain without mutating the
        /// shared catalog asset or the other team.</summary>
        public AIDifficultyPreset CloneRuntime()
        {
            AIDifficultyPreset copy = CreateInstance<AIDifficultyPreset>();
            copy.CopyFrom(this);
            return copy;
        }

        public void CopyFrom(AIDifficultyPreset other)
        {
            if (other == null) return;
            Id = other.Id;
            DisplayName = other.DisplayName;
            Choice = other.Choice;
            Tier = other.Tier;
            CommDelaySeconds = other.CommDelaySeconds;
            SyncErrorSeconds = other.SyncErrorSeconds;
            MistakeProbability = other.MistakeProbability;
            RotateConfirmationThreshold = other.RotateConfirmationThreshold;
            RotateDelaySeconds = other.RotateDelaySeconds;
            TradeProbability = other.TradeProbability;
            QuietMovementProbability = other.QuietMovementProbability;
            RetakeSyncProbability = other.RetakeSyncProbability;
            SaveAccuracy = other.SaveAccuracy;
            FakeDefuseProbability = other.FakeDefuseProbability;
            ClearCheckProbability = other.ClearCheckProbability;
            PreAimErrorDegrees = other.PreAimErrorDegrees;
            PrefireBeliefThreshold = other.PrefireBeliefThreshold;
            PrefireProbability = other.PrefireProbability;
            CrossfireProbability = other.CrossfireProbability;
            SimultaneousSwingProbability = other.SimultaneousSwingProbability;
            ClutchIsolateProbability = other.ClutchIsolateProbability;
            ReloadPunishProbability = other.ReloadPunishProbability;
            RepositionAfterKillProbability =
                other.RepositionAfterKillProbability;
            FakeResistanceProbability = other.FakeResistanceProbability;
            HesitationSeconds = other.HesitationSeconds;
            LowHealthRetreatProbability = other.LowHealthRetreatProbability;
            BaitPeekProbability = other.BaitPeekProbability;
            PlacementSettleSeconds = other.PlacementSettleSeconds;
            ReloadMagazineFraction = other.ReloadMagazineFraction;
            JumpPeekProbability = other.JumpPeekProbability;
            WallbangSkillProbability = other.WallbangSkillProbability;
        }
    }
}
