using UnityEngine;

namespace FpsTraining
{
    /// <summary>One training mode as the menu and the manager see it.</summary>
    public sealed class ModeDefinition
    {
        public readonly TrainingModeId Id;
        public readonly string DisplayName;
        public readonly string Description;
        /// <summary>Runs against a clock and ends itself.</summary>
        public readonly bool IsTimed;
        /// <summary>Endless until the player ends it from the pause menu.</summary>
        public readonly bool IsEndless;
        /// <summary>Bots can hurt the player here, so health is shown.</summary>
        public readonly bool UsesPlayerHealth;
        /// <summary>How many armed (shooting-back) bots this mode may field.
        /// The manager enforces this after setup, so target-only modes can
        /// never end up with a bot shooting the player.</summary>
        public readonly int ArmedBots;

        public ModeDefinition(TrainingModeId id, string displayName, string description,
            bool isTimed, bool isEndless, bool usesPlayerHealth, int armedBots)
        {
            Id = id;
            DisplayName = displayName;
            Description = description;
            IsTimed = isTimed;
            IsEndless = isEndless;
            UsesPlayerHealth = usesPlayerHealth;
            ArmedBots = armedBots;
        }
    }

    /// <summary>
    /// The mode registry. The menu is built from this list and the manager
    /// dispatches on it, so a mode cannot exist in one and not the other.
    /// Setup validation checks that all six ids are present exactly once.
    /// </summary>
    public static class TrainingModes
    {
        public static readonly ModeDefinition[] All =
        {
            new ModeDefinition(TrainingModeId.Range, "靶场",
                "静止靶和移动靶，都不反击，随便练", false, true, false, 0),
            new ModeDefinition(TrainingModeId.Clicking, "点击反应",
                "30 秒，头部大小的靶随机弹出，打掉一个补一个", true, false, false, 0),
            new ModeDefinition(TrainingModeId.Tracking, "追踪",
                "45 秒，靶平滑移动并随机变向，把准星贴在它身上", true, false, false, 0),
            new ModeDefinition(TrainingModeId.Peek, "峰窥 / 预瞄",
                "机器人从三个拐角突然探头急停，预瞄好再开枪", false, false, true, 1),
            new ModeDefinition(TrainingModeId.Duel, "1v1 机器人",
                "机器人会走位、急停、开枪，先赢 3 个回合", false, false, true, 1),
            new ModeDefinition(TrainingModeId.FreePractice, "自由练习",
                "自己放靶：调距离、大小、移动速度", false, true, false, 0)
        };

