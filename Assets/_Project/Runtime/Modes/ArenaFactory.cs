using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace FpsTraining
{
    /// <summary>Generated PBR materials handed to the runtime builders by
    /// the editor setup (SceneTextures): albedo, normal and
    /// metallic/smoothness maps, all procedural and original, no downloaded
    /// art. The first block is the set the arenas have always had - Floor is
    /// now gravel, Wall concrete, Crate planks - and the rest is what an
    /// outdoor range and the people on it need.</summary>
    [Serializable]
    public sealed class ArenaMaterials
    {
        public Material Floor;        // gravel
        public Material Wall;         // precast concrete panels
        public Material Accent;       // weathered orange range paint
        public Material Crate;        // timber planks
        public Material TargetBody;   // rust-red jacket canvas, red patches
        public Material TargetHead;   // pale canvas: cap, number plate
        public Material TargetDark;
        public Material BotBody;      // charcoal-slate camouflage
        public Material BotGlow;
        public Material SphereTarget;
        /// <summary>Red unlit, front faces culled; see EnemyHighlight.</summary>
        public Material EnemyOutline;
        public Material Grass;
        public Material Earth;        // grassy berm earth, worn patches
        public Material Rubber;       // ballistic panels, tyres
        public Material Sandbag;
        public Material Steel;        // galvanised, painted frames
        public Material WhitePaint;
        public Material Bark;
        public Material Foliage;
        public Material Mountain;
        public Material Vest;         // dark nylon
        public Material Skin;
        public Material HardGear;     // helmet, boots, rifle polymer
        /// <summary>Transparent generated cloud, for the sky dome.</summary>
        public Material Clouds;
    }

    /// <summary>One arena's inner rectangle: the faces a player can reach,
    /// relative to its centre. Walls, berms, treelines and spawns are all
    /// derived from this, so scenery cannot drift into a lane.</summary>
    public struct ArenaBounds
    {
        public readonly Vector3 Centre;
        public readonly float HalfWidth;
        public readonly float MinZ;
        public readonly float MaxZ;

        public ArenaBounds(Vector3 centre, float halfWidth, float minZ, float maxZ)
        {
            Centre = centre;
            HalfWidth = halfWidth;
            MinZ = minZ;
            MaxZ = maxZ;
        }

        public float Depth { get { return MaxZ - MinZ; } }
        public float MidZ { get { return (MinZ + MaxZ) * 0.5f; } }
    }

    /// <summary>One station of the range's distance lane: the distance
    /// painted on its board and where its dummy's root stands. The nominal
    /// distance is the horizontal distance from
    /// <see cref="ArenaLayout.DistancePad"/> to that root, nothing else.
    /// A shot is measured from the camera to the collider surface it
    /// actually meets, and that front surface stands a little nearer than
    /// the root, so a head or torso ray from the pad comes out slightly
    /// shorter than the board says (a low leg hit can give the height back
    /// and more). The debug readout shows the real ray; the board is only
    /// the station's name.</summary>
    public struct DistanceTarget
    {
        public readonly float NominalDistance;
        public readonly Vector3 Position;

        public DistanceTarget(float nominalDistance, Vector3 position)
        {
            NominalDistance = nominalDistance;
            Position = position;
        }

        /// <summary>"5m", "50m": what the board at this station reads.</summary>
        public string Label
        {
            get { return Mathf.RoundToInt(NominalDistance) + "m"; }
        }
    }

    /// <summary>
    /// One scene, five places. The stage-2 range stays at the origin; the
    /// clean arenas sit far enough apart that no mode can see or shoot into
    /// another, and the manager teleports between them. These constants are
    /// the single source for both the geometry and the spawns, so a wall
    /// and the bot hiding behind it can never drift apart.
    /// </summary>
    public static class ArenaLayout
    {
        public static readonly Vector3 RangeSpawn = new Vector3(0f, 0.05f, -18f);

        /// <summary>The distance lane's fixed firing point, on the gravel
        /// east of the platform, and its seven still stations running
        /// north along the side wall. This is the one source for the pad,
        /// the painted arcs, the boards, the dummies the manager places,
        /// captures and validation, so none of them can drift apart. The
        /// stations stagger east and west of each other's sightlines from
        /// the pad (every centre line passes at least 0.70 m from a nearer
        /// station's root, against a dummy about 0.39 m in half width) and
        /// clear the range's cover; each root is its nominal distance from
        /// the pad to well under a millimetre. See
        /// <see cref="DistanceTarget"/> for why the ray a shot is judged
        /// by is a little shorter than the board.</summary>
        public static readonly Vector3 DistancePad = new Vector3(15.4f, 0f, -18f);
        public static readonly DistanceTarget[] DistanceTargets =
        {
            new DistanceTarget(5f, new Vector3(16.8f, 0f, -13.2f)),
            new DistanceTarget(10f, new Vector3(14f, 0f, -8.0985f)),
            new DistanceTarget(15f, new Vector3(16.8f, 0f, -3.0655f)),
            new DistanceTarget(20f, new Vector3(14f, 0f, 1.9509f)),
            new DistanceTarget(30f, new Vector3(16.6f, 0f, 11.976f)),
            new DistanceTarget(40f, new Vector3(14.2f, 0f, 21.982f)),
            new DistanceTarget(50f, new Vector3(16f, 0f, 31.9964f))
        };

        public static readonly Vector3 AimCentre = new Vector3(80f, 0f, 0f);
        public static readonly Vector3 AimSpawn = new Vector3(80f, 0.05f, -10f);
        public const float ClickingPlaneZ = 0f;    // 10 m from the spawn
        public const float TrackingPlaneZ = 2f;    // 12 m from the spawn

        public static readonly Vector3 PeekCentre = new Vector3(160f, 0f, 0f);
        public static readonly Vector3 PeekSpawn = new Vector3(160f, 0.05f, -12f);
        public const float PeekWallZ = 8f;
        public const float PeekGapWidth = 2.4f;
        public static readonly float[] PeekGapCentres = { -8f, 0f, 8f };

        public static readonly Vector3 DuelCentre = new Vector3(240f, 0f, 0f);
        public static readonly Vector3 DuelSpawn = new Vector3(240f, 0.05f, -16f);
        public static readonly Vector3 DuelBotSpawn = new Vector3(240f, 0f, 13f);
        /// <summary>The bot's clear rectangle: no cover is built inside it.</summary>
        public const float DuelBotHalfWidth = 11f;
        public const float DuelBotMinZ = 9f;
        public const float DuelBotMaxZ = 16f;

        public static readonly Vector3 FreeCentre = new Vector3(320f, 0f, 0f);
        public static readonly Vector3 FreeSpawn = new Vector3(320f, 0.05f, -18f);
        /// <summary>Free-practice targets are clamped inside this, relative
        /// to the arena centre.</summary>
        public const float FreeHalfWidth = 19f;
        public const float FreeMinZ = -26f;
        public const float FreeMaxZ = 26f;

        // The inner faces the walls have always had, with one move: the
        // range's backstop went from z 24 to z 36 for the distance lane,
        // whose 50 m station stands at z 32 with 4 m of gravel behind it.
        // Everything else is the old scene's - side walls centred on
        // x +-18, spawn wall at z -27 - and because the shell, the berms
        // and the scenery are all derived from these bounds, the floor,
        // walls, fence, treelines and flag followed the backstop north
        // without a second number to keep in step. Nothing already in the
        // range moved: spawn, cover, platform and canopy are all south of
        // where the old wall stood.
        public static readonly ArenaBounds Range =
            new ArenaBounds(Vector3.zero, 17.5f, -27f, 36f);
        public static readonly ArenaBounds Aim =
            new ArenaBounds(AimCentre, 15f, -18f, 14f);
        public static readonly ArenaBounds Peek =
            new ArenaBounds(PeekCentre, 16f, -20f, 18f);
        public static readonly ArenaBounds Duel =
            new ArenaBounds(DuelCentre, 15f, -20f, 20f);
        public static readonly ArenaBounds Free =
            new ArenaBounds(FreeCentre, 21f, -28f, 28f);
        public static readonly ArenaBounds[] All = { Range, Aim, Peek, Duel, Free };

        // The bot range, east of the calibration wall. Deliberately
        // not in All: that list is the five shipped arenas the
        // scenery and validation know, and this one is owned by the
        // bot system (its cover walls for peek behaviours are pooled
        // and moved per session, because the distance is a setting).
        public static readonly Vector3 BotCentre = new Vector3(480f, 0f, 0f);
        public static readonly Vector3 BotSpawn = new Vector3(480f, 0.05f, -24f);
        public static readonly ArenaBounds Bot =
            new ArenaBounds(BotCentre, 26f, -30f, 36f);

        /// <summary>Perimeter heights. The old arenas were 8 m boxes; a
        /// range is a retaining wall with an earth berm behind it, and the
        /// collider is the wall the player can see rather than an invisible
        /// one above it, so a shot over the backstop goes into the berm
        /// (which has a mesh collider) instead of leaving a decal hanging
        /// in the sky. Nothing here is climbable: the lowest wall is 3.2 m
        /// with no step near it, the range's longer north end included.</summary>
        public const float BackstopHeight = 4.6f;
        public const float SideWallHeight = 3.2f;
        public const float BackBermHeight = 6.7f;
        public const float SideBermHeight = 4.9f;
    }

    /// <summary>
    /// Builds the five arenas and the pooled targets at startup, from
    /// modelled parts merged one mesh per material (MeshBuilder), and then
    /// the country round them (SceneryBuilder).
    ///
    /// The range used to be the one thing baked into the scene by the
    /// editor. It is built here now, with the other four, because its
    /// geometry is generated meshes with metre-scaled UVs: in the scene
    /// those would need a mesh asset per crate and wall, with GUIDs to keep
    /// stable, and the range and the arenas would be two code paths
    /// modelling the same concrete. ModeManager wakes at -150, before the
    /// player motor, so the floor exists before anybody can fall through
    /// it. The scene keeps the lighting, the sky and the player.
    ///
    /// Layout is not art's to change. Every cover position, size, collider,
    /// spawn, gap and strip below is the one the modes shipped with; what
    /// changed is what they are made of. New furniture with a collider
    /// stands only behind the range's and the aim arena's firing points.
    /// The range's distance lane is the one deliberate layout addition
    /// since: a longer backstop, paint, and low boards with no colliders
    /// at all, so it can neither stop a bullet nor trip the player.
    /// </summary>
    public static class ArenaFactory
    {
        /// <summary>Renderers and triangles the five arenas cost. For
        /// validation and the startup log.</summary>
        public static int ArenaRendererCount { get; private set; }
        public static int ArenaTriangleCount { get; private set; }

        // ---- Targets ------------------------------------------------------------

        public static GameObject BuildDummy(Transform parent, ArenaMaterials m,
            out TargetHealth health,
            float standingHeight = HumanoidHitboxes.DefaultActorHeight)
        {
            Resolve(m);
            GameObject root = new GameObject("Dummy");
            root.transform.SetParent(parent, false);
            // The carrier plate is the root's, not the body's, so a
            // shot-down target leaves it behind.
            HumanoidBuilder.Carrier(m).Build(root.transform, "Carrier");

            GameObject body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            // Same height as the actors it trains for: authored 2.00 m
            // scaled onto the standing capsule (see HumanoidHitboxes).
            body.transform.localScale = new Vector3(1f,
                HumanoidHitboxes.ActorScale(standingHeight), 1f);
            health = body.AddComponent<TargetHealth>();
            BuildHumanoidColliders(body.transform, health, false);
            MeshBuilder outline;
            HumanoidBuilder.Dummy(m, out outline).Build(body.transform, "Dummy");
            health.Initialize();
            AddOutline(body, health, m, outline);
            return root;
        }

        public static GameObject BuildBot(Transform parent, ArenaMaterials m,
            out TargetHealth health, out Transform muzzle,
            float standingHeight = HumanoidHitboxes.DefaultActorHeight)
        {
            Resolve(m);
            GameObject root = new GameObject("Bot");
            root.transform.SetParent(parent, false);

            GameObject body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            // BotAgent re-scales this from its motor every tick; the
            // spawn value just keeps a never-ticked bot capsule-true.
            body.transform.localScale = new Vector3(1f,
                HumanoidHitboxes.ActorScale(standingHeight), 1f);
            health = body.AddComponent<TargetHealth>();
            BuildHumanoidColliders(body.transform, health, true);
            MeshBuilder outline;
            HumanoidBuilder.Bot(m, out outline).Build(body.transform, "Bot");
            // Six static low models, toggled per spawn; no rig per bot.
            body.AddComponent<BotWeaponMount>();

            GameObject muzzleGo = new GameObject("Muzzle");
            muzzleGo.transform.SetParent(body.transform, false);
            muzzleGo.transform.localPosition = HumanoidHitboxes.BotMuzzle;
            muzzle = muzzleGo.transform;

            health.Initialize();
            AddOutline(body, health, m, outline);
            return root;
        }

        /// <summary>
        /// The stage-2 colliders, exactly, and now only colliders: the
        /// model is fitted inside them (HumanoidBuilder) instead of being
        /// the boxes themselves. The head keeps the old primitive's shape
        /// too - a radius 0.5 sphere on a 0.34/0.36/0.34 scale - so physics
        /// sees the same thing it always did. Arms are the one addition:
        /// body zone, like chest and stomach (legs stay legs), as capsules
        /// on the modelled joints at the sleeve's own radius, so a shot at
        /// a sleeve lands and a shot past one still misses. Head, torso and
        /// legs keep their sizes and places to the centimetre, and no arm
        /// capsule reaches the head sphere (see HumanoidHitboxes). The
        /// clicking and tracking spheres are untouched by all of this.
        /// </summary>
        private static void BuildHumanoidColliders(Transform body, TargetHealth health,
            bool armed)
        {
            HitBox(body, "LegL", HumanoidHitboxes.LegLPosition,
                HumanoidHitboxes.LegSize, health, HitZone.Legs);
            HitBox(body, "LegR", HumanoidHitboxes.LegRPosition,
                HumanoidHitboxes.LegSize, health, HitZone.Legs);
            HitBox(body, "Torso", HumanoidHitboxes.TorsoPosition,
                HumanoidHitboxes.TorsoSize, health, HitZone.Body);

            if (armed)
            {
                ArmColliders(body, "R", HumanoidHitboxes.BotShoulderR,
                    HumanoidHitboxes.BotElbowR, HumanoidHitboxes.BotWristR, health);
                ArmColliders(body, "L", HumanoidHitboxes.BotShoulderL,
                    HumanoidHitboxes.BotElbowL, HumanoidHitboxes.BotWristL, health);
            }
            else
            {
                for (int i = 0; i < 2; i++)
                {
                    float side = i == 0 ? -1f : 1f;
                    ArmColliders(body, side < 0f ? "L" : "R",
                        HumanoidHitboxes.Mirrored(HumanoidHitboxes.DummyShoulder, side),
                        HumanoidHitboxes.Mirrored(HumanoidHitboxes.DummyElbow, side),
                        HumanoidHitboxes.Mirrored(HumanoidHitboxes.DummyWrist, side),
                        health);
                }
            }

            GameObject head = new GameObject("Head");
            head.transform.SetParent(body, false);
            head.transform.localPosition = HumanoidHitboxes.HeadPosition;
            head.transform.localScale = HumanoidHitboxes.HeadSize;
            head.AddComponent<SphereCollider>().radius = 0.5f;
            head.AddComponent<Hitbox>().Configure(health, HitZone.Head);
        }

        private static void ArmColliders(Transform body, string side, Vector3 shoulder,
            Vector3 elbow, Vector3 wrist, TargetHealth health)
        {
            HitCapsule(body, "UpperArm" + side, shoulder, elbow,
                HumanoidHitboxes.UpperArmRadius, health);
            HitCapsule(body, "Forearm" + side, elbow, wrist,
                HumanoidHitboxes.ForearmRadius, health);
        }

        /// <summary>One limb segment as a capsule on its own joints. The
        /// height is the segment plus both end caps, so the straight part
        /// runs joint to joint and the caps close the elbow and cover the
        /// hand instead of leaving a wedge a bullet can slip through; no
        /// scale is involved, so the radius is the radius stated.</summary>
        private static void HitCapsule(Transform body, string name, Vector3 from,
            Vector3 to, float radius, TargetHealth health)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(body, false);
            Vector3 axis = to - from;
            go.transform.localPosition = (from + to) * 0.5f;
            go.transform.localRotation =
                Quaternion.FromToRotation(Vector3.up, axis.normalized);
            CapsuleCollider capsule = go.AddComponent<CapsuleCollider>();
            capsule.direction = 1; // local Y, the segment
            capsule.radius = radius;
            capsule.height = axis.magnitude + radius * 2f;
            go.AddComponent<Hitbox>().Configure(health, HitZone.Body);
        }

        private static void HitBox(Transform body, string name, Vector3 position,
            Vector3 size, TargetHealth health, HitZone zone)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(body, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            go.AddComponent<BoxCollider>();
            go.AddComponent<Hitbox>().Configure(health, zone);
        }

        /// <summary>
        /// The red shell, built only after TargetHealth.Initialize has
        /// cached the real renderers - a shell in that cache would flash
        /// white when hit and be switched back on by ResetTarget whatever
        /// the setting said. No collider, so a rim can never be shot, block
        /// a bot's line of sight or widen a hitbox; no shadows either way.
        /// One merged mesh now, where the primitives needed one per part.
        /// </summary>
        private static void AddOutline(GameObject host, TargetHealth health,
            ArenaMaterials m, MeshBuilder shell)
        {
            Material material = EnemyHighlight.OutlineMaterial(m.EnemyOutline);
            if (material == null || shell == null || shell.IsEmpty)
                return;
            GameObject go = new GameObject("OutlineShell");
            go.transform.SetParent(host.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = shell.Build("OutlineShell");
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            host.AddComponent<EnemyHighlight>().Bind(health,
                new Renderer[] { PrepareShell(renderer) });
        }

        private static Renderer PrepareShell(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            return renderer;
        }

        /// <summary>A unit sphere target; the manager scales the root.
        /// Deliberately still a flat, unlit, high-contrast ball: its edge is
        /// what the player is aiming at, and shading it would only soften
        /// the one thing clicking and tracking measure.</summary>
        public static GameObject BuildSphere(Transform parent, ArenaMaterials m, HitZone zone,
            out TargetHealth health)
        {
            Resolve(m);
            GameObject root = new GameObject("SphereTarget");
            root.transform.SetParent(parent, false);
            health = root.AddComponent<TargetHealth>();
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Sphere";
            sphere.transform.SetParent(root.transform, false);
            if (m.SphereTarget != null)
                sphere.GetComponent<Renderer>().sharedMaterial = m.SphereTarget;
            sphere.AddComponent<Hitbox>().Configure(health, zone);
            health.Initialize();
            // After Initialize, like the humanoids. A ratio rather than
            // metres: the manager scales this root, so the rim stays in
            // proportion to the sphere at every difficulty.
            Material outline = EnemyHighlight.OutlineMaterial(m.EnemyOutline);
            if (outline != null)
            {
                GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                shell.name = "OutlineShell";
                shell.transform.SetParent(root.transform, false);
                shell.transform.localScale =
                    Vector3.one * EnemyHighlight.SphereOutlineScale;
                Collider collider = shell.GetComponent<Collider>();
                if (collider != null)
                    UnityEngine.Object.DestroyImmediate(collider);
                shell.GetComponent<Renderer>().sharedMaterial = outline;
                root.AddComponent<EnemyHighlight>().Bind(health,
                    new[] { PrepareShell(shell.GetComponent<Renderer>()) });
            }
            return root;
        }

        /// <summary>A scene generated before a material existed still
        /// builds, in the nearest thing it has, instead of drawing magenta
        /// or throwing. The setup regenerates the scene, so this is a belt
        /// to that brace.</summary>
        private static void Resolve(ArenaMaterials m)
        {
            if (m == null)
                return;
            m.Grass = m.Grass != null ? m.Grass : m.Floor;
            m.Earth = m.Earth != null ? m.Earth : m.Floor;
            m.Rubber = m.Rubber != null ? m.Rubber : m.TargetDark;
            m.Sandbag = m.Sandbag != null ? m.Sandbag : m.Crate;
            m.Steel = m.Steel != null ? m.Steel : m.TargetDark;
            m.WhitePaint = m.WhitePaint != null ? m.WhitePaint : m.Wall;
            m.Bark = m.Bark != null ? m.Bark : m.Crate;
            m.Foliage = m.Foliage != null ? m.Foliage : m.Grass;
            m.Mountain = m.Mountain != null ? m.Mountain : m.Wall;
            m.Vest = m.Vest != null ? m.Vest : m.TargetDark;
            m.Skin = m.Skin != null ? m.Skin : m.TargetHead;
            m.HardGear = m.HardGear != null ? m.HardGear : m.TargetDark;
        }

        // ---- Arenas ---------------------------------------------------------------

        public static void BuildArenas(Transform parent, ArenaMaterials m)
        {
            Resolve(m);
            ArenaRendererCount = 0;
            ArenaTriangleCount = 0;
            BuildRange(parent, m);
            BuildAimArena(parent, m);
            BuildPeekArena(parent, m);
            BuildDuelArena(parent, m);
            BuildFreeArena(parent, m);
            BuildBotArena(parent, m);
            SceneryBuilder.Build(parent, m);
            Debug.Log("[Stage4] Arenas: " + ArenaTriangleCount + " triangles, " +
                      ArenaRendererCount + " renderers.");
        }

        /// <summary>
        /// What every arena stands in: gravel inside a grass margin, a
        /// concrete retaining wall on each old wall's inner face, an earth
        /// berm behind it, and a fence along the backstop crest. Returns
        /// the mesh set still open, so the mode's own cover merges into the
        /// same renderers.
        /// </summary>
        private static Transform Shell(Transform parent, ArenaMaterials m, string name,
            ArenaBounds b, out MeshSet set)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = b.Centre;
            Transform t = root.transform;
            set = new MeshSet();

            ColliderBox("Floor", t, new Vector3(0f, -0.25f, b.MidZ),
                new Vector3(b.HalfWidth * 2f + 2f, 0.5f, b.Depth + 2f));
            // Grass to the walls, gravel where the shooting happens, and a
            // few worn patches out at the edges. The lane itself stays
            // clean and pale, because targets stand on it.
            Surfaces.Grass(set, m).Plane(new Vector3(0f, -0.02f, b.MidZ),
                new Vector2(b.HalfWidth * 2f + 3f, b.Depth + 3f));
            Surfaces.Gravel(set, m).Plane(new Vector3(0f, 0f, b.MidZ),
                new Vector2(b.HalfWidth * 2f - 2.2f, b.Depth - 2.2f));
            int seed = 700 + Mathf.RoundToInt(b.Centre.x);
            for (int i = 0; i < 9; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Surfaces.Earth(set, m).Disc(new Vector3(
                        side * (b.HalfWidth - 1.6f - MeshBuilder.Hash(seed, i) * 3.5f),
                        0.005f, b.MinZ + 3f + MeshBuilder.Hash(seed + 1, i) * (b.Depth - 6f)),
                    new Vector2(1.4f + MeshBuilder.Hash(seed + 2, i) * 1.8f,
                        1.1f + MeshBuilder.Hash(seed + 3, i) * 1.5f), 12, seed + i);
            }

            WallX(set, m, t, "BackWall", b.MaxZ, 1f, b.HalfWidth * 2f + 2f,
                ArenaLayout.BackstopHeight, true);
            WallX(set, m, t, "SpawnWall", b.MinZ, -1f, b.HalfWidth * 2f + 2f,
                ArenaLayout.SideWallHeight, false);
            WallZ(set, m, t, "LeftWall", -b.HalfWidth, -1f, b.MidZ, b.Depth + 2f,
                ArenaLayout.SideWallHeight);
            WallZ(set, m, t, "RightWall", b.HalfWidth, 1f, b.MidZ, b.Depth + 2f,
                ArenaLayout.SideWallHeight);
            Berms(set, m, t, b);
            return t;
        }

        /// <summary>A retaining wall running along x, its front face on
        /// <paramref name="front"/> and its body behind it. The collider
        /// keeps the old wall's metre of thickness and inner face.</summary>
        private static void WallX(MeshSet set, ArenaMaterials m, Transform t, string name,
            float front, float direction, float length, float height, bool band)
        {
            ColliderBox(name, t, new Vector3(0f, height * 0.5f, front + direction * 0.5f),
                new Vector3(length, height, 1f));
            MeshBuilder concrete = Surfaces.Concrete(set, m);
            concrete.Box(new Vector3(0f, (height - 0.18f) * 0.5f, front + direction * 0.35f),
                new Vector3(length, height - 0.18f, 0.7f));
            concrete.TaperedBox(new Vector3(0f, height - 0.09f, front + direction * 0.45f),
                new Vector2(length, 0.9f), new Vector2(length, 0.72f), 0.18f);
            if (!band)
                return;
            // The painted band the old back wall had, at its height, with a
            // pale line under it: depth still reads at a glance.
            Surfaces.Paint(set, m).Box(new Vector3(0f, 3.2f, front - direction * 0.015f),
                new Vector3(length - 1f, 0.42f, 0.03f));
            Surfaces.White(set, m).Box(new Vector3(0f, 2.94f, front - direction * 0.015f),
                new Vector3(length - 1f, 0.09f, 0.03f));
        }

        private static void WallZ(MeshSet set, ArenaMaterials m, Transform t, string name,
            float front, float direction, float centreZ, float length, float height)
        {
            ColliderBox(name, t,
                new Vector3(front + direction * 0.5f, height * 0.5f, centreZ),
                new Vector3(1f, height, length));
            MeshBuilder concrete = Surfaces.Concrete(set, m);
            concrete.Box(new Vector3(front + direction * 0.35f, (height - 0.18f) * 0.5f, centreZ),
                new Vector3(0.7f, height - 0.18f, length));
            concrete.TaperedBox(new Vector3(front + direction * 0.45f, height - 0.09f, centreZ),
                new Vector2(0.9f, length), new Vector2(0.72f, length), 0.18f);
        }

        /// <summary>
        /// Earth behind every wall, grassed over, in one mesh with one
        /// static mesh collider - so a shot over the backstop thumps into
        /// the berm where the player can see it land. A few hundred
        /// triangles, built once, never moved.
        /// </summary>
        private static void Berms(MeshSet set, ArenaMaterials m, Transform t, ArenaBounds b)
        {
            MeshBuilder earth = new MeshBuilder(SurfaceScale.Earth);
            float back = ArenaLayout.BackBermHeight;
            earth.TaperedBox(new Vector3(0f, back * 0.5f - 0.15f, b.MaxZ + 5.6f),
                new Vector2(b.HalfWidth * 2f + 17f, 10.4f),
                new Vector2(b.HalfWidth * 2f + 7f, 2.8f), back);
            earth.TaperedBox(new Vector3(0f, 2.45f, b.MinZ - 5.2f),
                new Vector2(b.HalfWidth * 2f + 16f, 9.6f),
                new Vector2(b.HalfWidth * 2f + 7f, 2.5f), 5.2f);
            for (int side = -1; side <= 1; side += 2)
            {
                float height = ArenaLayout.SideBermHeight;
                earth.TaperedBox(new Vector3(side * (b.HalfWidth + 5f),
                        height * 0.5f - 0.15f, b.MidZ),
                    new Vector2(9.2f, b.Depth + 13f),
                    new Vector2(2.4f, b.Depth + 5f), height);
            }
            GameObject go = new GameObject("Berms");
            go.transform.SetParent(t, false);
            Mesh mesh = earth.Build("Berms");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = m.Earth;
            renderer.receiveShadows = true;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            ArenaRendererCount++;
            ArenaTriangleCount += earth.TriangleCount;

            // A post-and-rail fence along the backstop crest.
            MeshBuilder wood = Surfaces.Wood(set, m);
            float crestZ = b.MaxZ + 5.6f;
            float span = b.HalfWidth * 2f + 6f;
            int posts = Mathf.RoundToInt(span / 3.5f) + 1;
            for (int i = 0; i < posts; i++)
            {
                float x = -span * 0.5f + span * i / (posts - 1);
                wood.Box(new Vector3(x, back + 0.35f, crestZ), new Vector3(0.11f, 1.15f, 0.11f));
            }
            wood.Box(new Vector3(0f, back + 0.82f, crestZ), new Vector3(span, 0.07f, 0.05f));
            wood.Box(new Vector3(0f, back + 0.42f, crestZ), new Vector3(span, 0.07f, 0.05f));
        }

        private static void Finish(MeshSet set, Transform t, string name)
        {
            ArenaTriangleCount += set.TriangleCount;
            ArenaRendererCount += set.Build(t, name).Count;
        }

        /// <summary>A painted line on the gravel.</summary>
        private static void Line(MeshSet set, ArenaMaterials m, Vector3 centre,
            Vector2 size, bool orange)
        {
            MeshBuilder paint = orange ? Surfaces.Paint(set, m) : Surfaces.White(set, m);
            paint.Plane(new Vector3(centre.x, 0.012f, centre.z), size);
        }

        /// <summary>Distance boards flat on both side walls, where a real
        /// range puts them and where they can block nothing.</summary>
        private static void MarkerBoards(MeshSet set, ArenaMaterials m, ArenaBounds b,
            float[] atZ)
        {
            foreach (float z in atZ)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * (b.HalfWidth - 0.03f);
                    Surfaces.White(set, m).Box(new Vector3(x, 1.5f, z),
                        new Vector3(0.05f, 0.62f, 0.9f));
                    Surfaces.Paint(set, m).Box(new Vector3(x - side * 0.035f, 1.68f, z),
                        new Vector3(0.02f, 0.18f, 0.9f));
                    Surfaces.Dark(set, m).Box(new Vector3(x - side * 0.035f, 1.40f, z),
                        new Vector3(0.02f, 0.24f, 0.34f));
                }
            }
        }

        private static void Cover(MeshSet set, ArenaMaterials m, Transform t, string name,
            Vector3 centre, Vector3 size, int kind, int seed)
        {
            ColliderBox(name, t, centre, size);
            if (kind == 0)
                RangeProps.Crate(set, m, centre, size);
            else if (kind == 1)
                RangeProps.ConcreteBlock(set, m, centre, size);
            else if (kind == 2)
                RangeProps.SandbagWall(set, m, centre, size, seed);
            else
                RangeProps.Pillar(set, m, centre, size);
        }

        // ---- The distance lane ------------------------------------------------------

        /// <summary>
        /// The range's distance test, painted and boarded: a marked firing
        /// pad, one arc per station centred on the pad at exactly its
        /// nominal radius, and a low board reading that distance beside
        /// each dummy, face turned to the pad. All of it comes from
        /// ArenaLayout.DistancePad and DistanceTargets, the same numbers
        /// the manager places the dummies by.
        ///
        /// No colliders anywhere here, on purpose. Paint is paint, and a
        /// board a bullet could stop on would be cover the lane never
        /// asked for; the boards are also only 0.35 m tall and stand
        /// 0.95 m west of their dummy, which keeps even a crouching
        /// player's sightline to a farther station's feet clear of the
        /// nearer boards (the tightest is the 30 m board against the
        /// 50 m feet, 0.441 m of line over 0.35 m of board, 9 cm to spare). Boards, posts
        /// and paint merge into the range's own mesh set, so the lane costs
        /// no geometry renderers; only the lettering is its own, one small
        /// world-space canvas a board, because a dynamic font cannot merge
        /// into gravel.
        /// </summary>
        private static void DistanceLane(MeshSet set, ArenaMaterials m, Transform t,
            ArenaBounds b)
        {
            Vector3 pad = ArenaLayout.DistancePad;

            // The firing point: a concrete pad with a painted border, a
            // ring to stand in and its name on the gravel behind it, where
            // a player walking up reads it. Standing on the ring's centre
            // is what makes the boards true.
            Surfaces.Concrete(set, m).Plane(new Vector3(pad.x, 0.010f, pad.z),
                new Vector2(1.7f, 1.7f));
            MeshBuilder paint = Surfaces.Paint(set, m);
            for (int i = 0; i < 2; i++)
            {
                float edge = i == 0 ? -0.805f : 0.805f;
                paint.Plane(new Vector3(pad.x + edge, 0.016f, pad.z),
                    new Vector2(0.09f, 1.7f));
                paint.Plane(new Vector3(pad.x, 0.016f, pad.z + edge),
                    new Vector2(1.7f, 0.09f));
            }
            GroundArc(paint, pad, 0.34f, -Mathf.PI, Mathf.PI, 0.07f, 0.018f, b);
            paint.Plane(new Vector3(pad.x, 0.018f, pad.z), new Vector2(0.13f, 0.13f));
            GroundText(t, "距离测试", new Vector3(pad.x, 0.02f, pad.z - 1.35f),
                Quaternion.Euler(90f, 0f, 0f), 1.6f, 0.36f, 270,
                new Color(0.16f, 0.15f, 0.14f));

            for (int i = 0; i < ArenaLayout.DistanceTargets.Length; i++)
            {
                DistanceTarget station = ArenaLayout.DistanceTargets[i];
                // About 4.8 m of arc through the station, clipped to the
                // gravel: the eastern stations run into the side wall and
                // the paint simply stops there, as paint does.
                Vector3 toStation = station.Position - pad;
                float bearing = Mathf.Atan2(toStation.x, toStation.z);
                float half = 2.4f / station.NominalDistance;
                GroundArc(paint, pad, station.NominalDistance, bearing - half,
                    bearing + half, 0.15f, 0.018f, b);
                DistanceBoard(set, m, t, station);
            }
        }

        /// <summary>One station's board: white, orange-headed, on two steel
        /// posts west of the dummy and a little behind it, face to the pad.
        /// Visual only; see <see cref="DistanceLane"/>.</summary>
        private static void DistanceBoard(MeshSet set, ArenaMaterials m, Transform t,
            DistanceTarget station)
        {
            Vector3 away = station.Position - ArenaLayout.DistancePad;
            away.y = 0f;
            away.Normalize();
            Vector3 right = new Vector3(away.z, 0f, -away.x);
            Vector3 at = station.Position - right * 0.95f + away * 0.30f;
            Quaternion facing = Quaternion.LookRotation(away);

            // 0.35 m to the top of the orange head, and no taller: the
            // tightest sightline over a board is a crouching player's to
            // the 50 m feet across the 30 m board, at 0.441 m there.
            Surfaces.White(set, m).Box(at + Vector3.up * 0.20f,
                new Vector3(0.78f, 0.30f, 0.035f), facing);
            Surfaces.Paint(set, m).Box(at + Vector3.up * 0.325f,
                new Vector3(0.78f, 0.05f, 0.045f), facing);
            MeshBuilder steel = Surfaces.Steel(set, m);
            for (int i = 0; i < 2; i++)
            {
                Vector3 post = at + right * (i == 0 ? -0.28f : 0.28f) + away * 0.04f;
                steel.Box(post + Vector3.up * 0.11f, new Vector3(0.05f, 0.22f, 0.05f),
                    facing);
                steel.Box(post + Vector3.up * 0.015f, new Vector3(0.16f, 0.03f, 0.16f),
                    facing);
            }
            // A canvas is read from its -Z side, so its +Z points away from
            // the pad, down the lane: the lettering then faces the shooter.
            // Just proud of the board's front face, under the orange head.
            GroundText(t, station.Label,
                at - away * 0.024f + Vector3.up * 0.175f, facing, 0.72f, 0.24f, 190,
                new Color(0.08f, 0.09f, 0.10f));
        }

        /// <summary>
        /// Lettering in the world, in the game's own dynamic OS font
        /// (UiFont, the route every menu already uses) rather than a
        /// TextMesh, whose character size is a scale on a font's own idea
        /// of a glyph: here the rect is stated in millimetres and scaled
        /// by a thousandth, so the width and height asked for are the
        /// metres on the board, and the font is rasterised large enough to
        /// stay crisp at arm's length. No raycast target, no collider, and
        /// nothing here ever changes after startup.
        /// </summary>
        private static void GroundText(Transform parent, string content, Vector3 at,
            Quaternion rotation, float width, float height, int fontSize, Color color)
        {
            GameObject go = new GameObject("Distance Text " + content);
            go.transform.SetParent(parent, false);
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(width * 1000f, height * 1000f);
            go.transform.localPosition = at;
            go.transform.localRotation = rotation;
            go.transform.localScale = Vector3.one * 0.001f;

            GameObject label = new GameObject("Label");
            label.transform.SetParent(go.transform, false);
            RectTransform labelRect = label.AddComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            Text text = label.AddComponent<Text>();
            text.font = UiFont.Load();
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = content;
            ArenaRendererCount++;
        }

        /// <summary>
        /// A painted arc on the ground, centred where it says and clipped
        /// segment by segment to inside the walls, so an arc that would run
        /// through the side wall ends at the wall instead of painting the
        /// berm. Angles are bearings from +Z. The ribbon is centred on the
        /// radius, so the station's root stands on the middle of its line.
        /// </summary>
        private static void GroundArc(MeshBuilder paint, Vector3 centre, float radius,
            float from, float to, float width, float y, ArenaBounds b)
        {
            int segments = Mathf.Max(8,
                Mathf.CeilToInt(Mathf.Abs(to - from) * radius / 0.25f));
            for (int i = 0; i < segments; i++)
            {
                Vector3 a = ArcPoint(centre, radius,
                    Mathf.Lerp(from, to, (float)i / segments), y);
                Vector3 c = ArcPoint(centre, radius,
                    Mathf.Lerp(from, to, (float)(i + 1) / segments), y);
                if (!ClipToArena(ref a, ref c, b))
                    continue;
                Vector3 radialA = Radial(centre, a) * (width * 0.5f);
                Vector3 radialC = Radial(centre, c) * (width * 0.5f);
                // Wound for an upward normal, like MeshBuilder.Plane.
                paint.QuadPlan(a + radialA, c + radialC, c - radialC, a - radialA);
            }
        }

        private static Vector3 ArcPoint(Vector3 centre, float radius, float bearing,
            float y)
        {
            return new Vector3(centre.x + Mathf.Sin(bearing) * radius, y,
                centre.z + Mathf.Cos(bearing) * radius);
        }

        private static Vector3 Radial(Vector3 centre, Vector3 point)
        {
            Vector3 radial = new Vector3(point.x - centre.x, 0f, point.z - centre.z);
            return radial.sqrMagnitude > 0.0001f ? radial.normalized : Vector3.forward;
        }

        /// <summary>Liang-Barsky in plan, against the arena's inner faces
        /// pulled in a little, so a clipped ribbon's own width stays off
        /// the concrete. False when nothing of the segment is inside.</summary>
        private static bool ClipToArena(ref Vector3 a, ref Vector3 c, ArenaBounds b)
        {
            const float inset = 0.18f;
            float minX = -b.HalfWidth + inset;
            float maxX = b.HalfWidth - inset;
            float minZ = b.MinZ + inset;
            float maxZ = b.MaxZ - inset;
            Vector3 d = c - a;
            float enter = 0f;
            float leave = 1f;
            float[] p = { -d.x, d.x, -d.z, d.z };
            float[] q = { a.x - minX, maxX - a.x, a.z - minZ, maxZ - a.z };
            for (int i = 0; i < 4; i++)
            {
                if (Mathf.Abs(p[i]) < 0.000001f)
                {
                    if (q[i] < 0f)
                        return false;
                    continue;
                }
                float r = q[i] / p[i];
                if (p[i] < 0f)
                    enter = Mathf.Max(enter, r);
                else
                    leave = Mathf.Min(leave, r);
                if (enter > leave)
                    return false;
            }
            Vector3 start = a + d * enter;
            c = a + d * leave;
            a = start;
            return (c - a).sqrMagnitude > 0.000001f;
        }

        // ---- The five places ---------------------------------------------------------

        private static void BuildRange(Transform parent, ArenaMaterials m)
        {
            ArenaBounds b = ArenaLayout.Range;
            MeshSet set;
            Transform t = Shell(parent, m, "Range", b, out set);

            // The firing point: a concrete slab, a canopy over four benches
            // behind the spawn, barrels and tyres at its ends. New
            // colliders, but all of them at or behind z -20.5, where no
            // target stands and no lane runs.
            Surfaces.Concrete(set, m).Plane(new Vector3(0f, 0.008f, -21.5f),
                new Vector2(27f, 11f));
            for (int i = -2; i <= 2; i++)
                Line(set, m, new Vector3(i * 5f, 0f, -19f), new Vector2(0.10f, 5f), false);
            RangeProps.Canopy(set, m, new Vector3(0f, 0f, -23.8f), 20f, 4.6f);
            GameObject roof = ColliderBox("CanopyRoof", t, new Vector3(0f, 3.24f, -23.8f),
                new Vector3(20.8f, 0.10f, 5.3f));
            roof.transform.localRotation = Quaternion.Euler(-4.5f, 0f, 0f);
            for (int i = 0; i <= 5; i++)
            {
                float x = -10f + i * 4f;
                ColliderBox("CanopyPost", t, new Vector3(x, 1.6f, -21.75f),
                    new Vector3(0.2f, 3.2f, 0.2f));
                ColliderBox("CanopyPost", t, new Vector3(x, 1.5f, -25.85f),
                    new Vector3(0.2f, 3f, 0.2f));
            }
            float[] benches = { -7.5f, -2.5f, 2.5f, 7.5f };
            for (int i = 0; i < benches.Length; i++)
            {
                RangeProps.Bench(set, m, new Vector3(benches[i], 0f, -23.4f), 40 + i);
                ColliderBox("Bench", t, new Vector3(benches[i], 0.47f, -23.4f),
                    new Vector3(1.75f, 0.95f, 0.85f));
            }
            RangeProps.Barrel(set, m, new Vector3(-13.2f, 0f, -24.5f), true);
            RangeProps.Barrel(set, m, new Vector3(-12.4f, 0f, -25.2f), false);
            RangeProps.TyreStack(set, m, new Vector3(13.4f, 0f, -24.8f), 4);
            ColliderBox("Barrels", t, new Vector3(-12.8f, 0.45f, -24.85f),
                new Vector3(1.4f, 0.9f, 1.3f));
            ColliderBox("Tyres", t, new Vector3(13.4f, 0.5f, -24.8f),
                new Vector3(0.8f, 1f, 0.8f));
            RangeProps.Sign(set, m, new Vector3(-11.5f, 0f, -20.5f), 18f);
            ColliderBox("Sign", t, new Vector3(-11.5f, 0.9f, -20.5f),
                new Vector3(1.5f, 1.8f, 0.15f)).transform.localRotation =
                Quaternion.Euler(0f, 18f, 0f);

            float[] stripZ = { -8f, 2f, 12f, 20f };
            foreach (float z in stripZ)
                Line(set, m, new Vector3(0f, 0f, z), new Vector2(32f, 0.16f), true);
            Line(set, m, new Vector3(-6f, 0f, 0f), new Vector2(0.12f, 46f), false);
            Line(set, m, new Vector3(6f, 0f, 0f), new Vector2(0.12f, 46f), false);
            MarkerBoards(set, m, b, stripZ);

            // Cover and height variety for movement practice: the stage-2
            // positions and sizes, in sandbags, timber and concrete.
            Cover(set, m, t, "LowWall", new Vector3(4.5f, 0.55f, -9f),
                new Vector3(4.5f, 1.1f, 0.4f), 2, 11);
            Cover(set, m, t, "CrateA", new Vector3(-7f, 0.6f, -3f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 12);
            Cover(set, m, t, "CrateB", new Vector3(-7.2f, 1.7f, -3.1f),
                new Vector3(1f, 1f, 1f), 0, 13);
            Cover(set, m, t, "CrateC", new Vector3(8f, 0.5f, 5f),
                new Vector3(1f, 1f, 1f), 0, 14);
            Cover(set, m, t, "BlockD", new Vector3(11f, 1f, 13f),
                new Vector3(2f, 2f, 2f), 1, 15);
            Cover(set, m, t, "BlockE", new Vector3(-12f, 0.75f, 9f),
                new Vector3(2.4f, 1.5f, 1.2f), 1, 16);
            Cover(set, m, t, "PillarL", new Vector3(-3f, 1.6f, 15f),
                new Vector3(0.7f, 3.2f, 0.7f), 3, 17);
            Cover(set, m, t, "PillarR", new Vector3(3f, 1.6f, 15f),
                new Vector3(0.7f, 3.2f, 0.7f), 3, 18);

            // Steps up to a small platform on the right of spawn, timber
            // decked.
            Cover(set, m, t, "Step1", new Vector3(11f, 0.15f, -14f),
                new Vector3(2.4f, 0.3f, 1f), 1, 19);
            Cover(set, m, t, "Step2", new Vector3(11f, 0.3f, -15.1f),
                new Vector3(2.4f, 0.6f, 1f), 1, 20);
            Cover(set, m, t, "Step3", new Vector3(11f, 0.45f, -16.2f),
                new Vector3(2.4f, 0.9f, 1f), 1, 21);
            Cover(set, m, t, "Platform", new Vector3(11f, 0.6f, -19f),
                new Vector3(3.4f, 1.2f, 3.4f), 1, 22);
            Surfaces.Wood(set, m).Plane(new Vector3(11f, 1.206f, -19f),
                new Vector2(3.2f, 3.2f));

            // Last, over the gravel and the old strips: the distance
            // lane's pad, arcs and boards (no colliders; the dummies are
            // the manager's, from the same layout).
            DistanceLane(set, m, t, b);
            Finish(set, t, "Range");
        }

        private static void BuildAimArena(Transform parent, ArenaMaterials m)
        {
            MeshSet set;
            Transform t = Shell(parent, m, "AimArena", ArenaLayout.Aim, out set);
            // Dark ballistic rubber so bright spheres read instantly, in a
            // steel frame; a firing line you cannot walk past, and distance
            // strips. Sizes and colliders as they were.
            ColliderBox("Backdrop", t, new Vector3(0f, 3f, 13.8f),
                new Vector3(22f, 6f, 0.2f));
            Surfaces.Rubber(set, m).Box(new Vector3(0f, 3f, 13.8f),
                new Vector3(22f, 6f, 0.2f));
            MeshBuilder steel = Surfaces.Steel(set, m);
            for (int i = 0; i <= 6; i++)
            {
                float x = -11f + i * 22f / 6f;
                steel.Box(new Vector3(x, 3.1f, 13.66f), new Vector3(0.14f, 6.3f, 0.10f));
            }
            steel.Box(new Vector3(0f, 6.12f, 13.72f), new Vector3(22.4f, 0.16f, 0.24f));
            Surfaces.Paint(set, m).Box(new Vector3(0f, 6.30f, 13.72f),
                new Vector3(22.4f, 0.14f, 0.10f));

            ColliderBox("FiringLine", t, new Vector3(0f, 0.575f, -6.5f),
                new Vector3(30f, 1.15f, 0.4f));
            Surfaces.Concrete(set, m).Box(new Vector3(0f, 0.53f, -6.5f),
                new Vector3(30f, 1.06f, 0.4f));
            Surfaces.Wood(set, m).Box(new Vector3(0f, 1.13f, -6.5f),
                new Vector3(30f, 0.09f, 0.58f));
            Surfaces.Paint(set, m).Box(new Vector3(0f, 1.02f, -6.28f),
                new Vector3(30f, 0.10f, 0.03f));
            // Slab and benches behind the firing point.
            Surfaces.Concrete(set, m).Plane(new Vector3(0f, 0.008f, -12.5f),
                new Vector2(24f, 11f));
            for (int i = 0; i < 3; i++)
            {
                float x = -5f + i * 5f;
                RangeProps.Bench(set, m, new Vector3(x, 0f, -15.2f), 60 + i);
                ColliderBox("Bench", t, new Vector3(x, 0.47f, -15.2f),
                    new Vector3(1.75f, 0.95f, 0.85f));
            }
            float[] strips = { -10f, -5f, 0f, 5f, 10f };
            foreach (float z in strips)
                Line(set, m, new Vector3(0f, 0f, z), new Vector2(28f, 0.14f), true);
            Finish(set, t, "Aim");
        }

        private static void BuildPeekArena(Transform parent, ArenaMaterials m)
        {
            MeshSet set;
            Transform t = Shell(parent, m, "PeekArena", ArenaLayout.Peek, out set);

            // The peek wall, derived from the gaps so geometry and bot
            // positions always agree. Painted edges mark each corner, and
            // the wall is precast panels with a timber cap.
            float edge = -16f;
            for (int i = 0; i <= ArenaLayout.PeekGapCentres.Length; i++)
            {
                float end = i < ArenaLayout.PeekGapCentres.Length
                    ? ArenaLayout.PeekGapCentres[i] - ArenaLayout.PeekGapWidth * 0.5f
                    : 16f;
                if (end > edge)
                {
                    Vector3 centre = new Vector3((edge + end) * 0.5f, 1.8f,
                        ArenaLayout.PeekWallZ);
                    Vector3 size = new Vector3(end - edge, 3.6f, 0.6f);
                    ColliderBox("PeekWall", t, centre, size);
                    RangeProps.ConcreteBlock(set, m, centre, size);
                }
                if (i < ArenaLayout.PeekGapCentres.Length)
                {
                    float centre = ArenaLayout.PeekGapCentres[i];
                    float half = ArenaLayout.PeekGapWidth * 0.5f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = centre + side * (half + 0.05f);
                        Surfaces.Paint(set, m).Box(
                            new Vector3(x, 1.8f, ArenaLayout.PeekWallZ - 0.32f),
                            new Vector3(0.1f, 3.6f, 0.06f));
                        Surfaces.White(set, m).Box(
                            new Vector3(x + side * 0.10f, 1.8f, ArenaLayout.PeekWallZ - 0.32f),
                            new Vector3(0.07f, 3.6f, 0.06f));
                    }
                    edge = centre + half;
                }
            }
            Surfaces.Wood(set, m).Box(new Vector3(0f, 3.65f, ArenaLayout.PeekWallZ),
                new Vector3(32f, 0.1f, 0.66f));

            // A little cover on the player's side, none of it on a sightline
            // from the spawn to a gap.
            Cover(set, m, t, "CrateL", new Vector3(-11f, 0.6f, -5f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 31);
            Cover(set, m, t, "CrateR", new Vector3(11f, 0.6f, -5f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 32);
            Line(set, m, new Vector3(0f, 0f, -12f), new Vector2(28f, 0.14f), true);
            Line(set, m, new Vector3(0f, 0f, 0f), new Vector2(28f, 0.14f), true);
            Finish(set, t, "Peek");
        }

        private static void BuildDuelArena(Transform parent, ArenaMaterials m)
        {
            MeshSet set;
            Transform t = Shell(parent, m, "DuelArena", ArenaLayout.Duel, out set);
            // Cover for both sides, all of it outside the bot's rectangle
            // (z 9..16) so its repositioning never clips a crate.
            Cover(set, m, t, "CentreBlock", new Vector3(0f, 1f, 0f),
                new Vector3(3f, 2f, 1f), 1, 41);
            Surfaces.Wood(set, m).Box(new Vector3(0f, 2.05f, 0f),
                new Vector3(3.1f, 0.1f, 1.1f));
            Cover(set, m, t, "PillarL", new Vector3(-10f, 1.6f, 0f),
                new Vector3(0.8f, 3.2f, 0.8f), 3, 42);
            Cover(set, m, t, "PillarR", new Vector3(10f, 1.6f, 0f),
                new Vector3(0.8f, 3.2f, 0.8f), 3, 43);
            Cover(set, m, t, "CrateNearL", new Vector3(-7f, 0.6f, -7f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 44);
            Cover(set, m, t, "CrateNearR", new Vector3(7f, 0.6f, -7f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 45);
            Cover(set, m, t, "CrateFarL", new Vector3(-7f, 0.6f, 6f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 46);
            Cover(set, m, t, "CrateFarR", new Vector3(7f, 0.6f, 6f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 47);
            Cover(set, m, t, "LowWallL", new Vector3(-4f, 0.55f, -12f),
                new Vector3(4f, 1.1f, 0.4f), 2, 48);
            Cover(set, m, t, "LowWallR", new Vector3(4f, 0.55f, -12f),
                new Vector3(4f, 1.1f, 0.4f), 2, 49);
            Line(set, m, new Vector3(0f, 0f, 0f), new Vector2(28f, 0.14f), true);
            Finish(set, t, "Duel");
        }

        private static void BuildFreeArena(Transform parent, ArenaMaterials m)
        {
            ArenaBounds b = ArenaLayout.Free;
            MeshSet set;
            Transform t = Shell(parent, m, "FreeArena", b, out set);
            // Empty on purpose, with a strip every 5 m so distances are
            // real. Nothing new stands in it: a target can be put anywhere
            // in this rectangle, so the scenery stays outside the walls.
            for (int z = -25; z <= 25; z += 5)
            {
                Line(set, m, new Vector3(0f, 0f, z),
                    new Vector2(40f, z == 0 ? 0.3f : 0.14f), true);
            }
            MarkerBoards(set, m, b, new[] { -20f, -10f, 0f, 10f, 20f });
            Finish(set, t, "Free");
        }

        // ---- Colliders ----------------------------------------------------------------

        /// <summary>One invisible box collider. Visuals are merged meshes,
        /// so a collider is its own small object and its size is stated
        /// once, at the size the mode shipped with.</summary>
        /// <summary>The bot range shell and its fixed furniture:
        /// crates and pillars off the centre lanes for 1v1 cover and
        /// rush approaches, distance lines, nothing where a bot at a
        /// set distance has to stand. Peek cover is pooled by
        /// BotSystem and placed per session.</summary>
        private static void BuildBotArena(Transform parent, ArenaMaterials m)
        {
            MeshSet set;
            Transform t = Shell(parent, m, "BotArena", ArenaLayout.Bot, out set);
            for (int z = -20; z <= 30; z += 10)
                Line(set, m, new Vector3(0f, 0f, z), new Vector2(48f, 0.14f), true);
            Line(set, m, new Vector3(0f, 0f, 2f), new Vector2(0.12f, 60f), false);
            Cover(set, m, t, "BotCrateL1", new Vector3(-9f, 0.6f, -8f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 71);
            Cover(set, m, t, "BotCrateR1", new Vector3(9f, 0.6f, -8f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 72);
            Cover(set, m, t, "BotBlockL", new Vector3(-14f, 1f, 6f),
                new Vector3(2.4f, 2f, 1.2f), 1, 73);
            Cover(set, m, t, "BotBlockR", new Vector3(14f, 1f, 6f),
                new Vector3(2.4f, 2f, 1.2f), 1, 74);
            Cover(set, m, t, "BotPillarL", new Vector3(-7f, 1.6f, 16f),
                new Vector3(0.8f, 3.2f, 0.8f), 3, 75);
            Cover(set, m, t, "BotPillarR", new Vector3(7f, 1.6f, 16f),
                new Vector3(0.8f, 3.2f, 0.8f), 3, 76);
            Cover(set, m, t, "BotLowL", new Vector3(-18f, 0.55f, 20f),
                new Vector3(4f, 1.1f, 0.4f), 2, 77);
            Cover(set, m, t, "BotLowR", new Vector3(18f, 0.55f, 20f),
                new Vector3(4f, 1.1f, 0.4f), 2, 78);
            Cover(set, m, t, "BotCrateL2", new Vector3(-11f, 0.6f, 28f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 79);
            Cover(set, m, t, "BotCrateR2", new Vector3(11f, 0.6f, 28f),
                new Vector3(1.2f, 1.2f, 1.2f), 0, 80);
            Finish(set, t, "Bot");
        }

        public static GameObject ColliderBox(string name, Transform parent,
            Vector3 position, Vector3 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.AddComponent<BoxCollider>().size = size;
            return go;
        }
    }
}
