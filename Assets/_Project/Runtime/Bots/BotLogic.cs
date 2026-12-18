using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The pure half of the bot system: seeds, senses geometry, the
    /// player's analytic hit volumes, aim, the shared shooter state,
    /// peek trajectories, waypoints and the Monte Carlo simulation.
    /// No MonoBehaviour, no physics queries, no allocation in a tick,
    /// so EditMode tests drive exactly the code the live bots run and
    /// the simulation cannot drift from gameplay.
    ///
    /// Determinism contract: same platform, same build, fixed 128 Hz
    /// step, same master seed and same input sequence give the same
    /// event sequence. Cross-platform floating point and free-play
    /// human input are not promised. Every bot owns derived RNG
    /// streams; nothing here touches UnityEngine.Random.
    ///
    /// Angles are degrees throughout: yaw 0 faces +Z and grows toward
    /// +X (Unity's Y rotation), pitch positive is up, matching
    /// RecoilModel's offset (x right, y up).
    /// </summary>
    public static class BotLogic
    {
        /// <summary>Default hard reaction floor (patch v2: 0.16 s).
        /// BotConfig.ReactionFloorSeconds overrides it per game.</summary>
        public const float ReactionFloorSeconds = 0.16f;
        public const int TickRate = 128;
        public const float TickSeconds = 1f / TickRate;

        /// <summary>One bot's one stream, derived from the master
        /// seed so adding a bot never reshuffles the others.</summary>
        public static int DeriveSeed(int master, int botIndex, int stream)
        {
            unchecked
            {
                uint h = (uint)master * 0x9E3779B9u;
                h ^= (uint)(botIndex + 1) * 0x85EBCA6Bu;
                h ^= (uint)(stream + 1) * 0xC2B2AE35u;
                h ^= h >> 13;
                h *= 0x27D4EB2Fu;
                h ^= h >> 15;
                return (int)h;
            }
        }

        /// <summary>
        /// A reaction time as a whole number of 128 Hz ticks inside
        /// the preset's interval and never under the floor
        /// (BotConfig's, default 0.16 s patch v2).
        /// Ticks, not seconds, so "first shot no earlier than the
        /// reaction" is exact instead of a float comparison: the
        /// interval's ends are rounded inward.
        /// </summary>
        public static int ReactionTicks(float minSeconds, float maxSeconds,
            SeededRandom random)
        {
            return ReactionTicks(minSeconds, maxSeconds, random,
                ReactionFloorSeconds);
        }

        public static int ReactionTicks(float minSeconds, float maxSeconds,
            SeededRandom random, float floorSeconds)
        {
            float floor = floorSeconds > 0f ? floorSeconds
                : ReactionFloorSeconds;
            float lo = Mathf.Max(floor,
                Mathf.Min(minSeconds, maxSeconds));
            float hi = Mathf.Max(lo, Mathf.Max(minSeconds, maxSeconds));
            int loTicks = Mathf.CeilToInt(lo * TickRate - 0.0001f);
            int hiTicks = Mathf.FloorToInt(hi * TickRate + 0.0001f);
            if (hiTicks < loTicks)
                hiTicks = loTicks;
            int span = hiTicks - loTicks + 1;
            int pick = random == null ? 0
                : Mathf.Min(span - 1, (int)(random.NextFloat() * span));
            return loTicks + pick;
        }

        public static Vector3 DirectionOf(float yawDegrees, float pitchDegrees)
        {
            float yaw = yawDegrees * Mathf.Deg2Rad;
            float pitch = pitchDegrees * Mathf.Deg2Rad;
            float cosPitch = Mathf.Cos(pitch);
            return new Vector3(Mathf.Sin(yaw) * cosPitch, Mathf.Sin(pitch),
                Mathf.Cos(yaw) * cosPitch);
        }

        public static void YawPitchOf(Vector3 direction, out float yaw,
            out float pitch)
        {
            float horizontal = Mathf.Sqrt(direction.x * direction.x +
                direction.z * direction.z);
            yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            pitch = Mathf.Atan2(direction.y, horizontal) * Mathf.Rad2Deg;
        }

        /// <summary>Distance and field-of-view prescreen, before any
        /// ray is cast. Horizontal and vertical limits are checked
        /// separately, like a screen.</summary>
        public static bool InView(Vector3 eye, float aimYaw, float aimPitch,
            Vector3 point, BotConfig config)
        {
            Vector3 to = point - eye;
            float distance = to.magnitude;
            if (distance < 0.01f)
                return true;
            if (config != null && distance > config.SightRangeMetres)
                return false;
            float yaw, pitch;
            YawPitchOf(to, out yaw, out pitch);
            float halfH = (config != null ? config.HorizontalFovDegrees : 103f) * 0.5f;
            float halfV = (config != null ? config.VerticalFovDegrees : 71f) * 0.5f;
            return Mathf.Abs(Mathf.DeltaAngle(aimYaw, yaw)) <= halfH &&
                   Mathf.Abs(Mathf.DeltaAngle(aimPitch, pitch)) <= halfV;
        }

        /// <summary>FNV-1a over one event, for the determinism hash.
        /// Callers quantise floats before they reach here.</summary>
        public static uint HashEvent(uint hash, int a, int b, int c, int d)
        {
            unchecked
            {
                hash = (hash ^ (uint)a) * 16777619u;
                hash = (hash ^ (uint)b) * 16777619u;
                hash = (hash ^ (uint)c) * 16777619u;
                hash = (hash ^ (uint)d) * 16777619u;
                return hash;
            }
        }

        public const uint HashSeed = 2166136261u;
    }

    /// <summary>
    /// The player's head/body/legs as analytic volumes. The player
    /// capsule lives on the Ignore Raycast layer so their own shots
    /// can never hit it, and bolting raycastable colliders onto a
    /// CharacterController risks its movement and its knife; volumes
    /// tested in code give the same zones with neither risk. A bot
    /// shot resolves the world raycast and this test and the nearer
    /// one wins, so walls block bullets exactly as colliders would.
    ///
    /// Dimensions are HumanoidHitboxes' own - the colliders every bot
    /// and dummy wears - turned by the player's yaw and squashed by
    /// the crouch scale, so both sides of a duel are the same size.
    /// Since the shared motor the scale is ActorScale(capsule
    /// height), tick for tick through the 0.15 s transition, on both
    /// sides: a bot's Body transform and this body shrink by the same
    /// number at the same time. The boolean shapes remain for the
    /// pure simulations. Absolute heights agree too: the authored
    /// 2.00 m figure standing is 0.90 (head top the 1.8 m capsule),
    /// crouched 0.65 (1.3 m), bots, dummies and this body alike.
    /// Lean/flinch still tilt a bot's Body a few degrees; the
    /// capsule stays upright.
    /// </summary>
    public static class PlayerBody
    {
        public static float HeightScale(bool crouching, BotConfig config)
        {
            // Boolean callers have no motor: default capsule heights.
            // CrouchHeightScale stays crouch/standing (1.3/1.8).
            float standing = HumanoidHitboxes.ActorScale(0f);
            if (!crouching) return standing;
            // A null config used to silently mean "standing", which
            // made a crouching human settle as a standing body.
            float ratio = config != null ? config.CrouchHeightScale
                : 1.3f / 1.8f; // MovementConfig crouch/standing
            return standing * ratio;
        }

        public static Vector3 AimPoint(Vector3 root, bool crouching,
            BotConfig config, bool head)
        {
            return AimPoint(root, HeightScale(crouching, config), head);
        }

        public static Vector3 AimPoint(Vector3 root, float heightScale,
            bool head)
        {
            float scale = heightScale > 0f ? heightScale : 1f;
            float y = (head ? HumanoidHitboxes.HeadPosition.y
                : HumanoidHitboxes.TorsoPosition.y) * scale;
            return new Vector3(root.x, root.y + y, root.z);
        }

        /// <summary>Patch v2 part aim point at the target's current
        /// height scale (see AimTargetSelector).</summary>
        public static Vector3 AimPoint(Vector3 root, float heightScale,
            AimBodyPart part)
        {
            return AimTargetSelector.Point(root, heightScale, part);
        }

        /// <summary>Head, chest and hips, the points line of sight is
        /// sampled at. Seeing any one of them is seeing the player;
        /// a bot behind a low wall still sees a head over it.</summary>
        public static void SamplePoints(Vector3 root, bool crouching,
            BotConfig config, Vector3[] into)
        {
            SamplePoints(root, HeightScale(crouching, config), into);
        }

        public static void SamplePoints(Vector3 root, float heightScale,
            Vector3[] into)
        {
            float scale = heightScale > 0f ? heightScale : 1f;
            into[0] = new Vector3(root.x,
                root.y + HumanoidHitboxes.HeadPosition.y * scale, root.z);
            into[1] = new Vector3(root.x,
                root.y + HumanoidHitboxes.TorsoPosition.y * scale, root.z);
            into[2] = new Vector3(root.x, root.y + 0.85f * scale, root.z);
        }

        public static bool TryRaycast(Vector3 origin, Vector3 direction,
            Vector3 root, float yawDegrees, bool crouching, BotConfig config,
            out HitZone zone, out float distance)
        {
            return TryRaycast(origin, direction, root, yawDegrees,
                HeightScale(crouching, config), out zone, out distance);
        }

        public static bool TryRaycast(Vector3 origin, Vector3 direction,
            Vector3 root, float yawDegrees, float heightScale,
            out HitZone zone, out float distance)
        {
            zone = HitZone.Body;
            distance = float.MaxValue;
            // Into the player's frame: rotate by -yaw about Y.
            float yaw = -yawDegrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(yaw);
            float sin = Mathf.Sin(yaw);
            Vector3 rel = origin - root;
            Vector3 o = new Vector3(rel.x * cos + rel.z * sin, rel.y,
                -rel.x * sin + rel.z * cos);
            Vector3 d = new Vector3(direction.x * cos + direction.z * sin,
                direction.y, -direction.x * sin + direction.z * cos);
            float scale = heightScale > 0f ? heightScale : 1f;

            float t;
            if (Ellipsoid(o, d, Scaled(HumanoidHitboxes.HeadPosition, scale),
                    Scaled(HumanoidHitboxes.HeadSize, scale) * 0.5f, out t) &&
                t < distance)
            {
                distance = t;
                zone = HitZone.Head;
            }
            if (Box(o, d, Scaled(HumanoidHitboxes.TorsoPosition, scale),
                    Scaled(HumanoidHitboxes.TorsoSize, scale) * 0.5f, out t) &&
                t < distance)
            {
                distance = t;
                zone = HitZone.Body;
            }
            for (int leg = 0; leg < 2; leg++)
            {
                Vector3 at = leg == 0 ? HumanoidHitboxes.LegLPosition
                    : HumanoidHitboxes.LegRPosition;
                if (Box(o, d, Scaled(at, scale),
                        Scaled(HumanoidHitboxes.LegSize, scale) * 0.5f,
                        out t) && t < distance)
                {
                    distance = t;
                    zone = HitZone.Legs;
                }
            }
            return distance < float.MaxValue;
        }

        private static Vector3 Scaled(Vector3 v, float yScale)
        {
            return new Vector3(v.x, v.y * yScale, v.z);
        }

        private static bool Box(Vector3 o, Vector3 d, Vector3 centre,
            Vector3 half, out float t)
        {
            t = 0f;
            float near = 0f;
            float far = float.MaxValue;
            for (int axis = 0; axis < 3; axis++)
            {
                float origin = axis == 0 ? o.x : axis == 1 ? o.y : o.z;
                float dir = axis == 0 ? d.x : axis == 1 ? d.y : d.z;
                float c = axis == 0 ? centre.x : axis == 1 ? centre.y : centre.z;
                float h = axis == 0 ? half.x : axis == 1 ? half.y : half.z;
                if (Mathf.Abs(dir) < 0.000001f)
                {
                    if (origin < c - h || origin > c + h)
                        return false;
                    continue;
                }
                float t1 = (c - h - origin) / dir;
                float t2 = (c + h - origin) / dir;
                if (t1 > t2) { float swap = t1; t1 = t2; t2 = swap; }
                near = Mathf.Max(near, t1);
                far = Mathf.Min(far, t2);
                if (near > far)
                    return false;
            }
            t = near;
            return far >= 0f;
        }

        private static bool Ellipsoid(Vector3 o, Vector3 d, Vector3 centre,
            Vector3 radii, out float t)
        {
            t = 0f;
            Vector3 rel = o - centre;
            Vector3 so = new Vector3(rel.x / radii.x, rel.y / radii.y,
                rel.z / radii.z);
            Vector3 sd = new Vector3(d.x / radii.x, d.y / radii.y,
                d.z / radii.z);
            float a = Vector3.Dot(sd, sd);
            float b = 2f * Vector3.Dot(so, sd);
            float c = Vector3.Dot(so, so) - 1f;
            float disc = b * b - 4f * a * c;
            if (disc < 0f || a <= 0f)
                return false;
            float root = Mathf.Sqrt(disc);
            float t1 = (-b - root) / (2f * a);
            float t2 = (-b + root) / (2f * a);
            if (t2 < 0f)
                return false;
            t = Mathf.Max(0f, t1);
            return true;
        }
    }

    /// <summary>
    /// Where a bot is looking, turned at the preset's degrees per
    /// second and never snapped. An acquisition overshoots by a
    /// fraction of the turn and corrects as the overshoot decays,
    /// which is what makes a big flick look human instead of servoed.
    /// </summary>
    public sealed class BotAimState
    {
        private Vector2 _overshoot; // degrees, x yaw, y pitch

        public float Yaw { get; private set; }
        public float Pitch { get; private set; }

        public void Set(float yaw, float pitch)
        {
            Yaw = yaw;
            Pitch = Mathf.Clamp(pitch, -80f, 80f);
            _overshoot = Vector2.zero;
        }

        public void BeginOvershoot(float desiredYaw, float desiredPitch,
            BotSkill skill)
        {
            Vector2 error = new Vector2(Mathf.DeltaAngle(Yaw, desiredYaw),
                desiredPitch - Pitch);
            _overshoot = error * Mathf.Clamp01(skill.OvershootFraction);
            if (_overshoot.magnitude > skill.OvershootMaxDegrees)
                _overshoot = _overshoot.normalized *
                    Mathf.Max(0f, skill.OvershootMaxDegrees);
        }

        /// <summary>Turn one tick toward the desired angles (plus
        /// whatever overshoot is left). Returns the angle still
        /// between the aim and the desired point itself.</summary>
        public float Tick(float desiredYaw, float desiredPitch,
            BotSkill skill, BotConfig config, float dt)
        {
            float targetYaw = desiredYaw + _overshoot.x;
            float targetPitch = Mathf.Clamp(desiredPitch + _overshoot.y,
                -80f, 80f);
            Vector2 error = new Vector2(Mathf.DeltaAngle(Yaw, targetYaw),
                targetPitch - Pitch);
            float step = Mathf.Max(1f, skill.TurnSpeedDegrees) * dt;
            if (error.magnitude <= step)
            {
                Yaw = targetYaw;
                Pitch = targetPitch;
            }
            else
            {
                Vector2 move = error.normalized * step;
                Yaw += move.x;
                Pitch = Mathf.Clamp(Pitch + move.y, -80f, 80f);
            }
            float decay = config != null ? config.OvershootDecayPerSecond : 6f;
            _overshoot *= Mathf.Exp(-Mathf.Max(0f, decay) * dt);
            return ErrorTo(desiredYaw, desiredPitch);
        }

        public float ErrorTo(float yaw, float pitch)
        {
            float dy = Mathf.DeltaAngle(Yaw, yaw);
            float dp = pitch - Pitch;
            return Mathf.Sqrt(dy * dy + dp * dp);
        }
    }

    /// <summary>Burst lengths and pauses from BotConfig's distance
    /// bands. The weapon still decides rate, magazine and reload.</summary>
    public static class BurstPlanner
    {
        public static int PlanShots(BotConfig config, WeaponData weapon,
            float distance, SeededRandom random)
        {
            if (weapon == null || weapon.IsMelee)
                return 1;
            if (weapon.FireMode == WeaponFireMode.BoltAction)
                return 1;
            float close = config != null ? config.CloseRangeMetres : 10f;
            float mid = config != null ? config.MidRangeMetres : 25f;
            if (distance <= close)
                return Mathf.Max(1, weapon.MagazineSize); // spray it out
            if (distance > mid)
                return 1; // taps
            int lo = config != null ? config.MidBurstMinShots : 3;
            int hi = config != null ? config.MidBurstMaxShots : 5;
            if (hi < lo) hi = lo;
            int pick = random == null ? lo
                : lo + Mathf.Min(hi - lo, (int)(random.NextFloat() * (hi - lo + 1)));
            return Mathf.Max(1, pick);
        }

        public static float PauseAfter(BotConfig config, BotSkill skill,
            float distance)
        {
            float mid = config != null ? config.MidRangeMetres : 25f;
            float basePause = distance > mid
                ? (config != null ? config.TapPauseSeconds : 0.5f)
                : (config != null ? config.BurstPauseSeconds : 0.38f);
            // Disciplined bots reset and re-engage sooner; sloppy ones
            // sit in the pause. Bounded either way.
            return basePause * Mathf.Lerp(1.35f, 0.8f,
                Mathf.Clamp01(skill.BurstDiscipline));
        }
    }

    public struct BotCombatInput
    {
        public Vector3 Eye;
        public Vector3 TargetRoot;
        public bool TargetCrouching;
        public bool Visible;      // true line of sight this tick
        public bool TargetAlive;
        public bool WeaponsFree;
        public bool OwnCrouching;
        public float OwnSpeed;    // horizontal, m/s, actually measured
        // Off the ground this tick: the flat airborne error and the
        // area-uniform draw, the player's own rules. Inverted so a
        // caller that never sets it is grounded, as every pre-movement
        // caller was; the agent sets it from its motor.
        public bool OwnAirborne;
        // On a ladder or under a fire lock (KinematicMotor.CanFire
        // said no). Inverted like OwnAirborne, so a caller that never
        // sets it can fire; the agent sets it from its motor, and the
        // trigger - gun and knife both, hands on the rungs - waits.
        public bool FireBlocked;
        // The target's capsule height over standing, through the
        // crouch transition. 0 means "derive it from TargetCrouching",
        // which is what the pure simulations do.
        public float TargetHeightScale;
        // Patch v2: parts the perception snapshot saw (None = legacy
        // caller, treated as All) and the snapshot's estimated
        // target velocity for lead. Both are snapshot values, never
        // read off the live body at fire time.
        public AimPartVisibility VisibleParts;
        public Vector3 TargetVelocity;
        // Patch v2 belief pre-fire: caller (orders) already passed
        // the belief gate; this is an angle from team belief, never
        // a visible snapshot. Only honoured while not visible.
        public bool BeliefFire;
        public float BeliefYaw;
        public float BeliefPitch;
    }

    public struct BotShot
    {
        public Vector3 Origin;
        public Vector3 Direction;
        public float SpreadDegrees;
        public int BurstIndex;
        public bool Melee;
        public bool Aiming;
        /// <summary>Part this shot intended (diagnostics/tests).</summary>
        public AimBodyPart AimPart;
    }

    /// <summary>
    /// One bot's weapon and trigger, shared by the live agent and the
    /// Monte Carlo simulation so the two can never disagree about the
    /// rules. It owns reaction, tracking delay, noise, ADS, bursts,
    /// magazine, reload, bolt, equip, the movement-error state and
    /// the recoil model - the player's own SpreadModel and
    /// RecoilModel on the player's own WeaponData.
    ///
    /// Timing contract: the first tick line of sight is true starts
    /// the reaction; during it the bot neither tracks nor fires (the
    /// target is not fed to the aim early); the tick the reaction
    /// expires it may aim, and fire if the aim is already inside the
    /// threshold. A big turn therefore adds turn time on top of the
    /// reaction, honestly, instead of snapping to pass a test.
    /// </summary>
    public sealed class BotCombatState
    {
        private const int History = 192; // 1.5 s at 128 Hz

        private readonly BotAimState _aim = new BotAimState();
        private readonly RecoilModel _recoil = new RecoilModel();
        private readonly MovementErrorState _movementError =
            new MovementErrorState();
        private readonly Vector3[] _targetHistory = new Vector3[History];
        private readonly float[] _scaleHistory = new float[History];
        private readonly Vector2[] _recoilHistory = new Vector2[History];

        private BotConfig _config;
        private BotSkill _skill;
        private WeaponData _weapon;
        private SeededRandom _reactionRng;
        private SeededRandom _aimRng;
        private SeededRandom _spreadRng;
        private SeededRandom _fireRng;
        private SeededRandom _recoilRng;

        private long _tick;
        private int _historyCount;
        private bool _wasVisible;
        private int _reactionRemaining;
        private bool _overshootPending;
        private AimBodyPart _intentPart = AimBodyPart.Chest;
        private AimBodyPart _currentPart = AimBodyPart.Chest;
        private int _shotsThisAcquisition;
        private bool _counterStrafe;
        private bool _adsRolled;
        private Vector2 _noise; // degrees, x yaw, y pitch
        private float _leadError; // fraction of lead, Gaussian
        private float _noiseTimer;
        private float _equipRemaining;
        private float _reloadRemaining;
        private float _boltRemaining;
        private float _cooldown;
        private float _burstPause;
        private float _spoolSeconds; // patch v2 continuous-fire time
        private int _mechBurstShots;
        private int _burstRemaining;
        private float _scopeSettled;
        private bool _aiming;

        public WeaponData Weapon { get { return _weapon; } }
        public BotSkill Skill { get { return _skill; } }
        public float AimYaw { get { return _aim.Yaw; } }
        public float AimPitch { get { return _aim.Pitch; } }
        public int Ammo { get; private set; }
        /// <summary>Rounds behind the magazine. Only spent under a
        /// finite reserve (a match); training reloads forever and this
        /// stays at the issued number, exactly the player's policy.</summary>
        public int Reserve { get; private set; }
        public bool FiniteReserve { get; private set; }
        /// <summary>A dry gun under a finite reserve: no reload loops,
        /// the caller switches weapon or the bot stands honest.</summary>
        public bool Dry
        {
            get
            {
                return FiniteReserve && _weapon != null &&
                       !_weapon.IsMelee && Ammo <= 0 && Reserve <= 0;
            }
        }
        public bool Reloading { get { return _reloadRemaining > 0f; } }
        public bool Visible { get { return _wasVisible; } }
        public int LastReactionTicks { get; private set; }
        public int ReactionRemainingTicks { get { return _reactionRemaining; } }
        public float AimAmount { get; private set; }
        public bool CrouchWanted { get; private set; }
        public int ShotsFired { get; private set; }
        /// <summary>Intent part drawn at acquisition (patch v2);
        /// fixed for the whole engagement, never re-drawn per shot.</summary>
        public AimBodyPart IntentPart { get { return _intentPart; } }
        /// <summary>Part actually aimed at this tick after clamping
        /// the intent to the snapshot's visible mask.</summary>
        public AimBodyPart CurrentAimPart { get { return _currentPart; } }
        public int RngDraws { get; private set; }
        public float MovementError { get { return _movementError.Current; } }

        /// <summary>The shared motor's config, when the agent wires one:
        /// the accurate threshold and airborne coefficient then come
        /// from MovementLogic exactly as the player's do. Null keeps
        /// the shipped threshold, which is what the pure simulations
        /// and tests run.</summary>
        public MovementConfig MovementTuning { get; set; }

        /// <summary>The bot chose to counter-strafe this acquisition
        /// and can see the player: movement should stop it, and the
        /// trigger waits for the measured speed either way.</summary>
        public bool WantsCounterStrafe
        {
            get
            {
                return _wasVisible && _counterStrafe && _weapon != null &&
                       _weapon.Category == WeaponCategory.Primary &&
                       !_weapon.IsMelee;
            }
        }

        public void Reset(BotConfig config, BotSkill skill, WeaponData weapon,
            int masterSeed, int botIndex, float yaw, float pitch,
            bool equipTime)
        {
            _config = config;
            _skill = skill;
            _weapon = weapon;
            _reactionRng = new SeededRandom(
                BotLogic.DeriveSeed(masterSeed, botIndex, 1));
            _aimRng = new SeededRandom(
                BotLogic.DeriveSeed(masterSeed, botIndex, 2));
            _spreadRng = new SeededRandom(
                BotLogic.DeriveSeed(masterSeed, botIndex, 3));
            _fireRng = new SeededRandom(
                BotLogic.DeriveSeed(masterSeed, botIndex, 4));
            _recoilRng = new SeededRandom(
                BotLogic.DeriveSeed(masterSeed, botIndex, 5));
            _aim.Set(yaw, pitch);
            _recoil.Reset();
            _movementError.Reset();
            _tick = 0;
            _historyCount = 0;
            _wasVisible = false;
            _reactionRemaining = 0;
            _overshootPending = false;
            _noise = Vector2.zero;
            _noiseTimer = 0f;
            _reloadRemaining = 0f;
            _boltRemaining = 0f;
            _cooldown = 0f;
            _burstPause = 0f;
            _burstRemaining = 0;
            _scopeSettled = 0f;
            _aiming = false;
            AimAmount = 0f;
            CrouchWanted = false;
            ShotsFired = 0;
            RngDraws = 0;
            LastReactionTicks = 0;
            Ammo = weapon != null ? weapon.MagazineSize : 0;
            Reserve = WeaponAmmoLogic.ReserveSizeOf(weapon);
            FiniteReserve = false;
            _equipRemaining = equipTime && weapon != null
                ? weapon.EquipTime : 0f;
        }

        /// <summary>Switch weapons the slow way, equip time and all.
        /// Bots spawn with one weapon; this is the honest path if a
        /// behaviour ever changes it.</summary>
        public void Equip(WeaponData weapon)
        {
            _weapon = weapon;
            Ammo = weapon != null ? weapon.MagazineSize : 0;
            Reserve = WeaponAmmoLogic.ReserveSizeOf(weapon);
            _equipRemaining = weapon != null ? weapon.EquipTime : 0f;
            _reloadRemaining = 0f;
            _boltRemaining = 0f;
            _burstRemaining = 0;
            _aiming = false;
            AimAmount = 0f;
            _recoil.DropBurst(true);
        }

        /// <summary>A match weapon's real rounds, off its
        /// WeaponInstance: the same WeaponAmmoLogic the player's state
        /// machine runs, so a bot reload moves min(room, reserve) and
        /// an empty reserve refuses instead of looping.</summary>
        public void SetFiniteAmmo(int magazine, int reserve)
        {
            FiniteReserve = true;
            Ammo = Mathf.Clamp(magazine, 0,
                WeaponAmmoLogic.MagazineSizeOf(_weapon));
            Reserve = Mathf.Clamp(reserve, 0,
                WeaponAmmoLogic.ReserveSizeOf(_weapon));
            _reloadRemaining = 0f;
        }

        public void RequestReload()
        {
            if (_weapon == null || _weapon.IsMelee || _reloadRemaining > 0f ||
                _equipRemaining > 0f ||
                !WeaponAmmoLogic.CanReload(Ammo, Reserve,
                    _weapon.MagazineSize, FiniteReserve))
                return;
            _reloadRemaining = _weapon.ReloadTime;
            _burstRemaining = 0;
            _aiming = false;
            _recoil.DropBurst(true);
        }

        /// <summary>Turn toward a bearing while the player is not
        /// visible: a heard step, a shot taken, an angle to hold.
        /// Same turn speed, no target knowledge.</summary>
        public void LookTowards(float yaw, float pitch, float dt)
        {
            _aim.Tick(yaw, pitch, _skill, _config, dt);
        }

        public void SetAim(float yaw, float pitch)
        {
            _aim.Set(yaw, pitch);
        }

        private float Draw(SeededRandom rng)
        {
            RngDraws++;
            return rng.NextFloat();
        }

        public bool Tick(BotCombatInput input, float dt, out BotShot shot)
        {
            shot = new BotShot();
            if (_weapon == null || dt <= 0f)
                return false;
            _tick++;
            _recoil.Tick(dt);
            _movementError.Tick(_weapon, input.OwnSpeed, !input.OwnAirborne,
                input.OwnCrouching, dt, MovementTuning);
            _recoilHistory[(int)(_tick % History)] = _recoil.Offset;
            if (_equipRemaining > 0f) _equipRemaining -= dt;
            if (_boltRemaining > 0f) _boltRemaining -= dt;
            // Clamped just under zero so adding the interval on a
            // shot keeps the weapon's true rate across tick
            // boundaries, the way the player's next-shot time does.
            _cooldown = Mathf.Max(-BotLogic.TickSeconds, _cooldown - dt);
            if (_burstPause > 0f) _burstPause -= dt;
            if (_reloadRemaining > 0f)
            {
                _reloadRemaining -= dt;
                if (_reloadRemaining <= 0f)
                {
                    int magazine;
                    int reserve;
                    WeaponAmmoLogic.ReloadTransfer(Ammo, Reserve,
                        _weapon.MagazineSize, FiniteReserve,
                        out magazine, out reserve);
                    Ammo = magazine;
                    Reserve = reserve;
                }
            }

            bool visible = input.Visible && input.TargetAlive;
            if (visible)
            {
                int slot = (int)(_tick % History);
                _targetHistory[slot] = input.TargetRoot;
                _scaleHistory[slot] = input.TargetHeightScale > 0f
                    ? input.TargetHeightScale
                    : PlayerBody.HeightScale(input.TargetCrouching, _config);
                if (_historyCount < History) _historyCount++;
            }
            if (visible && !_wasVisible)
                Acquire(input);
            if (!visible && _wasVisible)
            {
                _burstRemaining = 0;
                _aiming = false;
                CrouchWanted = false;
            }
            _wasVisible = visible;
            if (!visible)
            {
                AimAmount = Mathf.MoveTowards(AimAmount, 0f,
                    dt / Mathf.Max(0.01f, _weapon.AdsTime));
                _scopeSettled = 0f;
                if (!_weapon.IsMelee && Ammo <= 0)
                    RequestReload();
                // Belief pre-fire: settled, stopped, gun ready, aim
                // actually on the belief angle. Same spread/recoil/
                // interval rules as a visible shot; no target data.
                if (!input.BeliefFire || _weapon.IsMelee ||
                    !input.WeaponsFree || input.FireBlocked ||
                    _equipRemaining > 0f || _reloadRemaining > 0f ||
                    _boltRemaining > 0f || _cooldown > 0f ||
                    _burstPause > 0f || Ammo <= 0 ||
                    input.OwnSpeed > 0.35f || input.OwnAirborne)
                    return false;
                float beliefError = _aim.Tick(input.BeliefYaw,
                    input.BeliefPitch, _skill, _config, dt);
                if (beliefError > Mathf.Max(0.5f,
                        _skill.FireThresholdDegrees * 2f))
                    return false;
                float bYaw = _aim.Yaw + _recoil.Offset.x;
                float bPitch = Mathf.Clamp(_aim.Pitch +
                    _recoil.Offset.y, -85f, 85f);
                Vector3 bForward = BotLogic.DirectionOf(bYaw, bPitch);
                float bRad = bYaw * Mathf.Deg2Rad;
                Vector3 bRight = new Vector3(Mathf.Cos(bRad), 0f,
                    -Mathf.Sin(bRad));
                Vector3 bUp = Vector3.Cross(bForward, bRight).normalized;
                SpreadBreakdown bSpread = SpreadModel.Compute(_weapon,
                    _movementError.Current, input.OwnCrouching,
                    _recoil.ShotsInBurst, AimAmount);
                bSpread.Total *= WeaponMechanisms
                    .SpoolSpreadMultiplierAt(_weapon, _spoolSeconds,
                        _aiming);
                Vector2 bOffset = SpreadModel.SampleOffset(_spreadRng,
                    _weapon, bSpread.Total,
                    _movementError.ErrorCoefficient,
                    _movementError.IsGrounded);
                if (bSpread.Total > 0f) RngDraws += 2;
                shot.Origin = input.Eye;
                shot.Direction = SpreadModel.ApplyCone(bForward, bRight,
                    bUp, bOffset);
                shot.SpreadDegrees = bSpread.Total;
                shot.BurstIndex = _recoil.ShotsInBurst;
                shot.Aiming = _aiming;
                shot.AimPart = _currentPart;
                Ammo--;
                ShotsFired++;
                _recoil.OnShot(_weapon, 1f,
                    RecoilModel.RunningVerticalRecoilScale(_weapon,
                        _movementError.SpeedRatio,
                        _movementError.IsGrounded), _recoilRng);
                float bInterval = _weapon.HasSpool
                    ? WeaponMechanisms.SpoolIntervalAt(_weapon,
                        _spoolSeconds, _aiming)
                    : SpreadModel.FireInterval(_weapon, _aiming);
                _spoolSeconds += bInterval;
                _cooldown += bInterval;
                if (_weapon.BoltTime > 0f)
                    _boltRemaining = _weapon.BoltTime;
                if (Ammo <= 0) RequestReload();
                return true;
            }
            if (_reactionRemaining > 0)
            {
                _reactionRemaining--;
                return false; // not tracking yet, by contract
            }

            // The tracked point is as old as the preset says.
            int delayTicks = Mathf.RoundToInt(
                Mathf.Max(0f, _skill.TrackingDelaySeconds) * BotLogic.TickRate);
            long sampleTick = _tick - Mathf.Min(delayTicks,
                Mathf.Max(0, _historyCount - 1));
            int sample = (int)(((sampleTick % History) + History) % History);
            Vector3 root = _targetHistory[sample];
            _currentPart = AimTargetSelector.ResolveVisible(_intentPart,
                input.VisibleParts);
            Vector3 point = PlayerBody.AimPoint(root, _scaleHistory[sample],
                _currentPart);
            // Lead: partially compensate the tracking-delay lag with
            // the snapshot's estimated velocity, scaled by LeadFactor
            // (<1) and carrying Gaussian error along the lead, so a
            // strafing target is neither perfectly led nor chased
            // purely where it was. Refreshed with the noise timer.
            float targetSpeed = input.TargetVelocity.magnitude;
            if (targetSpeed > 0.01f && _skill.LeadFactor > 0f)
            {
                Vector3 lead = input.TargetVelocity *
                    (_skill.TrackingDelaySeconds *
                     Mathf.Clamp01(_skill.LeadFactor));
                point += lead * (1f + _leadError);
            }
            float distance = Vector3.Distance(input.Eye,
                PlayerBody.AimPoint(input.TargetRoot,
                    input.TargetHeightScale > 0f ? input.TargetHeightScale
                        : PlayerBody.HeightScale(input.TargetCrouching, _config),
                    false));

            _noiseTimer -= dt;
            if (_noiseTimer <= 0f)
            {
                _noiseTimer = _config != null
                    ? _config.NoiseResampleSeconds : 0.45f;
                float baseSigma = _shotsThisAcquisition <= 0
                    ? _skill.FirstShotErrorDegrees
                    : _skill.TrackingErrorDegrees;
                float sigma = AimTargetSelector.EffectiveSigmaDegrees(
                    baseSigma, targetSpeed, distance, input.OwnSpeed);
                _noise = AimTargetSelector.GaussianDegrees(_aimRng, sigma);
                _leadError = AimTargetSelector.GaussianDegrees(_aimRng,
                    Mathf.Max(0f, _skill.LeadErrorFraction)).x;
                RngDraws += 4;
            }
            float desiredYaw, desiredPitch;
            BotLogic.YawPitchOf(point - input.Eye, out desiredYaw,
                out desiredPitch);
            desiredYaw += _noise.x;
            desiredPitch = Mathf.Clamp(desiredPitch + _noise.y, -80f, 80f);
            if (_overshootPending)
            {
                _overshootPending = false;
                _aim.BeginOvershoot(desiredYaw, desiredPitch, _skill);
            }
            float error = _aim.Tick(desiredYaw, desiredPitch, _skill,
                _config, dt);

            // The player's own rule: a sidearm bot never aims, and a
            // sidearm asset edited to Scope cannot lock its trigger
            // behind a scope settle it can never reach either.
            bool canAim = WeaponData.CanAimDownSights(_weapon);
            bool scope = canAim && _weapon.AimMode == WeaponAimMode.Scope;
            _aiming = canAim &&
                      _equipRemaining <= 0f && _reloadRemaining <= 0f &&
                      _boltRemaining <= 0f &&
                      (scope || (_adsRolled && distance >=
                          (_config != null ? _config.AdsMinDistanceMetres : 22f)));
            AimAmount = Mathf.MoveTowards(AimAmount, _aiming ? 1f : 0f,
                dt / Mathf.Max(0.01f, _weapon.AdsTime));
            _scopeSettled = AimAmount >= 1f ? _scopeSettled + dt : 0f;

            if (!input.WeaponsFree || input.FireBlocked ||
                _equipRemaining > 0f ||
                _reloadRemaining > 0f || _boltRemaining > 0f ||
                _cooldown > 0f || _burstPause > 0f)
                return false;
            if (error > Mathf.Max(0.05f, _skill.FireThresholdDegrees))
                return false;
            float speedGate = _config != null
                ? _config.CounterStrafeSpeedThreshold : 0.35f;
            if (WantsCounterStrafe && input.OwnSpeed > speedGate)
                return false; // the stop is measured, never assumed
            if (scope && (_scopeSettled < (_config != null
                    ? _config.ScopeSettleSeconds : 0.35f) ||
                    input.OwnSpeed > speedGate))
                return false; // an Operator bot scopes, settles, then fires
            if (_weapon.IsMelee)
            {
                if (distance > _weapon.Range + 0.4f)
                    return false;
                _cooldown += _weapon.FireInterval;
                ShotsFired++;
                shot.Origin = input.Eye;
                shot.Direction = BotLogic.DirectionOf(_aim.Yaw, _aim.Pitch);
                shot.Melee = true;
                shot.AimPart = _currentPart;
                AimDiagnostics.RecordAim(_currentPart);
                _shotsThisAcquisition++;
                return true;
            }
            if (Ammo <= 0)
            {
                RequestReload(); // empty and vulnerable for the reload
                return false;
            }
            if (_burstRemaining <= 0)
            {
                _burstRemaining = BurstPlanner.PlanShots(_config, _weapon,
                    distance, _fireRng);
                RngDraws++;
            }

            // Recoil really moves the shot; the bot pulls against a
            // lagged fraction of it, never all of it, never instantly.
            int lagTicks = Mathf.RoundToInt(Mathf.Max(0f,
                _skill.RecoilControlLagSeconds) * BotLogic.TickRate);
            long lagTick = Mathf.Max(0, (int)_tick - lagTicks);
            Vector2 lagged = _recoilHistory[(int)(lagTick % History)];
            Vector2 recoil = _recoil.Offset -
                lagged * Mathf.Clamp01(_skill.RecoilControlFactor);
            float yaw = _aim.Yaw + recoil.x;
            float pitch = Mathf.Clamp(_aim.Pitch + recoil.y, -85f, 85f);
            Vector3 forward = BotLogic.DirectionOf(yaw, pitch);
            float yawRad = yaw * Mathf.Deg2Rad;
            Vector3 right = new Vector3(Mathf.Cos(yawRad), 0f,
                -Mathf.Sin(yawRad));
            Vector3 up = Vector3.Cross(forward, right).normalized;
            SpreadBreakdown spread = SpreadModel.Compute(_weapon,
                _movementError.Current, input.OwnCrouching,
                _recoil.ShotsInBurst, AimAmount);
            spread.Total *= WeaponMechanisms.SpoolSpreadMultiplierAt(
                _weapon, _spoolSeconds, _aiming);
            if (_aiming && _weapon.AimMode == WeaponAimMode.Scope)
                spread.Total = Mathf.Max(0f, spread.Total +
                    WeaponMechanisms.ScopeBaseSpread(_weapon,
                        _movementError.SpeedRatio) - spread.Base);
            // The player's own draw: area-uniform while moving,
            // centre-biased once accurate, off the bot's measured speed.
            Vector2 offset = SpreadModel.SampleOffset(_spreadRng, _weapon,
                spread.Total, _movementError.ErrorCoefficient,
                _movementError.IsGrounded);
            if (spread.Total > 0f) RngDraws += 2;

            shot.Origin = input.Eye;
            shot.Direction = SpreadModel.ApplyCone(forward, right, up, offset);
            shot.SpreadDegrees = spread.Total;
            shot.BurstIndex = _recoil.ShotsInBurst;
            shot.Aiming = _aiming;
            shot.AimPart = _currentPart;
            AimDiagnostics.RecordAim(_currentPart);
            _shotsThisAcquisition++;
            // Micro-correction: after each shot the error re-centres
            // part-way toward a fresh tracking sample instead of
            // staying wrong by one offset for the whole burst.
            float micro = Mathf.Clamp01(_skill.MicroCorrectionFactor);
            if (micro > 0f)
            {
                float sigma = AimTargetSelector.EffectiveSigmaDegrees(
                    _skill.TrackingErrorDegrees, targetSpeed, distance,
                    input.OwnSpeed);
                _noise = Vector2.Lerp(_noise,
                    AimTargetSelector.GaussianDegrees(_aimRng, sigma),
                    micro);
                RngDraws += 2;
            }

            Ammo--;
            ShotsFired++;
            if (RecoilModel.HasPatternOffset(_weapon, _recoil.ShotsInBurst))
                RngDraws += 2;
            _recoil.OnShot(_weapon, Mathf.Lerp(1f,
                _weapon.AdsRecoilMultiplier, AimAmount),
                RecoilModel.RunningVerticalRecoilScale(_weapon,
                    _movementError.SpeedRatio, _movementError.IsGrounded),
                _recoilRng);
            // Patch v2: spool/burst interval for bots too; spool
            // decays when the burst pauses (reset in Acquire/lose).
            float mechInterval = SpreadModel.FireInterval(_weapon, _aiming);
            if (_weapon.HasSpool)
                mechInterval = WeaponMechanisms.SpoolIntervalAt(_weapon,
                    _spoolSeconds, _aiming);
            if (_aiming && WeaponMechanisms.BurstsWhileAiming(_weapon))
            {
                _mechBurstShots++;
                mechInterval = WeaponMechanisms.BurstDelayAfterShot(
                    _weapon, _mechBurstShots);
                if (WeaponMechanisms.BurstComplete(_weapon, _mechBurstShots))
                    _mechBurstShots = 0;
            }
            else _mechBurstShots = 0;
            _spoolSeconds += mechInterval;
            _cooldown += mechInterval;
            if (_weapon.BoltTime > 0f)
            {
                _boltRemaining = _weapon.BoltTime;
                _aiming = false;
                AimAmount = 0f;
                _scopeSettled = 0f;
            }
            _burstRemaining--;
            if (_burstRemaining <= 0)
                _burstPause = BurstPlanner.PauseAfter(_config, _skill,
                    distance);
            if (Ammo <= 0)
                RequestReload();
            return true;
        }

        private void Acquire(BotCombatInput input)
        {
            _reactionRemaining = BotLogic.ReactionTicks(
                _skill.ReactionMinSeconds, _skill.ReactionMaxSeconds,
                _reactionRng,
                _config != null ? _config.ReactionFloorSeconds
                    : BotLogic.ReactionFloorSeconds);
            RngDraws++;
            LastReactionTicks = _reactionRemaining;
            _overshootPending = true;
            // One intent draw per acquisition (patch v2). Pre-aimed
            // at head height against a slow target, the bot keeps
            // the head line it already holds instead of dropping to
            // centre-mass; the draw is still consumed so the stream
            // does not depend on the branch.
            float headRoll = Draw(_aimRng);
            float partRoll = Draw(_aimRng);
            _intentPart = AimTargetSelector.DrawIntent(_skill.HeadIntent,
                headRoll, partRoll);
            float scale = input.TargetHeightScale > 0f
                ? input.TargetHeightScale
                : PlayerBody.HeightScale(input.TargetCrouching, _config);
            Vector3 headPoint = PlayerBody.AimPoint(input.TargetRoot,
                scale, AimBodyPart.Head);
            float headYaw, headPitch;
            BotLogic.YawPitchOf(headPoint - input.Eye,
                out headYaw, out headPitch);
            // "At head height" means the pitch line is already the
            // head's (within 0.35 deg), yaw may still be travelling
            // along it; a chest pre-aim does not qualify.
            bool preAimedAtHead =
                Mathf.Abs(headPitch - _aim.Pitch) <= 0.35f &&
                Mathf.Abs(Mathf.DeltaAngle(_aim.Yaw, headYaw)) <=
                    (_config != null ? _config.PreAimAngleDegrees : 2.5f);
            bool headVisible = input.VisibleParts ==
                    AimPartVisibility.None ||
                (input.VisibleParts & AimPartVisibility.Head) != 0;
            if (preAimedAtHead && headVisible &&
                input.TargetVelocity.magnitude < 1.2f)
                _intentPart = AimBodyPart.Head;
            _currentPart = AimTargetSelector.ResolveVisible(_intentPart,
                input.VisibleParts);
            _shotsThisAcquisition = 0;
            _counterStrafe = Draw(_fireRng) <
                Mathf.Clamp01(_skill.CounterStrafeProbability);
            CrouchWanted = Draw(_fireRng) <
                Mathf.Clamp01(_skill.CrouchProbability);
            _adsRolled = Draw(_fireRng) < Mathf.Clamp01(_skill.AdsProbability);
            _noiseTimer = 0f; // fresh noise when tracking starts
            _historyCount = 1; // this tick's sample; nothing older is known
            _burstRemaining = 0;
            _burstPause = 0f;
        }
    }

    public enum PeekPhase
    {
        Hidden,
        MovingOut,
        Holding,
        Retreating
    }

    /// <summary>
    /// One peek style as phases and a target offset: hide, step out
    /// past the edge, hold, step back. Since the shared motor
    /// (2026-12-16) this class owns no trajectory at all - it is fed
    /// the bot's measured offset and speed along the peek axis and
    /// answers with where the bot should be trying to be, which the
    /// planner and motor then do honestly: the same acceleration
    /// curve, the same braking tables, the same cover to collide
    /// with and the same tagging if it is shot on the way out. A
    /// jiggle that never stops is genuinely inaccurate because the
    /// measured speed says so, not because a curve was drawn that way.
    ///
    /// A phase that cannot arrive (blocked by cover, an actor, a
    /// goal inside geometry) times out into the next one instead of
    /// pushing at a wall forever.
    /// </summary>
    public sealed class PeekCycle
    {
        /// <summary>Longest one leg may take before it is given up on.
        /// The widest peek at run speed is well under a second.</summary>
        public const float LegTimeoutSeconds = 2.5f;
        /// <summary>Arrived: this close to the target offset, metres,
        /// and no faster than this along the axis, m/s. The motor's
        /// exact stop lands inside both; the speed term is what stops
        /// a bot counting a fast pass through the point as a plant.</summary>
        public const float ArriveMetres = 0.09f;
        public const float ArriveSpeed = 0.8f;

        private PeekTuning _tuning;
        private SeededRandom _rng;
        private float _timer;
        private float _legElapsed;

        public PeekPhase Phase { get; private set; }
        /// <summary>Metres out the bot should be trying for now.</summary>
        public float TargetOffset { get; private set; }
        public bool JustExposed { get; private set; }
        public int Tries { get; private set; }

        public void Reset(PeekTuning tuning, int seed)
        {
            _tuning = tuning ?? new PeekTuning();
            _rng = new SeededRandom(seed);
            Phase = PeekPhase.Hidden;
            TargetOffset = 0f;
            Tries = 0;
            _legElapsed = 0f;
            _timer = Roll(_tuning.HideMinSeconds, _tuning.HideMaxSeconds);
        }

        private float Roll(float lo, float hi)
        {
            return lo + _rng.NextFloat() * Mathf.Max(0f, hi - lo);
        }

        private bool Arrived(float offset, float speedAlongAxis)
        {
            return Mathf.Abs(offset - TargetOffset) <= ArriveMetres &&
                Mathf.Abs(speedAlongAxis) <= ArriveSpeed;
        }

        /// <summary>One tick, given where the motor really is.</summary>
        public void Tick(float dt, float actualOffset, float speedAlongAxis)
        {
            JustExposed = false;
            if (dt <= 0f)
                return;
            switch (Phase)
            {
                case PeekPhase.Hidden:
                    TargetOffset = 0f;
                    _timer -= dt;
                    if (_timer <= 0f)
                    {
                        Tries++;
                        TargetOffset = Mathf.Max(0.2f, _tuning.ExposeMetres +
                            (_rng.NextFloat() * 2f - 1f) *
                            _tuning.PositionJitterMetres);
                        Phase = PeekPhase.MovingOut;
                        _legElapsed = 0f;
                        JustExposed = true;
                    }
                    break;
                case PeekPhase.MovingOut:
                    _legElapsed += dt;
                    if (Arrived(actualOffset, speedAlongAxis) ||
                        _legElapsed >= LegTimeoutSeconds)
                    {
                        Phase = PeekPhase.Holding;
                        _timer = Roll(_tuning.HoldMinSeconds,
                            _tuning.HoldMaxSeconds);
                    }
                    break;
                case PeekPhase.Holding:
                    _timer -= dt;
                    if (_timer <= 0f)
                    {
                        Phase = PeekPhase.Retreating;
                        TargetOffset = 0f;
                        _legElapsed = 0f;
                    }
                    break;
                default:
                    _legElapsed += dt;
                    if (Arrived(actualOffset, speedAlongAxis) ||
                        _legElapsed >= LegTimeoutSeconds)
                    {
                        Phase = PeekPhase.Hidden;
                        _timer = Roll(_tuning.HideMinSeconds,
                            _tuning.HideMaxSeconds);
                    }
                    break;
            }
        }
    }

    /// <summary>
    /// An explicit waypoint graph for long moves and cover, walked at
    /// the bot's own kinematic speed. This is not NavMesh and does
    /// not pretend to be: the arenas are procedural and known, so the
    /// nodes are placed where the cover is and breadth-first search
    /// over a few dozen nodes is plenty. Preallocated; a search
    /// allocates nothing.
    /// </summary>
    public sealed class WaypointGraph
    {
        public const int MaxNodes = 64;

        private readonly Vector3[] _nodes;
        private readonly int[][] _edges;
        private readonly int[] _cameFrom = new int[MaxNodes];
        private readonly int[] _queue = new int[MaxNodes];

        public int Count { get { return _nodes.Length; } }
        public Vector3 Node(int index) { return _nodes[index]; }

        public WaypointGraph(Vector3[] nodes, int[][] edges)
        {
            _nodes = nodes ?? new Vector3[0];
            _edges = edges ?? new int[0][];
        }

        public int Nearest(Vector3 point)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _nodes.Length; i++)
            {
                float d = (_nodes[i] - point).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>Breadth-first path into a caller-owned buffer.
        /// Returns the node count, 0 when there is no route.</summary>
        public int FindPath(int start, int goal, int[] into)
        {
            if (start < 0 || goal < 0 || start >= _nodes.Length ||
                goal >= _nodes.Length || into == null || into.Length == 0)
                return 0;
            for (int i = 0; i < _nodes.Length && i < MaxNodes; i++)
                _cameFrom[i] = -2;
            int head = 0;
            int tail = 0;
            _queue[tail++] = start;
            _cameFrom[start] = -1;
            while (head < tail)
            {
                int node = _queue[head++];
                if (node == goal)
                    break;
                int[] edges = node < _edges.Length ? _edges[node] : null;
                if (edges == null)
                    continue;
                for (int i = 0; i < edges.Length; i++)
                {
                    int next = edges[i];
                    if (next < 0 || next >= _nodes.Length ||
                        _cameFrom[next] != -2)
                        continue;
                    _cameFrom[next] = node;
                    if (tail < MaxNodes)
                        _queue[tail++] = next;
                }
            }
            if (_cameFrom[goal] == -2)
                return 0;
            int length = 0;
            for (int node = goal; node >= 0; node = _cameFrom[node])
                length++;
            if (length > into.Length)
                return 0;
            int at = length;
            for (int node = goal; node >= 0; node = _cameFrom[node])
                into[--at] = node;
            return length;
        }
    }

    public struct BotSimResult
    {
        public int Trials;
        public int Shots;
        public int Hits;
        public int HeadHits;
        public int Kills;
        public int RngDraws;
        public float MeanKillSeconds; // unkilled trials count the cap
        public uint Hash;

        public float HitProbability
        {
            get { return Shots > 0 ? Hits / (float)Shots : 0f; }
        }
    }

    /// <summary>
    /// The fixed-seed Monte Carlo the difficulty ladder is judged by:
    /// the real BotCombatState, the real WeaponData, spread, recoil
    /// and damage, against the analytic player body. Scenario, stated
    /// plainly: a stationary standing player, a bot crossing at the
    /// weapon's run speed that sees them 10 degrees off its aim and
    /// either counter-strafes (the preset's chance) or keeps moving,
    /// no armour, 100 health, a time cap unkilled trials are charged.
    /// It measures the presets against each other, not a human.
    /// The counter-strafe is MovementLogic's own ground velocity
    /// against a reverse wish - the tables the live motor runs, not
    /// a scalar brake that could drift from them. No geometry here,
    /// so this is the motor's maths, never its collision.
    /// </summary>
    public static class BotSimulation
    {
        public const float InitialErrorDegrees = 10f;

        private static MovementConfig _defaultMovement;

        /// <summary>The shipped movement numbers for a caller that
        /// carries no config (tests, the cloud mirror's counterpart).
        /// One cached instance; a live game passes its own asset.</summary>
        public static MovementConfig DefaultMovement()
        {
            if (_defaultMovement == null)
            {
                _defaultMovement =
                    ScriptableObject.CreateInstance<MovementConfig>();
                _defaultMovement.EnsureDefaults();
            }
            return _defaultMovement;
        }

        public static BotSimResult Run(BotConfig config, BotSkill skill,
            WeaponData weapon, int masterSeed, int trials, float distance,
            float capSeconds)
        {
            return Run(config, skill, weapon, masterSeed, trials, distance,
                capSeconds, DefaultMovement());
        }

        public static BotSimResult Run(BotConfig config, BotSkill skill,
            WeaponData weapon, int masterSeed, int trials, float distance,
            float capSeconds, MovementConfig movement)
        {
            if (movement == null)
                movement = DefaultMovement();
            BotSimResult result = new BotSimResult();
            result.Trials = trials;
            result.Hash = BotLogic.HashSeed;
            float killTotal = 0f;
            int maxTicks = Mathf.RoundToInt(capSeconds * BotLogic.TickRate);
            BotCombatState combat = new BotCombatState();
            for (int trial = 0; trial < trials; trial++)
            {
                // Player at +Z facing the bot; the bot's aim starts
                // InitialErrorDegrees off the chest.
                Vector3 root = new Vector3(0f, 0f, distance);
                Vector3 eye = new Vector3(0f,
                    config != null ? config.EyeHeight : 1.62f, 0f);
                float yaw, pitch;
                BotLogic.YawPitchOf(PlayerBody.AimPoint(root, false, config,
                    false) - eye, out yaw, out pitch);
                combat.Reset(config, skill, weapon, masterSeed, trial,
                    yaw + InitialErrorDegrees, pitch, false);
                combat.MovementTuning = movement;
                Vector3 velocity = Vector3.right * weapon.RunSpeed;
                float health = 100f;
                int killTick = -1;
                for (int tick = 0; tick < maxTicks; tick++)
                {
                    if (combat.WantsCounterStrafe)
                    {
                        DecelerationTier tier;
                        DecelerationMode mode;
                        velocity = MovementLogic.GroundVelocity(velocity,
                            BotSteering.StopWish(velocity, true),
                            weapon.RunSpeed, weapon.RunSpeed, false,
                            BotLogic.TickSeconds, movement, out tier,
                            out mode);
                    }
                    float speed = velocity.magnitude;
                    bool crouch = combat.CrouchWanted && speed < 0.35f;
                    BotCombatInput input = new BotCombatInput
                    {
                        Eye = new Vector3(0f, crouch && config != null
                            ? config.CrouchEyeHeight : eye.y, 0f),
                        TargetRoot = root,
                        Visible = true,
                        TargetAlive = health > 0f,
                        WeaponsFree = true,
                        OwnCrouching = crouch,
                        OwnSpeed = speed
                    };
                    BotShot shot;
                    if (!combat.Tick(input, BotLogic.TickSeconds, out shot))
                        continue;
                    result.Shots++;
                    HitZone zone;
                    float hitDistance;
                    int damage = 0;
                    int zoneCode = -1;
                    if (PlayerBody.TryRaycast(shot.Origin, shot.Direction,
                            root, 180f, false, config, out zone,
                            out hitDistance) &&
                        hitDistance <= weapon.Range)
                    {
                        damage = DamageCalculator.GetDamage(weapon, zone,
                            hitDistance);
                        zoneCode = (int)zone;
                        result.Hits++;
                        if (zone == HitZone.Head) result.HeadHits++;
                        AimDiagnostics.RecordHit(zone);
                        health -= damage;
                    }
                    else
                    {
                        AimDiagnostics.RecordMiss(AimMissReason
                            .AimOrSpreadError);
                    }
                    result.Hash = BotLogic.HashEvent(result.Hash, trial,
                        tick, zoneCode + 1, damage * 64 +
                        Mathf.RoundToInt(shot.SpreadDegrees * 100f));
                    if (health <= 0f)
                    {
                        killTick = tick;
                        result.Kills++;
                        break;
                    }
                }
                result.RngDraws += combat.RngDraws;
                killTotal += killTick >= 0
                    ? (killTick + 1) * BotLogic.TickSeconds : capSeconds;
            }
            result.MeanKillSeconds = trials > 0 ? killTotal / trials : 0f;
            return result;
        }

        /// <summary>
        /// Ticks from first line of sight to the first shot for a bot
        /// standing still with its aim already on the chest, plus the
        /// reaction it rolled. The reaction is in the preset's
        /// interval by construction; the shot can trail it by the
        /// tick or two the aim needs to settle inside the threshold
        /// against its own noise, which the tests state rather than
        /// hide.
        /// </summary>
        public static int FirstShotTicks(BotConfig config, BotSkill skill,
            WeaponData weapon, int masterSeed, int botIndex, float distance,
            out int reactionTicks)
        {
            Vector3 root = new Vector3(0f, 0f, distance);
            Vector3 eye = new Vector3(0f,
                config != null ? config.EyeHeight : 1.62f, 0f);
            float yaw, pitch;
            BotLogic.YawPitchOf(PlayerBody.AimPoint(root, false, config,
                false) - eye, out yaw, out pitch);
            BotCombatState combat = new BotCombatState();
            combat.Reset(config, skill, weapon, masterSeed, botIndex, yaw,
                pitch, false);
            reactionTicks = 0;
            for (int tick = 0; tick < BotLogic.TickRate * 4; tick++)
            {
                BotCombatInput input = new BotCombatInput
                {
                    Eye = eye,
                    TargetRoot = root,
                    Visible = true,
                    TargetAlive = true,
                    WeaponsFree = true,
                    OwnSpeed = 0f
                };
                BotShot shot;
                bool fired = combat.Tick(input, BotLogic.TickSeconds,
                    out shot);
                reactionTicks = combat.LastReactionTicks;
                if (fired)
                    return tick;
            }
            return -1;
        }
    }
}