        public static ModeDefinition Find(TrainingModeId id)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].Id == id)
                    return All[i];
            }
            return All[0];
        }
    }

    /// <summary>
    /// The session state machine, pure and scene-free so setup can walk
    /// every legal and illegal move. Menu -&gt; Playing &lt;-&gt; Paused,
    /// Playing/Paused -&gt; Results or back to Menu, restart from anywhere a
    /// mode is loaded. The manager asks here first and only touches the
    /// scene when a move is accepted, which is what keeps Esc, the pause
    /// buttons and the results screen from ever disagreeing.
    /// </summary>
    public sealed class ModeSession
    {
        public ModePhase Phase { get; private set; }
        public TrainingModeId Mode { get; private set; }
        public bool HasMode { get; private set; }

        public ModeSession()
        {
            Phase = ModePhase.Menu;
        }

        public bool StartMode(TrainingModeId mode)
        {
            if (Phase == ModePhase.Playing || Phase == ModePhase.Paused)
                return false; // leave the current mode first
            Mode = mode;
            HasMode = true;
            Phase = ModePhase.Playing;
            return true;
        }

        public bool Pause()
        {
            if (Phase != ModePhase.Playing)
                return false;
            Phase = ModePhase.Paused;
            return true;
        }

        public bool Resume()
        {
            if (Phase != ModePhase.Paused)
                return false;
            Phase = ModePhase.Playing;
            return true;
        }

        /// <summary>Session over, show the score. Legal from pause too:
        /// endless modes are ended from the pause menu.</summary>
        public bool Finish()
        {
            if (Phase != ModePhase.Playing && Phase != ModePhase.Paused)
                return false;
            Phase = ModePhase.Results;
            return true;
        }

        public bool Restart()
        {
            if (!HasMode || Phase == ModePhase.Menu)
                return false;
            Phase = ModePhase.Playing;
            return true;
        }

        public bool BackToMenu()
        {
            if (Phase == ModePhase.Menu)
                return false;
            Phase = ModePhase.Menu;
            HasMode = false;
            return true;
        }
    }

    /// <summary>A countdown that cannot go negative or finish twice.</summary>
    public sealed class SessionTimer
    {
        public float Duration { get; private set; }
        public float Remaining { get; private set; }
        public bool IsFinished { get; private set; }

        public float Elapsed { get { return Duration - Remaining; } }

        public void Start(float duration)
        {
            Duration = Mathf.Max(0f, duration);
            Remaining = Duration;
            IsFinished = Duration <= 0f;
        }

        /// <returns>True only on the tick the timer runs out.</returns>
        public bool Tick(float deltaTime)
        {
            if (IsFinished)
                return false;
            Remaining = Mathf.Max(0f, Remaining - Mathf.Max(0f, deltaTime));
            if (Remaining > 0f)
                return false;
            IsFinished = true;
            return true;
        }
    }

    /// <summary>
    /// Scoring as pure functions, shared by the HUD, the results screen and
    /// setup validation. Stage 3 scores one session and forgets it;
    /// history and statistics are stage 4.
    /// </summary>
    public static class ScoreLogic
    {
        public static float Accuracy(int hits, int shots)
        {
            if (shots <= 0)
                return 0f;
            return Mathf.Clamp01(hits / (float)shots);
        }

        /// <summary>100 a target, plus up to 20 a target for not spraying.</summary>
        public static int ClickingScore(int hits, int shots)
        {
            if (hits <= 0)
                return 0;
            return hits * 100 + Mathf.RoundToInt(hits * 20f * Accuracy(hits, shots));
        }

        /// <summary>100 points per second the crosshair stayed on the target.</summary>
        public static int TrackingScore(float onTargetSeconds)
        {
            return Mathf.RoundToInt(Mathf.Max(0f, onTargetSeconds) * 100f);
        }

        public static float OnTargetFraction(float onTargetSeconds, float sessionSeconds)
        {
            if (sessionSeconds <= 0f)
                return 0f;
            return Mathf.Clamp01(onTargetSeconds / sessionSeconds);
        }

        /// <summary>300 a kill, faster kills worth up to 200 more, being shot
        /// first costs nothing extra - the lost attempt is the penalty.</summary>
        public static int PeekScore(int kills, float averageKillSeconds)
        {
            if (kills <= 0)
                return 0;
            float speedBonus = Mathf.Clamp01(1f - averageKillSeconds / 1.5f) * 200f;
            return Mathf.RoundToInt(kills * (300f + speedBonus));
        }

        public static string FormatSeconds(float seconds)
        {
            // Rounded to tenths first: 75.2f is really 75.19999, and a
            // clock that reads 1:15.1 for it is a clock nobody trusts.
            int totalTenths = Mathf.RoundToInt(Mathf.Max(0f, seconds) * 10f);
            int whole = totalTenths / 10;
            int tenths = totalTenths % 10;
            if (whole >= 60)
                return string.Format("{0}:{1:00}.{2}", whole / 60, whole % 60, tenths);
            return string.Format("{0}.{1}", whole, tenths);
        }
    }

    /// <summary>
    /// Free-practice target parameters with their limits in one place.
    /// Every adjustment goes through here and is clamped, so no key
    /// combination can place a target inside the player, behind the back
    /// wall or at a size with no collider worth shooting.
    /// </summary>
    public sealed class FreePracticeParameters
    {
        public const float MinDistance = 4f;
        public const float MaxDistance = 36f;
        public const float MinSize = 0.5f;
        public const float MaxSize = 2f;
        public const float MinSpeed = 0f;
        public const float MaxSpeed = 6f;

        public const float DistanceStep = 1f;
        public const float SizeStep = 0.1f;
        public const float SpeedStep = 0.5f;

        /// <summary>Metres in front of the player the next target goes.</summary>
        public float Distance { get; private set; }
        /// <summary>Whole-dummy scale, 1 = normal person.</summary>
        public float Size { get; private set; }
        /// <summary>Strafe speed in m/s, 0 = standing still.</summary>
        public float Speed { get; private set; }

        public FreePracticeParameters()
        {
            Distance = 15f;
            Size = 1f;
            Speed = 0f;
        }

        public void AdjustDistance(int steps)
        {
            Distance = Mathf.Clamp(Distance + steps * DistanceStep, MinDistance, MaxDistance);
        }

        public void AdjustSize(int steps)
        {
            // Rounded so repeated 0.1 steps read as 1.3, not 1.3000001.
            Size = Mathf.Clamp(Mathf.Round((Size + steps * SizeStep) * 10f) / 10f,
                MinSize, MaxSize);
        }

        public void AdjustSpeed(int steps)
        {
            Speed = Mathf.Clamp(Speed + steps * SpeedStep, MinSpeed, MaxSpeed);
        }

        public void Set(float distance, float size, float speed)
        {
            Distance = Mathf.Clamp(distance, MinDistance, MaxDistance);
            Size = Mathf.Clamp(size, MinSize, MaxSize);
            Speed = Mathf.Clamp(speed, MinSpeed, MaxSpeed);
        }
    }

    /// <summary>
    /// The bot aim model, pure: a profile's hit chance is for a stationary
    /// player at 15 m. Running makes you harder to hit (which is the lesson
    /// a trainer should teach), distance helps a little, and the result is
    /// always a real probability - never a guaranteed hit or miss.
    /// </summary>
    /// <summary>
    /// Retired with the old fake bot: no runtime code calls this.
    /// Bots now fire the player's own WeaponData through
    /// BotCombatState, so there is no hit chance to look up. The
    /// class stays only because Stage3Validation (another round's
    /// file) still checks the old profiles' arithmetic; deleting it
    /// belongs with that validation's next edit.
    /// </summary>
    public static class BotAim
    {
        public const float ReferenceDistance = 15f;

        public static float HitChance(DifficultyProfile profile, float playerSpeed,
            float distance)
        {
            if (profile == null)
                return 0f;
            float speedFactor = Mathf.Lerp(1f, 0.45f,
                Mathf.Clamp01(Mathf.Max(0f, playerSpeed) / 5.4f));
            float distanceFactor = Mathf.Clamp(
                ReferenceDistance / Mathf.Max(4f, distance), 0.65f, 1.25f);
            return Mathf.Clamp(profile.BotHitChance * speedFactor * distanceFactor,
                0.02f, 0.92f);
        }

        /// <summary>Reaction rolled once per sighting, floored so even hard
        /// mode leaves a human a chance.</summary>
        public static float ReactionSeconds(DifficultyProfile profile, float random01)
        {
            if (profile == null)
                return 0.6f;
            float offset = (Mathf.Clamp01(random01) * 2f - 1f) * profile.BotReactionVariance;
            return Mathf.Max(0.15f, profile.BotReactionTime + offset);
        }
    }
}
