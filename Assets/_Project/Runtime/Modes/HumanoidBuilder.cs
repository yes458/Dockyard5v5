using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// The head / body / leg colliders every humanoid has worn since stage
    /// 2, in one place and unchanged to the centimetre. The modelling below
    /// is fitted inside these numbers, never the other way round: a nicer
    /// bot must not move a headshot, widen a torso or change what a flick
    /// learned last week does today. Dummies and armed bots share them, so
    /// the damage model still cannot tell which it hit. The one addition
    /// since is the arms, which were modelled outside the torso box and
    /// could be shot through: they are body zone, like chest and stomach,
    /// and they are the exception that proves the rule above - their
    /// capsules are fitted to the limbs as modelled, joints and radii
    /// shared with the builder below, because an arm collider anywhere
    /// else would be shooting air again.
    ///
    /// Facing +Z, feet at the root's origin, AUTHORED 2.00 m to the top
    /// of the head sphere - but no actor wears it at that height since
    /// the shared motor (2026-12-16): the specification's capsule is
    /// 1.8 m standing / 1.3 m crouched and capsule, eye and hitboxes
    /// must agree, so every body (bot mesh+colliders, dummy, and the
    /// player's analytic volumes) is Y-scaled by ActorScale(capsule
    /// height): 0.90 standing (head centre 1.638, top exactly 1.8),
    /// 0.65 crouched (top exactly 1.3), widths unchanged. That is a
    /// deliberate retune of head height from the old 2.00 m training
    /// figure to the specified capsule, stated in the README, not a
    /// silent one. That head is wider than a real one (0.34 m) because it is a
    /// training target, so the helmet and ear defenders below are modelled
    /// out to meet it rather than leaving the player shooting air.
    /// </summary>
    public static class HumanoidHitboxes
    {
        /// <summary>Height the numbers below were authored at.</summary>
        public const float AuthoredHeight = 2.0f;
        /// <summary>MovementConfig's standing capsule, for bodies
        /// built without a motor (dummies pass the live config's).</summary>
        public const float DefaultActorHeight = 1.8f;
        /// <summary>Y scale that puts the authored head top exactly
        /// on a capsule of this height.</summary>
        public static float ActorScale(float capsuleHeight)
        {
            return (capsuleHeight > 0f ? capsuleHeight
                : DefaultActorHeight) / AuthoredHeight;
        }

        public static readonly Vector3 LegLPosition = new Vector3(-0.13f, 0.45f, 0f);
        public static readonly Vector3 LegRPosition = new Vector3(0.13f, 0.45f, 0f);
        public static readonly Vector3 LegSize = new Vector3(0.18f, 0.9f, 0.24f);
        public static readonly Vector3 TorsoPosition = new Vector3(0f, 1.26f, 0f);
        public static readonly Vector3 TorsoSize = new Vector3(0.56f, 0.72f, 0.3f);
        public static readonly Vector3 HeadPosition = new Vector3(0f, 1.82f, 0f);
        /// <summary>The head sphere's diameters, as the old primitive's
        /// scale: a SphereCollider of radius 0.5 on this scale.</summary>
        public static readonly Vector3 HeadSize = new Vector3(0.34f, 0.36f, 0.34f);
        /// <summary>Where the bot's tracers have always left from.</summary>
        public static readonly Vector3 BotMuzzle = new Vector3(0.14f, 1.45f, 0.94f);

        // The arms, as joints: the builder models its sleeves between
        // exactly these points and the colliders are capsules on the same
        // segments, so what is drawn is what is hit. The dummy's are one
        // arm, mirrored; the bot holds a rifle, so its two differ and its
        // forearms stand in front of the torso, where a shot through one
        // is a body hit either way. Nothing here reaches the head: the
        // highest point of any arm capsule, end cap included, is 1.612 m,
        // under a head sphere that starts at 1.64 m. The rifle itself
        // stays visual.
        public static readonly Vector3 DummyShoulder = new Vector3(0.26f, 1.54f, 0f);
        public static readonly Vector3 DummyElbow = new Vector3(0.325f, 1.26f, 0.01f);
        public static readonly Vector3 DummyWrist = new Vector3(0.305f, 1.00f, 0.045f);
        public static readonly Vector3 BotShoulderR = new Vector3(0.26f, 1.54f, 0f);
        public static readonly Vector3 BotElbowR = new Vector3(0.36f, 1.30f, 0.06f);
        public static readonly Vector3 BotWristR = new Vector3(0.175f, 1.33f, 0.24f);
        public static readonly Vector3 BotShoulderL = new Vector3(-0.26f, 1.54f, 0f);
        public static readonly Vector3 BotElbowL = new Vector3(-0.31f, 1.25f, 0.16f);
        public static readonly Vector3 BotWristL = new Vector3(0.10f, 1.385f, 0.55f);
        /// <summary>The modelled sleeve's mean radius, upper arm and
        /// forearm (0.082 to 0.064, then 0.060 to 0.047): a capsule cannot
        /// taper, so it wears the average rather than the shoulder.</summary>
        public const float UpperArmRadius = 0.072f;
        public const float ForearmRadius = 0.054f;

        /// <summary>The dummy's other arm.</summary>
        public static Vector3 Mirrored(Vector3 point, float side)
        {
            return new Vector3(point.x * side, point.y, point.z);
        }
    }

    /// <summary>
    /// People, modelled: boots, shins, thighs, pelvis, belt, a torso that
    /// narrows at the waist, shoulders, upper arms, forearms, gloves, neck
    /// and head, in camouflage, nylon, skin and matte polymer instead of
    /// one flat colour. The armed bot adds a plate carrier with pouches,
    /// knee pads, a helmet with rails and goggles, and a rifle held in
    /// both hands; the plain target is the same person in a rust-red jacket,
    /// cap and ear defenders, arms down, on a steel carrier plate.
    ///
    /// Colour is a training decision before it is an art one. The bot is
    /// charcoal slate against pale gravel and a concrete backstop, with
    /// red shoulder patches and a cyan visor - "that one shoots back" still
    /// reads at a glance, and nothing on either of them is the green of
    /// the grass or the brown of the berm behind them.
    ///
    /// Everything is merged one mesh per material (see MeshBuilder), so
    /// sixty parts cost about eight renderers, and the red outline is a
    /// second, slightly grown set of the same main volumes.
    /// </summary>
    public static class HumanoidBuilder
    {
        /// <summary>Parts in the last bot / dummy built. For validation:
        /// building with an empty ArenaMaterials merges everything into one
        /// builder and still counts the parts honestly.</summary>
        public static int LastBotPartCount { get; private set; }
        public static int LastDummyPartCount { get; private set; }
        public static int LastBotTriangleCount { get; private set; }
        public static int LastDummyTriangleCount { get; private set; }

        private const int LimbSegments = 10;

        public static MeshSet Bot(ArenaMaterials m, out MeshBuilder outline)
        {
            MeshSet set = new MeshSet();
            Body body = new Body(set, m, true);
            body.Build();
            outline = body.Outline();
            LastBotPartCount = set.PartCount;
            LastBotTriangleCount = set.TriangleCount;
            return set;
        }

        public static MeshSet Dummy(ArenaMaterials m, out MeshBuilder outline)
        {
            MeshSet set = new MeshSet();
            Body body = new Body(set, m, false);
            body.Build();
            outline = body.Outline();
            LastDummyPartCount = set.PartCount;
            LastDummyTriangleCount = set.TriangleCount;
            return set;
        }

        /// <summary>The steel plate a plain target stands on, built apart
        /// from the body so TargetHealth neither flashes it nor hides it:
        /// a shot-down target leaves its carrier on the gravel, as the old
        /// base disc did.</summary>
        public static MeshSet Carrier(ArenaMaterials m)
        {
            MeshSet set = new MeshSet();
            MeshBuilder steel = Surfaces.Steel(set, m);
            steel.TaperedBox(new Vector3(0f, 0.012f, 0f),
                new Vector2(0.86f, 0.62f), new Vector2(0.78f, 0.54f), 0.025f);
            steel.Box(new Vector3(0f, 0.032f, 0.20f), new Vector3(0.70f, 0.018f, 0.05f));
            steel.Box(new Vector3(0f, 0.032f, -0.20f), new Vector3(0.70f, 0.018f, 0.05f));
            set.For(m.HardGear, SurfaceScale.Polymer)
                .Box(new Vector3(0f, 0.065f, -0.24f), new Vector3(0.30f, 0.09f, 0.12f));
            set.For(m.TargetBody, SurfaceScale.Fabric)
                .Box(new Vector3(0f, 0.035f, 0.30f), new Vector3(0.50f, 0.035f, 0.02f));
            return set;
        }

        /// <summary>One person under construction, so the materials and the
        /// armed/plain choice are said once instead of on every line.</summary>
        private sealed class Body
        {
            private readonly bool _armed;
            private readonly MeshBuilder _uniform;   // camouflage, or the red jacket
            private readonly MeshBuilder _trousers;
            private readonly MeshBuilder _nylon;     // carrier, pouches, gloves
            private readonly MeshBuilder _skin;
            private readonly MeshBuilder _polymer;   // helmet, boots, knee pads
            private readonly MeshBuilder _steel;
            private readonly MeshBuilder _patch;     // red identification
            private readonly MeshBuilder _pale;      // cap, target number plate
            private readonly MeshBuilder _glow;

            public Body(MeshSet set, ArenaMaterials m, bool armed)
            {
                _armed = armed;
                _uniform = set.For(armed ? m.BotBody : m.TargetBody,
                    armed ? SurfaceScale.Uniform : SurfaceScale.Fabric);
                _trousers = set.For(armed ? m.BotBody : m.Vest,
                    armed ? SurfaceScale.Uniform : SurfaceScale.Fabric);
                _nylon = set.For(m.Vest, SurfaceScale.Fabric);
                _skin = set.For(m.Skin, SurfaceScale.Skin);
                _polymer = set.For(m.HardGear, SurfaceScale.Polymer);
                _steel = set.For(m.Steel, SurfaceScale.Steel);
                _patch = set.For(m.TargetBody, SurfaceScale.Fabric);
                _pale = set.For(m.TargetHead, SurfaceScale.Fabric);
                _glow = set.For(m.BotGlow, 1f);
            }

            public void Build()
            {
                Leg(-1f);
                Leg(1f);
                Pelvis();
                Torso();
                if (_armed)
                {
                    PlateCarrier();
                    ArmsOnRifle();
                    // The gun is a static Blender low model on
                    // BotWeaponMount now, per weapon; the old merged
                    // carbine below is kept only as a regression reference
                    // and is not built.
                    HelmetedHead();
                }
                else
                {
                    ArmsDown();
                    CappedHead();
                }
            }

            // ---- Legs and boots -------------------------------------------

            private void Leg(float side)
            {
                Vector3 hip = new Vector3(0.115f * side, 0.98f, 0f);
                Vector3 knee = new Vector3(0.14f * side, 0.53f, 0.015f);
                Vector3 ankle = new Vector3(0.15f * side, 0.15f, -0.01f);
                _trousers.Cylinder(hip, knee, 0.10f, 0.079f, LimbSegments);
                _trousers.Cylinder(knee, ankle, 0.073f, 0.057f, LimbSegments);
                // Cargo pocket on the outside of the thigh, and the cuff
                // gathered over the boot.
                _trousers.Box(new Vector3(0.205f * side, 0.76f, 0.01f),
                    new Vector3(0.045f, 0.17f, 0.15f));
                _trousers.Cylinder(new Vector3(0.15f * side, 0.24f, -0.008f), ankle,
                    0.066f, 0.062f, LimbSegments);
                if (_armed)
                {
                    _polymer.Ellipsoid(new Vector3(0.14f * side, 0.53f, 0.07f),
                        new Vector3(0.078f, 0.095f, 0.05f), 10, 7);
                    _nylon.Box(new Vector3(0.14f * side, 0.44f, 0.01f),
                        new Vector3(0.15f, 0.035f, 0.15f));
                }

                // Boot: shaft, foot, toe and a sole that is its own thing.
                // The toe stops near the leg collider's front face, so a
                // shot at a boot is a shot at the leg.
                _polymer.Cylinder(new Vector3(0.15f * side, 0.22f, -0.01f),
                    new Vector3(0.15f * side, 0.08f, -0.01f), 0.064f, 0.06f, LimbSegments);
                _polymer.TaperedBox(new Vector3(0.15f * side, 0.07f, 0.03f),
                    new Vector2(0.115f, 0.27f), new Vector2(0.10f, 0.22f), 0.085f);
                _polymer.Ellipsoid(new Vector3(0.15f * side, 0.055f, 0.145f),
                    new Vector3(0.056f, 0.045f, 0.055f), 10, 6);
                _nylon.Box(new Vector3(0.15f * side, 0.018f, 0.035f),
                    new Vector3(0.12f, 0.036f, 0.29f));
            }

            private void Pelvis()
            {
                _trousers.TaperedBox(new Vector3(0f, 0.975f, 0f),
                    new Vector2(0.335f, 0.215f), new Vector2(0.365f, 0.23f), 0.19f);
                _nylon.Box(new Vector3(0f, 1.075f, 0f), new Vector3(0.38f, 0.06f, 0.245f));
                _steel.Box(new Vector3(0f, 1.075f, 0.128f), new Vector3(0.07f, 0.045f, 0.015f));
                if (!_armed)
                    return;
                // Holster on the right thigh, dump pouch and a spare
                // magazine on the belt: the clutter that says equipped.
                _polymer.TaperedBox(new Vector3(0.235f, 0.83f, 0.02f),
                    new Vector2(0.055f, 0.11f), new Vector2(0.065f, 0.13f), 0.21f);
                _nylon.Box(new Vector3(-0.215f, 0.99f, -0.05f),
                    new Vector3(0.07f, 0.18f, 0.16f));
                _nylon.Box(new Vector3(-0.13f, 1.06f, 0.135f),
                    new Vector3(0.06f, 0.13f, 0.05f));
            }

            // ---- Torso --------------------------------------------------------

            private void Torso()
            {
                // Waist, chest, shoulder line. The collider is a 0.56 m box
                // to 1.62 m; the shoulders and sleeves are what fill it.
                _uniform.TaperedBox(new Vector3(0f, 1.305f, 0f),
                    new Vector2(0.385f, 0.23f), new Vector2(0.465f, 0.265f), 0.47f);
                _uniform.TaperedBox(new Vector3(0f, 1.575f, 0f),
                    new Vector2(0.465f, 0.26f), new Vector2(0.35f, 0.20f), 0.09f);
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    _uniform.Ellipsoid(new Vector3(0.235f * side, 1.555f, 0f),
                        new Vector3(0.098f, 0.08f, 0.10f), 12, 8);
                }
                _uniform.Cylinder(new Vector3(0f, 1.59f, 0f), new Vector3(0f, 1.68f, 0f),
                    0.09f, 0.082f, 12);
                if (_armed)
                    return;
                // The plain target's jacket: zip, chest pockets and a pale
                // number plate where a carrier would be.
                _nylon.Box(new Vector3(0f, 1.32f, 0.13f), new Vector3(0.025f, 0.44f, 0.02f));
                _uniform.Box(new Vector3(-0.12f, 1.42f, 0.128f),
                    new Vector3(0.11f, 0.12f, 0.03f));
                _uniform.Box(new Vector3(0.12f, 1.42f, 0.128f),
                    new Vector3(0.11f, 0.12f, 0.03f));
                _pale.Box(new Vector3(0f, 1.20f, 0.132f), new Vector3(0.17f, 0.13f, 0.018f));
                _patch.Box(new Vector3(0f, 1.20f, 0.144f), new Vector3(0.05f, 0.09f, 0.008f));
            }

            private void PlateCarrier()
            {
                _nylon.TaperedBox(new Vector3(0f, 1.34f, 0.148f),
                    new Vector2(0.365f, 0.075f), new Vector2(0.33f, 0.07f), 0.43f);
                _nylon.TaperedBox(new Vector3(0f, 1.34f, -0.148f),
                    new Vector2(0.365f, 0.075f), new Vector2(0.33f, 0.07f), 0.43f);
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    _nylon.Box(new Vector3(0.205f * side, 1.27f, 0f),
                        new Vector3(0.05f, 0.20f, 0.24f));
                    _nylon.Box(new Vector3(0.13f * side, 1.60f, 0f),
                        new Vector3(0.095f, 0.045f, 0.31f),
                        Quaternion.Euler(0f, 0f, -6f * side));
                }
                // Three magazine pouches with flaps, an admin pouch above
                // them, a radio and its aerial.
                for (int i = -1; i <= 1; i++)
                {
                    _nylon.TaperedBox(new Vector3(0.115f * i, 1.225f, 0.205f),
                        new Vector2(0.095f, 0.055f), new Vector2(0.10f, 0.06f), 0.175f);
                    _nylon.Box(new Vector3(0.115f * i, 1.315f, 0.21f),
                        new Vector3(0.10f, 0.03f, 0.065f));
                }
                _nylon.Box(new Vector3(0.07f, 1.45f, 0.195f),
                    new Vector3(0.17f, 0.11f, 0.045f));
                _patch.Box(new Vector3(0.07f, 1.475f, 0.222f),
                    new Vector3(0.11f, 0.035f, 0.008f));
                _polymer.Box(new Vector3(-0.145f, 1.44f, 0.19f),
                    new Vector3(0.07f, 0.14f, 0.05f));
                _polymer.Cylinder(new Vector3(-0.17f, 1.50f, 0.19f),
                    new Vector3(-0.185f, 1.86f, 0.16f), 0.006f, 0.003f, 5);
                // Hydration pack behind, and a small cyan marker light on
                // the shoulder - the old glowing chest core, grown up.
                _nylon.TaperedBox(new Vector3(0f, 1.36f, -0.215f),
                    new Vector2(0.24f, 0.07f), new Vector2(0.20f, 0.06f), 0.36f);
                _glow.Box(new Vector3(-0.13f, 1.64f, -0.06f),
                    new Vector3(0.045f, 0.02f, 0.07f));
            }

            // ---- Arms ------------------------------------------------------------

            private void Arm(Vector3 shoulder, Vector3 elbow, Vector3 wrist,
                bool glove, float side)
            {
                _uniform.Cylinder(shoulder, elbow, 0.082f, 0.064f, LimbSegments);
                _uniform.Cylinder(elbow, wrist, 0.06f, 0.047f, LimbSegments);
                _uniform.Ellipsoid(elbow, new Vector3(0.066f, 0.066f, 0.066f), 10, 7);
                if (_armed)
                {
                    // Red patch on the upper arm, facing out.
                    Vector3 patch = Vector3.Lerp(shoulder, elbow, 0.35f) +
                        new Vector3(0.075f * side, 0.01f, 0f);
                    _patch.Box(patch, new Vector3(0.02f, 0.09f, 0.11f));
                }
                MeshBuilder hand = glove ? _nylon : _skin;
                hand.Ellipsoid(wrist, new Vector3(0.045f, 0.055f, 0.05f), 9, 6);
            }

            private void ArmsDown()
            {
                // The hitboxes' joints, so the sleeve and its capsule are
                // the same arm (see HumanoidHitboxes).
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    Arm(HumanoidHitboxes.Mirrored(HumanoidHitboxes.DummyShoulder, side),
                        HumanoidHitboxes.Mirrored(HumanoidHitboxes.DummyElbow, side),
                        HumanoidHitboxes.Mirrored(HumanoidHitboxes.DummyWrist, side),
                        false, side);
                }
            }

            private void ArmsOnRifle()
            {
                // Right hand on the grip, left arm across to the handguard.
                // The rifle sits at x 0.14 because its muzzle always has.
                Arm(HumanoidHitboxes.BotShoulderR, HumanoidHitboxes.BotElbowR,
                    HumanoidHitboxes.BotWristR, true, 1f);
                Arm(HumanoidHitboxes.BotShoulderL, HumanoidHitboxes.BotElbowL,
                    HumanoidHitboxes.BotWristL, true, -1f);
            }

            private void Rifle()
            {
                // An original carbine, modelled the way the viewmodels are:
                // receiver, handguard, stock, magazine, optic, suppressor.
                // Visual only, as it always was - a rim or a collider on a
                // gun reads as a bigger gun.
                const float x = 0.14f;
                _polymer.Box(new Vector3(x, 1.44f, 0.30f), new Vector3(0.055f, 0.10f, 0.34f));
                _polymer.Box(new Vector3(x, 1.505f, 0.36f), new Vector3(0.035f, 0.025f, 0.52f));
                _polymer.Cylinder(new Vector3(x, 1.44f, 0.44f), new Vector3(x, 1.44f, 0.68f),
                    0.042f, 0.040f, 10);
                _steel.Cylinder(new Vector3(x, 1.45f, 0.68f), new Vector3(x, 1.45f, 0.80f),
                    0.013f, 0.013f, 8);
                _polymer.Cylinder(new Vector3(x, 1.45f, 0.78f), new Vector3(x, 1.45f, 0.93f),
                    0.030f, 0.030f, 10);
                _polymer.TaperedBox(new Vector3(x, 1.42f, 0.02f),
                    new Vector2(0.045f, 0.20f), new Vector2(0.04f, 0.16f), 0.11f,
                    Quaternion.Euler(-6f, 0f, 0f));
                _polymer.Box(new Vector3(x, 1.31f, 0.36f), new Vector3(0.04f, 0.17f, 0.075f),
                    Quaternion.Euler(14f, 0f, 0f));
                _polymer.Box(new Vector3(x, 1.335f, 0.20f), new Vector3(0.038f, 0.12f, 0.055f),
                    Quaternion.Euler(-18f, 0f, 0f));
                _polymer.Box(new Vector3(x, 1.365f, 0.50f), new Vector3(0.035f, 0.09f, 0.05f),
                    Quaternion.Euler(10f, 0f, 0f));
                // Optic on a mount, front and rear sights, sling to the chest.
                _steel.Box(new Vector3(x, 1.535f, 0.30f), new Vector3(0.03f, 0.04f, 0.07f));
                _polymer.Cylinder(new Vector3(x, 1.575f, 0.23f), new Vector3(x, 1.575f, 0.38f),
                    0.032f, 0.036f, 10);
                _glow.Cylinder(new Vector3(x, 1.575f, 0.378f), new Vector3(x, 1.575f, 0.386f),
                    0.028f, 0.028f, 10);
                _steel.Box(new Vector3(x, 1.545f, 0.64f), new Vector3(0.012f, 0.055f, 0.02f));
                _nylon.Cylinder(new Vector3(x - 0.03f, 1.40f, 0.10f),
                    new Vector3(-0.10f, 1.58f, 0.10f), 0.012f, 0.012f, 5);
            }

            // ---- Heads --------------------------------------------------------------

            private void HelmetedHead()
            {
                _nylon.Cylinder(new Vector3(0f, 1.60f, 0f), new Vector3(0f, 1.72f, 0f),
                    0.06f, 0.056f, 10);
                // Balaclava, then the face it leaves. No modelled features:
                // goggles and a covered jaw are what a range bot wears, and
                // they cannot come out uncanny at ten metres.
                _nylon.Ellipsoid(new Vector3(0f, 1.805f, 0.005f),
                    new Vector3(0.112f, 0.135f, 0.12f), 14, 10);
                _skin.Box(new Vector3(0f, 1.855f, 0.108f), new Vector3(0.15f, 0.05f, 0.04f));

                // Helmet shell out to 0.29 m wide and 1.99 m tall, close
                // under the 0.34 m head sphere it stands for.
                _polymer.Dome(new Vector3(0f, 1.845f, -0.008f),
                    new Vector3(0.147f, 0.145f, 0.158f), 16, 7, -14f);
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    _polymer.Box(new Vector3(0.148f * side, 1.855f, 0f),
                        new Vector3(0.022f, 0.045f, 0.19f));
                    // Ear defenders under the rails, and a counterweight
                    // pouch behind.
                    _nylon.Ellipsoid(new Vector3(0.132f * side, 1.79f, 0f),
                        new Vector3(0.038f, 0.065f, 0.07f), 9, 7);
                }
                _nylon.Box(new Vector3(0f, 1.85f, -0.165f), new Vector3(0.13f, 0.10f, 0.05f));
                _steel.Box(new Vector3(0f, 1.90f, 0.145f), new Vector3(0.055f, 0.06f, 0.03f));
                _patch.Box(new Vector3(0f, 1.955f, -0.10f), new Vector3(0.09f, 0.035f, 0.09f),
                    Quaternion.Euler(28f, 0f, 0f));

                // Goggles: frame, cyan lens, strap.
                _polymer.Box(new Vector3(0f, 1.855f, 0.112f), new Vector3(0.20f, 0.078f, 0.065f));
                _glow.Box(new Vector3(0f, 1.855f, 0.148f), new Vector3(0.175f, 0.055f, 0.014f));
                _nylon.Box(new Vector3(0f, 1.855f, -0.02f), new Vector3(0.235f, 0.04f, 0.20f));
            }

            private void CappedHead()
            {
                _skin.Cylinder(new Vector3(0f, 1.60f, 0f), new Vector3(0f, 1.72f, 0f),
                    0.055f, 0.052f, 10);
                _skin.Ellipsoid(new Vector3(0f, 1.81f, 0.005f),
                    new Vector3(0.108f, 0.135f, 0.118f), 14, 10);
                _skin.Ellipsoid(new Vector3(0f, 1.73f, 0.03f),
                    new Vector3(0.085f, 0.07f, 0.09f), 10, 7);
                _skin.TaperedBox(new Vector3(0f, 1.805f, 0.125f),
                    new Vector2(0.035f, 0.035f), new Vector2(0.02f, 0.02f), 0.055f);
                // Shooting glasses, cap with a peak, ear defenders - which
                // are also what carry the head out towards its collider.
                _polymer.Box(new Vector3(0f, 1.855f, 0.11f), new Vector3(0.185f, 0.055f, 0.045f));
                _steel.Box(new Vector3(0f, 1.855f, 0.135f), new Vector3(0.165f, 0.042f, 0.01f));
                _pale.Dome(new Vector3(0f, 1.855f, -0.005f),
                    new Vector3(0.125f, 0.125f, 0.135f), 14, 6, -6f);
                _pale.TaperedBox(new Vector3(0f, 1.885f, 0.165f),
                    new Vector2(0.16f, 0.11f), new Vector2(0.13f, 0.08f), 0.016f,
                    Quaternion.Euler(9f, 0f, 0f));
                _patch.Box(new Vector3(0f, 1.925f, 0.115f), new Vector3(0.07f, 0.045f, 0.02f),
                    Quaternion.Euler(-18f, 0f, 0f));
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    _polymer.Ellipsoid(new Vector3(0.128f * side, 1.80f, 0f),
                        new Vector3(0.042f, 0.07f, 0.075f), 9, 7);
                }
            }

            // ---- Outline --------------------------------------------------------------

            /// <summary>
            /// The red rim's volumes: the main masses above, grown by
            /// EnemyHighlight.OutlineMetres a side, merged into one shell.
            /// Fitted to the model rather than to the colliders - a shell
            /// round the old 0.56 m torso box would hang in the air off a
            /// tapered waist - but covering the same person, shoulders and
            /// upper arms included, because they are the widest thing on
            /// him. Rifle, pouches and carrier plate are left alone.
            /// </summary>
            public MeshBuilder Outline()
            {
                float g = EnemyHighlight.OutlineMetres;
                MeshBuilder shell = new MeshBuilder(1f);
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    shell.Cylinder(new Vector3(0.115f * side, 0.98f, 0f),
                        new Vector3(0.14f * side, 0.53f, 0.015f),
                        0.10f + g, 0.082f + g, 10);
                    shell.Cylinder(new Vector3(0.14f * side, 0.53f, 0.015f),
                        new Vector3(0.15f * side, 0.10f, -0.01f),
                        0.076f + g, 0.062f + g, 10);
                    shell.Box(new Vector3(0.15f * side, 0.06f, 0.035f),
                        new Vector3(0.12f + g * 2f, 0.12f + g, 0.29f + g * 2f));
                    shell.Ellipsoid(new Vector3(0.235f * side, 1.555f, 0f),
                        new Vector3(0.098f + g, 0.08f + g, 0.10f + g), 12, 8);
                }
                shell.TaperedBox(new Vector3(0f, 0.99f, 0f),
                    new Vector2(0.345f + g * 2f, 0.225f + g * 2f),
                    new Vector2(0.375f + g * 2f, 0.24f + g * 2f), 0.22f);
                // Deep enough to clear the plate carrier on the bot.
                float depth = _armed ? 0.40f : 0.28f;
                shell.TaperedBox(new Vector3(0f, 1.33f, 0f),
                    new Vector2(0.40f + g * 2f, depth + g * 2f),
                    new Vector2(0.475f + g * 2f, depth + 0.02f + g * 2f), 0.56f);
                if (_armed)
                {
                    shell.Cylinder(new Vector3(0.26f, 1.54f, 0f),
                        new Vector3(0.36f, 1.30f, 0.06f), 0.082f + g, 0.066f + g, 9);
                    shell.Cylinder(new Vector3(-0.26f, 1.54f, 0f),
                        new Vector3(-0.31f, 1.25f, 0.16f), 0.082f + g, 0.066f + g, 9);
                    shell.Ellipsoid(new Vector3(0f, 1.845f, -0.005f),
                        new Vector3(0.150f + g, 0.155f + g, 0.160f + g), 14, 9);
                }
                else
                {
                    for (int i = 0; i < 2; i++)
                    {
                        float side = i == 0 ? -1f : 1f;
                        shell.Cylinder(new Vector3(0.26f * side, 1.54f, 0f),
                            new Vector3(0.325f * side, 1.26f, 0.01f),
                            0.082f + g, 0.066f + g, 9);
                        shell.Cylinder(new Vector3(0.325f * side, 1.26f, 0.01f),
                            new Vector3(0.305f * side, 1.00f, 0.045f),
                            0.062f + g, 0.05f + g, 9);
                    }
                    shell.Ellipsoid(new Vector3(0f, 1.83f, 0.005f),
                        new Vector3(0.135f + g, 0.155f + g, 0.14f + g), 14, 9);
                }
                return shell;
            }
        }
    }
}
