using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Which original kill-feedback theme a weapon carries. One per weapon,
    /// keyed off <see cref="WeaponSound"/> because the catalog already gives
    /// every weapon its own sound and nothing else in the data says "this is
    /// the revolver" without reading a display name. The themes take only a
    /// palette and a material from the weapons the player asked for - black
    /// and gold embers, silver violet crystal, white and blue energy, a
    /// quiet deep violet, white and gold geometry, a gold blade with a
    /// blue-white slash. Every emblem, sound and burst is generated in this
    /// project; no banner, icon, finisher, text, logo or sample from any
    /// other game is copied, traced or extracted anywhere.
    /// </summary>
    public enum KillTheme
    {
        Vandal,
        Phantom,
        Operator,
        Ghost,
        Sheriff,
        Knife
    }

    /// <summary>One theme's colours and burst shape, as plain numbers so the
    /// badge, the world burst and validation all read the same table.</summary>
    public struct KillThemeSpec
    {
        public Color Dark;
        public Color Plate;
        public Color Primary;
        public Color Accent;
        public Color Bright;
        public Color Glow;
        /// <summary>Shards at the high graphics tier, before the headshot
        /// bonus. Low and medium scale this down; see KillEffectLogic.</summary>
        public int Shards;
        /// <summary>Shard speed, metres per second at burst scale 1.</summary>
        public float ShardSpeed;
        /// <summary>Shard gravity. Embers fall, crystal hangs, the Operator
        /// pulse goes straight out.</summary>
        public float ShardGravity;
        public float BurstSeconds;
        /// <summary>Final ring radius and flash size at burst scale 1.</summary>
        public float RingRadius;
        public float FlashSize;
        /// <summary>Shard length at burst scale 1.</summary>
        public float ShardLength;
        /// <summary>How far past 1.0 the burst colours are pushed, so the
        /// medium and high tiers' bloom (threshold 1.0) catches the core
        /// and nothing else. The badge never uses this: HUD colours stay
        /// inside the display.</summary>
        public float GlowBoost;
    }

    public static class KillThemes
    {
        public const int Count = 6;

        /// <summary>The catalog's one-sound-per-weapon table, restated in
        /// one place: rifle Vandal, suppressed rifle Phantom, sniper
        /// Operator, suppressed pistol Ghost, revolver Sheriff, knife.</summary>
        public static KillTheme ForSound(WeaponSound sound)
        {
            switch (sound)
            {
                case WeaponSound.SuppressedRifle: return KillTheme.Phantom;
                case WeaponSound.Sniper: return KillTheme.Operator;
                case WeaponSound.SuppressedPistol: return KillTheme.Ghost;
                case WeaponSound.Revolver: return KillTheme.Sheriff;
                case WeaponSound.Knife: return KillTheme.Knife;
                default: return KillTheme.Vandal;
            }
        }

        public static KillThemeSpec Spec(KillTheme theme)
        {
            switch (theme)
            {
                case KillTheme.Phantom:
                    // Silver-white frame, violet crystal: slow shards that
                    // hang in the air rather than dropping.
                    return new KillThemeSpec
                    {
                        Dark = new Color(0.16f, 0.13f, 0.26f),
                        Plate = new Color(0.82f, 0.84f, 0.92f),
                        Primary = new Color(0.55f, 0.32f, 0.95f),
                        Accent = new Color(0.78f, 0.62f, 1f),
                        Bright = Color.white,
                        Glow = new Color(0.6f, 0.4f, 1f),
                        Shards = 20, ShardSpeed = 2.6f, ShardGravity = -1.2f,
                        BurstSeconds = 0.65f, RingRadius = 0.9f, FlashSize = 1f,
                        ShardLength = 0.2f, GlowBoost = 1.7f
                    };
                case KillTheme.Operator:
                    // White and blue energy pulse, the biggest of the six by
                    // some margin: one shot, one event, nothing to save for.
                    return new KillThemeSpec
                    {
                        Dark = new Color(0.05f, 0.10f, 0.20f),
                        Plate = new Color(0.88f, 0.93f, 1f),
                        Primary = new Color(0.10f, 0.55f, 1f),
                        Accent = new Color(0.35f, 0.85f, 1f),
                        Bright = Color.white,
                        Glow = new Color(0.15f, 0.6f, 1f),
                        Shards = 28, ShardSpeed = 4.6f, ShardGravity = -0.5f,
                        BurstSeconds = 0.72f, RingRadius = 1.3f, FlashSize = 1.55f,
                        ShardLength = 0.24f, GlowBoost = 2.2f
                    };
                case KillTheme.Ghost:
                    // Deep violet and suppressed, so the feedback is too:
                    // few shards, slow, gone quickly. The reference for this
                    // weapon was a few blurry seconds, so nothing here
                    // pretends to be a mark or emblem off the gun.
                    return new KillThemeSpec
                    {
                        Dark = new Color(0.08f, 0.05f, 0.16f),
                        Plate = new Color(0.16f, 0.10f, 0.30f),
                        Primary = new Color(0.45f, 0.25f, 0.85f),
                        Accent = new Color(0.70f, 0.55f, 1f),
                        Bright = new Color(0.88f, 0.80f, 1f),
                        Glow = new Color(0.45f, 0.25f, 0.9f),
                        Shards = 12, ShardSpeed = 1.9f, ShardGravity = -0.8f,
                        BurstSeconds = 0.44f, RingRadius = 0.68f, FlashSize = 0.78f,
                        ShardLength = 0.13f, GlowBoost = 1.4f
                    };
                case KillTheme.Sheriff:
                    // White and gold geometry: crisp shards, a clean ring.
                    return new KillThemeSpec
                    {
                        Dark = new Color(0.20f, 0.14f, 0.05f),
                        Plate = new Color(0.94f, 0.90f, 0.80f),
                        Primary = new Color(0.88f, 0.64f, 0.18f),
                        Accent = new Color(1f, 0.82f, 0.38f),
                        Bright = new Color(1f, 0.97f, 0.88f),
                        Glow = new Color(0.95f, 0.72f, 0.25f),
                        Shards = 24, ShardSpeed = 3.6f, ShardGravity = -3f,
                        BurstSeconds = 0.6f, RingRadius = 0.98f, FlashSize = 1.12f,
                        ShardLength = 0.19f, GlowBoost = 1.8f
                    };
                case KillTheme.Knife:
                    // Gold and white blade, blue-white slash. The burst is
                    // mostly the slash arc; the shards just follow it.
                    return new KillThemeSpec
                    {
                        Dark = new Color(0.08f, 0.09f, 0.14f),
                        Plate = new Color(0.14f, 0.15f, 0.22f),
                        Primary = new Color(0.92f, 0.72f, 0.30f),
                        Accent = new Color(0.65f, 0.85f, 1f),
                        Bright = Color.white,
                        Glow = new Color(0.55f, 0.75f, 1f),
                        Shards = 14, ShardSpeed = 3f, ShardGravity = -2f,
                        BurstSeconds = 0.46f, RingRadius = 0.72f, FlashSize = 0.85f,
                        ShardLength = 0.16f, GlowBoost = 1.9f
                    };
                default:
                    // Vandal: black and gold, red embers that actually fall.
                    return new KillThemeSpec
                    {
                        Dark = new Color(0.07f, 0.06f, 0.08f),
                        Plate = new Color(0.13f, 0.10f, 0.12f),
                        Primary = new Color(0.85f, 0.16f, 0.10f),
                        Accent = new Color(0.95f, 0.72f, 0.28f),
                        Bright = new Color(1f, 0.88f, 0.55f),
                        Glow = new Color(0.9f, 0.2f, 0.08f),
                        Shards = 22, ShardSpeed = 3.2f, ShardGravity = -5.5f,
                        BurstSeconds = 0.58f, RingRadius = 0.92f, FlashSize = 1.05f,
                        ShardLength = 0.17f, GlowBoost = 1.9f
                    };
            }
        }
    }

    /// <summary>
    /// One kill, captured by the weapon before the damage lands. Before,
    /// because TargetHealth's Damaged handlers may move or reset the target
    /// inside ApplyDamage - clicking puts a fresh sphere somewhere else in
    /// that very call - so a position read afterwards is the next target's,
    /// not the dead one's. A plain struct in a preallocated ring: a kill
    /// allocates nothing.
    /// </summary>
    public struct KillEvent
    {
        public int Sequence;
        public KillTheme Theme;
        /// <summary>A real head zone on a target that has a body too. The
        /// clicking sphere is all head zone and is not a headshot.</summary>
        public bool Headshot;
        /// <summary>The killing bullet came through a wall.</summary>
        public bool ThroughWall;
        public bool Melee;
        /// <summary>The knife's heavy attack: the deeper variant of its
        /// sound, where a gun would have its headshot variant.</summary>
        public bool Heavy;
        /// <summary>Streak level, 1..5, already decided at the kill.</summary>
        public int Level;
        /// <summary>Where the burst goes: the hit point for a headshot, the
        /// target's centre otherwise.</summary>
        public Vector3 Position;
        /// <summary>The target's height when it died, metres.</summary>
        public float TargetHeight;
        /// <summary>Shot or swing direction, so the ring faces the shooter
        /// and the knife's shards keep the swing's direction.</summary>
        public Vector3 Direction;
        public float Distance;
        /// <summary>Simulation time of the kill (Time.fixedTime).</summary>
        public float Time;
    }

    /// <summary>
    /// The last few kills, in a fixed ring. The HUD polls once a frame and
    /// a low frame rate can hold several 128 Hz ticks - and several kills -
    /// so a single "last kill" field would drop weapons and levels on the
    /// floor. The HUD walks every sequence number it has not seen and the
    /// badge lands on the newest; nothing is queued up to be shown late,
    /// and nothing is guessed. 32 deep is far past any frame this game
    /// will ever render; older than that, TryGet simply says no.
    /// </summary>
    public sealed class KillEventBuffer
    {
        public const int Capacity = 32;

        private readonly KillEvent[] _events = new KillEvent[Capacity];

        /// <summary>Kills pushed so far. Sequence numbers start at 1 and
        /// never reset, so a poller can never mistake a new mode's first
        /// kill for one it already showed.</summary>
        public int Sequence { get; private set; }

        public int Push(KillEvent kill)
        {
            Sequence++;
            kill.Sequence = Sequence;
            _events[(Sequence - 1) % Capacity] = kill;
            return Sequence;
        }

        public bool TryGet(int sequence, out KillEvent kill)
        {
            kill = default(KillEvent);
            if (sequence < 1 || sequence > Sequence)
                return false;
            KillEvent stored = _events[(sequence - 1) % Capacity];
            if (stored.Sequence != sequence)
                return false; // overwritten by a newer lap of the ring
            kill = stored;
            return true;
        }
    }

    /// <summary>What kind of boundary a weapon reset is. The streak rule
    /// lives on this, in one place, so a peek attempt can refill magazines
    /// and drop a scope without touching the streak either way - only
    /// its own seconds on the clock can end one.</summary>
    public enum KillStreakBoundary
    {
        ModeOrRestart,
        DuelRound,
        PeekAttempt,
        Death
    }

    /// <summary>One level's badge, burst and melody numbers, as a table the
    /// badge, the world burst, the synth and validation all read. Every
    /// column moves at every level on purpose: the old table capped wing
    /// pairs at three, so four and five were the same badge with a halo,
    /// and the player read that correctly as "it only goes to three".</summary>
    public struct KillLevelSpec
    {
        public int WingPairs;
        /// <summary>0 none, 1 a low open arc, 2 side arcs with top and
        /// bottom gems, 3 a closed double ring with cardinal spikes,
        /// 4 a segmented halo outside a thin ring.</summary>
        public int RingTier;
        public float RingRadius;
        /// <summary>Half width of the longest wing blade, 1080p units.</summary>
        public float WingTipX;
        public int CrownSpikes;
        public int Rays;
        /// <summary>0 the emblem alone, 1 a small centre gem, 2 a bright
        /// gem in a ring, 3 the lit star core five wears.</summary>
        public int CentreTier;
        public float PipScale;
        /// <summary>Legacy level-table degree (audio ladders live in KillAudio per
        /// weapon since 2026-12-16). Table values 0, 4, 7, 9, 12, where the
        /// old pitch bend reached two and a half semitones in total and
        /// levels three to five were inside a semitone of each other.</summary>
        public int Semitones;
        /// <summary>Voices in the melody layer, main note included.</summary>
        public int NoteLayers;
        public float ExtraSeconds;
        public int ShardBonus;
        public float BurstScaleMultiplier;
        public float BurstSecondsBonus;
        public float ShardSpeedMultiplier;
    }

    /// <summary>The whole streak: the level of the last kill (0 = none)
    /// and the simulation time it stops counting. A plain struct the
    /// weapon holds by value, so a kill updates two fields in place and
    /// allocates nothing.</summary>
    public struct KillStreakState
    {
        public int Level;
        /// <summary>Last kill's time plus the window. A kill at or after
        /// this is a new streak, never a continuation.</summary>
        public double Deadline;
    }

    /// <summary>
    /// The streak, as arithmetic. A level is earned only by chaining:
    /// each kill inside the window climbs one level and refreshes the
    /// window from its own moment, a kill at or after the deadline
    /// starts again at one, and five is the end of a cycle, not a state
    /// to sit in - the next kill, inside the window or out of it, opens
    /// a new cycle at one. The player rejected both neighbours of this
    /// rule: the old three-second window sat at one to three in the
    /// range, and the cumulative no-clock ladder that replaced it wore
    /// five forever once five was reached.
    ///
    /// Five seconds, from this game's own pacing. The range fields
    /// eleven targets at once with a two-second dummy respawn, so a
    /// chain never waits on a respawn, but a reload is real time inside
    /// the window: 2.5 s for the rifles, 3.7 s for the Operator, whose
    /// shots are also 1.67 s apart. Peek is the tightest forced gap:
    /// after a kill the bot is gone for 0.7 s between attempts, 0.7 to
    /// 1.4 s waiting, then about 0.4 to 0.7 s crossing 2.6 m into the
    /// gap - up to roughly 2.8 s before it stands exposed, which is
    /// why three seconds could not chain there at all. Five leaves
    /// about two seconds to kill that bot, room for a rifle reload and
    /// a re-aim in the range, and still ends the moment the player
    /// stops chaining and goes for a walk.
    ///
    /// The clock is the caller's, and it must be simulation time
    /// (Time.fixedTimeAsDouble in the weapon): monotonic, on the 128 Hz
    /// tick the shot itself lands on, and frozen while paused, because
    /// pause is Time.timeScale 0 and fixed time does not advance under
    /// it. A pause therefore costs the window nothing, while everything
    /// that runs in play - a peek attempt's waiting and moving out
    /// included - spends it honestly. Countdowns never spend a live
    /// streak: the only ones in the game follow a mode start or a 1v1
    /// round, and both reset first.
    ///
    /// Boundaries on top of the clock: a mode start or restart, a new
    /// 1v1 round and the player's death reset at once. A peek attempt
    /// does not - magazines and health come back, the state is left
    /// exactly as it was, and only the clock decides whether the next
    /// bot dies inside the window or after it.
    /// </summary>
    public static class KillStreakLogic
    {
        public const int MaxLevel = 5;

        /// <summary>Seconds from one kill to the next for the chain to
        /// hold, refreshed by every kill. The deadline itself is already
        /// expired: the window is [kill, kill + 5), so exactly five
        /// seconds later is a new streak.</summary>
        public const double WindowSeconds = 5.0;

        /// <summary>The level a kill at <paramref name="now"/> earns,
        /// with the state moved to that kill: one level up inside the
        /// window, one again after five or after the deadline, and the
        /// deadline always this kill plus the window. No streak yet
        /// (level 0) and junk levels outside 1..5 both read as no live
        /// streak. Constant time, no allocation.</summary>
        public static int RegisterKill(ref KillStreakState state, double now)
        {
            bool live = state.Level >= 1 && state.Level <= MaxLevel &&
                now < state.Deadline;
            state.Level = live && state.Level < MaxLevel ? state.Level + 1 : 1;
            state.Deadline = now + WindowSeconds;
            return state.Level;
        }

        public static void Reset(ref KillStreakState state)
        {
            state.Level = 0;
            state.Deadline = 0.0;
        }

        /// <summary>A boundary, applied. PeekAttempt leaves the state
        /// untouched on purpose: not reset, and not refreshed either,
        /// so the attempt's own seconds still run against the window.</summary>
        public static void ApplyBoundary(ref KillStreakState state,
            KillStreakBoundary boundary)
        {
            if (ResetsStreak(boundary))
                Reset(ref state);
        }

        public static bool ResetsStreak(KillStreakBoundary boundary)
        {
            return boundary != KillStreakBoundary.PeekAttempt;
        }

        public static int ClampLevel(int level)
        {
            return Mathf.Clamp(level, 1, MaxLevel);
        }

        public static KillLevelSpec SpecForLevel(int level)
        {
            switch (ClampLevel(level))
            {
                case 2:
                    return new KillLevelSpec
                    {
                        WingPairs = 1, RingTier = 1, RingRadius = 58f,
                        WingTipX = 120f, CrownSpikes = 0, Rays = 0,
                        CentreTier = 0, PipScale = 1f, Semitones = 4,
                        NoteLayers = 2, ExtraSeconds = 0.04f, ShardBonus = 3,
                        BurstScaleMultiplier = 1f, BurstSecondsBonus = 0.03f,
                        ShardSpeedMultiplier = 1.06f
                    };
                case 3:
                    return new KillLevelSpec
                    {
                        WingPairs = 2, RingTier = 2, RingRadius = 60f,
                        WingTipX = 132f, CrownSpikes = 0, Rays = 0,
                        CentreTier = 1, PipScale = 1.08f, Semitones = 7,
                        NoteLayers = 3, ExtraSeconds = 0.08f, ShardBonus = 6,
                        BurstScaleMultiplier = 1.09f, BurstSecondsBonus = 0.06f,
                        ShardSpeedMultiplier = 1.13f
                    };
                case 4:
                    return new KillLevelSpec
                    {
                        WingPairs = 3, RingTier = 3, RingRadius = 61f,
                        WingTipX = 142f, CrownSpikes = 0, Rays = 4,
                        CentreTier = 2, PipScale = 1.16f, Semitones = 9,
                        NoteLayers = 4, ExtraSeconds = 0.13f, ShardBonus = 9,
                        BurstScaleMultiplier = 1.19f, BurstSecondsBonus = 0.10f,
                        ShardSpeedMultiplier = 1.21f
                    };
                case 5:
                    return new KillLevelSpec
                    {
                        WingPairs = 4, RingTier = 4, RingRadius = 68f,
                        WingTipX = 158f, CrownSpikes = 5, Rays = 8,
                        CentreTier = 3, PipScale = 1.3f, Semitones = 12,
                        NoteLayers = 5, ExtraSeconds = 0.22f, ShardBonus = 13,
                        BurstScaleMultiplier = 1.33f, BurstSecondsBonus = 0.16f,
                        ShardSpeedMultiplier = 1.32f
                    };
                default:
                    return new KillLevelSpec
                    {
                        WingPairs = 0, RingTier = 0, RingRadius = 0f,
                        WingTipX = 76f, CrownSpikes = 0, Rays = 0,
                        CentreTier = 0, PipScale = 1f, Semitones = 0,
                        NoteLayers = 1, ExtraSeconds = 0f, ShardBonus = 0,
                        BurstScaleMultiplier = 0.92f, BurstSecondsBonus = 0f,
                        ShardSpeedMultiplier = 1f
                    };
            }
        }
    }

    /// <summary>Burst sizing, pure so validation can walk the tiers and the
    /// target sizes without a scene.</summary>
    public static class KillEffectLogic
    {
        /// <summary>The pool's shard ceiling per burst: the Operator's 28
        /// plus the headshot bonus and level five's 13, with a little
        /// air.</summary>
        public const int MaxShardsPerBurst = 48;

        /// <summary>Shards for a graphics tier (0 low / 1 medium / 2 high).
        /// Low keeps the event readable at under half the pieces; a
        /// headshot always throws a few more than a body kill, and the
        /// streak level throws more again at every step.</summary>
        public static int ShardCount(KillTheme theme, int graphicsQuality, bool headshot,
            int level = 1)
        {
            int full = KillThemes.Spec(theme).Shards + (headshot ? 6 : 0) +
                KillStreakLogic.SpecForLevel(level).ShardBonus;
            float scale = GraphicsTiers.Clamp(graphicsQuality) == GraphicsTiers.Low ? 0.42f
                : GraphicsTiers.Clamp(graphicsQuality) == GraphicsTiers.High ? 1f
                : 0.72f;
            return Mathf.Clamp(Mathf.RoundToInt(full * scale), 5, MaxShardsPerBurst);
        }

        /// <summary>How big the burst is. A humanoid (about 1.8 m) gets a
        /// little over 1, a clicking sphere about 0.6, and distance adds
        /// up to a third so a far Operator kill still reads - capped, so a
        /// burst never becomes a wall in front of the next target.</summary>
        public static float BurstScale(float targetHeight, float distance)
        {
            float height = Mathf.Clamp(targetHeight, 0.2f, 2.2f);
            float far = 1f + Mathf.Clamp(distance - 15f, 0f, 40f) * 0.008f;
            return (0.45f + height * 0.38f) * far;
        }
    }
}
