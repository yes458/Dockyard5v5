using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Six original viewmodels, built in the same order as WeaponCatalog
    /// and put on the Viewmodel layer for the overlay camera. No imported
    /// mesh, texture, icon or third-party art of any kind.
    ///
    /// All six were rebuilt as real part lists -
    /// chamfered geometry, procedural brushed / stippled / checkered
    /// surfaces and a metal-against-polymer finish split, all from
    /// WeaponModelKit. Their reference frames set only broad proportions,
    /// palette and finish (black-gold-red rifle, silver streamlined rifle
    /// with violet crystal, gold-and-white claw knife with a blue-lit edge,
    /// dark pistol with violet light, white-and-blue bolt-action rifle,
    /// white-and-gold faceted revolver); no lettering, emblem, character,
    /// texture or skin layout is copied, every inlay and strip is an
    /// original arrangement, and no reference image enters the project.
    /// The Operator had no separate full-length side view, so its stock
    /// and overall length are inferred inside the old model's extents;
    /// see its method.
    ///
    /// Muzzles are the old ones; roots moved a little up and in (the old
    /// guns sat small in the corner) and rifle ADS pushed out with a
    /// lower sight line, so the sights are small and the stock comb no
    /// longer fills the bottom of the screen. Equip, reload, kick, bolt
    /// and swing are still root-space timers and need no child nodes.
    /// The iron
    /// sights were designed backwards from those ADS positions instead:
    /// at ADS the root sits at (0, adsY, adsZ) under a camera looking down
    /// +Z, so a sight point at local height -adsY projects to the exact
    /// centre of the screen whatever its Z. The *SightLineY
    /// constants are those heights, the front post tips end on them
    /// and the rear aperture / notch are centred on them. The two
    /// rifles are the exceptions, reworked 2026-12-15 against the
    /// player's own ADS pictures: no aperture stands on either centre.
    /// Thin screen-space shapes in the HUD (the Vandal's broken gold
    /// frame, the Phantom's rose-violet arch) do the aiming, and both
    /// rifles are held centred and well down under them - low
    /// housings, red shoulders or a low charm and wings, the whole
    /// top of each gun clear below its shape. Their anchors are the tops
    /// that have to stay down, and VerifyAnchors projects them. Sway and bob
    /// still move the whole gun a little while aiming (existing
    /// presentation, scaled to a quarter), so the sights sit on the
    /// crosshair at rest and breathe around it in motion, as before.
    ///
    /// Detail is built on both sides of every gun. The hip position is
    /// low-right, which means the camera mostly sees a gun's left side;
    /// right-side-only furniture would be detail nobody ever sees.
    /// </summary>
    internal static class ViewmodelBuilder
    {
        // ---- Anchors and sight lines (validation reads these) ------------------
        //
        // Hip roots pushed 60-70 mm out and raised 14-18 mm in the
        // 2026-12-15 hand rework: projected through the 47-degree
        // overlay, the old rifle grip tops sat on the bottom pixel row
        // and the right hands were literally out of the picture. The
        // guns read about a tenth smaller and the trigger finger,
        // thumb and upper grip are in frame; ADS positions, sight lines
        // and the sights themselves are untouched. The knife also came
        // down from 1.35 to 1.18 scale - at 1.35 its fist was a 116 mm
        // palm 34 cm from the eye.
        //
        // SightLineY must equal -AdsPosition.y for the sights to
        // land on the crosshair; VerifyAnchors below enforces it at setup,
        // and validation can assert the same identity from these fields.
        //
        // The Vandal has no sight line any more. Its ADS root is centred
        // and 73 mm lower and 180 mm nearer than the old aperture pose:
        // projected through the 47-degree overlay, the small front ring
        // tops out about 59% of the way down the screen (the HUD frame's
        // lower runs sit at about 57%), the wing tips and rear housing
        // lower again, and the buttpad's top is a sliver at the bottom
        // edge instead of the black oval that used to fill the lower
        // middle. Nearer matters as much as lower: at the old distance
        // the same drop would have left a small rifle in the corner of
        // an empty picture. The tops and stations below are the ones
        // the geometry is built to, so the projection checks in
        // VerifyAnchors and validation are about the real parts.

        internal static readonly Vector3 VandalRootPosition = new Vector3(0.172f, -0.110f, 0.66f);
        internal static readonly Vector3 VandalAdsPosition = new Vector3(0f, -0.178f, 0.80f);
        internal static readonly Vector3 VandalMuzzlePosition = new Vector3(0f, 0.02f, 0.68f);
        internal const float VandalRearSightTopY = 0.088f; // housing crest and its raised triangle
        internal const float VandalRearSightZ = -0.160f;
        internal const float VandalFrontSightTopY = 0.080f;
        internal const float VandalFrontSightZ = 0.420f;
        // The low red shoulders' highest corner, at their rear
        // station: 21 mm under the first version's salmon antennae,
        // which the v5 capture showed standing clear of the receiver
        // at 32 degrees in full RedGlow. These are deep enamel lofts
        // hugging the receiver's sides, tapering forward.
        internal const float VandalWingTipY = 0.075f;
        internal const float VandalWingTipZ = -0.005f;
        // The buttpad loft's own top and station: the part that must
        // not come back up into the picture as a flat black oval.
        internal const float VandalButtTopY = 0.032f;
        internal const float VandalButtZ = -0.460f;

        internal static readonly Vector3 PhantomRootPosition = new Vector3(0.172f, -0.110f, 0.66f);
        // The Phantom, reworked 2026-12-15 against the player's own
        // ADS picture (their call: that picture's arch, charm and
        // wings on this rifle, as original procedural geometry - no
        // character art, expression, lettering or texture from it).
        // Like the Vandal it has no sight line and no aperture: a
        // thin rose-violet horseshoe in the HUD
        // (PhantomAdsReticleLogic) does the aiming, and the rifle is
        // held centred and well down under it. Projected through the
        // 47-degree overlay the charm's ears, the highest thing on
        // the gun, land about 60% of the way down the screen - a
        // clear tenth of the height under the centre, so sway, bob
        // and kick cannot lift them into the crosshair - the front
        // nub and wings lower again, the butt off the bottom edge.
        // The tops below are the ones the geometry is built to.
        internal static readonly Vector3 PhantomAdsPosition = new Vector3(0f, -0.172f, 0.82f);
        internal static readonly Vector3 PhantomMuzzlePosition = new Vector3(0f, 0.02f, 0.69f);
        internal const float PhantomCharmTopY = 0.100f; // ear tips
        internal const float PhantomCharmZ = 0.005f;
        internal const float PhantomWingTopY = 0.089f;
        internal const float PhantomWingZ = -0.045f;
        internal const float PhantomFrontSightTopY = 0.062f;
        internal const float PhantomFrontSightZ = 0.340f;
        internal const float PhantomRearSightTopY = 0.080f;
        internal const float PhantomRearSightZ = -0.160f;
        internal const float PhantomButtTopY = -0.009f;
        internal const float PhantomButtZ = -0.452f;

        internal static readonly Vector3 GhostRootPosition = new Vector3(0.126f, -0.094f, 0.55f);
        internal static readonly Vector3 GhostAdsPosition = new Vector3(0f, -0.085f, 0.70f);
        internal static readonly Vector3 GhostMuzzlePosition = new Vector3(0f, 0.035f, 0.39f);
        internal const float GhostSightLineY = 0.085f;
        internal const float GhostFrontSightZ = 0.132f;
        internal const float GhostRearSightZ = -0.112f;

        internal static readonly Vector3 OperatorRootPosition = new Vector3(0.179f, -0.114f, 0.70f);
        internal static readonly Vector3 OperatorAdsPosition = new Vector3(0f, -0.122f, 0.82f);
        internal static readonly Vector3 OperatorMuzzlePosition = new Vector3(0f, 0.025f, 0.84f);
        // Scope optical axis. Scoped play hides the root behind the HUD
        // mask, but the axis still equals -OperatorAdsPosition.y.
        internal const float OperatorScopeLineY = 0.122f;
        internal const float OperatorScopeObjectiveZ = 0.238f;
        internal const float OperatorScopeEyepieceZ = -0.224f;
        // 2026-12-15 22:35 proportions pass (user video, generic
        // outline/ratios only): a five-round magazine is a short
        // stub - its baseplate sits about 70 mm above the grip's
        // foot, where v26's ran 140 mm below the receiver to grip
        // depth and the generic reload then pulled it 145 mm more.
        internal const float OperatorMagazineTopY = -0.058f;
        internal const float OperatorMagazineBottomY = -0.129f;
        internal const float OperatorGripBottomY = -0.198f;
        internal const float OperatorForendEndZ = 0.460f;

        internal static readonly Vector3 SheriffRootPosition = new Vector3(0.126f, -0.096f, 0.56f);
        internal static readonly Vector3 SheriffAdsPosition = new Vector3(0f, -0.095f, 0.70f);
        internal static readonly Vector3 SheriffMuzzlePosition = new Vector3(0f, 0.045f, 0.38f);
        internal const float SheriffSightLineY = 0.095f;
        internal const float SheriffFrontSightZ = 0.340f;
        internal const float SheriffRearSightZ = -0.090f;

        // Down and to the right from the old centred fist, same cant
        // (the heavy's compensating yaw is written against it): the
        // reference idle is a fist low right with the claw hooking up
        // to the right, not a blade standing in the middle.
        internal static readonly Vector3 KnifeRootPosition = new Vector3(0.098f, -0.108f, 0.390f);
        internal static readonly Vector3 KnifeMuzzlePosition = new Vector3(0f, 0.058f, 0.220f); // blade tip; root = ring centre
        // The claw profile itself, published so validation can hold
        // the anti-sickle invariants against the exact stations the
        // mesh is built from (see Knife). Five stations: root, one
        // collinear mid, the kink, the hook shoulder, the point.
        internal static readonly Vector3[] KnifeSpine =
        {
            new Vector3(0f, -0.018f, 0.100f), new Vector3(0f, -0.011f, 0.150f),
            new Vector3(0f, -0.004f, 0.196f), new Vector3(0f, 0.028f, 0.228f),
            new Vector3(0f, 0.058f, 0.220f)
        };
        internal static readonly Vector3[] KnifeEdge =
        {
            new Vector3(0f, 0.016f, 0.098f), new Vector3(0f, 0.023f, 0.146f),
            new Vector3(0f, 0.027f, 0.189f), new Vector3(0f, 0.042f, 0.213f),
            new Vector3(0f, 0.058f, 0.220f)
        };
        internal static readonly Vector3[] KnifeFacet =
        {
            new Vector3(0f, -0.002f, 0.099f), new Vector3(0f, 0.012f, 0.147f),
            new Vector3(0f, 0.022f, 0.190f), new Vector3(0f, 0.041f, 0.214f),
            new Vector3(0f, 0.058f, 0.220f)
        };

        // Rendered part names per rebuilt weapon, in build order. The
        // builder verifies the finished root against its list, so these
        // cannot drift from the geometry: validation can assert the counts
        // (43 / 40 / 45 / 34 / 37 / 21, in catalog order), uniqueness, and - after a scene build - that
        // WeaponModelKit.CountParts(root) equals the list length, since
        // the muzzle empty is the only child without a renderer.
        internal static readonly string[] VandalParts =
        {
            "ReceiverUpper", "ReceiverLower", "ReceiverPanels", "GoldInlays",
            "EjectionPorts", "BoltCarrier", "ChargingHandles", "TopRail",
            "RailTeeth", "RearSight", "FrontSight", "GasBlock", "GasTube",
            "Handguard", "HandguardVents", "HandguardTrim", "Barrel",
            "BarrelCollar", "MuzzleBrake", "MuzzlePorts", "MuzzleBore",
            "MagazineWell", "Magazine", "MagazineRibs", "MagazineBaseplate",
            "Grip", "GripBase", "TriggerGuard", "Trigger", "Controls",
            "Stock", "StockCheek", "StockTrim", "Buttpad", "RedCore", "SightAccents",
            "HeroPlates", "HeroGold", "RightHandGloveBody", "RightHandGlove", "LeftHandGloveBody", "LeftHandGlove", "Sleeves"
        };

        internal static readonly string[] PhantomParts =
        {
            "ReceiverUpper", "ReceiverLower", "SideShells", "AmethystInlays",
            "EjectionPorts", "BoltCarrier", "ChargingHandle", "TopSpine",
            "RearSight", "FrontSight", "Handguard", "HandguardVents",
            "EnergyChannel", "Barrel", "Suppressor", "SuppressorRings",
            "MuzzleCrystal", "MuzzleBore", "MagazineWell", "MagazineCrystal",
            "MagazineFrame", "Grip", "GripInlay", "TriggerGuard", "Trigger",
            "Controls", "Stock", "StockCrystal", "StockTrim", "GlowStrips",
            "SightCharm", "CharmWings", "CharmFace", "HeroViolet", "HeroSilver", "RightHandGloveBody", "RightHandGlove", "LeftHandGloveBody", "LeftHandGlove", "Sleeves"
        };

        internal static readonly string[] GhostParts =
        {
            "Slide", "SlideTopRib", "SlideInlays", "SlideSerrations",
            "EjectionPort", "BarrelHood", "Frame", "DustCoverRail",
            "BarrelStub", "Suppressor", "SuppressorRings", "SuppressorVents",
            "SuppressorEndCap", "MuzzleBore", "Grip", "GripPanels",
            "MagazineBaseplate", "TriggerGuard", "Trigger", "RearSight",
            "FrontSight", "Beavertail", "Hammer", "Controls", "EnergyVeins",
            "GlowRings", "SightDots", "HeroViolet", "HeroDark", "RightHandGloveBody", "RightHandGlove", "LeftHandGloveBody", "LeftHandGlove", "Sleeves"
        };

        internal static readonly string[] OperatorParts =
        {
            "ReceiverCore", "ReceiverShells", "LowerChassis", "TopSpine",
            "EnergyWindowFrames", "EnergyCores", "EjectionPorts", "BoltBody",
            "BoltHandle", "BoltKnob", "ScopeMounts", "ScopeRings",
            "ScopeTube", "ScopeObjective", "ScopeEyepiece", "ScopeTurrets",
            "ScopeLenses", "ScopeGlowRings", "Forend", "ForendVents",
            "Barrel", "BarrelCollars", "MuzzleBrake", "MuzzlePorts",
            "MuzzleBore", "MagazineWell", "Magazine", "MagazineBaseplate",
            "Grip", "GripPanels", "TriggerGuard", "Trigger",
            "Controls", "Stock", "StockInserts", "CheekRest",
            "Buttpad", "GlowStrips", "HeroWindow", "HeroShell", "RightHandGloveBody", "RightHandGlove", "LeftHandGloveBody", "LeftHandGlove", "Sleeves"
        };

        internal static readonly string[] SheriffParts =
        {
            "FrameCore", "FrameArmor", "TopStrap", "Cylinder",
            "CylinderFlutes", "CylinderChambers", "CylinderTrim", "Crane",
            "EjectorRod", "BarrelCore", "BarrelArmor", "BarrelFacets",
            "TopRib", "Underlug", "MuzzleCrown", "MuzzleBore",
            "FrontSight", "RearSight", "Hammer", "TriggerGuard",
            "Trigger", "GripCore", "GripArmor", "GripInlays",
            "Backstrap", "ButtCap", "Controls", "GoldSeams",
            "EnergyCore", "SightDots", "HeroFacets", "HeroGold", "RightHandGloveBody", "RightHandGlove", "LeftHandGloveBody", "LeftHandGlove", "Sleeves"
        };

        internal static readonly string[] KnifeParts =
        {
            "BladeGold", "BladeWhite", "EdgeGlow", "FacetSeam", "SpineTrim", "Guard",
            "Bolster", "HandleCore", "WhiteScales", "ScaleInlays",
            "GripGrooves", "Pins", "FingerRing", "RingGlow", "Pommel",
            "RightHandGloveBody", "KnifeFingers", "KnifeThumb",
            "RightHandGlove", "Sleeves", "KnifeUpperArm"
        };

        // ---- Blender path (2026-12-16) ------------------------------------
        //
        // Default and only build path: FBX models exported by
        // Tools/blender/build_viewmodels_bpy.py, sockets from
        // ViewmodelConfig, vertex-colour slots decoded against the config,
        // one shared glove-arm rig on Animation Rigging. The procedural
        // builders below are a regression reference and are NOT called; a
        // missing FBX fails setup with the exact file and command, because
        // quietly drawing the old guns would be a lie about what shipped.

        private static GloveArmRig _armRig;
        private static Transform _rightTarget, _leftTarget;
        private static ViewmodelConfig _config;

        public static void BuildAll(Transform camera, Stage3Assets a,
            out Transform[] roots, out Transform[] muzzles, out Vector3[] adsPositions)
        {
            // 2026-12-16 visual rework, after the player's real-machine
            // verdict that the Blender/IK round was uglier than the old
            // guns on every weapon and the hands read as robots: first
            // person is the restored procedural geometry below (the
            // accepted v26/Bot-round proportions, sight lines, part
            // density and per-weapon baked hand contact), with muted
            // materials, full gloves and true pivots for the parts the
            // animation system rotates. The FBX viewmodels and IK arms
            // are no longer built (files stay, unused; third-person low
            // models still load in BotWeaponMount). Animation Rigging
            // is therefore not used in first person: hands ride the
            // weapon root, so contact cannot drift, and the knife
            // finger/thumb groups keep their own logic. Original art
            // throughout; references set only category outline,
            // proportion, screen placement and functional part position.
            BuildViewmodelLights(camera);
            _config = a.Viewmodels;
            if (_config == null)
                throw new InvalidOperationException(
                    "ViewmodelConfig asset missing from Stage3Assets.");
            _config.EnsureDefaults();
            VerifyAnchors(_config);
            WeaponModelKit.Palette palette = WeaponModelKit.EnsurePalette();

            Transform viewmodelRoot = Node("ViewmodelRoot", camera);
            Transform adsPivot = Node("ADSPivot", viewmodelRoot);
            Transform recoil = Node("VisualRecoil", adsPivot);
            _rightTarget = Node("RightHandTarget", viewmodelRoot);
            _leftTarget = Node("LeftHandTarget", viewmodelRoot);
            _armRig = null;

            // Seven roots: the six presentations, then the match's
            // starting pistol appended (below). ViewmodelConfig stays
            // six - its placements, validation and the viewer are the
            // range catalogue, and the pistol borrows the Ghost's hip
            // placement and sockets rather than growing a seventh
            // presentation nobody tuned.
            roots = new Transform[7];
            muzzles = new Transform[7];
            adsPositions = new Vector3[7];
            for (int i = 0; i < 6; i++)
            {
                WeaponPresentationData weapon = _config.Weapons[i];
                Transform anchor = Node(weapon.Id + " Viewmodel", recoil);
                anchor.localPosition = weapon.HipPosition;
                anchor.localRotation = Quaternion.Euler(weapon.HipEuler);
                if (i == 5)
                    anchor.localScale = Vector3.one * 1.18f;
                // Sockets first, so exact-name lookup finds the socket
                // node rather than a same-named mesh part (Grip,
                // EjectionPort). Muzzle is made by the geometry itself.
                for (int n = 0; n < weapon.Sockets.Length; n++)
                {
                    if (weapon.Sockets[n].Name == "Muzzle")
                        continue;
                    Transform socket = Node(weapon.Sockets[n].Name, anchor);
                    socket.localPosition = weapon.Sockets[n].Position;
                    socket.localRotation =
                        Quaternion.Euler(weapon.Sockets[n].Euler);
                }
                muzzles[i] = i == 0 ? Vandal(anchor, palette)
                    : i == 1 ? Phantom(anchor, palette)
                    : i == 2 ? Operator(anchor, palette)
                    : i == 3 ? Ghost(anchor, palette)
                    : i == 4 ? Sheriff(anchor, palette)
                    : Knife(anchor, palette);
                // Parts the animation rotates were baked in root space
                // with the origin as pivot; give them their real axes.
                if (i == 3)
                    Repivot(anchor, "Hammer", new Vector3(0f, 0.020f, -0.145f));
                if (i == 4)
                {
                    Repivot(anchor, "Cylinder", new Vector3(0f, 0.016f, 0f));
                    Repivot(anchor, "CylinderFlutes", new Vector3(0f, 0.016f, 0f));
                    Repivot(anchor, "CylinderChambers", new Vector3(0f, 0.016f, 0f));
                    Repivot(anchor, "Hammer", new Vector3(0f, 0.020f, -0.115f));
                }
                string[] absent = OriginalWeaponModels.MissingParts(anchor, i);
                if (absent.Length > 0)
                    throw new InvalidOperationException(weapon.Id
                        + " procedural model is missing contract names: "
                        + string.Join(", ", absent));
                roots[i] = anchor;
                adsPositions[i] = weapon.AdsPosition;
                SetLayerRecursive(anchor.gameObject, GameLayers.Viewmodel);
                anchor.gameObject.SetActive(i == 0);
            }
            roots[6] = StartingPistol(roots[3], recoil, palette,
                out muzzles[6]);
            // Unused, as every sidearm's is: the aim amount never leaves
            // zero for a sidearm. Carried so the arrays stay one length.
            adsPositions[6] = adsPositions[3];
            SetLayerRecursive(viewmodelRoot.gameObject, GameLayers.Viewmodel);
        }

        /// <summary>
        /// The starting pistol (match stage 2): an original simplified
        /// placeholder, and honestly that. It is this project's own
        /// procedural pistol with everything that made the Ghost the
        /// Ghost taken off - no suppressor, rings, vents, energy veins,
        /// glow or hero inlay - in plain steel and polymer, the muzzle
        /// back at the barrel stub. The slide, hammer, magazine
        /// baseplate, trigger, hands and sockets are the real parts, so
        /// equip, fire cycling, both reloads and inspect run the same
        /// animation paths as any other gun; what it does not have is a
        /// silhouette of its own, and no capture should claim one.
        ///
        /// A clone, not a second Ghost() call: the part meshes are
        /// shared assets refilled in place, and Repivot has already
        /// shifted the hammer's vertices onto its axis - rebuilding the
        /// geometry would refill that mesh in root space and leave the
        /// Ghost's hammer orbiting a pivot it no longer sits on.
        /// </summary>
        private static Transform StartingPistol(Transform ghost,
            Transform parent, WeaponModelKit.Palette palette,
            out Transform muzzle)
        {
            GameObject clone = UnityEngine.Object.Instantiate(
                ghost.gameObject, parent, false);
            clone.name = WeaponIds.StartingPistol + " Viewmodel";
            string[] stripped =
            {
                "Suppressor", "SuppressorRings", "SuppressorVents",
                "SuppressorEndCap", "MuzzleBore", "EnergyVeins",
                "GlowRings", "SightDots", "HeroViolet", "HeroDark"
            };
            for (int i = 0; i < stripped.Length; i++)
            {
                Transform part = clone.transform.Find(stripped[i]);
                if (part != null)
                    UnityEngine.Object.DestroyImmediate(part.gameObject);
            }
            // By renderer, not by Find: a socket node shares the Grip
            // and EjectionPort names and comes first in the hierarchy.
            MeshRenderer[] renderers =
                clone.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                string name = renderers[i].gameObject.name;
                if (name == "Slide")
                    renderers[i].sharedMaterial = palette.SteelBlack;
                else if (name == "SlideTopRib" || name == "SlideInlays")
                    renderers[i].sharedMaterial = palette.SteelSatin;
                else if (name == "Frame" || name == "Grip" ||
                        name == "TriggerGuard" || name == "Beavertail")
                    renderers[i].sharedMaterial = palette.PolymerBlack;
            }
            muzzle = clone.transform.Find("Muzzle");
            if (muzzle == null)
                throw new InvalidOperationException(
                    "Starting pistol viewmodel has no Muzzle socket.");
            // The barrel stub the suppressor used to cover, not the
            // suppressor's end 19 cm further out: tracers and flash
            // start where the gun now ends.
            muzzle.localPosition = new Vector3(0f, 0.035f, 0.20f);
            string[] required =
            {
                "Slide", "Hammer", "MagazineBaseplate", "Trigger",
                "Muzzle", "EjectionPort", "MagazineSocket", "Grip",
                "Foregrip", "ADSPoint"
            };
            for (int i = 0; i < required.Length; i++)
                if (WeaponViewmodels.FindDeep(clone.transform,
                        required[i]) == null)
                    throw new InvalidOperationException(
                        "Starting pistol viewmodel is missing " +
                        required[i] + ".");
            clone.SetActive(false);
            return clone.transform;
        }

        /// <summary>Move a baked part's pivot to its real axis: vertices
        /// shift by -centre, the transform takes centre. Meshes are
        /// refilled in place every setup, so this never accumulates.</summary>
        private static void Repivot(Transform root, string name, Vector3 centre)
        {
            Transform part = root.Find(name);
            MeshFilter filter = part != null ? part.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null)
                throw new InvalidOperationException("Repivot: no mesh " + name);
            Mesh mesh = filter.sharedMesh;
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] -= centre;
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            UnityEditor.EditorUtility.SetDirty(mesh);
            part.localPosition = centre;
        }

        /// <summary>Second half, once WeaponViewmodels exists: presentation
        /// tuning, theme colours, the arm rig and the viewer. Called by
        /// RangeSceneBuilder; the rig graph is built once, never per switch.</summary>
        public static ViewmodelViewer FinishPresentation(WeaponViewmodels viewmodels,
            GameSettings settings, WeaponData[] weapons, GameObject host)
        {
            if (_config == null || viewmodels == null)
                return null;
            viewmodels.ConfigurePresentation(settings, weapons, _config.Motion,
                _config.Effects, _config.GloveColor);
            viewmodels.SetThemeColours(_config.EmissionColours(),
                _config.EmissionIntensities());
            if (_armRig != null)
                _armRig.Configure(_config, viewmodels, _rightTarget, _leftTarget);
            ViewmodelViewer viewer = host.GetComponent<ViewmodelViewer>()
                ?? host.AddComponent<ViewmodelViewer>();
            viewer.Configure(viewmodels, weapons, settings);
            return viewer;
        }

        private static Transform Node(string name, Transform parent)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static Material ViewmodelMaterial(string name, float lighting)
        {
            string path = Stage4Build.Root + "/Materials/" + name + ".mat";
            Material material =
                UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(
                    Stage4Build.Root
                    + "/Resources/Shaders/ViewmodelVertexColor.shader");
                if (shader == null)
                    throw new InvalidOperationException(
                        "ViewmodelVertexColor shader missing.");
                material = new Material(shader) { name = name };
                UnityEditor.AssetDatabase.CreateAsset(material, path);
            }
            material.SetFloat("_UseLighting", lighting);
            UnityEditor.EditorUtility.SetDirty(material);
            return material;
        }

        private static void Dress(Transform root, string id, Color[] palette)
        {
            Material lit = ViewmodelMaterial("ViewmodelLit", 1f);
            Material emission = ViewmodelMaterial("ViewmodelEmission", 0f);
            string folder = OriginalWeaponModels.ViewmodelFolder + "/Generated";
            if (!UnityEditor.AssetDatabase.IsValidFolder(folder))
                UnityEditor.AssetDatabase.CreateFolder(
                    OriginalWeaponModels.ViewmodelFolder, "Generated");
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Mesh source = ViewmodelMeshData.MeshOf(renderers[i]);
                if (source != null)
                {
                    string path = folder + "/" + id + "_"
                        + renderers[i].gameObject.name + ".asset";
                    Mesh decoded = ViewmodelMeshData.DecodedCopy(source, palette);
                    Mesh existing =
                        UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (existing == null)
                    {
                        UnityEditor.AssetDatabase.CreateAsset(decoded, path);
                        existing = decoded;
                    }
                    else
                    {
                        UnityEditor.EditorUtility.CopySerialized(decoded, existing);
                        UnityEditor.EditorUtility.SetDirty(existing);
                    }
                    SkinnedMeshRenderer skinned =
                        renderers[i] as SkinnedMeshRenderer;
                    if (skinned != null)
                        skinned.sharedMesh = existing;
                    else
                        renderers[i].GetComponent<MeshFilter>().sharedMesh = existing;
                }
                string name = renderers[i].gameObject.name;
                renderers[i].sharedMaterial = name.Contains("Glow") ||
                    name.Contains("Halo") || name.Contains("Orbit")
                    ? emission : lit;
                renderers[i].shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
            }
        }

        // ---- The six guns ---------------------------------------------------------
        //
        // Geometry is written out part by part in root space (+Z to the
        // muzzle, metres). Bodies are lofts through rounded stations,
        // shells sit over dark cores with real gaps, and every part is
        // one mesh in one shared material, so the part counts validation
        // asserts are also the renderer counts. Cloud previews of this
        // exact data live in PreviewChecks/.

        /// <summary>
        /// Long, low black/gold/red rifle, original platework throughout:
        /// a dark lofted core, satin plates separated by real gaps, a long
        /// pale wedge handguard over the front half, slim gold barrel and
        /// segmented muzzle, deep curved magazine and a low red comb. No
        /// lettering or emblem of any kind. Nothing tall stands on the
        /// top: a low sloped rear housing carrying a thin red triangle,
        /// two red wings swept up and out over a gold cradle, and a small
        /// front ring on the gas block - furniture for the HUD's broken
        /// gold ADS frame to sit over, not sights to look through, so
        /// hip and ADS show the same gun and neither has an aperture in
        /// the middle of it.
        /// </summary>
        private static Transform Vandal(Transform t, WeaponModelKit.Palette p)
        {
            ModelPart(t, "Vandal", "ReceiverUpper", p.SteelBlack, B()
                .Loft(new[] { new Vector4(-0.245f, 0.01f, 0.052f, 0.064f), new Vector4(-0.225f, 0.013f, 0.068f, 0.078f), new Vector4(-0.16f, 0.014f, 0.072f, 0.082f), new Vector4(-0.02f, 0.014f, 0.072f, 0.082f), new Vector4(0.08f, 0.013f, 0.068f, 0.078f), new Vector4(0.135f, 0.012f, 0.06f, 0.07f), new Vector4(0.16f, 0.012f, 0.052f, 0.062f) }, 0.5f)
                .Loft(new[] { new Vector4(0.12f, 0.01f, 0.05f, 0.058f), new Vector4(0.25f, 0.008f, 0.046f, 0.052f), new Vector4(0.38f, 0.01f, 0.04f, 0.044f), new Vector4(0.465f, 0.014f, 0.032f, 0.036f) }, 0.55f)
                .Box(V(0f, 0.052f, -0.235f), V(0.046f, 0.018f, 0.03f), V(-10f, 0f, 0f)));
            ModelPart(t, "Vandal", "ReceiverLower", p.SteelBlack, B()
                .Loft(new[] { new Vector4(-0.215f, -0.034f, 0.046f, 0.04f), new Vector4(-0.18f, -0.037f, 0.058f, 0.048f), new Vector4(-0.05f, -0.038f, 0.058f, 0.048f), new Vector4(0.06f, -0.036f, 0.054f, 0.044f), new Vector4(0.115f, -0.03f, 0.046f, 0.036f) }, 0.5f)
                .Box(V(0f, -0.06f, -0.075f), V(0.042f, 0.014f, 0.15f), V(0f, 0f, 0f)));
            ModelPart(t, "Vandal", "ReceiverPanels", p.SteelSatin, B()
                .ExtrudeYZ(new[] { new Vector2(-0.215f, -0.012f), new Vector2(-0.2f, 0.038f), new Vector2(-0.13f, 0.047f), new Vector2(-0.105f, 0.01f), new Vector2(-0.125f, -0.018f), new Vector2(-0.19f, -0.02f) }, 0.005f, -0.0365f)
                .ExtrudeYZ(new[] { new Vector2(-0.095f, 0.044f), new Vector2(-0.01f, 0.047f), new Vector2(0f, 0.012f), new Vector2(-0.03f, -0.016f), new Vector2(-0.09f, -0.01f) }, 0.005f, -0.0365f)
                .ExtrudeYZ(new[] { new Vector2(0.012f, 0.04f), new Vector2(0.085f, 0.036f), new Vector2(0.115f, 0.006f), new Vector2(0.085f, -0.018f), new Vector2(0.02f, -0.012f) }, 0.005f, -0.0355f)
                .Box(V(-0.0305f, -0.04f, -0.045f), V(0.004f, 0.03f, 0.17f), V(0f, 0f, 0f))
                .Box(V(-0.037f, 0.05f, -0.05f), V(0.004f, 0.006f, 0.3f), V(0f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.215f, -0.012f), new Vector2(-0.2f, 0.038f), new Vector2(-0.13f, 0.047f), new Vector2(-0.105f, 0.01f), new Vector2(-0.125f, -0.018f), new Vector2(-0.19f, -0.02f) }, 0.005f, 0.0365f)
                .ExtrudeYZ(new[] { new Vector2(-0.095f, 0.044f), new Vector2(-0.01f, 0.047f), new Vector2(0f, 0.012f), new Vector2(-0.03f, -0.016f), new Vector2(-0.09f, -0.01f) }, 0.005f, 0.0365f)
                .ExtrudeYZ(new[] { new Vector2(0.012f, 0.04f), new Vector2(0.085f, 0.036f), new Vector2(0.115f, 0.006f), new Vector2(0.085f, -0.018f), new Vector2(0.02f, -0.012f) }, 0.005f, 0.0355f)
                .Box(V(0.0305f, -0.04f, -0.045f), V(0.004f, 0.03f, 0.17f), V(0f, 0f, 0f))
                .Box(V(0.037f, 0.05f, -0.05f), V(0.004f, 0.006f, 0.3f), V(0f, 0f, 0f)));
            ModelPart(t, "Vandal", "GoldInlays", p.Gold, B()
                .ExtrudeYZ(new[] { new Vector2(-0.195f, 0.002f), new Vector2(-0.165f, 0.032f), new Vector2(-0.125f, 0.034f), new Vector2(-0.135f, 0.002f), new Vector2(-0.17f, -0.01f) }, 0.004f, -0.04f)
                .ExtrudeYZ(new[] { new Vector2(-0.075f, 0.03f), new Vector2(-0.025f, 0.034f), new Vector2(-0.035f, 0.006f), new Vector2(-0.07f, -0.002f) }, 0.004f, -0.04f)
                .ExtrudeYZ(new[] { new Vector2(0.03f, 0.026f), new Vector2(0.075f, 0.024f), new Vector2(0.095f, 0.002f), new Vector2(0.055f, -0.008f), new Vector2(0.028f, 0.002f) }, 0.004f, -0.039f)
                .Box(V(-0.033f, -0.052f, 0.015f), V(0.0035f, 0.008f, 0.085f), V(8f, 0f, 0f))
                .Box(V(-0.04f, -0.016f, -0.155f), V(0.0035f, 0.006f, 0.07f), V(-6f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.195f, 0.002f), new Vector2(-0.165f, 0.032f), new Vector2(-0.125f, 0.034f), new Vector2(-0.135f, 0.002f), new Vector2(-0.17f, -0.01f) }, 0.004f, 0.04f)
                .ExtrudeYZ(new[] { new Vector2(-0.075f, 0.03f), new Vector2(-0.025f, 0.034f), new Vector2(-0.035f, 0.006f), new Vector2(-0.07f, -0.002f) }, 0.004f, 0.04f)
                .ExtrudeYZ(new[] { new Vector2(0.03f, 0.026f), new Vector2(0.075f, 0.024f), new Vector2(0.095f, 0.002f), new Vector2(0.055f, -0.008f), new Vector2(0.028f, 0.002f) }, 0.004f, 0.039f)
                .Box(V(0.033f, -0.052f, 0.015f), V(0.0035f, 0.008f, 0.085f), V(8f, 0f, 0f))
                .Box(V(0.04f, -0.016f, -0.155f), V(0.0035f, 0.006f, 0.07f), V(-6f, 0f, 0f)));
            ModelPart(t, "Vandal", "EjectionPorts", p.DarkInset, B()
                .Box(V(-0.0375f, 0.032f, 0.055f), V(0.005f, 0.024f, 0.095f), V(0f, 0f, 0f))
                .Box(V(-0.038f, -0.02f, -0.1f), V(0.004f, 0.005f, 0.18f), V(0f, 0f, 0f))
                .Box(V(-0.032f, -0.062f, -0.045f), V(0.004f, 0.004f, 0.15f), V(0f, 0f, 0f))
                .Box(V(0.0375f, 0.032f, 0.055f), V(0.005f, 0.024f, 0.095f), V(0f, 0f, 0f))
                .Box(V(0.038f, -0.02f, -0.1f), V(0.004f, 0.005f, 0.18f), V(0f, 0f, 0f))
                .Box(V(0.032f, -0.062f, -0.045f), V(0.004f, 0.004f, 0.15f), V(0f, 0f, 0f)));
            ModelPart(t, "Vandal", "BoltCarrier", p.GoldDark, B()
                .Box(V(-0.039f, 0.032f, 0.038f), V(0.004f, 0.015f, 0.052f), V(0f, 0f, 0f))
                .Box(V(-0.04f, 0.032f, 0.072f), V(0.003f, 0.009f, 0.018f), V(0f, 0f, 0f))
                .Box(V(0.039f, 0.032f, 0.038f), V(0.004f, 0.015f, 0.052f), V(0f, 0f, 0f))
                .Box(V(0.04f, 0.032f, 0.072f), V(0.003f, 0.009f, 0.018f), V(0f, 0f, 0f)));
            ModelPart(t, "Vandal", "ChargingHandles", p.SteelBlack, B()
                .Box(V(0f, 0.04f, -0.248f), V(0.018f, 0.01f, 0.035f), V(0f, 0f, 0f))
                .Box(V(-0.03f, 0.04f, -0.26f), V(0.038f, 0.011f, 0.018f), V(0f, 8f, 0f))
                .Box(V(0.03f, 0.04f, -0.26f), V(0.038f, 0.011f, 0.018f), V(0f, -8f, 0f))
                .Cylinder(V(0f, 0.04f, -0.26f), 0.0045f, 0.076f, V(0f, 90f, 0f), 10));
            ModelPart(t, "Vandal", "TopRail", p.SteelBlack, B()
                .Box(V(0f, 0.057f, -0.02f), V(0.026f, 0.007f, 0.4f), V(0f, 0f, 0f))
                .Box(V(0f, 0.053f, 0.3f), V(0.02f, 0.006f, 0.26f), V(0f, 0f, 0f)));
            ModelPart(t, "Vandal", "RailTeeth", p.SteelSatin, B()
                .Box(V(0f, 0.0635f, -0.2f), V(0.034f, 0.006f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0635f, -0.173f), V(0.034f, 0.006f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0635f, -0.146f), V(0.034f, 0.006f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0635f, -0.119f), V(0.034f, 0.006f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0635f, -0.092f), V(0.034f, 0.006f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0635f, -0.065f), V(0.034f, 0.006f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0635f, -0.038f), V(0.034f, 0.006f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0635f, -0.011f), V(0.034f, 0.006f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0635f, 0.016f), V(0.034f, 0.006f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0595f, 0.2f), V(0.028f, 0.005f, 0.013f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0595f, 0.23f), V(0.028f, 0.005f, 0.013f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0595f, 0.26f), V(0.028f, 0.005f, 0.013f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0595f, 0.29f), V(0.028f, 0.005f, 0.013f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0595f, 0.32f), V(0.028f, 0.005f, 0.013f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0595f, 0.35f), V(0.028f, 0.005f, 0.013f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0595f, 0.38f), V(0.028f, 0.005f, 0.013f), V(0f, 0f, 0f)));
            // The low rear housing: one sloped loft cresting just
            // under VandalRearSightTopY at VandalRearSightZ (the lit
            // triangle on it is the last two millimetres), falling away
            // behind and in front, on a shallow base with a small
            // adjuster each side kept below the crest. The red triangle
            // that rides its top is in SightAccents, with the wings.
            ModelPart(t, "Vandal", "RearSight", p.SteelBlack, B()
                .Box(V(0f, 0.060f, -0.165f), V(0.048f, 0.009f, 0.170f), V(0f, 0f, 0f))
                .Loft(new[] { new Vector4(-0.245f, 0.064f, 0.042f, 0.024f), new Vector4(-0.205f, 0.067f, 0.052f, 0.030f), new Vector4(VandalRearSightZ, 0.068f, 0.050f, 0.030f), new Vector4(-0.115f, 0.066f, 0.042f, 0.028f), new Vector4(-0.082f, 0.061f, 0.032f, 0.018f) }, 0.38f)
                .Box(V(0f, 0.066f, -0.248f), V(0.034f, 0.018f, 0.008f), V(-14f, 0f, 0f))
                .Cylinder(V(0.028f, 0.064f, -0.195f), 0.0065f, 0.008f, V(0f, 90f, 0f), 14)
                .Cylinder(V(-0.028f, 0.064f, -0.195f), 0.0065f, 0.008f, V(0f, 90f, 0f), 14)
                .Box(V(-0.026f, 0.058f, -0.120f), V(0.005f, 0.010f, 0.055f), V(0f, 0f, 0f))
                .Box(V(0.026f, 0.058f, -0.120f), V(0.005f, 0.010f, 0.055f), V(0f, 0f, 0f)));
            // A small ring on a short post, its top exactly
            // VandalFrontSightTopY: read from behind it is the highest
            // thing on the gun and still well under the frame, and from
            // the hip it is a nub on the gas block, not a tower.
            ModelPart(t, "Vandal", "FrontSight", p.SteelBlack, B()
                .Box(V(0f, 0.055f, VandalFrontSightZ), V(0.024f, 0.008f, 0.026f), V(0f, 0f, 0f))
                .Box(V(0f, 0.062f, VandalFrontSightZ), V(0.0035f, 0.014f, 0.004f), V(0f, 0f, 0f))
                .Torus(V(0f, 0.0705f, VandalFrontSightZ), 0.0078f, 0.0017f, V(0f, 0f, 0f), 24, 8)
                .Cylinder(V(0f, 0.058f, VandalFrontSightZ), 0.0045f, 0.028f, V(0f, 90f, 0f), 10));
            ModelPart(t, "Vandal", "GasBlock", p.SteelBlack, B()
                .Loft(new[] { new Vector4(0.395f, 0.018f, 0.038f, 0.062f), new Vector4(0.42f, 0.02f, 0.042f, 0.068f), new Vector4(0.445f, 0.018f, 0.036f, 0.058f) }, 0.5f)
                .Cylinder(V(0f, 0.02f, 0.42f), 0.019f, 0.056f, V(0f, 0f, 0f), 18)
                .Cylinder(V(0f, 0.042f, 0.42f), 0.004f, 0.05f, V(0f, 90f, 0f), 10));
            ModelPart(t, "Vandal", "GasTube", p.GoldDark, B()
                .Cylinder(V(0f, 0.046f, 0.285f), 0.0075f, 0.25f, V(0f, 0f, 0f), 14)
                .Cylinder(V(0f, 0.046f, 0.175f), 0.0105f, 0.024f, V(0f, 0f, 0f), 14)
                .Cylinder(V(0f, 0.046f, 0.395f), 0.01f, 0.018f, V(0f, 0f, 0f), 14));
            ModelPart(t, "Vandal", "Handguard", p.Silver, B()
                .Loft(new[] { new Vector4(0.135f, -0.002f, 0.062f, 0.072f), new Vector4(0.18f, -0.004f, 0.066f, 0.076f), new Vector4(0.27f, -0.003f, 0.062f, 0.07f), new Vector4(0.36f, 0f, 0.055f, 0.062f), new Vector4(0.435f, 0.004f, 0.046f, 0.052f), new Vector4(0.47f, 0.008f, 0.038f, 0.042f) }, 0.52f)
                .Loft(new[] { new Vector4(0.16f, -0.038f, 0.05f, 0.022f), new Vector4(0.28f, -0.036f, 0.047f, 0.02f), new Vector4(0.4f, -0.028f, 0.04f, 0.017f), new Vector4(0.455f, -0.02f, 0.032f, 0.014f) }, 0.6f));
            ModelPart(t, "Vandal", "HandguardVents", p.DarkInset, B()
                .Box(V(-0.0345f, 0.006f, 0.185f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(-0.0335f, -0.02f, 0.197f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(-0.0329f, 0.006f, 0.229f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(-0.0319f, -0.02f, 0.241f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(-0.0313f, 0.006f, 0.273f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(-0.0303f, -0.02f, 0.285f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(-0.0297f, 0.006f, 0.317f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(-0.0287f, -0.02f, 0.329f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(-0.0281f, 0.006f, 0.361f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(-0.0271f, -0.02f, 0.373f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(-0.0265f, 0.006f, 0.405f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(-0.0255f, -0.02f, 0.417f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(-0.034f, 0.028f, 0.29f), V(0.004f, 0.005f, 0.24f), V(0f, 0f, 0f))
                .Box(V(0.0345f, 0.006f, 0.185f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(0.0335f, -0.02f, 0.197f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(0.0329f, 0.006f, 0.229f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(0.0319f, -0.02f, 0.241f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(0.0313f, 0.006f, 0.273f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(0.0303f, -0.02f, 0.285f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(0.0297f, 0.006f, 0.317f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(0.0287f, -0.02f, 0.329f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(0.0281f, 0.006f, 0.361f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(0.0271f, -0.02f, 0.373f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(0.0265f, 0.006f, 0.405f), V(0.0045f, 0.012f, 0.028f), V(-16f, 0f, 0f))
                .Box(V(0.0255f, -0.02f, 0.417f), V(0.004f, 0.007f, 0.024f), V(-16f, 0f, 0f))
                .Box(V(0.034f, 0.028f, 0.29f), V(0.004f, 0.005f, 0.24f), V(0f, 0f, 0f)));
            ModelPart(t, "Vandal", "HandguardTrim", p.Gold, B()
                .Box(V(0f, -0.001f, 0.15f), V(0.07f, 0.08f, 0.011f), V(0f, 0f, 0f))
                .Box(V(0f, 0.006f, 0.452f), V(0.05f, 0.058f, 0.01f), V(0f, 0f, 0f))
                .BarYZ(V(-0.0345f, 0.02f, 0.17f), V(-0.0345f, 0.023f, 0.425f), 0.0035f, 0.007f)
                .BarYZ(V(-0.032f, -0.034f, 0.19f), V(-0.032f, -0.024f, 0.42f), 0.0035f, 0.006f)
                .BarYZ(V(0.0345f, 0.02f, 0.17f), V(0.0345f, 0.023f, 0.425f), 0.0035f, 0.007f)
                .BarYZ(V(0.032f, -0.034f, 0.19f), V(0.032f, -0.024f, 0.42f), 0.0035f, 0.006f));
            ModelPart(t, "Vandal", "Barrel", p.GoldDark, B()
                .Cylinder(V(0f, 0.02f, 0.545f), 0.0095f, 0.19f, V(0f, 0f, 0f), 18)
                .Cylinder(V(0f, 0.02f, 0.475f), 0.0115f, 0.03f, V(0f, 0f, 0f), 16));
            ModelPart(t, "Vandal", "BarrelCollar", p.Gold, B()
                .Cylinder(V(0f, 0.02f, 0.5f), 0.0155f, 0.02f, V(0f, 0f, 0f), 18)
                .Cylinder(V(0f, 0.02f, 0.592f), 0.0145f, 0.016f, V(0f, 0f, 0f), 18)
                .Cylinder(V(0f, 0.02f, 0.545f), 0.0125f, 0.008f, V(0f, 0f, 0f), 16));
            ModelPart(t, "Vandal", "MuzzleBrake", p.SteelBlack, B()
                .Loft(new[] { new Vector4(0.598f, 0.02f, 0.034f, 0.034f), new Vector4(0.615f, 0.02f, 0.04f, 0.04f), new Vector4(0.64f, 0.02f, 0.038f, 0.038f), new Vector4(0.66f, 0.02f, 0.034f, 0.034f), new Vector4(0.676f, 0.02f, 0.028f, 0.028f) }, 0.95f)
                .Cylinder(V(0f, 0.02f, 0.606f), 0.0205f, 0.01f, V(0f, 0f, 0f), 18));
            ModelPart(t, "Vandal", "MuzzlePorts", p.DarkInset, B()
                .Box(V(-0.0185f, 0.02f, 0.628f), V(0.007f, 0.016f, 0.016f), V(0f, 0f, 0f))
                .Box(V(-0.0175f, 0.02f, 0.656f), V(0.007f, 0.014f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0.0185f, 0.02f, 0.628f), V(0.007f, 0.016f, 0.016f), V(0f, 0f, 0f))
                .Box(V(0.0175f, 0.02f, 0.656f), V(0.007f, 0.014f, 0.014f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0395f, 0.64f), V(0.013f, 0.007f, 0.036f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0005f, 0.64f), V(0.011f, 0.006f, 0.028f), V(0f, 0f, 0f)));
            ModelPart(t, "Vandal", "MuzzleBore", p.DarkInset, B()
                .Cylinder(V(0f, 0.02f, 0.678f), 0.0085f, 0.008f, V(0f, 0f, 0f), 16)
                .Cylinder(V(0f, 0.02f, 0.674f), 0.012f, 0.004f, V(0f, 0f, 0f), 16));
            ModelPart(t, "Vandal", "MagazineWell", p.SteelBlack, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.054f, 0.096f), new Vector4(0.035f, 0.004f, 0.058f, 0.1f), new Vector4(0.055f, 0.008f, 0.056f, 0.096f) }, 0.45f, V(0f, -0.045f, 0.03f), V(86f, 0f, 0f)));
            ModelPart(t, "Vandal", "Magazine", p.SteelBlack, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.047f, 0.072f), new Vector4(0.04f, 0.0062f, 0.04653f, 0.07056f), new Vector4(0.09f, 0.02108f, 0.04559f, 0.0684f), new Vector4(0.15f, 0.04464f, 0.04418f, 0.06552f), new Vector4(0.185f, 0.062f, 0.04324f, 0.06336f) }, 0.48f, V(0f, -0.075f, 0.038f), V(86f, 0f, 0f)));
            ModelPart(t, "Vandal", "MagazineRibs", p.GoldDark, B()
                .Box(V(0f, -0.11991f, 0.04761f), V(0.0505f, 0.009f, 0.07225f), V(-9.15f, 0f, 0f))
                .Box(V(0f, -0.16981f, 0.06599f), V(0.0505f, 0.009f, 0.06975f), V(-12.65f, 0f, 0f))
                .Box(V(0f, -0.21971f, 0.09014f), V(0.0505f, 0.009f, 0.06725f), V(-16.15f, 0f, 0f))
                .BarYZ(V(-0.0245f, -0.1f, 0.03f), V(-0.0245f, -0.2f, 0.075f), 0.0035f, 0.009f)
                .BarYZ(V(-0.0245f, -0.1f, 0.062f), V(-0.0245f, -0.2f, 0.108f), 0.0035f, 0.007f)
                .BarYZ(V(0.0245f, -0.1f, 0.03f), V(0.0245f, -0.2f, 0.075f), 0.0035f, 0.009f)
                .BarYZ(V(0.0245f, -0.1f, 0.062f), V(0.0245f, -0.2f, 0.108f), 0.0035f, 0.007f));
            ModelPart(t, "Vandal", "MagazineBaseplate", p.RedEnamel, B()
                .Box(V(0f, -0.263f, 0.112f), V(0.052f, 0.017f, 0.078f), V(-20f, 0f, 0f))
                .Box(V(0f, -0.255f, 0.108f), V(0.048f, 0.008f, 0.072f), V(-20f, 0f, 0f)));
            ModelPart(t, "Vandal", "Grip", p.GripRubber, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.03956f, 0.06696f), new Vector4(0.025f, -0.0028f, 0.043f, 0.062f), new Vector4(0.07f, -0.0077f, 0.04386f, 0.05828f), new Vector4(0.125f, -0.0119f, 0.04214f, 0.05952f), new Vector4(0.15f, -0.014f, 0.04515f, 0.06324f) }, 0.62f, V(0f, -0.052f, -0.15f), V(105f, 0f, 0f))
                .Box(V(0f, -0.052f, -0.185f), V(0.04f, 0.024f, 0.07f), V(12f, 0f, 0f)));
            ModelPart(t, "Vandal", "GripBase", p.GoldDark, B()
                .Box(V(0f, -0.2f, -0.198f), V(0.047f, 0.016f, 0.068f), V(15f, 0f, 0f)));
            ModelPart(t, "Vandal", "TriggerGuard", p.SteelBlack, B()
                .BarYZ(V(0f, -0.058f, -0.122f), V(0f, -0.088f, -0.112f), 0.0095f, 0.0075f)
                .BarYZ(V(0f, -0.088f, -0.112f), V(0f, -0.1f, -0.075f), 0.0095f, 0.0075f)
                .BarYZ(V(0f, -0.1f, -0.075f), V(0f, -0.098f, -0.035f), 0.0095f, 0.0075f)
                .BarYZ(V(0f, -0.098f, -0.035f), V(0f, -0.078f, -0.006f), 0.0095f, 0.0075f)
                .BarYZ(V(0f, -0.078f, -0.006f), V(0f, -0.058f, 0.002f), 0.0095f, 0.0075f));
            ModelPart(t, "Vandal", "Trigger", p.GoldDark, B()
                .BarYZ(V(0f, -0.056f, -0.072f), V(0f, -0.08f, -0.078f), 0.0065f, 0.009f)
                .BarYZ(V(0f, -0.08f, -0.078f), V(0f, -0.094f, -0.092f), 0.0065f, 0.009f));
            ModelPart(t, "Vandal", "Controls", p.SteelSatin, B()
                .Cylinder(V(-0.0405f, 0.04f, -0.2f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0405f, 0.04f, 0.1f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0405f, -0.014f, -0.19f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0405f, -0.014f, 0.095f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0405f, -0.048f, -0.12f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0405f, 0.04f, -0.2f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0405f, 0.04f, 0.1f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0405f, -0.014f, -0.19f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0405f, -0.014f, 0.095f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0405f, -0.048f, -0.12f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0f, 0.005f, -0.185f), 0.0045f, 0.082f, V(0f, 90f, 0f), 10)
                .Cylinder(V(0f, -0.018f, 0.115f), 0.0045f, 0.078f, V(0f, 90f, 0f), 10)
                .Cylinder(V(0f, -0.04f, -0.12f), 0.004f, 0.07f, V(0f, 90f, 0f), 10)
                .Box(V(0f, -0.056f, 0f), V(0.056f, 0.012f, 0.018f), V(0f, 0f, 0f))
                .BarYZ(V(-0.04f, -0.006f, -0.145f), V(-0.04f, -0.032f, -0.105f), 0.005f, 0.011f)
                .Cylinder(V(-0.038f, -0.03f, 0.055f), 0.008f, 0.007f, V(0f, 90f, 0f), 14)
                .Box(V(-0.039f, 0.012f, -0.225f), V(0.004f, 0.01f, 0.03f), V(-12f, 0f, 0f))
                .BarYZ(V(0.04f, -0.006f, -0.145f), V(0.04f, -0.032f, -0.105f), 0.005f, 0.011f)
                .Cylinder(V(0.038f, -0.03f, 0.055f), 0.008f, 0.007f, V(0f, 90f, 0f), 14)
                .Box(V(0.039f, 0.012f, -0.225f), V(0.004f, 0.01f, 0.03f), V(-12f, 0f, 0f)));
            ModelPart(t, "Vandal", "Stock", p.PolymerBlack, B()
                .Loft(new[] { new Vector4(-0.445f, -0.028f, 0.05f, 0.104f), new Vector4(-0.41f, -0.022f, 0.054f, 0.096f), new Vector4(-0.35f, -0.014f, 0.054f, 0.084f), new Vector4(-0.29f, -0.006f, 0.05f, 0.074f), new Vector4(-0.245f, 0.006f, 0.046f, 0.068f) }, 0.55f)
                .Cylinder(V(0f, 0.018f, -0.24f), 0.021f, 0.045f, V(0f, 0f, 0f), 16));
            ModelPart(t, "Vandal", "StockCheek", p.RedEnamel, B()
                .Loft(new[] { new Vector4(-0.435f, 0.008f, 0.056f, 0.028f), new Vector4(-0.38f, 0.012f, 0.058f, 0.03f), new Vector4(-0.31f, 0.012f, 0.054f, 0.028f), new Vector4(-0.265f, 0.01f, 0.048f, 0.024f) }, 0.65f)
                .ExtrudeYZ(new[] { new Vector2(-0.43f, -0.055f), new Vector2(-0.36f, -0.03f), new Vector2(-0.3f, -0.038f), new Vector2(-0.33f, -0.068f), new Vector2(-0.41f, -0.075f) }, 0.004f, -0.0285f)
                .ExtrudeYZ(new[] { new Vector2(-0.43f, -0.055f), new Vector2(-0.36f, -0.03f), new Vector2(-0.3f, -0.038f), new Vector2(-0.33f, -0.068f), new Vector2(-0.41f, -0.075f) }, 0.004f, 0.0285f));
            ModelPart(t, "Vandal", "StockTrim", p.Gold, B()
                .Box(V(0f, 0.002f, -0.262f), V(0.056f, 0.082f, 0.009f), V(-4f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.415f, 0.012f), new Vector2(-0.355f, 0.02f), new Vector2(-0.315f, 0.002f), new Vector2(-0.345f, -0.016f), new Vector2(-0.405f, -0.012f) }, 0.0035f, -0.029f)
                .BarYZ(V(-0.029f, -0.03f, -0.43f), V(-0.029f, -0.018f, -0.3f), 0.0035f, 0.006f)
                .ExtrudeYZ(new[] { new Vector2(-0.415f, 0.012f), new Vector2(-0.355f, 0.02f), new Vector2(-0.315f, 0.002f), new Vector2(-0.345f, -0.016f), new Vector2(-0.405f, -0.012f) }, 0.0035f, 0.029f)
                .BarYZ(V(0.029f, -0.03f, -0.43f), V(0.029f, -0.018f, -0.3f), 0.0035f, 0.006f));
            ModelPart(t, "Vandal", "Buttpad", p.GripRubber, B()
                .Loft(new[] { new Vector4(-0.468f, -0.026f, 0.054f, 0.116f), new Vector4(-0.454f, -0.027f, 0.056f, 0.118f), new Vector4(-0.442f, -0.028f, 0.052f, 0.11f) }, 0.6f));
            ModelPart(t, "Vandal", "RedCore", p.RedGlow, B()
                .Ellipsoid(V(-0.0415f, -0.002f, -0.085f), V(0.003f, 0.008f, 0.008f), V(0f, 0f, 0f))
                .Box(V(-0.0355f, -0.03f, 0.29f), V(0.003f, 0.004f, 0.15f), V(0f, 0f, 0f))
                .Ellipsoid(V(-0.03f, 0.008f, -0.375f), V(0.0025f, 0.005f, 0.01f), V(0f, 0f, 0f))
                .Ellipsoid(V(0.0415f, -0.002f, -0.085f), V(0.003f, 0.008f, 0.008f), V(0f, 0f, 0f))
                .Box(V(0.0355f, -0.03f, 0.29f), V(0.003f, 0.004f, 0.15f), V(0f, 0f, 0f))
                .Ellipsoid(V(0.03f, 0.008f, -0.375f), V(0.0025f, 0.005f, 0.01f), V(0f, 0f, 0f))
                // The small lit triangle on the rear housing, apex
                // forward, as a raised frame rather than the v5
                // sticker: 5.6 mm tube on three short posts, 22 mm
                // across and 48 long, its top VandalRearSightTopY.
                // RedGlow itself was dimmed with it (2.4 to 1.55 red),
                // which is what washed the old one salmon-pink.
                .Tube(V(-0.011f, 0.0852f, -0.190f), V(0.011f, 0.0852f, -0.190f), 0.0028f, 10)
                .Tube(V(-0.011f, 0.0852f, -0.190f), V(0f, 0.0832f, -0.142f), 0.0028f, 10)
                .Tube(V(0.011f, 0.0852f, -0.190f), V(0f, 0.0832f, -0.142f), 0.0028f, 10)
                .Tube(V(-0.011f, 0.079f, -0.190f), V(-0.011f, 0.0852f, -0.190f), 0.0022f, 8)
                .Tube(V(0.011f, 0.079f, -0.190f), V(0.011f, 0.0852f, -0.190f), 0.0022f, 8)
                .Tube(V(0f, 0.078f, -0.142f), V(0f, 0.0832f, -0.142f), 0.0022f, 8));
            // The red shoulders, rebuilt after the v5 capture: the
            // first version was two 58 mm RedGlow bars rolled 32
            // degrees with tip caps, and read exactly as the player
            // would have called it - salmon antennae, a bow tie over
            // the receiver, as loud from the hip as in ADS. These are
            // deep-enamel lofts laid along the receiver's own sides,
            // roots buried in it, 26 mm wide and 20 high at the rear
            // station tapering to 11 by 8 at the front, rolled only
            // 18 degrees so the top face catches light as a diagonal
            // from behind without leaving the gun. Highest corner
            // VandalWingTipY, about half the old bars' projected area
            // and nothing floating free at any angle: every station overlaps the
            // receiver or the handguard root. The gold cradle between
            // them (HeroGold) is the bright thing in the middle now.
            ModelPart(t, "Vandal", "SightAccents", p.RedEnamel, B()
                .Loft(new[] { new Vector4(-0.005f, 0f, 0.026f, 0.020f), new Vector4(0.045f, -0.001f, 0.024f, 0.018f), new Vector4(0.095f, -0.003f, 0.018f, 0.013f), new Vector4(0.145f, -0.005f, 0.011f, 0.008f) }, 0.42f, V(-0.032f, 0.060f, 0f), V(0f, 0f, -18f))
                .Loft(new[] { new Vector4(-0.005f, 0f, 0.026f, 0.020f), new Vector4(0.045f, -0.001f, 0.024f, 0.018f), new Vector4(0.095f, -0.003f, 0.018f, 0.013f), new Vector4(0.145f, -0.005f, 0.011f, 0.008f) }, 0.42f, V(0.032f, 0.060f, 0f), V(0f, 0f, 18f))
                .Tube(V(-0.016f, 0.058f, 0.010f), V(-0.028f, 0.062f, 0.030f), 0.0035f, 10)
                .Tube(V(0.016f, 0.058f, 0.010f), V(0.028f, 0.062f, 0.030f), 0.0035f, 10));
            ModelPart(t, "Vandal", "HeroPlates", p.SteelBlack, B()
                .Loft(new[] { new Vector4(0.14f, 0.032f, 0.066f, 0.034f), new Vector4(0.24f, 0.03f, 0.064f, 0.032f), new Vector4(0.36f, 0.028f, 0.056f, 0.028f), new Vector4(0.46f, 0.026f, 0.046f, 0.024f) }, 0.45f));
            // The spine strip, and the gold cradle the wings stand
            // over: a low lit-looking core between their roots and a
            // slim run out to each, all of it below the wing line.
            ModelPart(t, "Vandal", "HeroGold", p.Gold, B()
                .Box(V(0f, 0.062f, -0.06f), V(0.012f, 0.006f, 0.34f), V(0f, 0f, 0f))
                .Ellipsoid(V(0f, 0.069f, 0.070f), V(0.011f, 0.007f, 0.032f), V(0f, 0f, 0f))
                .Tube(V(-0.008f, 0.064f, 0.118f), V(-0.032f, 0.071f, 0.058f), 0.0032f, 10)
                .Tube(V(0.008f, 0.064f, 0.118f), V(0.032f, 0.071f, 0.058f), 0.0032f, 10)
                .Box(V(0f, 0.063f, 0.130f), V(0.020f, 0.007f, 0.030f), V(10f, 0f, 0f)));
            HandBuilder.AddRifleHands(t, "Vandal", p, V(0f, -0.055f, -0.155f), 15f, V(0f, -0.08f, -0.09f), 0.022f, 0.029f, V(0f, -0.005f, 0.27f), 0.032f, 0.030f, -0.044f);
            VerifyParts(t, VandalParts, "Vandal");
            return Muzzle(t, VandalMuzzlePosition);
        }

        /// <summary>
        /// Silver streamlined rifle with a violet crystal slot, long
        /// light channel, crystal magazine and a swept stock with a curled
        /// lower run. Shells are lofts, not slabs; the crystal is a slot
        /// in the shell, not a blob on it. Original outlines throughout.
        /// </summary>
        private static Transform Phantom(Transform t, WeaponModelKit.Palette p)
        {
            ModelPart(t, "Phantom", "ReceiverUpper", p.Silver, B()
                .Loft(new[] { new Vector4(-0.24f, 0.012f, 0.046f, 0.058f), new Vector4(-0.21f, 0.016f, 0.062f, 0.074f), new Vector4(-0.12f, 0.018f, 0.068f, 0.08f), new Vector4(0.02f, 0.017f, 0.066f, 0.078f), new Vector4(0.11f, 0.015f, 0.058f, 0.07f), new Vector4(0.165f, 0.013f, 0.048f, 0.058f) }, 0.78f)
                .Loft(new[] { new Vector4(0.1f, 0.01f, 0.044f, 0.052f), new Vector4(0.24f, 0.01f, 0.04f, 0.046f), new Vector4(0.36f, 0.013f, 0.034f, 0.038f), new Vector4(0.425f, 0.016f, 0.028f, 0.032f) }, 0.8f));
            ModelPart(t, "Phantom", "ReceiverLower", p.SteelSatin, B()
                .Loft(new[] { new Vector4(-0.205f, -0.032f, 0.042f, 0.036f), new Vector4(-0.15f, -0.036f, 0.054f, 0.046f), new Vector4(0f, -0.037f, 0.054f, 0.046f), new Vector4(0.09f, -0.033f, 0.048f, 0.04f), new Vector4(0.14f, -0.026f, 0.04f, 0.032f) }, 0.7f));
            ModelPart(t, "Phantom", "SideShells", p.PearlWhite, B()
                .ExtrudeYZ(new[] { new Vector2(-0.215f, -0.006f), new Vector2(-0.185f, 0.04f), new Vector2(-0.09f, 0.054f), new Vector2(0.03f, 0.05f), new Vector2(0.12f, 0.024f), new Vector2(0.145f, -0.002f), new Vector2(0.06f, -0.024f), new Vector2(-0.08f, -0.028f), new Vector2(-0.18f, -0.022f) }, 0.006f, -0.0345f)
                .ExtrudeYZ(new[] { new Vector2(-0.16f, -0.03f), new Vector2(-0.05f, -0.022f), new Vector2(0.07f, -0.028f), new Vector2(0.05f, -0.048f), new Vector2(-0.08f, -0.052f), new Vector2(-0.15f, -0.046f) }, 0.005f, -0.0295f)
                .ExtrudeYZ(new[] { new Vector2(-0.215f, -0.006f), new Vector2(-0.185f, 0.04f), new Vector2(-0.09f, 0.054f), new Vector2(0.03f, 0.05f), new Vector2(0.12f, 0.024f), new Vector2(0.145f, -0.002f), new Vector2(0.06f, -0.024f), new Vector2(-0.08f, -0.028f), new Vector2(-0.18f, -0.022f) }, 0.006f, 0.0345f)
                .ExtrudeYZ(new[] { new Vector2(-0.16f, -0.03f), new Vector2(-0.05f, -0.022f), new Vector2(0.07f, -0.028f), new Vector2(0.05f, -0.048f), new Vector2(-0.08f, -0.052f), new Vector2(-0.15f, -0.046f) }, 0.005f, 0.0295f));
            ModelPart(t, "Phantom", "AmethystInlays", p.Amethyst, B()
                .ExtrudeYZ(new[] { new Vector2(-0.18f, 0.01f), new Vector2(-0.13f, 0.026f), new Vector2(-0.03f, 0.029f), new Vector2(0.055f, 0.018f), new Vector2(0.03f, 0.004f), new Vector2(-0.09f, 0f), new Vector2(-0.165f, 0.002f) }, 0.0045f, -0.039f)
                .Ellipsoid(V(-0.04f, 0.014f, -0.055f), V(0.003f, 0.007f, 0.026f), V(0f, 0f, 0f))
                .Box(V(-0.036f, -0.018f, 0.115f), V(0.0035f, 0.008f, 0.06f), V(-12f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.18f, 0.01f), new Vector2(-0.13f, 0.026f), new Vector2(-0.03f, 0.029f), new Vector2(0.055f, 0.018f), new Vector2(0.03f, 0.004f), new Vector2(-0.09f, 0f), new Vector2(-0.165f, 0.002f) }, 0.0045f, 0.039f)
                .Ellipsoid(V(0.04f, 0.014f, -0.055f), V(0.003f, 0.007f, 0.026f), V(0f, 0f, 0f))
                .Box(V(0.036f, -0.018f, 0.115f), V(0.0035f, 0.008f, 0.06f), V(-12f, 0f, 0f)));
            ModelPart(t, "Phantom", "EjectionPorts", p.DarkInset, B()
                .Box(V(-0.0365f, 0.038f, 0.075f), V(0.005f, 0.018f, 0.085f), V(-4f, 0f, 0f))
                .Box(V(-0.038f, -0.026f, -0.05f), V(0.004f, 0.004f, 0.2f), V(0f, 0f, 0f))
                .Box(V(0.0365f, 0.038f, 0.075f), V(0.005f, 0.018f, 0.085f), V(-4f, 0f, 0f))
                .Box(V(0.038f, -0.026f, -0.05f), V(0.004f, 0.004f, 0.2f), V(0f, 0f, 0f)));
            ModelPart(t, "Phantom", "BoltCarrier", p.VioletDark, B()
                .Box(V(-0.0385f, 0.038f, 0.06f), V(0.004f, 0.011f, 0.045f), V(-4f, 0f, 0f))
                .Box(V(0.0385f, 0.038f, 0.06f), V(0.004f, 0.011f, 0.045f), V(-4f, 0f, 0f)));
            ModelPart(t, "Phantom", "ChargingHandle", p.SteelSatin, B()
                .Box(V(0f, 0.042f, -0.245f), V(0.018f, 0.01f, 0.04f), V(0f, 0f, 0f))
                .Box(V(-0.028f, 0.042f, -0.26f), V(0.036f, 0.01f, 0.017f), V(0f, 10f, 0f))
                .Box(V(0.028f, 0.042f, -0.26f), V(0.036f, 0.01f, 0.017f), V(0f, -10f, 0f)));
            ModelPart(t, "Phantom", "TopSpine", p.SteelSatin, B()
                .Loft(new[] { new Vector4(-0.21f, 0.058f, 0.024f, 0.012f), new Vector4(-0.05f, 0.062f, 0.028f, 0.013f), new Vector4(0.12f, 0.058f, 0.024f, 0.012f), new Vector4(0.26f, 0.05f, 0.018f, 0.01f), new Vector4(0.38f, 0.042f, 0.014f, 0.008f) }, 0.7f));
            // No aperture, no posts: the old 25 mm rear ring and
            // 60 mm front tower are gone in hip and ADS alike. A low
            // sloped saddle behind the charm (crest
            // PhantomRearSightTopY) and a small wedge nub on the
            // handguard (PhantomFrontSightTopY) are all that stands
            // on the spine besides the charm itself; the HUD arch
            // does the aiming, well above both.
            ModelPart(t, "Phantom", "RearSight", p.SteelSatin, B()
                .Box(V(0f, 0.060f, -0.165f), V(0.044f, 0.008f, 0.150f), V(0f, 0f, 0f))
                .Loft(new[] { new Vector4(-0.235f, 0.064f, 0.036f, 0.020f), new Vector4(-0.195f, 0.067f, 0.046f, 0.026f), new Vector4(PhantomRearSightZ, 0.067f, 0.044f, 0.026f), new Vector4(-0.120f, 0.065f, 0.036f, 0.022f), new Vector4(-0.090f, 0.061f, 0.026f, 0.014f) }, 0.55f)
                .Cylinder(V(0.026f, 0.063f, -0.190f), 0.006f, 0.008f, V(0f, 90f, 0f), 14)
                .Cylinder(V(-0.026f, 0.063f, -0.190f), 0.006f, 0.008f, V(0f, 90f, 0f), 14));
            ModelPart(t, "Phantom", "FrontSight", p.SteelSatin, B()
                .Box(V(0f, 0.046f, PhantomFrontSightZ), V(0.026f, 0.008f, 0.030f), V(0f, 0f, 0f))
                .Loft(new[] { new Vector4(0.322f, 0.050f, 0.018f, 0.012f), new Vector4(PhantomFrontSightZ, 0.054f, 0.014f, 0.016f), new Vector4(0.360f, 0.049f, 0.010f, 0.010f) }, 0.5f)
                .Cylinder(V(0f, 0.048f, PhantomFrontSightZ), 0.004f, 0.030f, V(0f, 90f, 0f), 10));
            ModelPart(t, "Phantom", "Handguard", p.Silver, B()
                .Loft(new[] { new Vector4(0.135f, 0.004f, 0.058f, 0.07f), new Vector4(0.2f, 0.005f, 0.06f, 0.072f), new Vector4(0.28f, 0.007f, 0.054f, 0.066f), new Vector4(0.36f, 0.01f, 0.046f, 0.056f), new Vector4(0.425f, 0.014f, 0.038f, 0.046f) }, 0.8f)
                .Loft(new[] { new Vector4(0.17f, -0.032f, 0.044f, 0.018f), new Vector4(0.29f, -0.029f, 0.04f, 0.016f), new Vector4(0.4f, -0.02f, 0.032f, 0.013f) }, 0.8f));
            ModelPart(t, "Phantom", "HandguardVents", p.VioletDark, B()
                .Box(V(-0.0315f, 0.02f, 0.205f), V(0.004f, 0.009f, 0.036f), V(-20f, 0f, 0f))
                .Box(V(-0.0293f, 0.02f, 0.263f), V(0.004f, 0.009f, 0.036f), V(-20f, 0f, 0f))
                .Box(V(-0.0271f, 0.02f, 0.321f), V(0.004f, 0.009f, 0.036f), V(-20f, 0f, 0f))
                .Box(V(-0.0249f, 0.02f, 0.379f), V(0.004f, 0.009f, 0.036f), V(-20f, 0f, 0f))
                .Box(V(-0.03f, -0.012f, 0.29f), V(0.004f, 0.006f, 0.19f), V(3f, 0f, 0f))
                .Box(V(0.0315f, 0.02f, 0.205f), V(0.004f, 0.009f, 0.036f), V(-20f, 0f, 0f))
                .Box(V(0.0293f, 0.02f, 0.263f), V(0.004f, 0.009f, 0.036f), V(-20f, 0f, 0f))
                .Box(V(0.0271f, 0.02f, 0.321f), V(0.004f, 0.009f, 0.036f), V(-20f, 0f, 0f))
                .Box(V(0.0249f, 0.02f, 0.379f), V(0.004f, 0.009f, 0.036f), V(-20f, 0f, 0f))
                .Box(V(0.03f, -0.012f, 0.29f), V(0.004f, 0.006f, 0.19f), V(3f, 0f, 0f)));
            ModelPart(t, "Phantom", "EnergyChannel", p.PurpleGlow, B()
                .BarYZ(V(-0.0395f, -0.014f, -0.175f), V(-0.0395f, -0.006f, 0.06f), 0.003f, 0.0055f)
                .BarYZ(V(-0.0325f, -0.006f, 0.15f), V(-0.0325f, -0.001f, 0.29f), 0.003f, 0.0055f)
                .BarYZ(V(-0.0265f, -0.001f, 0.31f), V(-0.0265f, 0.006f, 0.415f), 0.003f, 0.005f)
                .Ellipsoid(V(-0.0405f, 0.012f, -0.055f), V(0.0025f, 0.006f, 0.012f), V(0f, 0f, 0f))
                .BarYZ(V(0.0395f, -0.014f, -0.175f), V(0.0395f, -0.006f, 0.06f), 0.003f, 0.0055f)
                .BarYZ(V(0.0325f, -0.006f, 0.15f), V(0.0325f, -0.001f, 0.29f), 0.003f, 0.0055f)
                .BarYZ(V(0.0265f, -0.001f, 0.31f), V(0.0265f, 0.006f, 0.415f), 0.003f, 0.005f)
                .Ellipsoid(V(0.0405f, 0.012f, -0.055f), V(0.0025f, 0.006f, 0.012f), V(0f, 0f, 0f)));
            ModelPart(t, "Phantom", "Barrel", p.SteelSatin, B()
                .Cylinder(V(0f, 0.02f, 0.445f), 0.009f, 0.06f, V(0f, 0f, 0f), 16));
            ModelPart(t, "Phantom", "Suppressor", p.Silver, B()
                .Loft(new[] { new Vector4(0.438f, 0.02f, 0.05f, 0.05f), new Vector4(0.485f, 0.02f, 0.046f, 0.046f), new Vector4(0.56f, 0.02f, 0.043f, 0.043f), new Vector4(0.635f, 0.02f, 0.04f, 0.04f), new Vector4(0.665f, 0.02f, 0.034f, 0.034f) }, 1f));
            ModelPart(t, "Phantom", "SuppressorRings", p.Amethyst, B()
                .Cylinder(V(0f, 0.02f, 0.492f), 0.0245f, 0.012f, V(0f, 0f, 0f), 20)
                .Cylinder(V(0f, 0.02f, 0.575f), 0.023f, 0.009f, V(0f, 0f, 0f), 20)
                .Cylinder(V(0f, 0.02f, 0.648f), 0.0215f, 0.011f, V(0f, 0f, 0f), 20));
            ModelPart(t, "Phantom", "MuzzleCrystal", p.Amethyst, B()
                .Loft(new[] { new Vector4(0.658f, 0.02f, 0.03f, 0.03f), new Vector4(0.678f, 0.02f, 0.022f, 0.026f), new Vector4(0.692f, 0.02f, 0.01f, 0.014f) }, 0.45f));
            ModelPart(t, "Phantom", "MuzzleBore", p.DarkInset, B()
                .Cylinder(V(0f, 0.02f, 0.69f), 0.007f, 0.007f, V(0f, 0f, 0f), 14));
            ModelPart(t, "Phantom", "MagazineWell", p.Silver, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.052f, 0.094f), new Vector4(0.035f, 0.005f, 0.056f, 0.098f), new Vector4(0.055f, 0.009f, 0.053f, 0.092f) }, 0.6f, V(0f, -0.042f, 0.032f), V(85f, 0f, 0f)));
            ModelPart(t, "Phantom", "MagazineCrystal", p.Amethyst, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.045f, 0.068f), new Vector4(0.04f, 0.0066f, 0.04455f, 0.06664f), new Vector4(0.09f, 0.02244f, 0.04365f, 0.0646f), new Vector4(0.155f, 0.04752f, 0.0423f, 0.06188f), new Vector4(0.19f, 0.066f, 0.0414f, 0.05984f) }, 0.48f, V(0f, -0.072f, 0.04f), V(85f, 0f, 0f)));
            ModelPart(t, "Phantom", "MagazineFrame", p.Silver, B()
                .Box(V(0f, -0.1219f, 0.05215f), V(0.0495f, 0.01f, 0.07f), V(-10.75f, 0f, 0f))
                .Box(V(0f, -0.18677f, 0.07956f), V(0.0495f, 0.01f, 0.06675f), V(-15.625f, 0f, 0f))
                .Box(V(0f, -0.266f, 0.118f), V(0.05f, 0.018f, 0.074f), V(-22f, 0f, 0f))
                .BarYZ(V(-0.024f, -0.1f, 0.035f), V(-0.024f, -0.21f, 0.085f), 0.0035f, 0.008f)
                .BarYZ(V(0.024f, -0.1f, 0.035f), V(0.024f, -0.21f, 0.085f), 0.0035f, 0.008f));
            ModelPart(t, "Phantom", "Grip", p.PearlWhite, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.03772f, 0.0648f), new Vector4(0.025f, -0.0032f, 0.041f, 0.06f), new Vector4(0.07f, -0.0088f, 0.04182f, 0.0564f), new Vector4(0.123f, -0.0136f, 0.04018f, 0.0576f), new Vector4(0.148f, -0.016f, 0.04305f, 0.0612f) }, 0.62f, V(0f, -0.05f, -0.148f), V(107f, 0f, 0f))
                .Box(V(0f, -0.05f, -0.185f), V(0.038f, 0.024f, 0.072f), V(14f, 0f, 0f))
                .Box(V(0f, -0.196f, -0.202f), V(0.045f, 0.016f, 0.066f), V(17f, 0f, 0f)));
            ModelPart(t, "Phantom", "GripInlay", p.Amethyst, B()
                .ExtrudeYZ(new[] { new Vector2(-0.185f, -0.075f), new Vector2(-0.15f, -0.068f), new Vector2(-0.132f, -0.115f), new Vector2(-0.145f, -0.175f), new Vector2(-0.18f, -0.182f), new Vector2(-0.198f, -0.125f) }, 0.004f, -0.0215f)
                .ExtrudeYZ(new[] { new Vector2(-0.185f, -0.075f), new Vector2(-0.15f, -0.068f), new Vector2(-0.132f, -0.115f), new Vector2(-0.145f, -0.175f), new Vector2(-0.18f, -0.182f), new Vector2(-0.198f, -0.125f) }, 0.004f, 0.0215f));
            ModelPart(t, "Phantom", "TriggerGuard", p.Silver, B()
                .Tube(V(0f, -0.05f, -0.128f), V(0f, -0.082f, -0.126f), 0.0055f, 12)
                .Tube(V(0f, -0.082f, -0.126f), V(0f, -0.106f, -0.102f), 0.0055f, 12)
                .Tube(V(0f, -0.106f, -0.102f), V(0f, -0.116f, -0.062f), 0.0055f, 12)
                .Tube(V(0f, -0.116f, -0.062f), V(0f, -0.11f, -0.02f), 0.0055f, 12)
                .Tube(V(0f, -0.11f, -0.02f), V(0f, -0.088f, 0.008f), 0.0055f, 12)
                .Tube(V(0f, -0.088f, 0.008f), V(0f, -0.058f, 0.014f), 0.0055f, 12)
                .Tube(V(0f, -0.058f, 0.014f), V(0f, -0.048f, 0.006f), 0.0055f, 12));
            ModelPart(t, "Phantom", "Trigger", p.VioletDark, B()
                .BarYZ(V(0f, -0.054f, -0.076f), V(0f, -0.082f, -0.082f), 0.0065f, 0.01f)
                .BarYZ(V(0f, -0.082f, -0.082f), V(0f, -0.102f, -0.098f), 0.0065f, 0.01f));
            ModelPart(t, "Phantom", "Controls", p.SteelSatin, B()
                .Cylinder(V(-0.0395f, 0.042f, -0.185f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0395f, 0.038f, 0.12f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0395f, -0.018f, -0.175f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0395f, 0.042f, -0.185f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0395f, 0.038f, 0.12f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0395f, -0.018f, -0.175f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0f, 0f, -0.182f), 0.0045f, 0.08f, V(0f, 90f, 0f), 10)
                .Cylinder(V(0f, -0.016f, 0.122f), 0.0045f, 0.076f, V(0f, 90f, 0f), 10)
                .Box(V(0f, -0.054f, 0f), V(0.054f, 0.012f, 0.018f), V(0f, 0f, 0f))
                .BarYZ(V(-0.039f, -0.008f, -0.145f), V(-0.039f, -0.032f, -0.108f), 0.005f, 0.01f)
                .BarYZ(V(0.039f, -0.008f, -0.145f), V(0.039f, -0.032f, -0.108f), 0.005f, 0.01f));
            ModelPart(t, "Phantom", "Stock", p.Silver, B()
                .Loft(new[] { new Vector4(-0.44f, -0.05f, 0.04f, 0.066f), new Vector4(-0.4f, -0.034f, 0.047f, 0.076f), new Vector4(-0.34f, -0.016f, 0.05f, 0.08f), new Vector4(-0.285f, -0.004f, 0.048f, 0.074f), new Vector4(-0.235f, 0.004f, 0.044f, 0.064f) }, 0.8f)
                .Tube(V(0f, -0.055f, -0.285f), V(0f, -0.082f, -0.345f), 0.008f, 12)
                .Tube(V(0f, -0.082f, -0.345f), V(0f, -0.088f, -0.4f), 0.0075f, 12)
                .Tube(V(0f, -0.088f, -0.4f), V(0f, -0.072f, -0.438f), 0.007f, 12));
            ModelPart(t, "Phantom", "StockCrystal", p.Amethyst, B()
                .Loft(new[] { new Vector4(-0.472f, -0.052f, 0.03f, 0.07f), new Vector4(-0.452f, -0.051f, 0.04f, 0.082f), new Vector4(-0.432f, -0.05f, 0.039f, 0.076f) }, 0.55f));
            ModelPart(t, "Phantom", "StockTrim", p.PearlWhite, B()
                .BarYZ(V(-0.0265f, 0.024f, -0.26f), V(-0.0265f, 0.002f, -0.36f), 0.0035f, 0.008f)
                .BarYZ(V(-0.0255f, -0.014f, -0.285f), V(-0.0255f, -0.04f, -0.39f), 0.0035f, 0.007f)
                .ExtrudeYZ(new[] { new Vector2(-0.4f, 0.01f), new Vector2(-0.34f, 0.018f), new Vector2(-0.305f, 0f), new Vector2(-0.335f, -0.018f), new Vector2(-0.39f, -0.012f) }, 0.0035f, -0.0265f)
                .BarYZ(V(0.0265f, 0.024f, -0.26f), V(0.0265f, 0.002f, -0.36f), 0.0035f, 0.008f)
                .BarYZ(V(0.0255f, -0.014f, -0.285f), V(0.0255f, -0.04f, -0.39f), 0.0035f, 0.007f)
                .ExtrudeYZ(new[] { new Vector2(-0.4f, 0.01f), new Vector2(-0.34f, 0.018f), new Vector2(-0.305f, 0f), new Vector2(-0.335f, -0.018f), new Vector2(-0.39f, -0.012f) }, 0.0035f, 0.0265f));
            ModelPart(t, "Phantom", "GlowStrips", p.PurpleGlow, B()
                .BarYZ(V(-0.0405f, 0.046f, -0.17f), V(-0.0405f, 0.05f, -0.03f), 0.003f, 0.004f)
                .BarYZ(V(-0.027f, -0.002f, -0.3f), V(-0.027f, -0.028f, -0.405f), 0.003f, 0.004f)
                .BarYZ(V(0.0405f, 0.046f, -0.17f), V(0.0405f, 0.05f, -0.03f), 0.003f, 0.004f)
                .BarYZ(V(0.027f, -0.002f, -0.3f), V(0.027f, -0.028f, -0.405f), 0.003f, 0.004f)
                .Cylinder(V(0f, 0.02f, 0.532f), 0.0228f, 0.005f, V(0f, 0f, 0f), 20)
                // Lit leading edges on the wings and a low tilted halo
                // over the charm, flat enough that in ADS it is a line
                // behind the ears, never a second ring round the
                // crosshair. From the hip it is the little arch the
                // silver-violet reference carries.
                .Tube(V(-0.016f, 0.080f, -0.005f), V(-0.075f, 0.0885f, -0.034f), 0.0018f, 8)
                .Tube(V(-0.075f, 0.0885f, -0.034f), V(-0.126f, 0.085f, -0.059f), 0.0018f, 8)
                .Tube(V(0.016f, 0.080f, -0.005f), V(0.075f, 0.0885f, -0.034f), 0.0018f, 8)
                .Tube(V(0.075f, 0.0885f, -0.034f), V(0.126f, 0.085f, -0.059f), 0.0018f, 8)
                .Tube(V(-0.024f, 0.068f, -0.010f), V(-0.096f, 0.064f, -0.047f), 0.0013f, 8)
                .Tube(V(0.024f, 0.068f, -0.010f), V(0.096f, 0.064f, -0.047f), 0.0013f, 8)
                .Torus(V(0f, 0.087f, 0.012f), 0.030f, 0.0016f, V(68f, 0f, 0f), 36, 8));
            // The charm the arch sits over, small-fixed 2026-12-15
            // (v8/v9) after the v7 capture: the ring's size was right,
            // but the black rear saddle hid the lower half of the
            // head and the wings read as a flat pink-violet star /
            // bow. So the head itself is lifted 9 mm and moved
            // 15 mm forward on a short enamel neck - in ADS its
            // chin now projects about 65.3% of the way down, clear
            // above the saddle crest at 66.0%, with face, ears and
            // round dark eyes all readable - while the ear tips
            // stay at PhantomCharmTopY, about 60.0% down: below
            // the centre, with a clear gap under the HUD stem's
            // end (59.3%). The wings are one swept-back rounded
            // plate a side: a many-point curved leading edge, a
            // blunt rounded tip and only shallow feather scallops
            // in the trailing edge, rose enamel dominant with a
            // smaller inset violet facet in HeroViolet - no sharp
            // star points, nothing reaching the centre; the v8
            // shot still had the wing tops level with the head,
            // so v9 drops the wings 5 mm and the head and ears
            // stand clear above them. Original
            // simplified geometry throughout: round eyes and a
            // nose dot, no expression, emblem or art from any
            // reference. Hands stay on grip and handguard.
            ModelPart(t, "Phantom", "SightCharm", p.RoseEnamel, B()
                .Ellipsoid(V(0f, 0.080f, PhantomCharmZ), V(0.046f, 0.018f, 0.017f), V(0f, 0f, 0f))
                .Ellipsoid(V(0f, 0.074f, -0.008f), V(0.018f, 0.008f, 0.008f), V(0f, 0f, 0f))
                .Plate(new[] { V(-0.047f, 0.088f, 0.002f), V(-0.037f, PhantomCharmTopY, 0.006f), V(-0.008f, 0.093f, 0.004f) }, 0.005f)
                .Plate(new[] { V(0.047f, 0.088f, 0.002f), V(0.008f, 0.093f, 0.004f), V(0.037f, PhantomCharmTopY, 0.006f) }, 0.005f)
                .Loft(new[] { new Vector4(-0.030f, 0.064f, 0.034f, 0.018f), new Vector4(0.005f, 0.066f, 0.040f, 0.020f), new Vector4(0.038f, 0.062f, 0.028f, 0.016f) }, 0.6f));
            ModelPart(t, "Phantom", "CharmWings", p.RoseEnamel, B()
                .Plate(new[] { V(-0.014f, 0.080f, -0.001f), V(-0.018f, 0.061f, -0.003f), V(-0.035f, 0.055f, -0.011f), V(-0.058f, 0.052f, -0.022f), V(-0.082f, 0.052f, -0.033f), V(-0.088f, 0.060f, -0.036f), V(-0.106f, 0.059f, -0.045f), V(-0.112f, 0.067f, -0.048f), V(-0.128f, 0.068f, -0.055f), V(-0.134f, 0.077f, -0.058f), V(-0.126f, 0.085f, -0.055f), V(-0.105f, PhantomWingTopY, PhantomWingZ), V(-0.075f, 0.0885f, -0.030f), V(-0.042f, 0.085f, -0.014f) }, 0.0045f)
                .Plate(new[] { V(0.014f, 0.080f, -0.001f), V(0.042f, 0.085f, -0.014f), V(0.075f, 0.0885f, -0.030f), V(0.105f, PhantomWingTopY, PhantomWingZ), V(0.126f, 0.085f, -0.055f), V(0.134f, 0.077f, -0.058f), V(0.128f, 0.068f, -0.055f), V(0.112f, 0.067f, -0.048f), V(0.106f, 0.059f, -0.045f), V(0.088f, 0.060f, -0.036f), V(0.082f, 0.052f, -0.033f), V(0.058f, 0.052f, -0.022f), V(0.035f, 0.055f, -0.011f), V(0.018f, 0.061f, -0.003f) }, 0.0045f));
            ModelPart(t, "Phantom", "CharmFace", p.DarkInset, B()
                .Ellipsoid(V(-0.017f, 0.0835f, -0.0115f), V(0.0055f, 0.007f, 0.0022f), V(0f, 0f, 0f))
                .Ellipsoid(V(0.017f, 0.0835f, -0.0115f), V(0.0055f, 0.007f, 0.0022f), V(0f, 0f, 0f))
                .Ellipsoid(V(0f, 0.0765f, -0.0155f), V(0.003f, 0.0022f, 0.0016f), V(0f, 0f, 0f)));
            ModelPart(t, "Phantom", "HeroViolet", p.Amethyst, B()
                .Plate(new[] { V(-0.028f, 0.076f, -0.011f), V(-0.038f, 0.064f, -0.016f), V(-0.068f, 0.062f, -0.030f), V(-0.096f, 0.066f, -0.044f), V(-0.110f, 0.073f, -0.051f), V(-0.096f, 0.080f, -0.044f), V(-0.064f, 0.081f, -0.029f) }, 0.003f)
                .Plate(new[] { V(0.028f, 0.076f, -0.011f), V(0.064f, 0.081f, -0.029f), V(0.096f, 0.080f, -0.044f), V(0.110f, 0.073f, -0.051f), V(0.096f, 0.066f, -0.044f), V(0.068f, 0.062f, -0.030f), V(0.038f, 0.064f, -0.016f) }, 0.003f)
                .Loft(new[] { new Vector4(-0.47f, -0.05f, 0.046f, 0.09f), new Vector4(-0.42f, -0.04f, 0.052f, 0.088f), new Vector4(-0.38f, -0.03f, 0.05f, 0.08f) }, 0.7f));
            ModelPart(t, "Phantom", "HeroSilver", p.PearlWhite, B()
                .Loft(new[] { new Vector4(-0.10f, 0.045f, 0.062f, 0.03f), new Vector4(0.05f, 0.043f, 0.06f, 0.028f), new Vector4(0.18f, 0.038f, 0.052f, 0.026f), new Vector4(0.32f, 0.032f, 0.044f, 0.022f) }, 0.75f));
            HandBuilder.AddRifleHands(t, "Phantom", p, V(0f, -0.052f, -0.152f), 17f, V(0f, -0.078f, -0.088f), 0.0235f, 0.028f, V(0f, 0f, 0.26f), 0.030f, 0.036f, -0.038f);
            VerifyParts(t, PhantomParts, "Phantom");
            return Muzzle(t, PhantomMuzzlePosition);
        }

        /// <summary>
        /// Broad streamlined white/blue bolt rifle - not a square sniper.
        /// A wide lofted body with white shells above and below a dark
        /// window waist, blue core and rear capsule set into that waist,
        /// a large low scope (objective, tube and eyepiece all stepped,
        /// blue rings, domed lenses) on OperatorScopeLineY, a narrow top
        /// spine, thin exposed barrel and a slim blade-like muzzle
        /// shroud. Bolt handle out the right. No full-length side
        /// reference existed, so stock and overall length are inferred
        /// inside the old extents. Scoped play still hides the root.
        /// </summary>
        private static Transform Operator(Transform t, WeaponModelKit.Palette p)
        {
            ModelPart(t, "Operator", "ReceiverCore", p.SteelBlack, B()
                .Loft(new[] { new Vector4(-0.26f, 0.008f, 0.058f, 0.076f), new Vector4(-0.22f, 0.01f, 0.074f, 0.092f), new Vector4(-0.1f, 0.011f, 0.08f, 0.098f), new Vector4(0.06f, 0.01f, 0.078f, 0.094f), new Vector4(0.16f, 0.01f, 0.068f, 0.084f), new Vector4(0.22f, 0.012f, 0.056f, 0.07f) }, 0.72f)
                .Loft(new[] { new Vector4(0.16f, 0.008f, 0.052f, 0.064f), new Vector4(0.3f, 0.01f, 0.046f, 0.056f), new Vector4(0.42f, 0.014f, 0.038f, 0.046f), new Vector4(0.5f, 0.018f, 0.03f, 0.036f) }, 0.75f)
                .Cylinder(V(0f, 0.025f, 0.215f), 0.023f, 0.055f, V(0f, 0f, 0f), 18));
            ModelPart(t, "Operator", "ReceiverShells", p.WhiteEnamel, B()
                .ExtrudeYZ(new[] { new Vector2(-0.235f, 0.018f), new Vector2(-0.2f, 0.054f), new Vector2(-0.08f, 0.062f), new Vector2(0.08f, 0.058f), new Vector2(0.175f, 0.036f), new Vector2(0.205f, 0.014f), new Vector2(0.1f, 0.026f), new Vector2(-0.05f, 0.03f), new Vector2(-0.18f, 0.026f) }, 0.007f, -0.0415f)
                .ExtrudeYZ(new[] { new Vector2(-0.225f, -0.018f), new Vector2(-0.1f, -0.026f), new Vector2(0.08f, -0.024f), new Vector2(0.175f, -0.01f), new Vector2(0.19f, -0.03f), new Vector2(0.08f, -0.052f), new Vector2(-0.1f, -0.055f), new Vector2(-0.2f, -0.046f) }, 0.007f, -0.0415f)
                .ExtrudeYZ(new[] { new Vector2(-0.245f, -0.01f), new Vector2(-0.225f, 0.03f), new Vector2(-0.205f, 0.034f), new Vector2(-0.2f, -0.02f), new Vector2(-0.225f, -0.032f) }, 0.006f, -0.0385f)
                .ExtrudeYZ(new[] { new Vector2(-0.235f, 0.018f), new Vector2(-0.2f, 0.054f), new Vector2(-0.08f, 0.062f), new Vector2(0.08f, 0.058f), new Vector2(0.175f, 0.036f), new Vector2(0.205f, 0.014f), new Vector2(0.1f, 0.026f), new Vector2(-0.05f, 0.03f), new Vector2(-0.18f, 0.026f) }, 0.007f, 0.0415f)
                .ExtrudeYZ(new[] { new Vector2(-0.225f, -0.018f), new Vector2(-0.1f, -0.026f), new Vector2(0.08f, -0.024f), new Vector2(0.175f, -0.01f), new Vector2(0.19f, -0.03f), new Vector2(0.08f, -0.052f), new Vector2(-0.1f, -0.055f), new Vector2(-0.2f, -0.046f) }, 0.007f, 0.0415f)
                .ExtrudeYZ(new[] { new Vector2(-0.245f, -0.01f), new Vector2(-0.225f, 0.03f), new Vector2(-0.205f, 0.034f), new Vector2(-0.2f, -0.02f), new Vector2(-0.225f, -0.032f) }, 0.006f, 0.0385f)
                .Loft(new[] { new Vector4(-0.235f, 0.042f, 0.07f, 0.038f), new Vector4(-0.15f, 0.047f, 0.082f, 0.04f), new Vector4(0.02f, 0.047f, 0.082f, 0.04f), new Vector4(0.14f, 0.042f, 0.072f, 0.036f), new Vector4(0.205f, 0.036f, 0.06f, 0.03f) }, 0.8f)
                .Loft(new[] { new Vector4(-0.225f, -0.03f, 0.066f, 0.034f), new Vector4(-0.1f, -0.035f, 0.078f, 0.036f), new Vector4(0.08f, -0.034f, 0.076f, 0.034f), new Vector4(0.185f, -0.026f, 0.064f, 0.028f) }, 0.8f));
            ModelPart(t, "Operator", "LowerChassis", p.SteelBlack, B()
                .Loft(new[] { new Vector4(-0.2f, -0.052f, 0.046f, 0.024f), new Vector4(-0.05f, -0.056f, 0.052f, 0.026f), new Vector4(0.1f, -0.052f, 0.048f, 0.024f), new Vector4(0.2f, -0.044f, 0.04f, 0.02f) }, 0.7f));
            // No rail teeth: the reference top is one smooth spine
            // the scope saddles sit in, and v26's tooth row was the
            // first thing that read as a conventional sniper.
            ModelPart(t, "Operator", "TopSpine", p.Silver, B()
                .Loft(new[] { new Vector4(-0.2f, 0.066f, 0.024f, 0.011f), new Vector4(-0.02f, 0.069f, 0.027f, 0.012f), new Vector4(0.14f, 0.064f, 0.023f, 0.010f), new Vector4(0.28f, 0.052f, 0.016f, 0.008f), new Vector4(0.42f, 0.040f, 0.011f, 0.006f) }, 0.65f));
            // The window is the receiver's main event, not an inlay:
            // 330 mm long and 80 mm tall in a 110 mm body, dark glass
            // in the white shell, with the rear capsule behind it.
            ModelPart(t, "Operator", "EnergyWindowFrames", p.DarkInset, B()
                .ExtrudeYZ(new[] { new Vector2(-0.170f, -0.006f), new Vector2(-0.130f, 0.036f), new Vector2(0.020f, 0.042f), new Vector2(0.135f, 0.024f), new Vector2(0.165f, -0.006f), new Vector2(0.100f, -0.036f), new Vector2(-0.070f, -0.040f), new Vector2(-0.150f, -0.028f) }, 0.006f, -0.041f)
                .Ellipsoid(V(-0.0405f, 0.002f, -0.202f), V(0.006f, 0.026f, 0.036f), V(0f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.170f, -0.006f), new Vector2(-0.130f, 0.036f), new Vector2(0.020f, 0.042f), new Vector2(0.135f, 0.024f), new Vector2(0.165f, -0.006f), new Vector2(0.100f, -0.036f), new Vector2(-0.070f, -0.040f), new Vector2(-0.150f, -0.028f) }, 0.006f, 0.041f)
                .Ellipsoid(V(0.0405f, 0.002f, -0.202f), V(0.006f, 0.026f, 0.036f), V(0f, 0f, 0f)));
            ModelPart(t, "Operator", "EnergyCores", p.BlueCrystal, B()
                .ExtrudeYZ(new[] { new Vector2(-0.138f, -0.004f), new Vector2(-0.108f, 0.024f), new Vector2(0.015f, 0.030f), new Vector2(0.110f, 0.016f), new Vector2(0.132f, -0.006f), new Vector2(0.075f, -0.026f), new Vector2(-0.065f, -0.029f), new Vector2(-0.122f, -0.020f) }, 0.004f, -0.045f)
                .Ellipsoid(V(-0.047f, 0.001f, -0.010f), V(0.003f, 0.013f, 0.040f), V(0f, 0f, 0f))
                .Ellipsoid(V(-0.0455f, 0.002f, -0.202f), V(0.0035f, 0.014f, 0.020f), V(0f, 0f, 0f))
                .Ellipsoid(V(-0.047f, -0.002f, 0.082f), V(0.003f, 0.009f, 0.016f), V(0f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.138f, -0.004f), new Vector2(-0.108f, 0.024f), new Vector2(0.015f, 0.030f), new Vector2(0.110f, 0.016f), new Vector2(0.132f, -0.006f), new Vector2(0.075f, -0.026f), new Vector2(-0.065f, -0.029f), new Vector2(-0.122f, -0.020f) }, 0.004f, 0.045f)
                .Ellipsoid(V(0.047f, 0.001f, -0.010f), V(0.003f, 0.013f, 0.040f), V(0f, 0f, 0f))
                .Ellipsoid(V(0.0455f, 0.002f, -0.202f), V(0.0035f, 0.014f, 0.020f), V(0f, 0f, 0f))
                .Ellipsoid(V(0.047f, -0.002f, 0.082f), V(0.003f, 0.009f, 0.016f), V(0f, 0f, 0f)));
            ModelPart(t, "Operator", "EjectionPorts", p.DarkInset, B()
                .Box(V(-0.0405f, 0.044f, 0.105f), V(0.005f, 0.016f, 0.095f), V(-3f, 0f, 0f))
                .Box(V(-0.043f, -0.04f, -0.02f), V(0.004f, 0.004f, 0.22f), V(0f, 0f, 0f))
                .Box(V(0.0405f, 0.044f, 0.105f), V(0.005f, 0.016f, 0.095f), V(-3f, 0f, 0f))
                .Box(V(0.043f, -0.04f, -0.02f), V(0.004f, 0.004f, 0.22f), V(0f, 0f, 0f)));
            ModelPart(t, "Operator", "BoltBody", p.SteelSatin, B()
                .Box(V(-0.0435f, 0.044f, 0.088f), V(0.004f, 0.009f, 0.052f), V(-3f, 0f, 0f))
                .Box(V(0.0435f, 0.044f, 0.088f), V(0.004f, 0.009f, 0.052f), V(-3f, 0f, 0f))
                .Cylinder(V(0f, 0.025f, -0.268f), 0.019f, 0.055f, V(0f, 0f, 0f), 18)
                .Cylinder(V(0f, 0.025f, -0.3f), 0.015f, 0.016f, V(0f, 0f, 0f), 16)
                .Ellipsoid(V(0f, 0.025f, -0.312f), V(0.013f, 0.013f, 0.008f), V(0f, 0f, 0f)));
            ModelPart(t, "Operator", "BoltHandle", p.SteelBlack, B()
                .Tube(V(0.035f, 0.02f, -0.115f), V(0.075f, 0.01f, -0.128f), 0.0065f, 12)
                .Tube(V(0.075f, 0.01f, -0.128f), V(0.098f, -0.004f, -0.14f), 0.0055f, 12)
                .Cylinder(V(0.04f, 0.02f, -0.115f), 0.011f, 0.014f, V(0f, 90f, 0f), 14));
            ModelPart(t, "Operator", "BoltKnob", p.Silver, B()
                .Ellipsoid(V(0.106f, -0.009f, -0.146f), V(0.012f, 0.013f, 0.022f), V(18f, 0f, 0f)));
            // Integrated saddles, not ring mounts on a rail: two low
            // faired feet the tube sinks into.
            ModelPart(t, "Operator", "ScopeMounts", p.SteelBlack, B()
                .Loft(new[] { new Vector4(-0.115f, 0.078f, 0.030f, 0.026f), new Vector4(-0.080f, 0.086f, 0.038f, 0.040f), new Vector4(-0.045f, 0.078f, 0.030f, 0.026f) }, 0.7f)
                .Loft(new[] { new Vector4(0.035f, 0.078f, 0.030f, 0.026f), new Vector4(0.070f, 0.086f, 0.038f, 0.040f), new Vector4(0.105f, 0.078f, 0.030f, 0.026f) }, 0.7f));
            ModelPart(t, "Operator", "ScopeRings", p.SteelSatin, B()
                .Torus(V(0f, 0.122f, -0.080f), 0.0305f, 0.0035f, V(0f, 0f, 0f), 28, 10)
                .Torus(V(0f, 0.122f, 0.070f), 0.0305f, 0.0035f, V(0f, 0f, 0f), 28, 10));
            // One fat low tube, 58 mm through, no square turret
            // housing: in the frames the scope is a smooth black
            // body almost as deep as the receiver, not a thin tube
            // with furniture bolted on.
            ModelPart(t, "Operator", "ScopeTube", p.SteelBlack, B()
                .Loft(new[] { new Vector4(-0.150f, 0.122f, 0.056f, 0.056f), new Vector4(-0.100f, 0.122f, 0.059f, 0.059f), new Vector4(0.040f, 0.122f, 0.059f, 0.059f), new Vector4(0.100f, 0.122f, 0.055f, 0.055f) }, 1f));
            // White faired objective housing ahead of the black tube,
            // tapering to the lens - the colour break the frames show.
            ModelPart(t, "Operator", "ScopeObjective", p.WhiteEnamel, B()
                .Loft(new[] { new Vector4(0.090f, 0.122f, 0.057f, 0.057f), new Vector4(0.135f, 0.122f, 0.072f, 0.072f), new Vector4(0.180f, 0.122f, 0.079f, 0.079f), new Vector4(0.218f, 0.122f, 0.076f, 0.076f), new Vector4(0.240f, 0.122f, 0.068f, 0.068f) }, 1f)
                .Cylinder(V(0f, 0.122f, 0.234f), 0.036f, 0.009f, V(0f, 0f, 0f), 28));
            ModelPart(t, "Operator", "ScopeEyepiece", p.PolymerBlack, B()
                .Loft(new[] { new Vector4(-0.226f, 0.122f, 0.070f, 0.070f), new Vector4(-0.205f, 0.122f, 0.075f, 0.075f), new Vector4(-0.175f, 0.122f, 0.068f, 0.068f), new Vector4(-0.145f, 0.122f, 0.059f, 0.059f) }, 1f)
                .Cylinder(V(0f, 0.122f, -0.222f), 0.037f, 0.009f, V(0f, 0f, 0f), 24));
            // Low oval dials sunk into the tube, a few millimetres
            // proud - v26's tall knurled turrets were conventional
            // sniper furniture the reference does not have.
            ModelPart(t, "Operator", "ScopeTurrets", p.PolymerBlack, B()
                .Ellipsoid(V(0f, 0.150f, 0.005f), V(0.017f, 0.007f, 0.023f), V(0f, 0f, 0f))
                .Ellipsoid(V(-0.029f, 0.122f, 0.005f), V(0.006f, 0.015f, 0.020f), V(0f, 0f, 0f))
                .Ellipsoid(V(0.029f, 0.122f, 0.005f), V(0.006f, 0.015f, 0.020f), V(0f, 0f, 0f))
                .Ellipsoid(V(0f, 0.148f, -0.085f), V(0.013f, 0.006f, 0.017f), V(0f, 0f, 0f)));
            ModelPart(t, "Operator", "ScopeLenses", p.ScopeLens, B()
                .Ellipsoid(V(0f, 0.122f, 0.238f), V(0.032f, 0.032f, 0.007f), V(0f, 0f, 0f))
                .Ellipsoid(V(0f, 0.122f, -0.224f), V(0.030f, 0.030f, 0.006f), V(0f, 0f, 0f)));
            ModelPart(t, "Operator", "ScopeGlowRings", p.BlueGlow, B()
                .Cylinder(V(0f, 0.122f, -0.140f), 0.0305f, 0.0045f, V(0f, 0f, 0f), 24)
                .Cylinder(V(0f, 0.122f, 0.098f), 0.0295f, 0.0045f, V(0f, 0f, 0f), 24)
                .Cylinder(V(0f, 0.122f, 0.205f), 0.0395f, 0.004f, V(0f, 0f, 0f), 28)
                .Box(V(0f, 0.1575f, 0.005f), V(0.005f, 0.0025f, 0.018f), V(0f, 0f, 0f)));
            // Shorter, lower forend ending at OperatorForendEndZ: the
            // frames show a long thin exposed barrel ahead of it, not
            // shell almost to the muzzle.
            ModelPart(t, "Operator", "Forend", p.WhiteEnamel, B()
                .Loft(new[] { new Vector4(0.185f, 0.006f, 0.066f, 0.078f), new Vector4(0.260f, 0.008f, 0.062f, 0.072f), new Vector4(0.340f, 0.011f, 0.053f, 0.061f), new Vector4(0.410f, 0.015f, 0.043f, 0.049f), new Vector4(0.460f, 0.018f, 0.033f, 0.038f) }, 0.82f)
                .Loft(new[] { new Vector4(0.220f, -0.030f, 0.046f, 0.017f), new Vector4(0.330f, -0.023f, 0.040f, 0.015f), new Vector4(0.425f, -0.013f, 0.030f, 0.012f) }, 0.8f));
            ModelPart(t, "Operator", "ForendVents", p.DarkInset, B()
                .Box(V(-0.0335f, 0.01f, 0.245f), V(0.0045f, 0.01f, 0.038f), V(-18f, 0f, 0f))
                .Box(V(-0.0309f, 0.01f, 0.305f), V(0.0045f, 0.01f, 0.038f), V(-18f, 0f, 0f))
                .Box(V(-0.0283f, 0.01f, 0.365f), V(0.0045f, 0.01f, 0.038f), V(-18f, 0f, 0f))
                .Box(V(-0.0257f, 0.01f, 0.425f), V(0.0045f, 0.01f, 0.038f), V(-18f, 0f, 0f))
                .Box(V(-0.03f, -0.018f, 0.35f), V(0.004f, 0.006f, 0.17f), V(4f, 0f, 0f))
                .Box(V(0.0335f, 0.01f, 0.245f), V(0.0045f, 0.01f, 0.038f), V(-18f, 0f, 0f))
                .Box(V(0.0309f, 0.01f, 0.305f), V(0.0045f, 0.01f, 0.038f), V(-18f, 0f, 0f))
                .Box(V(0.0283f, 0.01f, 0.365f), V(0.0045f, 0.01f, 0.038f), V(-18f, 0f, 0f))
                .Box(V(0.0257f, 0.01f, 0.425f), V(0.0045f, 0.01f, 0.038f), V(-18f, 0f, 0f))
                .Box(V(0.03f, -0.018f, 0.35f), V(0.004f, 0.006f, 0.17f), V(4f, 0f, 0f)));
            ModelPart(t, "Operator", "Barrel", p.SteelBlack, B()
                .Cylinder(V(0f, 0.025f, 0.630f), 0.0068f, 0.380f, V(0f, 0f, 0f), 16)
                .Cylinder(V(0f, 0.025f, 0.475f), 0.0095f, 0.045f, V(0f, 0f, 0f), 16));
            ModelPart(t, "Operator", "BarrelCollars", p.Silver, B()
                .Cylinder(V(0f, 0.025f, 0.465f), 0.0145f, 0.020f, V(0f, 0f, 0f), 18)
                .Cylinder(V(0f, 0.025f, 0.600f), 0.0095f, 0.010f, V(0f, 0f, 0f), 14));
            // A slim blade shroud over the last 260 mm, pointed at
            // the muzzle - the long flat fin the frames show, not a
            // fat brake drum.
            ModelPart(t, "Operator", "MuzzleBrake", p.WhiteEnamel, B()
                .ExtrudeYZ(new[] { new Vector2(0.585f, 0.038f), new Vector2(0.720f, 0.042f), new Vector2(0.815f, 0.036f), new Vector2(0.850f, 0.026f), new Vector2(0.800f, 0.014f), new Vector2(0.660f, 0.011f), new Vector2(0.590f, 0.018f) }, 0.013f, 0f)
                .Cylinder(V(0f, 0.025f, 0.800f), 0.0105f, 0.070f, V(0f, 0f, 0f), 16));
            ModelPart(t, "Operator", "MuzzlePorts", p.DarkInset, B()
                .Box(V(-0.008f, 0.025f, 0.788f), V(0.005f, 0.013f, 0.02f), V(-10f, 0f, 0f))
                .Box(V(-0.008f, 0.025f, 0.82f), V(0.005f, 0.01f, 0.014f), V(-10f, 0f, 0f))
                .Box(V(0.008f, 0.025f, 0.788f), V(0.005f, 0.013f, 0.02f), V(-10f, 0f, 0f))
                .Box(V(0.008f, 0.025f, 0.82f), V(0.005f, 0.01f, 0.014f), V(-10f, 0f, 0f)));
            ModelPart(t, "Operator", "MuzzleBore", p.DarkInset, B()
                .Cylinder(V(0f, 0.025f, 0.842f), 0.0075f, 0.008f, V(0f, 0f, 0f), 14));
            ModelPart(t, "Operator", "MagazineWell", p.SteelBlack, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.050f, 0.092f), new Vector4(0.018f, 0.002f, 0.053f, 0.095f), new Vector4(0.030f, 0.004f, 0.050f, 0.090f) }, 0.6f, V(0f, -0.046f, 0.030f), V(86f, 0f, 0f)));
            // Five rounds: 62 mm of body from OperatorMagazineTopY,
            // raked a few degrees, ribs on both faces. v26's was
            // 115 mm of loft plus baseplate to grip depth.
            ModelPart(t, "Operator", "Magazine", p.PolymerBlack, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.042f, 0.068f), new Vector4(0.024f, 0.002f, 0.041f, 0.066f), new Vector4(0.046f, 0.005f, 0.040f, 0.063f), new Vector4(0.062f, 0.007f, 0.039f, 0.061f) }, 0.48f, V(0f, OperatorMagazineTopY, 0.034f), V(86f, 0f, 0f))
                .BarYZ(V(-0.022f, -0.070f, 0.016f), V(-0.022f, -0.112f, 0.026f), 0.0035f, 0.007f)
                .BarYZ(V(-0.022f, -0.070f, 0.050f), V(-0.022f, -0.112f, 0.058f), 0.0035f, 0.006f)
                .BarYZ(V(0.022f, -0.070f, 0.016f), V(0.022f, -0.112f, 0.026f), 0.0035f, 0.007f)
                .BarYZ(V(0.022f, -0.070f, 0.050f), V(0.022f, -0.112f, 0.058f), 0.0035f, 0.006f));
            ModelPart(t, "Operator", "MagazineBaseplate", p.Silver, B()
                .Box(V(0f, -0.124f, 0.045f), V(0.047f, 0.010f, 0.072f), V(-6f, 0f, 0f)));
            ModelPart(t, "Operator", "Grip", p.PolymerBlack, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.03864f, 0.0648f), new Vector4(0.025f, -0.003f, 0.042f, 0.06f), new Vector4(0.07f, -0.00825f, 0.04284f, 0.0564f), new Vector4(0.12f, -0.01275f, 0.04116f, 0.0576f), new Vector4(0.145f, -0.015f, 0.0441f, 0.0612f) }, 0.62f, V(0f, -0.055f, -0.17f), V(108f, 0f, 0f))
                .Box(V(0f, -0.055f, -0.205f), V(0.04f, 0.024f, 0.07f), V(14f, 0f, 0f))
                .Box(V(0f, -0.198f, -0.222f), V(0.046f, 0.015f, 0.064f), V(18f, 0f, 0f)));
            ModelPart(t, "Operator", "GripPanels", p.GripRubber, B()
                .ExtrudeYZ(new[] { new Vector2(-0.205f, -0.08f), new Vector2(-0.168f, -0.072f), new Vector2(-0.15f, -0.12f), new Vector2(-0.162f, -0.18f), new Vector2(-0.198f, -0.188f), new Vector2(-0.218f, -0.13f) }, 0.004f, -0.022f)
                .ExtrudeYZ(new[] { new Vector2(-0.205f, -0.08f), new Vector2(-0.168f, -0.072f), new Vector2(-0.15f, -0.12f), new Vector2(-0.162f, -0.18f), new Vector2(-0.198f, -0.188f), new Vector2(-0.218f, -0.13f) }, 0.004f, 0.022f));
            ModelPart(t, "Operator", "TriggerGuard", p.SteelBlack, B()
                .BarYZ(V(0f, -0.06f, -0.132f), V(0f, -0.092f, -0.12f), 0.0095f, 0.0075f)
                .BarYZ(V(0f, -0.092f, -0.12f), V(0f, -0.102f, -0.075f), 0.0095f, 0.0075f)
                .BarYZ(V(0f, -0.102f, -0.075f), V(0f, -0.096f, -0.035f), 0.0095f, 0.0075f)
                .BarYZ(V(0f, -0.096f, -0.035f), V(0f, -0.074f, -0.008f), 0.0095f, 0.0075f));
            ModelPart(t, "Operator", "Trigger", p.SteelSatin, B()
                .BarYZ(V(0f, -0.062f, -0.082f), V(0f, -0.086f, -0.088f), 0.0065f, 0.009f)
                .BarYZ(V(0f, -0.086f, -0.088f), V(0f, -0.098f, -0.102f), 0.0065f, 0.009f));
            ModelPart(t, "Operator", "Controls", p.SteelSatin, B()
                .Cylinder(V(-0.0455f, 0.05f, -0.2f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0455f, 0.046f, 0.17f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0455f, -0.044f, -0.18f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0455f, -0.04f, 0.15f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0455f, 0.05f, -0.2f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0455f, 0.046f, 0.17f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0455f, -0.044f, -0.18f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0455f, -0.04f, 0.15f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0f, 0.002f, -0.205f), 0.0045f, 0.086f, V(0f, 90f, 0f), 10)
                .Cylinder(V(0f, -0.018f, 0.16f), 0.0045f, 0.08f, V(0f, 90f, 0f), 10)
                .Box(V(0f, -0.06f, -0.002f), V(0.056f, 0.012f, 0.018f), V(0f, 0f, 0f))
                .BarYZ(V(-0.044f, -0.01f, -0.165f), V(-0.044f, -0.034f, -0.125f), 0.005f, 0.01f)
                .Cylinder(V(-0.043f, 0.034f, -0.2f), 0.007f, 0.006f, V(0f, 90f, 0f), 12)
                .BarYZ(V(0.044f, -0.01f, -0.165f), V(0.044f, -0.034f, -0.125f), 0.005f, 0.01f)
                .Cylinder(V(0.043f, 0.034f, -0.2f), 0.007f, 0.006f, V(0f, 90f, 0f), 12));
            ModelPart(t, "Operator", "Stock", p.WhiteEnamel, B()
                .Loft(new[] { new Vector4(-0.465f, -0.018f, 0.048f, 0.104f), new Vector4(-0.42f, -0.01f, 0.054f, 0.1f), new Vector4(-0.35f, -0.002f, 0.056f, 0.092f), new Vector4(-0.295f, 0.004f, 0.052f, 0.082f), new Vector4(-0.25f, 0.008f, 0.047f, 0.072f) }, 0.8f));
            ModelPart(t, "Operator", "StockInserts", p.DarkInset, B()
                .ExtrudeYZ(new[] { new Vector2(-0.435f, -0.02f), new Vector2(-0.37f, -0.008f), new Vector2(-0.31f, -0.014f), new Vector2(-0.325f, -0.048f), new Vector2(-0.4f, -0.055f), new Vector2(-0.435f, -0.045f) }, 0.0045f, -0.0285f)
                .Box(V(-0.0285f, 0.022f, -0.315f), V(0.004f, 0.007f, 0.085f), V(-14f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.435f, -0.02f), new Vector2(-0.37f, -0.008f), new Vector2(-0.31f, -0.014f), new Vector2(-0.325f, -0.048f), new Vector2(-0.4f, -0.055f), new Vector2(-0.435f, -0.045f) }, 0.0045f, 0.0285f)
                .Box(V(0.0285f, 0.022f, -0.315f), V(0.004f, 0.007f, 0.085f), V(-14f, 0f, 0f)));
            // White shell over the stock, dark inserts below it: v26's
            // black cheek block was the biggest dark mass on the gun.
            ModelPart(t, "Operator", "CheekRest", p.WhiteEnamel, B()
                .Loft(new[] { new Vector4(-0.450f, 0.036f, 0.050f, 0.026f), new Vector4(-0.380f, 0.041f, 0.054f, 0.028f), new Vector4(-0.315f, 0.039f, 0.050f, 0.025f), new Vector4(-0.275f, 0.032f, 0.044f, 0.021f) }, 0.75f));
            ModelPart(t, "Operator", "Buttpad", p.GripRubber, B()
                .Loft(new[] { new Vector4(-0.49f, -0.016f, 0.052f, 0.122f), new Vector4(-0.474f, -0.017f, 0.054f, 0.124f), new Vector4(-0.462f, -0.018f, 0.05f, 0.116f) }, 0.7f));
            ModelPart(t, "Operator", "GlowStrips", p.BlueGlow, B()
                .BarYZ(V(-0.0445f, -0.034f, -0.19f), V(-0.0445f, -0.03f, 0.05f), 0.003f, 0.0045f)
                .BarYZ(V(-0.0335f, -0.008f, 0.21f), V(-0.0335f, -0.004f, 0.34f), 0.003f, 0.0045f)
                .BarYZ(V(-0.0275f, -0.002f, 0.36f), V(-0.0275f, 0.004f, 0.440f), 0.003f, 0.004f)
                .BarYZ(V(-0.0295f, 0.006f, -0.3f), V(-0.0295f, -0.01f, -0.425f), 0.003f, 0.004f)
                .BarYZ(V(0.0445f, -0.034f, -0.19f), V(0.0445f, -0.03f, 0.05f), 0.003f, 0.0045f)
                .BarYZ(V(0.0335f, -0.008f, 0.21f), V(0.0335f, -0.004f, 0.34f), 0.003f, 0.0045f)
                .BarYZ(V(0.0275f, -0.002f, 0.36f), V(0.0275f, 0.004f, 0.440f), 0.003f, 0.004f)
                .BarYZ(V(0.0295f, 0.006f, -0.3f), V(0.0295f, -0.01f, -0.425f), 0.003f, 0.004f)
                .Cylinder(V(0f, 0.025f, 0.540f), 0.0085f, 0.0045f, V(0f, 0f, 0f), 16)
                .Cylinder(V(0f, 0.025f, 0.695f), 0.0085f, 0.0045f, V(0f, 0f, 0f), 16));
            ModelPart(t, "Operator", "HeroWindow", p.BlueCrystal, B()
                .Ellipsoid(V(-0.05f, 0.002f, -0.198f), V(0.004f, 0.016f, 0.026f), V(0f, 0f, 0f))
                .Ellipsoid(V(0.05f, 0.002f, -0.198f), V(0.004f, 0.016f, 0.026f), V(0f, 0f, 0f)));
            ModelPart(t, "Operator", "HeroShell", p.WhiteEnamel, B()
                .Loft(new[] { new Vector4(-0.24f, 0.052f, 0.078f, 0.034f), new Vector4(-0.10f, 0.058f, 0.086f, 0.036f), new Vector4(0.08f, 0.054f, 0.082f, 0.034f), new Vector4(0.20f, 0.042f, 0.066f, 0.028f) }, 0.8f));
            HandBuilder.AddRifleHands(t, "Operator", p, V(0f, -0.058f, -0.175f), 18f, V(0f, -0.082f, -0.09f), 0.024f, 0.028f, V(0f, 0.002f, 0.30f), 0.030f, 0.042f, -0.030f);
            VerifyParts(t, OperatorParts, "Operator");
            return Muzzle(t, OperatorMuzzlePosition);
        }

        /// <summary>
        /// Dark anodised suppressed pistol with violet light. The
        /// reference was weak and blurred, so this is a correctly
        /// proportioned original pistol - serrations, port, rail, rings,
        /// vents and controls - with original stripwork, and no unseen
        /// detail claimed.
        /// </summary>
        private static Transform Ghost(Transform t, WeaponModelKit.Palette p)
        {
            ModelPart(t, "Ghost", "Slide", p.VioletMetal, B()
                .Loft(new[] { new Vector4(-0.145f, 0.038f, 0.04f, 0.046f), new Vector4(-0.125f, 0.039f, 0.047f, 0.052f), new Vector4(-0.02f, 0.039f, 0.048f, 0.053f), new Vector4(0.09f, 0.038f, 0.046f, 0.051f), new Vector4(0.145f, 0.036f, 0.04f, 0.045f), new Vector4(0.165f, 0.034f, 0.034f, 0.038f) }, 0.5f));
            ModelPart(t, "Ghost", "SlideTopRib", p.VioletDark, B()
                .Box(V(0f, 0.067f, 0.005f), V(0.017f, 0.007f, 0.25f), V(0f, 0f, 0f))
                .Box(V(0f, 0.064f, 0.145f), V(0.014f, 0.006f, 0.04f), V(6f, 0f, 0f)));
            ModelPart(t, "Ghost", "SlideInlays", p.VioletDark, B()
                .ExtrudeYZ(new[] { new Vector2(-0.075f, 0.02f), new Vector2(-0.045f, 0.052f), new Vector2(0.035f, 0.054f), new Vector2(0.075f, 0.034f), new Vector2(0.045f, 0.016f), new Vector2(-0.04f, 0.014f) }, 0.004f, -0.0245f)
                .Box(V(-0.0245f, 0.018f, -0.115f), V(0.0035f, 0.006f, 0.05f), V(0f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.075f, 0.02f), new Vector2(-0.045f, 0.052f), new Vector2(0.035f, 0.054f), new Vector2(0.075f, 0.034f), new Vector2(0.045f, 0.016f), new Vector2(-0.04f, 0.014f) }, 0.004f, 0.0245f)
                .Box(V(0.0245f, 0.018f, -0.115f), V(0.0035f, 0.006f, 0.05f), V(0f, 0f, 0f)));
            ModelPart(t, "Ghost", "SlideSerrations", p.DarkInset, B()
                .Box(V(-0.025f, 0.038f, -0.132f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(-0.024f, 0.037f, 0.098f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(-0.025f, 0.038f, -0.1215f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(-0.024f, 0.037f, 0.108f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(-0.025f, 0.038f, -0.111f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(-0.024f, 0.037f, 0.118f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(-0.025f, 0.038f, -0.1005f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(-0.024f, 0.037f, 0.128f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(-0.025f, 0.038f, -0.09f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(-0.024f, 0.037f, 0.138f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(-0.025f, 0.038f, -0.0795f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(-0.024f, 0.037f, 0.148f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(0.025f, 0.038f, -0.132f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(0.024f, 0.037f, 0.098f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(0.025f, 0.038f, -0.1215f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(0.024f, 0.037f, 0.108f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(0.025f, 0.038f, -0.111f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(0.024f, 0.037f, 0.118f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(0.025f, 0.038f, -0.1005f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(0.024f, 0.037f, 0.128f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(0.025f, 0.038f, -0.09f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(0.024f, 0.037f, 0.138f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f))
                .Box(V(0.025f, 0.038f, -0.0795f), V(0.004f, 0.04f, 0.0048f), V(18f, 0f, 0f))
                .Box(V(0.024f, 0.037f, 0.148f), V(0.004f, 0.036f, 0.0048f), V(-18f, 0f, 0f)));
            ModelPart(t, "Ghost", "EjectionPort", p.DarkInset, B()
                .Box(V(-0.025f, 0.052f, 0.02f), V(0.0045f, 0.019f, 0.074f), V(0f, 0f, 0f))
                .Box(V(0.025f, 0.052f, 0.02f), V(0.0045f, 0.019f, 0.074f), V(0f, 0f, 0f)));
            ModelPart(t, "Ghost", "BarrelHood", p.SteelSatin, B()
                .Box(V(-0.0265f, 0.052f, 0.012f), V(0.0035f, 0.011f, 0.042f), V(0f, 0f, 0f))
                .Box(V(-0.026f, 0.052f, 0.048f), V(0.003f, 0.008f, 0.012f), V(0f, 0f, 0f))
                .Box(V(0.0265f, 0.052f, 0.012f), V(0.0035f, 0.011f, 0.042f), V(0f, 0f, 0f))
                .Box(V(0.026f, 0.052f, 0.048f), V(0.003f, 0.008f, 0.012f), V(0f, 0f, 0f)));
            ModelPart(t, "Ghost", "Frame", p.VioletDark, B()
                .Loft(new[] { new Vector4(-0.135f, 0.002f, 0.038f, 0.032f), new Vector4(-0.08f, 0.003f, 0.043f, 0.035f), new Vector4(0.05f, 0.002f, 0.043f, 0.034f), new Vector4(0.12f, 0f, 0.039f, 0.03f), new Vector4(0.155f, -0.004f, 0.034f, 0.025f) }, 0.55f));
            ModelPart(t, "Ghost", "DustCoverRail", p.SteelBlack, B()
                .Box(V(0f, -0.018f, 0.088f), V(0.03f, 0.007f, 0.115f), V(0f, 0f, 0f))
                .Box(V(0f, -0.025f, 0.048f), V(0.036f, 0.007f, 0.01f), V(0f, 0f, 0f))
                .Box(V(0f, -0.025f, 0.068f), V(0.036f, 0.007f, 0.01f), V(0f, 0f, 0f))
                .Box(V(0f, -0.025f, 0.088f), V(0.036f, 0.007f, 0.01f), V(0f, 0f, 0f))
                .Box(V(0f, -0.025f, 0.108f), V(0.036f, 0.007f, 0.01f), V(0f, 0f, 0f))
                .Box(V(0f, -0.025f, 0.128f), V(0.036f, 0.007f, 0.01f), V(0f, 0f, 0f)));
            ModelPart(t, "Ghost", "BarrelStub", p.SteelSatin, B()
                .Cylinder(V(0f, 0.035f, 0.172f), 0.009f, 0.035f, V(0f, 0f, 0f), 16)
                .Cylinder(V(0f, 0.035f, 0.188f), 0.011f, 0.01f, V(0f, 0f, 0f), 14));
            ModelPart(t, "Ghost", "Suppressor", p.VioletMetal, B()
                .Loft(new[] { new Vector4(0.18f, 0.035f, 0.054f, 0.054f), new Vector4(0.205f, 0.035f, 0.05f, 0.05f), new Vector4(0.28f, 0.035f, 0.048f, 0.048f), new Vector4(0.35f, 0.035f, 0.046f, 0.046f), new Vector4(0.378f, 0.035f, 0.041f, 0.041f) }, 1f));
            ModelPart(t, "Ghost", "SuppressorRings", p.SteelSatin, B()
                .Cylinder(V(0f, 0.035f, 0.215f), 0.026f, 0.009f, V(0f, 0f, 0f), 20)
                .Cylinder(V(0f, 0.035f, 0.355f), 0.0245f, 0.009f, V(0f, 0f, 0f), 20)
                .Cylinder(V(0f, 0.035f, 0.285f), 0.025f, 0.006f, V(0f, 0f, 0f), 20));
            ModelPart(t, "Ghost", "SuppressorVents", p.DarkInset, B()
                .Box(V(-0.0245f, 0.035f, 0.238f), V(0.005f, 0.011f, 0.019f), V(-14f, 0f, 0f))
                .Box(V(-0.0245f, 0.035f, 0.27f), V(0.005f, 0.011f, 0.019f), V(-14f, 0f, 0f))
                .Box(V(-0.0245f, 0.035f, 0.302f), V(0.005f, 0.011f, 0.019f), V(-14f, 0f, 0f))
                .Box(V(-0.0245f, 0.035f, 0.334f), V(0.005f, 0.011f, 0.019f), V(-14f, 0f, 0f))
                .Box(V(0.0245f, 0.035f, 0.238f), V(0.005f, 0.011f, 0.019f), V(-14f, 0f, 0f))
                .Box(V(0.0245f, 0.035f, 0.27f), V(0.005f, 0.011f, 0.019f), V(-14f, 0f, 0f))
                .Box(V(0.0245f, 0.035f, 0.302f), V(0.005f, 0.011f, 0.019f), V(-14f, 0f, 0f))
                .Box(V(0.0245f, 0.035f, 0.334f), V(0.005f, 0.011f, 0.019f), V(-14f, 0f, 0f))
                .Box(V(0f, 0.0595f, 0.29f), V(0.012f, 0.005f, 0.09f), V(0f, 0f, 0f)));
            ModelPart(t, "Ghost", "SuppressorEndCap", p.VioletDark, B()
                .Cylinder(V(0f, 0.035f, 0.383f), 0.0195f, 0.011f, V(0f, 0f, 0f), 20)
                .Torus(V(0f, 0.035f, 0.388f), 0.013f, 0.003f, V(0f, 0f, 0f), 20, 8));
            ModelPart(t, "Ghost", "MuzzleBore", p.DarkInset, B()
                .Cylinder(V(0f, 0.035f, 0.389f), 0.0075f, 0.007f, V(0f, 0f, 0f), 14));
            ModelPart(t, "Ghost", "Grip", p.VioletDark, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.03956f, 0.07344f), new Vector4(0.025f, -0.0032f, 0.043f, 0.068f), new Vector4(0.07f, -0.0088f, 0.04386f, 0.06392f), new Vector4(0.16f, -0.0136f, 0.04214f, 0.06528f), new Vector4(0.185f, -0.016f, 0.04515f, 0.06936f) }, 0.62f, V(0f, -0.012f, -0.082f), V(104f, 0f, 0f))
                .Box(V(0f, -0.02f, -0.12f), V(0.04f, 0.034f, 0.062f), V(10f, 0f, 0f)));
            ModelPart(t, "Ghost", "GripPanels", p.GripRubber, B()
                .ExtrudeYZ(new[] { new Vector2(-0.125f, -0.045f), new Vector2(-0.082f, -0.038f), new Vector2(-0.062f, -0.095f), new Vector2(-0.072f, -0.172f), new Vector2(-0.112f, -0.182f), new Vector2(-0.138f, -0.115f) }, 0.0045f, -0.0225f)
                .ExtrudeYZ(new[] { new Vector2(-0.125f, -0.045f), new Vector2(-0.082f, -0.038f), new Vector2(-0.062f, -0.095f), new Vector2(-0.072f, -0.172f), new Vector2(-0.112f, -0.182f), new Vector2(-0.138f, -0.115f) }, 0.0045f, 0.0225f));
            ModelPart(t, "Ghost", "MagazineBaseplate", p.SteelBlack, B()
                .Box(V(0f, -0.2f, -0.122f), V(0.049f, 0.018f, 0.078f), V(14f, 0f, 0f))
                .Box(V(0f, -0.19f, -0.118f), V(0.045f, 0.008f, 0.07f), V(14f, 0f, 0f)));
            ModelPart(t, "Ghost", "TriggerGuard", p.VioletDark, B()
                .BarYZ(V(0f, -0.026f, -0.058f), V(0f, -0.056f, -0.052f), 0.009f, 0.008f)
                .BarYZ(V(0f, -0.056f, -0.052f), V(0f, -0.066f, -0.01f), 0.009f, 0.008f)
                .BarYZ(V(0f, -0.066f, -0.01f), V(0f, -0.062f, 0.032f), 0.009f, 0.008f)
                .BarYZ(V(0f, -0.062f, 0.032f), V(0f, -0.04f, 0.058f), 0.009f, 0.008f)
                .BarYZ(V(0f, -0.04f, 0.058f), V(0f, -0.014f, 0.062f), 0.009f, 0.008f));
            ModelPart(t, "Ghost", "Trigger", p.SteelBlack, B()
                .BarYZ(V(0f, -0.014f, -0.018f), V(0f, -0.04f, -0.024f), 0.006f, 0.009f)
                .BarYZ(V(0f, -0.04f, -0.024f), V(0f, -0.058f, -0.038f), 0.006f, 0.009f));
            ModelPart(t, "Ghost", "RearSight", p.SteelBlack, B()
                .Box(V(0f, 0.068f, -0.112f), V(0.042f, 0.009f, 0.022f), V(0f, 0f, 0f))
                .Box(V(-0.0155f, 0.081f, -0.112f), V(0.01f, 0.027f, 0.016f), V(0f, 0f, -4f))
                .Box(V(0.0155f, 0.081f, -0.112f), V(0.01f, 0.027f, 0.016f), V(0f, 0f, 4f)));
            ModelPart(t, "Ghost", "FrontSight", p.SteelBlack, B()
                .Box(V(0f, 0.065f, 0.132f), V(0.026f, 0.008f, 0.024f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0735f, 0.132f), V(0.0042f, 0.023f, 0.005f), V(0f, 0f, 0f))
                .Cylinder(V(0f, 0.07f, 0.132f), 0.006f, 0.01f, V(90f, 0f, 0f), 12));
            ModelPart(t, "Ghost", "Beavertail", p.VioletDark, B()
                .Loft(new[] { new Vector4(-0.17f, 0.002f, 0.03f, 0.014f), new Vector4(-0.145f, 0.006f, 0.036f, 0.018f), new Vector4(-0.12f, 0.006f, 0.038f, 0.02f) }, 0.65f));
            ModelPart(t, "Ghost", "Hammer", p.SteelBlack, B()
                .Box(V(0f, 0.04f, -0.152f), V(0.012f, 0.04f, 0.018f), V(26f, 0f, 0f))
                .Box(V(0f, 0.062f, -0.166f), V(0.018f, 0.01f, 0.03f), V(16f, 0f, 0f))
                .Box(V(0f, 0.068f, -0.156f), V(0.019f, 0.0035f, 0.0035f), V(16f, 0f, 0f))
                .Box(V(0f, 0.066f, -0.163f), V(0.019f, 0.0035f, 0.0035f), V(16f, 0f, 0f))
                .Box(V(0f, 0.064f, -0.17f), V(0.019f, 0.0035f, 0.0035f), V(16f, 0f, 0f))
                .Box(V(0f, 0.062f, -0.177f), V(0.019f, 0.0035f, 0.0035f), V(16f, 0f, 0f)));
            ModelPart(t, "Ghost", "Controls", p.SteelSatin, B()
                .Cylinder(V(-0.0255f, 0.012f, -0.115f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0255f, -0.15f, -0.1f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0255f, 0.012f, -0.115f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0255f, -0.15f, -0.1f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0f, 0.002f, 0.03f), 0.0042f, 0.054f, V(0f, 90f, 0f), 10)
                .Cylinder(V(0f, -0.012f, -0.098f), 0.0042f, 0.054f, V(0f, 90f, 0f), 10)
                .Cylinder(V(0f, -0.155f, -0.1f), 0.0038f, 0.056f, V(0f, 90f, 0f), 10)
                .Box(V(-0.024f, 0.008f, -0.02f), V(0.004f, 0.011f, 0.058f), V(0f, 0f, 0f))
                .Cylinder(V(-0.0245f, -0.032f, -0.062f), 0.008f, 0.006f, V(0f, 90f, 0f), 14)
                .BarYZ(V(-0.0245f, 0.016f, -0.125f), V(-0.0245f, -0.002f, -0.095f), 0.004f, 0.009f)
                .Box(V(0.024f, 0.008f, -0.02f), V(0.004f, 0.011f, 0.058f), V(0f, 0f, 0f))
                .Cylinder(V(0.0245f, -0.032f, -0.062f), 0.008f, 0.006f, V(0f, 90f, 0f), 14)
                .BarYZ(V(0.0245f, 0.016f, -0.125f), V(0.0245f, -0.002f, -0.095f), 0.004f, 0.009f));
            ModelPart(t, "Ghost", "EnergyVeins", p.PurpleGlow, B()
                .BarYZ(V(-0.027f, 0.018f, -0.118f), V(-0.027f, 0.034f, -0.045f), 0.003f, 0.0045f)
                .BarYZ(V(-0.027f, 0.034f, -0.045f), V(-0.027f, 0.022f, 0.035f), 0.003f, 0.0045f)
                .BarYZ(V(-0.027f, 0.022f, 0.035f), V(-0.027f, 0.04f, 0.122f), 0.003f, 0.0045f)
                .BarYZ(V(-0.027f, 0.056f, -0.1f), V(-0.027f, 0.044f, -0.015f), 0.003f, 0.0035f)
                .BarYZ(V(-0.027f, 0.044f, -0.015f), V(-0.027f, 0.058f, 0.075f), 0.003f, 0.0035f)
                .BarYZ(V(-0.0255f, 0.024f, 0.205f), V(-0.0255f, 0.044f, 0.285f), 0.003f, 0.0045f)
                .BarYZ(V(-0.0255f, 0.044f, 0.285f), V(-0.0255f, 0.028f, 0.365f), 0.003f, 0.0045f)
                .BarYZ(V(-0.026f, -0.045f, -0.068f), V(-0.026f, -0.115f, -0.102f), 0.003f, 0.004f)
                .BarYZ(V(-0.026f, -0.115f, -0.102f), V(-0.026f, -0.175f, -0.088f), 0.003f, 0.004f)
                .BarYZ(V(0.027f, 0.018f, -0.118f), V(0.027f, 0.034f, -0.045f), 0.003f, 0.0045f)
                .BarYZ(V(0.027f, 0.034f, -0.045f), V(0.027f, 0.022f, 0.035f), 0.003f, 0.0045f)
                .BarYZ(V(0.027f, 0.022f, 0.035f), V(0.027f, 0.04f, 0.122f), 0.003f, 0.0045f)
                .BarYZ(V(0.027f, 0.056f, -0.1f), V(0.027f, 0.044f, -0.015f), 0.003f, 0.0035f)
                .BarYZ(V(0.027f, 0.044f, -0.015f), V(0.027f, 0.058f, 0.075f), 0.003f, 0.0035f)
                .BarYZ(V(0.0255f, 0.024f, 0.205f), V(0.0255f, 0.044f, 0.285f), 0.003f, 0.0045f)
                .BarYZ(V(0.0255f, 0.044f, 0.285f), V(0.0255f, 0.028f, 0.365f), 0.003f, 0.0045f)
                .BarYZ(V(0.026f, -0.045f, -0.068f), V(0.026f, -0.115f, -0.102f), 0.003f, 0.004f)
                .BarYZ(V(0.026f, -0.115f, -0.102f), V(0.026f, -0.175f, -0.088f), 0.003f, 0.004f));
            ModelPart(t, "Ghost", "GlowRings", p.PurpleGlow, B()
                .Cylinder(V(0f, 0.035f, 0.248f), 0.0252f, 0.0045f, V(0f, 0f, 0f), 20)
                .Cylinder(V(0f, 0.035f, 0.326f), 0.0242f, 0.0045f, V(0f, 0f, 0f), 20));
            ModelPart(t, "Ghost", "SightDots", p.PurpleGlow, B()
                .Ellipsoid(V(0f, 0.082f, 0.132f), V(0.0032f, 0.0032f, 0.0032f), V(0f, 0f, 0f))
                .Ellipsoid(V(-0.0155f, 0.082f, -0.1215f), V(0.0028f, 0.0028f, 0.002f), V(0f, 0f, 0f))
                .Ellipsoid(V(0.0155f, 0.082f, -0.1215f), V(0.0028f, 0.0028f, 0.002f), V(0f, 0f, 0f)));
            ModelPart(t, "Ghost", "HeroViolet", p.Amethyst, B()
                .Cylinder(V(0f, 0.035f, 0.24f), 0.0245f, 0.05f, V(0f, 0f, 0f), 24)
                .Cylinder(V(0f, 0.035f, 0.335f), 0.0235f, 0.035f, V(0f, 0f, 0f), 24));
            ModelPart(t, "Ghost", "HeroDark", p.SteelBlack, B()
                .Loft(new[] { new Vector4(-0.14f, 0.062f, 0.042f, 0.016f), new Vector4(0f, 0.064f, 0.044f, 0.016f), new Vector4(0.14f, 0.058f, 0.038f, 0.014f) }, 0.5f));
            HandBuilder.AddPistolHands(t, "Ghost", p, V(0f, -0.015f, -0.085f), 14f, V(0f, -0.038f, -0.025f), 0.0248f, 0.032f);
            VerifyParts(t, GhostParts, "Ghost");
            return Muzzle(t, GhostMuzzlePosition);
        }

        /// <summary>
        /// Faceted white/gold revolver: open cylinder window, six
        /// chambers and flutes, gold barrel core showing through real
        /// gaps between low-roundness armour segments, facet plates,
        /// crane, ejector rod and a curved grip. Original plates.
        /// </summary>
        private static Transform Sheriff(Transform t, WeaponModelKit.Palette p)
        {
            ModelPart(t, "Sheriff", "FrameCore", p.SteelBlack, B()
                .Loft(new[] { new Vector4(-0.12f, 0.008f, 0.036f, 0.09f), new Vector4(-0.095f, 0.01f, 0.042f, 0.1f), new Vector4(-0.055f, 0.01f, 0.04f, 0.096f), new Vector4(-0.042f, 0.008f, 0.036f, 0.088f) }, 0.45f)
                .Loft(new[] { new Vector4(0.042f, 0.01f, 0.036f, 0.086f), new Vector4(0.065f, 0.012f, 0.04f, 0.092f), new Vector4(0.098f, 0.014f, 0.036f, 0.082f) }, 0.45f)
                .Box(V(0f, -0.042f, -0.005f), V(0.036f, 0.028f, 0.2f), V(0f, 0f, 0f))
                .Cylinder(V(0f, 0.045f, 0.085f), 0.021f, 0.045f, V(0f, 0f, 0f), 18)
                .Box(V(0f, -0.058f, -0.06f), V(0.032f, 0.02f, 0.07f), V(8f, 0f, 0f)));
            ModelPart(t, "Sheriff", "FrameArmor", p.WhiteEnamel, B()
                .ExtrudeYZ(new[] { new Vector2(-0.122f, -0.02f), new Vector2(-0.108f, 0.04f), new Vector2(-0.072f, 0.058f), new Vector2(-0.046f, 0.036f), new Vector2(-0.05f, -0.022f), new Vector2(-0.084f, -0.042f) }, 0.006f, -0.0225f)
                .ExtrudeYZ(new[] { new Vector2(0.044f, -0.014f), new Vector2(0.058f, 0.042f), new Vector2(0.09f, 0.054f), new Vector2(0.106f, 0.018f), new Vector2(0.092f, -0.032f), new Vector2(0.058f, -0.038f) }, 0.006f, -0.0215f)
                .Box(V(-0.0195f, -0.042f, -0.005f), V(0.004f, 0.018f, 0.125f), V(-4f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.122f, -0.02f), new Vector2(-0.108f, 0.04f), new Vector2(-0.072f, 0.058f), new Vector2(-0.046f, 0.036f), new Vector2(-0.05f, -0.022f), new Vector2(-0.084f, -0.042f) }, 0.006f, 0.0225f)
                .ExtrudeYZ(new[] { new Vector2(0.044f, -0.014f), new Vector2(0.058f, 0.042f), new Vector2(0.09f, 0.054f), new Vector2(0.106f, 0.018f), new Vector2(0.092f, -0.032f), new Vector2(0.058f, -0.038f) }, 0.006f, 0.0215f)
                .Box(V(0.0195f, -0.042f, -0.005f), V(0.004f, 0.018f, 0.125f), V(-4f, 0f, 0f)));
            ModelPart(t, "Sheriff", "TopStrap", p.WhiteEnamel, B()
                .Box(V(0f, 0.068f, -0.005f), V(0.024f, 0.013f, 0.22f), V(0f, 0f, 0f), 0.003f)
                .Box(V(0f, 0.064f, 0.112f), V(0.02f, 0.011f, 0.04f), V(6f, 0f, 0f))
                .Box(V(0f, 0.0755f, -0.005f), V(0.014f, 0.004f, 0.19f), V(0f, 0f, 0f)));
            ModelPart(t, "Sheriff", "Cylinder", p.Gold, B()
                .Loft(new[] { new Vector4(-0.04f, 0.016f, 0.078f, 0.078f), new Vector4(-0.034f, 0.016f, 0.084f, 0.084f), new Vector4(0.034f, 0.016f, 0.084f, 0.084f), new Vector4(0.04f, 0.016f, 0.078f, 0.078f) }, 1f));
            ModelPart(t, "Sheriff", "CylinderFlutes", p.DarkInset, B()
                .Box(V(-0.02075f, 0.05194f, 0f), V(0.007f, 0.018f, 0.06f), V(0f, 0f, 120f))
                .Box(V(-0.0415f, 0.016f, 0f), V(0.007f, 0.018f, 0.06f), V(0f, 0f, 180f))
                .Box(V(-0.02075f, -0.01994f, 0f), V(0.007f, 0.018f, 0.06f), V(0f, 0f, 240f))
                .Box(V(0.02075f, -0.01994f, 0f), V(0.007f, 0.018f, 0.06f), V(0f, 0f, 300f))
                .Box(V(0.0415f, 0.016f, 0f), V(0.007f, 0.018f, 0.06f), V(0f, 0f, 360f))
                .Box(V(0.02075f, 0.05194f, 0f), V(0.007f, 0.018f, 0.06f), V(0f, 0f, 420f)));
            ModelPart(t, "Sheriff", "CylinderChambers", p.DarkInset, B()
                .Cylinder(V(0f, 0.0435f, -0.041f), 0.008f, 0.006f, V(0f, 0f, 0f), 14)
                .Cylinder(V(0f, 0.0435f, 0.041f), 0.0068f, 0.005f, V(0f, 0f, 0f), 12)
                .Cylinder(V(-0.02382f, 0.02975f, -0.041f), 0.008f, 0.006f, V(0f, 0f, 0f), 14)
                .Cylinder(V(-0.02382f, 0.02975f, 0.041f), 0.0068f, 0.005f, V(0f, 0f, 0f), 12)
                .Cylinder(V(-0.02382f, 0.00225f, -0.041f), 0.008f, 0.006f, V(0f, 0f, 0f), 14)
                .Cylinder(V(-0.02382f, 0.00225f, 0.041f), 0.0068f, 0.005f, V(0f, 0f, 0f), 12)
                .Cylinder(V(0f, -0.0115f, -0.041f), 0.008f, 0.006f, V(0f, 0f, 0f), 14)
                .Cylinder(V(0f, -0.0115f, 0.041f), 0.0068f, 0.005f, V(0f, 0f, 0f), 12)
                .Cylinder(V(0.02382f, 0.00225f, -0.041f), 0.008f, 0.006f, V(0f, 0f, 0f), 14)
                .Cylinder(V(0.02382f, 0.00225f, 0.041f), 0.0068f, 0.005f, V(0f, 0f, 0f), 12)
                .Cylinder(V(0.02382f, 0.02975f, -0.041f), 0.008f, 0.006f, V(0f, 0f, 0f), 14)
                .Cylinder(V(0.02382f, 0.02975f, 0.041f), 0.0068f, 0.005f, V(0f, 0f, 0f), 12));
            ModelPart(t, "Sheriff", "CylinderTrim", p.Silver, B()
                .Torus(V(0f, 0.016f, -0.036f), 0.0405f, 0.0035f, V(0f, 0f, 0f), 28, 8)
                .Torus(V(0f, 0.016f, 0.036f), 0.0405f, 0.0035f, V(0f, 0f, 0f), 28, 8)
                .Cylinder(V(0f, 0.016f, -0.045f), 0.0085f, 0.01f, V(0f, 0f, 0f), 14)
                .Cylinder(V(0f, 0.016f, 0.047f), 0.006f, 0.014f, V(0f, 0f, 0f), 12)
                .Box(V(0.0435f, 0.016f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 0f))
                .Box(V(0.04088f, 0.03088f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 20f))
                .Box(V(0.03332f, 0.04396f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 40f))
                .Box(V(0.02175f, 0.05367f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 60f))
                .Box(V(0.00755f, 0.05884f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 80f))
                .Box(V(-0.00755f, 0.05884f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 100f))
                .Box(V(-0.02175f, 0.05367f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 120f))
                .Box(V(-0.03332f, 0.04396f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 140f))
                .Box(V(-0.04088f, 0.03088f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 160f))
                .Box(V(-0.0435f, 0.016f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 180f))
                .Box(V(-0.04088f, 0.00112f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 200f))
                .Box(V(-0.03332f, -0.01196f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 220f))
                .Box(V(-0.02175f, -0.02167f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 240f))
                .Box(V(-0.00755f, -0.02684f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 260f))
                .Box(V(0.00755f, -0.02684f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 280f))
                .Box(V(0.02175f, -0.02167f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 300f))
                .Box(V(0.03332f, -0.01196f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 320f))
                .Box(V(0.04088f, 0.00112f, -0.036f), V(0.004f, 0.006f, 0.006f), V(0f, 0f, 340f)));
            ModelPart(t, "Sheriff", "Crane", p.SteelBlack, B()
                .Box(V(-0.012f, -0.018f, 0.052f), V(0.018f, 0.064f, 0.024f), V(-8f, 0f, 0f))
                .Box(V(0f, -0.04f, 0.062f), V(0.03f, 0.022f, 0.048f), V(0f, 0f, 0f)));
            ModelPart(t, "Sheriff", "EjectorRod", p.SteelSatin, B()
                .Cylinder(V(0f, 0.016f, 0.168f), 0.0055f, 0.24f, V(0f, 0f, 0f), 12)
                .Cylinder(V(0f, 0.016f, 0.276f), 0.0085f, 0.026f, V(0f, 0f, 0f), 14)
                .Cylinder(V(0f, 0.016f, 0.12f), 0.0075f, 0.012f, V(0f, 0f, 0f), 12));
            ModelPart(t, "Sheriff", "BarrelCore", p.Gold, B()
                .Cylinder(V(0f, 0.045f, 0.21f), 0.0165f, 0.31f, V(0f, 0f, 0f), 18));
            ModelPart(t, "Sheriff", "BarrelArmor", p.WhiteEnamel, B()
                .Loft(new[] { new Vector4(0.068f, 0.045f, 0.038f, 0.05f), new Vector4(0.085f, 0.045f, 0.043f, 0.056f), new Vector4(0.135f, 0.045f, 0.043f, 0.056f), new Vector4(0.148f, 0.045f, 0.039f, 0.051f) }, 0.38f)
                .Loft(new[] { new Vector4(0.16f, 0.045f, 0.035f, 0.046f), new Vector4(0.178f, 0.045f, 0.039f, 0.051f), new Vector4(0.228f, 0.045f, 0.039f, 0.051f), new Vector4(0.24f, 0.045f, 0.035f, 0.046f) }, 0.38f)
                .Loft(new[] { new Vector4(0.252f, 0.045f, 0.031f, 0.041f), new Vector4(0.268f, 0.045f, 0.035f, 0.046f), new Vector4(0.312f, 0.045f, 0.034f, 0.044f), new Vector4(0.322f, 0.045f, 0.03f, 0.039f) }, 0.38f)
                .Loft(new[] { new Vector4(0.332f, 0.045f, 0.027f, 0.035f), new Vector4(0.348f, 0.045f, 0.029f, 0.038f), new Vector4(0.366f, 0.045f, 0.025f, 0.032f) }, 0.4f));
            ModelPart(t, "Sheriff", "BarrelFacets", p.Silver, B()
                .ExtrudeYZ(new[] { new Vector2(0.08f, 0.03f), new Vector2(0.098f, 0.066f), new Vector2(0.134f, 0.07f), new Vector2(0.144f, 0.04f), new Vector2(0.116f, 0.022f) }, 0.004f, -0.023f)
                .ExtrudeYZ(new[] { new Vector2(0.17f, 0.026f), new Vector2(0.19f, 0.064f), new Vector2(0.228f, 0.066f), new Vector2(0.238f, 0.036f), new Vector2(0.204f, 0.02f) }, 0.004f, -0.021f)
                .ExtrudeYZ(new[] { new Vector2(0.26f, 0.028f), new Vector2(0.28f, 0.062f), new Vector2(0.312f, 0.062f), new Vector2(0.32f, 0.036f), new Vector2(0.29f, 0.022f) }, 0.004f, -0.019f)
                .Box(V(-0.016f, 0.054f, 0.348f), V(0.0035f, 0.016f, 0.03f), V(-14f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.105f, 0.005f), new Vector2(-0.085f, 0.038f), new Vector2(-0.058f, 0.032f), new Vector2(-0.07f, -0.005f) }, 0.0035f, -0.027f)
                .ExtrudeYZ(new[] { new Vector2(0.08f, 0.03f), new Vector2(0.098f, 0.066f), new Vector2(0.134f, 0.07f), new Vector2(0.144f, 0.04f), new Vector2(0.116f, 0.022f) }, 0.004f, 0.023f)
                .ExtrudeYZ(new[] { new Vector2(0.17f, 0.026f), new Vector2(0.19f, 0.064f), new Vector2(0.228f, 0.066f), new Vector2(0.238f, 0.036f), new Vector2(0.204f, 0.02f) }, 0.004f, 0.021f)
                .ExtrudeYZ(new[] { new Vector2(0.26f, 0.028f), new Vector2(0.28f, 0.062f), new Vector2(0.312f, 0.062f), new Vector2(0.32f, 0.036f), new Vector2(0.29f, 0.022f) }, 0.004f, 0.019f)
                .Box(V(0.016f, 0.054f, 0.348f), V(0.0035f, 0.016f, 0.03f), V(-14f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.105f, 0.005f), new Vector2(-0.085f, 0.038f), new Vector2(-0.058f, 0.032f), new Vector2(-0.07f, -0.005f) }, 0.0035f, 0.027f));
            ModelPart(t, "Sheriff", "TopRib", p.SteelBlack, B()
                .Box(V(0f, 0.075f, 0.125f), V(0.013f, 0.008f, 0.125f), V(0f, 0f, 0f))
                .Box(V(0f, 0.072f, 0.238f), V(0.012f, 0.007f, 0.115f), V(2f, 0f, 0f))
                .Box(V(0f, 0.068f, 0.332f), V(0.011f, 0.007f, 0.075f), V(3f, 0f, 0f))
                .Box(V(0f, 0.0795f, 0.085f), V(0.016f, 0.0035f, 0.008f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0795f, 0.103f), V(0.016f, 0.0035f, 0.008f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0795f, 0.121f), V(0.016f, 0.0035f, 0.008f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0795f, 0.139f), V(0.016f, 0.0035f, 0.008f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0795f, 0.157f), V(0.016f, 0.0035f, 0.008f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0795f, 0.175f), V(0.016f, 0.0035f, 0.008f), V(0f, 0f, 0f)));
            ModelPart(t, "Sheriff", "Underlug", p.SteelBlack, B()
                .Loft(new[] { new Vector4(0.055f, 0.01f, 0.02f, 0.02f), new Vector4(0.12f, 0.009f, 0.023f, 0.023f), new Vector4(0.22f, 0.011f, 0.021f, 0.021f), new Vector4(0.285f, 0.015f, 0.016f, 0.017f) }, 0.5f));
            ModelPart(t, "Sheriff", "MuzzleCrown", p.GoldDark, B()
                .Cylinder(V(0f, 0.045f, 0.37f), 0.0155f, 0.022f, V(0f, 0f, 0f), 18)
                .Cylinder(V(0f, 0.045f, 0.36f), 0.018f, 0.008f, V(0f, 0f, 0f), 18));
            ModelPart(t, "Sheriff", "MuzzleBore", p.DarkInset, B()
                .Cylinder(V(0f, 0.045f, 0.382f), 0.0075f, 0.006f, V(0f, 0f, 0f), 14)
                .Cylinder(V(0f, 0.045f, 0.379f), 0.011f, 0.004f, V(0f, 0f, 0f), 14));
            ModelPart(t, "Sheriff", "FrontSight", p.SteelBlack, B()
                .Box(V(0f, 0.069f, 0.34f), V(0.026f, 0.008f, 0.024f), V(0f, 0f, 0f))
                .Box(V(0f, 0.0805f, 0.34f), V(0.0042f, 0.029f, 0.005f), V(0f, 0f, 0f))
                .Cylinder(V(0f, 0.074f, 0.34f), 0.006f, 0.01f, V(90f, 0f, 0f), 12));
            ModelPart(t, "Sheriff", "RearSight", p.SteelBlack, B()
                .Box(V(0f, 0.077f, -0.09f), V(0.04f, 0.009f, 0.026f), V(0f, 0f, 0f))
                .Box(V(-0.0145f, 0.089f, -0.09f), V(0.01f, 0.025f, 0.015f), V(0f, 0f, -4f))
                .Box(V(0.0145f, 0.089f, -0.09f), V(0.01f, 0.025f, 0.015f), V(0f, 0f, 4f)));
            ModelPart(t, "Sheriff", "Hammer", p.SteelBlack, B()
                .Box(V(0f, 0.042f, -0.124f), V(0.013f, 0.054f, 0.02f), V(26f, 0f, 0f))
                .Box(V(0f, 0.072f, -0.145f), V(0.021f, 0.011f, 0.04f), V(14f, 0f, 0f))
                .Box(V(0f, 0.079f, -0.132f), V(0.022f, 0.004f, 0.004f), V(14f, 0f, 0f))
                .Box(V(0f, 0.0768f, -0.1405f), V(0.022f, 0.004f, 0.004f), V(14f, 0f, 0f))
                .Box(V(0f, 0.0746f, -0.149f), V(0.022f, 0.004f, 0.004f), V(14f, 0f, 0f))
                .Box(V(0f, 0.0724f, -0.1575f), V(0.022f, 0.004f, 0.004f), V(14f, 0f, 0f)));
            ModelPart(t, "Sheriff", "TriggerGuard", p.SteelBlack, B()
                .Tube(V(0f, -0.05f, -0.064f), V(0f, -0.08f, -0.058f), 0.0048f, 12)
                .Tube(V(0f, -0.08f, -0.058f), V(0f, -0.096f, -0.028f), 0.0048f, 12)
                .Tube(V(0f, -0.096f, -0.028f), V(0f, -0.098f, 0.014f), 0.0048f, 12)
                .Tube(V(0f, -0.098f, 0.014f), V(0f, -0.084f, 0.048f), 0.0048f, 12)
                .Tube(V(0f, -0.084f, 0.048f), V(0f, -0.058f, 0.06f), 0.0048f, 12)
                .Tube(V(0f, -0.058f, 0.06f), V(0f, -0.048f, 0.052f), 0.0048f, 12));
            ModelPart(t, "Sheriff", "Trigger", p.GoldDark, B()
                .BarYZ(V(0f, -0.054f, -0.018f), V(0f, -0.078f, -0.024f), 0.006f, 0.009f)
                .BarYZ(V(0f, -0.078f, -0.024f), V(0f, -0.092f, -0.038f), 0.006f, 0.009f));
            ModelPart(t, "Sheriff", "GripCore", p.PolymerBlack, B()
                .Loft(new[] { new Vector4(0f, 0f, 0.0368f, 0.06048f), new Vector4(0.025f, -0.0032f, 0.04f, 0.056f), new Vector4(0.07f, -0.0088f, 0.0408f, 0.05264f), new Vector4(0.133f, -0.0136f, 0.0392f, 0.05376f), new Vector4(0.158f, -0.016f, 0.042f, 0.05712f) }, 0.62f, V(0f, -0.04f, -0.092f), V(106f, 0f, 0f)));
            ModelPart(t, "Sheriff", "GripArmor", p.WhiteEnamel, B()
                .ExtrudeYZ(new[] { new Vector2(-0.06f, -0.052f), new Vector2(-0.088f, -0.036f), new Vector2(-0.12f, -0.068f), new Vector2(-0.132f, -0.142f), new Vector2(-0.11f, -0.188f), new Vector2(-0.072f, -0.176f), new Vector2(-0.054f, -0.11f) }, 0.006f, -0.0225f)
                .ExtrudeYZ(new[] { new Vector2(-0.06f, -0.052f), new Vector2(-0.088f, -0.036f), new Vector2(-0.12f, -0.068f), new Vector2(-0.132f, -0.142f), new Vector2(-0.11f, -0.188f), new Vector2(-0.072f, -0.176f), new Vector2(-0.054f, -0.11f) }, 0.006f, 0.0225f));
            ModelPart(t, "Sheriff", "GripInlays", p.Silver, B()
                .ExtrudeYZ(new[] { new Vector2(-0.082f, -0.06f), new Vector2(-0.104f, -0.075f), new Vector2(-0.112f, -0.135f), new Vector2(-0.096f, -0.168f), new Vector2(-0.078f, -0.12f) }, 0.0035f, -0.027f)
                .Box(V(-0.027f, -0.155f, -0.08f), V(0.0035f, 0.01f, 0.042f), V(-18f, 0f, 0f))
                .ExtrudeYZ(new[] { new Vector2(-0.082f, -0.06f), new Vector2(-0.104f, -0.075f), new Vector2(-0.112f, -0.135f), new Vector2(-0.096f, -0.168f), new Vector2(-0.078f, -0.12f) }, 0.0035f, 0.027f)
                .Box(V(0.027f, -0.155f, -0.08f), V(0.0035f, 0.01f, 0.042f), V(-18f, 0f, 0f)));
            ModelPart(t, "Sheriff", "Backstrap", p.SteelBlack, B()
                .BarYZ(V(0f, -0.028f, -0.13f), V(0f, -0.105f, -0.146f), 0.03f, 0.013f)
                .BarYZ(V(0f, -0.105f, -0.146f), V(0f, -0.185f, -0.142f), 0.03f, 0.013f));
            ModelPart(t, "Sheriff", "ButtCap", p.GoldDark, B()
                .Box(V(0f, -0.196f, -0.112f), V(0.047f, 0.015f, 0.072f), V(18f, 0f, 0f))
                .Ellipsoid(V(0f, -0.201f, -0.114f), V(0.017f, 0.006f, 0.027f), V(18f, 0f, 0f)));
            ModelPart(t, "Sheriff", "Controls", p.SteelSatin, B()
                .Cylinder(V(-0.0285f, 0.03f, -0.105f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0285f, -0.03f, 0.085f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(-0.0285f, -0.13f, -0.1f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0285f, 0.03f, -0.105f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0285f, -0.03f, 0.085f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0.0285f, -0.13f, -0.1f), 0.0036f, 0.0045f, V(0f, 90f, 0f), 12)
                .Cylinder(V(0f, -0.01f, -0.095f), 0.0042f, 0.058f, V(0f, 90f, 0f), 10)
                .Cylinder(V(0f, -0.044f, 0.055f), 0.0042f, 0.054f, V(0f, 90f, 0f), 10)
                .Cylinder(V(0f, -0.128f, -0.1f), 0.004f, 0.06f, V(0f, 90f, 0f), 10)
                .Box(V(-0.028f, 0.018f, -0.072f), V(0.007f, 0.018f, 0.04f), V(-10f, 0f, 0f))
                .Cylinder(V(0.027f, 0.018f, -0.072f), 0.008f, 0.006f, V(0f, 90f, 0f), 12));
            ModelPart(t, "Sheriff", "GoldSeams", p.GoldGlow, B()
                .BarYZ(V(-0.028f, 0.048f, -0.11f), V(-0.028f, 0.054f, -0.062f), 0.003f, 0.004f)
                .BarYZ(V(-0.028f, -0.032f, -0.102f), V(-0.028f, -0.04f, -0.056f), 0.003f, 0.004f)
                .BarYZ(V(-0.0265f, 0.05f, 0.058f), V(-0.0265f, 0.02f, 0.102f), 0.003f, 0.004f)
                .BarYZ(V(-0.028f, -0.055f, -0.07f), V(-0.028f, -0.122f, -0.062f), 0.003f, 0.004f)
                .BarYZ(V(-0.028f, -0.122f, -0.062f), V(-0.028f, -0.178f, -0.094f), 0.003f, 0.004f)
                .Box(V(-0.0235f, 0.045f, 0.198f), V(0.003f, 0.005f, 0.062f), V(0f, 0f, 0f))
                .Box(V(-0.0215f, 0.045f, 0.288f), V(0.003f, 0.004f, 0.045f), V(0f, 0f, 0f))
                .BarYZ(V(0.028f, 0.048f, -0.11f), V(0.028f, 0.054f, -0.062f), 0.003f, 0.004f)
                .BarYZ(V(0.028f, -0.032f, -0.102f), V(0.028f, -0.04f, -0.056f), 0.003f, 0.004f)
                .BarYZ(V(0.0265f, 0.05f, 0.058f), V(0.0265f, 0.02f, 0.102f), 0.003f, 0.004f)
                .BarYZ(V(0.028f, -0.055f, -0.07f), V(0.028f, -0.122f, -0.062f), 0.003f, 0.004f)
                .BarYZ(V(0.028f, -0.122f, -0.062f), V(0.028f, -0.178f, -0.094f), 0.003f, 0.004f)
                .Box(V(0.0235f, 0.045f, 0.198f), V(0.003f, 0.005f, 0.062f), V(0f, 0f, 0f))
                .Box(V(0.0215f, 0.045f, 0.288f), V(0.003f, 0.004f, 0.045f), V(0f, 0f, 0f)));
            ModelPart(t, "Sheriff", "EnergyCore", p.GoldGlow, B()
                .Cylinder(V(0f, 0.045f, 0.154f), 0.018f, 0.009f, V(0f, 0f, 0f), 18)
                .Cylinder(V(0f, 0.045f, 0.246f), 0.018f, 0.009f, V(0f, 0f, 0f), 18)
                .Cylinder(V(0f, 0.045f, 0.327f), 0.0175f, 0.007f, V(0f, 0f, 0f), 18)
                .Torus(V(0f, 0.016f, 0f), 0.043f, 0.0022f, V(0f, 0f, 0f), 28, 6));
            ModelPart(t, "Sheriff", "SightDots", p.GoldGlow, B()
                .Ellipsoid(V(0f, 0.092f, 0.34f), V(0.0032f, 0.0032f, 0.0032f), V(0f, 0f, 0f))
                .Ellipsoid(V(-0.0145f, 0.09f, -0.0995f), V(0.0028f, 0.0028f, 0.002f), V(0f, 0f, 0f))
                .Ellipsoid(V(0.0145f, 0.09f, -0.0995f), V(0.0028f, 0.0028f, 0.002f), V(0f, 0f, 0f)));
            ModelPart(t, "Sheriff", "HeroFacets", p.WhiteEnamel, B()
                .Box(V(0f, 0.058f, 0f), V(0.01f, 0.005f, 0.2f), V(0f, 0f, 0f)));
            ModelPart(t, "Sheriff", "HeroGold", p.Gold, B()
                .Cylinder(V(0f, 0.016f, -0.042f), 0.045f, 0.008f, V(0f, 0f, 0f), 28)
                .Cylinder(V(0f, 0.016f, 0.042f), 0.045f, 0.008f, V(0f, 0f, 0f), 28));
            HandBuilder.AddPistolHands(t, "Sheriff", p, V(0f, -0.045f, -0.095f), 16f, V(0f, -0.075f, -0.028f), 0.0255f, 0.026f);
            VerifyParts(t, SheriffParts, "Sheriff");
            return Muzzle(t, SheriffMuzzlePosition);
        }

        /// <summary>
        /// Claw knife, profile rebuilt again 2026-12-15 (v7) after
        /// the v6 capture still read as a gold-and-white crescent
        /// sickle. The v6 root cause was in the stations, not the
        /// shading: its point sat 130 mm above the spine root and
        /// only 62 mm ahead of it, so the blade mostly climbed.
        /// This one mostly runs FORWARD and hooks only at the end:
        /// 128 mm from spine root to the hook shoulder's station,
        /// the point 120 mm ahead of the root and 59 mm above the
        /// root centreline, turned 8 mm back from the shoulder.
        /// Five stations only (KnifeSpine/Edge/Facet above): root,
        /// a collinear mid, ONE kink at 75% of the forward run
        /// where the spine turns from 8 to 45 degrees (a 37-degree
        /// break, not an arc), the hook shoulder, and a short
        /// point. Widths 34 / 34 / 32 / 20 mm to the point - the
        /// root a quarter of the 135 mm chord, broad and hard.
        /// The gold facet is about 73% of the visible
        /// face by area; white enamel is a root wedge narrowing to
        /// a sliver at the hook, and blue stays a 1 mm hairline on
        /// the cutting edge. Stage4Validation asserts forward
        /// over rise, the kink's place and angle, the station
        /// count and the gold share, so a later tweak cannot
        /// quietly bend it back into a sickle.
        ///
        /// THE ROOT ORIGIN IS STILL THE FINGER-RING CENTRE and the
        /// handle keeps the stations the fist was built round, so
        /// the equip turn keeps its pivot. The longer blade was
        /// sampled through the real equip, both light arcs and
        /// the thrust with the idle cant and 1.18 scale included:
        /// the blade never comes nearer the eye than 0.28 m
        /// (0.31 m on the turn), against a 0.01 m near plane, and
        /// idle the point projects low-right at about 83% across,
        /// 32% down, hooking back over the fist. The cast is
        /// still on the 128 Hz tick and nothing here touches it.
        /// Original outline and furniture throughout: no
        /// lettering, emblem, texture or reference image.
        /// </summary>
        private static Transform Knife(Transform t, WeaponModelKit.Palette p)
        {
            Vector3[] spine = KnifeSpine;
            Vector3[] edge = KnifeEdge;
            Vector3[] facet = KnifeFacet;
            Vector3[] shoulder = BladeOffset(spine, edge, 0.001f, 0.18f, true);
            // Half-thicknesses per line: a real spine with distal
            // taper, the facet line a step under it so the two faces
            // catch light at different angles even in shadow, the
            // white grind falling to a third of a millimetre and a
            // 0.14 mm edge. One tip half-thickness everywhere, so
            // the point closes clean.
            float[] spineHalf = { 0.0022f, 0.0021f, 0.0019f, 0.0013f, 0.00008f };
            float[] facetHalf = { 0.0019f, 0.0018f, 0.0016f, 0.0010f, 0.00008f };
            float[] shoulderHalf = { 0.00035f, 0.00033f, 0.00029f, 0.00020f, 0.00008f };
            float[] edgeHalf = { 0.00007f, 0.00007f, 0.00007f, 0.00006f, 0.00008f };

            ModelPart(t, "Knife", "BladeGold", p.Gold, B()
                .BladeBandYZ(spine, facet, spineHalf, facetHalf, true, false));
            ModelPart(t, "Knife", "BladeWhite", p.WhiteEnamel, B()
                .BladeBandYZ(facet, shoulder, facetHalf, shoulderHalf, false, false));
            ModelPart(t, "Knife", "EdgeGlow", p.BlueGlow, B()
                .BladeBandYZ(shoulder, edge, shoulderHalf, edgeHalf, false, true));
            // A centre ridge seam across the gold face and jimping
            // notches on the spine root (2026-12-15 22:35 detail
            // pass; the accepted stations and outline are untouched).
            ModelPart(t, "Knife", "FacetSeam", p.GoldDark, B()
                .BladeBandYZ(LerpLines(facet, spine, 0.07f), facet,
                    new[] { 0.00202f, 0.00192f, 0.00172f, 0.00112f, 0.00012f },
                    new[] { 0.00202f, 0.00192f, 0.00172f, 0.00112f, 0.00012f },
                    true, true)
                .BladeBandYZ(LerpLines(facet, spine, 0.52f),
                    LerpLines(facet, spine, 0.46f),
                    new[] { 0.00214f, 0.00204f, 0.00184f, 0.00124f, 0.00012f },
                    new[] { 0.00214f, 0.00204f, 0.00184f, 0.00124f, 0.00012f },
                    true, true));
            ModelPart(t, "Knife", "SpineTrim", p.GoldDark, B()
                .BladeBandYZ(spine, BladeOffset(spine, edge, 0.002f, 0.15f, false),
                    new[] { 0.00232f, 0.00222f, 0.00202f, 0.00142f, 0.00014f },
                    new[] { 0.00228f, 0.00218f, 0.00198f, 0.00138f, 0.00014f },
                    true, true)
                .Box(V(0f, -0.0172f, 0.108f), V(0.0052f, 0.0022f, 0.0028f), V(-8f, 0f, 0f))
                .Box(V(0f, -0.0160f, 0.117f), V(0.0052f, 0.0022f, 0.0028f), V(-8f, 0f, 0f))
                .Box(V(0f, -0.0148f, 0.126f), V(0.0052f, 0.0022f, 0.0028f), V(-8f, 0f, 0f))
                .Box(V(0f, -0.0136f, 0.135f), V(0.0052f, 0.0022f, 0.0028f), V(-8f, 0f, 0f)));
            // Angular gold guard and white bolster, cut faces rather
            // than the old slim drum: the junction the thumb and the
            // eye both find.
            ModelPart(t, "Knife", "Guard", p.Gold, B()
                .ExtrudeYZ(new[] { new Vector2(0.094f, -0.020f), new Vector2(0.104f, -0.022f), new Vector2(0.109f, -0.006f), new Vector2(0.106f, 0.014f), new Vector2(0.097f, 0.016f), new Vector2(0.093f, 0.002f) }, 0.024f, 0f));
            ModelPart(t, "Knife", "Bolster", p.WhiteEnamel, B()
                .Loft(new[] { new Vector4(0.086f, -0.004f, 0.022f, 0.034f), new Vector4(0.095f, -0.003f, 0.023f, 0.036f), new Vector4(0.100f, -0.003f, 0.020f, 0.032f) }, 0.35f));
            // White angular handle under the fist, gold between the
            // fingers - no black polymer core showing anywhere. Same
            // stations and surfaces the hand was built round (top
            // about 0.011, scales at x 0.012), so the fingers still
            // sit on it rather than in it.
            ModelPart(t, "Knife", "HandleCore", p.WhiteEnamel, B()
                .Loft(new[] { new Vector4(0.016f, -0.006f, 0.018f, 0.030f), new Vector4(0.040f, -0.006f, 0.019f, 0.032f), new Vector4(0.070f, -0.005f, 0.019f, 0.031f), new Vector4(0.092f, -0.004f, 0.017f, 0.029f) }, 0.38f));
            ModelPart(t, "Knife", "WhiteScales", p.PearlWhite, B()
                .ExtrudeYZ(new[] { new Vector2(0.020f, -0.019f), new Vector2(0.028f, 0.009f), new Vector2(0.058f, 0.011f), new Vector2(0.090f, 0.007f), new Vector2(0.088f, -0.017f), new Vector2(0.050f, -0.021f) }, 0.003f, -0.0105f)
                .ExtrudeYZ(new[] { new Vector2(0.020f, -0.019f), new Vector2(0.028f, 0.009f), new Vector2(0.058f, 0.011f), new Vector2(0.090f, 0.007f), new Vector2(0.088f, -0.017f), new Vector2(0.050f, -0.021f) }, 0.003f, 0.0105f));
            ModelPart(t, "Knife", "ScaleInlays", p.Gold, B()
                .ExtrudeYZ(new[] { new Vector2(0.030f, -0.014f), new Vector2(0.048f, 0.006f), new Vector2(0.080f, 0.004f), new Vector2(0.066f, -0.015f) }, 0.0018f, -0.0126f)
                .ExtrudeYZ(new[] { new Vector2(0.030f, -0.014f), new Vector2(0.048f, 0.006f), new Vector2(0.080f, 0.004f), new Vector2(0.066f, -0.015f) }, 0.0018f, 0.0126f));
            // Gold bands between the fingers (which sit at 0.034 /
            // 0.055 / 0.075), 3 mm wide.
            ModelPart(t, "Knife", "GripGrooves", p.GoldDark, B()
                .Box(V(0f, -0.0055f, 0.045f), V(0.025f, 0.033f, 0.003f), V(-5f, 0f, 0f))
                .Box(V(0f, -0.005f, 0.065f), V(0.025f, 0.033f, 0.003f), V(-5f, 0f, 0f))
                .Box(V(0f, -0.0045f, 0.085f), V(0.024f, 0.032f, 0.003f), V(-5f, 0f, 0f)));
            ModelPart(t, "Knife", "Pins", p.Gold, B()
                .Cylinder(V(0f, -0.006f, 0.028f), 0.0028f, 0.027f, V(0f, 90f, 0f), 14)
                .Cylinder(V(0f, -0.004f, 0.088f), 0.0028f, 0.027f, V(0f, 90f, 0f), 14)
                .Cylinder(V(-0.0132f, -0.006f, 0.028f), 0.0042f, 0.0016f, V(0f, 90f, 0f), 14)
                .Cylinder(V(0.0132f, -0.006f, 0.028f), 0.0042f, 0.0016f, V(0f, 90f, 0f), 14)
                .Cylinder(V(-0.0132f, -0.004f, 0.088f), 0.0042f, 0.0016f, V(0f, 90f, 0f), 14)
                .Cylinder(V(0.0132f, -0.004f, 0.088f), 0.0042f, 0.0016f, V(0f, 90f, 0f), 14));
            // The ring, up from 33 to 38 mm outside with a 28 mm bore
            // and a 5 mm wall, necked tight into the handle: in the
            // frames it is a clear gold circle under the fist, not a
            // detail. Its centre is the root and the turn's pivot.
            ModelPart(t, "Knife", "FingerRing", p.Gold, B()
                .Torus(V(0f, 0f, 0f), 0.0165f, 0.0025f, V(0f, 90f, 0f), 40, 10)
                .Tube(V(0f, -0.004f, 0.013f), V(0f, -0.006f, 0.026f), 0.0055f, 12)
                .Torus(V(0f, 0f, 0f), 0.0182f, 0.0011f, V(0f, 90f, 0f), 40, 8)
                .Box(V(0f, -0.005f, 0.021f), V(0.014f, 0.016f, 0.005f), V(-8f, 0f, 0f)));
            ModelPart(t, "Knife", "RingGlow", p.BlueGlow, B()
                .Torus(V(0f, 0f, 0f), 0.0138f, 0.0008f, V(0f, 90f, 0f), 40, 8));
            ModelPart(t, "Knife", "Pommel", p.Gold, B()
                .Box(V(0f, -0.006f, 0.018f), V(0.020f, 0.030f, 0.009f), V(-8f, 0f, 0f)));
            HandBuilder.AddKnifeHand(t, "Knife", p);
            VerifyParts(t, KnifeParts, "Knife");
            return Muzzle(t, KnifeMuzzlePosition);
        }

        /// <summary>One blade line moved a share of the way toward
        /// another, station by station: the seam beside the facet.</summary>
        private static Vector3[] LerpLines(Vector3[] from, Vector3[] to, float share)
        {
            Vector3[] line = new Vector3[from.Length];
            for (int i = 0; i < from.Length; i++)
                line[i] = Vector3.Lerp(from[i], to[i], share);
            return line;
        }

        /// <summary>A line across the blade a set distance from the spine
        /// (or back from the edge), capped at a share of each station's
        /// width so the bands keep their order as the blade tapers and
        /// all of them arrive at the tip together.</summary>
        private static Vector3[] BladeOffset(Vector3[] spine, Vector3[] edge,
            float distance, float maxShare, bool fromEdge)
        {
            Vector3[] line = new Vector3[spine.Length];
            for (int i = 0; i < spine.Length; i++)
            {
                Vector3 across = edge[i] - spine[i];
                float width = across.magnitude;
                if (width < 0.0001f)
                {
                    line[i] = spine[i];
                    continue;
                }
                float along = Mathf.Min(distance, width * maxShare);
                line[i] = fromEdge
                    ? edge[i] - across * (along / width)
                    : spine[i] + across * (along / width);
            }
            return line;
        }

        // ---- Rebuilt-weapon helpers -------------------------------------------------

        private static Vector3 V(float x, float y, float z)
        {
            return new Vector3(x, y, z);
        }

        private static WeaponMeshBuilder B()
        {
            return new WeaponMeshBuilder();
        }

        private static void ModelPart(Transform parent, string weapon, string name,
            Material material, WeaponMeshBuilder builder)
        {
            WeaponModelKit.CreatePart(parent, weapon + "_" + name, name, material, builder);
        }

        /// <summary>Rear aperture whose ring centre is exactly on the sight
        /// line. The ring is generous on purpose: at ADS it is about 30 cm
        /// from the camera, and a realistic peep would be a keyhole.</summary>
        private static WeaponMeshBuilder ApertureSight(float z, float lineY, float baseY, float ringRadius)
        {
            float supportTop = lineY - ringRadius * 0.45f;
            WeaponMeshBuilder b = B()
                .Box(V(0f, baseY + 0.005f, z), V(0.042f, 0.011f, 0.032f))
                .Torus(V(0f, lineY, z), ringRadius, 0.0042f, Vector3.zero, 24, 8)
                .Cylinder(V(0.026f, baseY + 0.012f, z), 0.007f, 0.010f, V(0f, 90f, 0f), 12);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(V(s * 0.013f, (baseY + supportTop) * 0.5f, z),
                    V(0.007f, supportTop - baseY, 0.010f));
            }
            return b;
        }

        private static WeaponMeshBuilder FrontPost(float z, float lineY, float baseY)
        {
            return FrontPost(z, lineY, baseY, true);
        }

        /// <summary>Front post ending exactly on the sight line, with
        /// protective ears kept below it so nothing but the post touches
        /// the crosshair.</summary>
        private static WeaponMeshBuilder FrontPost(float z, float lineY, float baseY, bool ears)
        {
            WeaponMeshBuilder b = B()
                .Box(V(0f, baseY + 0.004f, z), V(0.028f, 0.011f, 0.022f))
                .Box(V(0f, (baseY + lineY) * 0.5f, z), V(0.0055f, lineY - baseY, 0.006f));
            if (ears)
            {
                float earTop = lineY - 0.007f;
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Box(V(s * 0.017f, (baseY + earTop) * 0.5f, z),
                        V(0.0045f, earTop - baseY, 0.009f));
                }
            }
            return b;
        }

        /// <summary>How far down the overlay picture a root-space point
        /// lands at rest in ADS, 0 at the top and 1 at the bottom: the
        /// centred root, the point's own station, and the overlay lens.
        /// Shared by the anchor check below and validation, so the two
        /// cannot project the same gun two ways.</summary>
        internal static float AdsScreenDown(Vector3 ads, float localY, float localZ)
        {
            float halfTan = Mathf.Tan(
                RangeSceneBuilder.ViewmodelFieldOfView * 0.5f * Mathf.Deg2Rad);
            return 0.5f - 0.5f * (ads.y + localY) / ((ads.z + localZ) * halfTan);
        }

        /// <summary>The ADS identity the sights are built on, enforced
        /// rather than trusted: a centred root, and a sight line at exactly
        /// minus the root height. The Vandal, which has no sight line,
        /// is enforced the other way round: centred, and every top on
        /// the gun projected clear below the HUD frame's lower runs,
        /// the buttpad down at the bottom edge.</summary>
        private static void VerifyAnchors(ViewmodelConfig config)
        {
            // Configured ADS positions and the procedural guard tops
            // (OriginalWeaponModels mirrors the constants above).
            WeaponPresentationData[] w = config.Weapons;
            float frameBottom = 0.5f + VandalAdsReticleLogic.HalfHeight /
                VandalAdsReticleLogic.ReferenceHeight;
            Vector2[] vt = OriginalWeaponModels.VandalAdsTops;
            if (Mathf.Abs(w[0].AdsPosition.x) > 0.0001f ||
                AdsScreenDown(w[0].AdsPosition, vt[1].x, vt[1].y) <
                    frameBottom + 0.015f ||
                AdsScreenDown(w[0].AdsPosition, vt[2].x, vt[2].y) <
                    frameBottom + 0.015f ||
                AdsScreenDown(w[0].AdsPosition, vt[0].x, vt[0].y) <
                    frameBottom + 0.015f ||
                AdsScreenDown(w[0].AdsPosition, vt[3].x, vt[3].y) < 0.92f)
            {
                throw new InvalidOperationException(
                    "Vandal ADS is not centred and down under its frame: ADS " +
                    w[0].AdsPosition + ", frame bottom " + frameBottom + ".");
            }
            float stemBottom = 0.5f - PhantomAdsReticleLogic.StemBottomY /
                PhantomAdsReticleLogic.ReferenceHeight;
            Vector2[] pt = OriginalWeaponModels.PhantomAdsTops;
            if (Mathf.Abs(w[1].AdsPosition.x) > 0.0001f ||
                AdsScreenDown(w[1].AdsPosition, pt[0].x, pt[0].y) <
                    stemBottom + 0.004f ||
                AdsScreenDown(w[1].AdsPosition, pt[0].x, pt[0].y) > 0.66f ||
                AdsScreenDown(w[1].AdsPosition, pt[1].x, pt[1].y) < 0.60f ||
                AdsScreenDown(w[1].AdsPosition, pt[2].x, pt[2].y) < 0.58f ||
                AdsScreenDown(w[1].AdsPosition, pt[4].x, pt[4].y) < 1f)
            {
                throw new InvalidOperationException(
                    "Phantom ADS is not centred and down under its arch: ADS " +
                    w[1].AdsPosition + ", stem bottom " + stemBottom + ".");
            }
            for (int i = 2; i <= 4; i++)
            {
                ViewmodelSocketData point;
                if (w[i].TryGetSocket("ADSPoint", out point))
                    VerifyAnchor(w[i].Id, w[i].AdsPosition, point.Position.y);
            }
        }

        private static void VerifyAnchor(string weapon, Vector3 ads, float sightLineY)
        {
            if (Mathf.Abs(ads.x) > 0.0001f || Mathf.Abs(sightLineY + ads.y) > 0.0001f)
            {
                throw new InvalidOperationException(
                    weapon + " sights would not land on the crosshair: ADS " + ads +
                    ", sight line " + sightLineY + ".");
            }
        }

        /// <summary>Finished root against its published part list, in order.
        /// A part added, dropped or renamed without updating the list fails
        /// the setup here instead of drifting past validation.</summary>
        private static void VerifyParts(Transform root, string[] expected, string weapon)
        {
            MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            List<string> actual = new List<string>();
            foreach (MeshRenderer renderer in renderers)
                actual.Add(renderer.gameObject.name);
            if (actual.Count != expected.Length)
            {
                throw new InvalidOperationException(
                    weapon + " viewmodel has " + actual.Count + " parts, its list says " +
                    expected.Length + ": " + string.Join(", ", actual.ToArray()));
            }
            for (int i = 0; i < expected.Length; i++)
            {
                if (actual[i] != expected[i])
                {
                    throw new InvalidOperationException(
                        weapon + " viewmodel part " + i + " is " + actual[i] +
                        ", its list says " + expected[i] + ".");
                }
            }
        }

        // ---- Helpers ----------------------------------------------------------------

        /// <summary>
        /// Two shadowless point lights that exist only for the guns
        /// (points, not directionals: URP's additional lights are point
        /// and spot, so a second directional could simply be dropped).
        /// Checked against the scene first: the overlay camera renders
        /// only the Viewmodel layer with shadows and post off
        /// (RangeSceneBuilder), the sun and trilight ambient are world
        /// light the player can turn away from, and the URP asset is the
        /// default additional-lights setup. So these are parented to the
        /// viewmodel camera (stable key and rim wherever the player
        /// looks), put on the Viewmodel layer, and masked to that layer
        /// alone - they cannot light the arena, change its exposure or
        /// cast anything. No reflection probe: a probe box around the
        /// camera would also reach nearby world renderers, and the
        /// skybox default reflection plus these two lights is what the
        /// metal was tuned against. Cost is two additional lights on at
        /// most 38 small renderers, one gun active.
        /// </summary>
        private static void BuildViewmodelLights(Transform camera)
        {
            ViewmodelLight(camera, "Viewmodel Key", new Vector3(-0.65f, 0.75f, 0.10f),
                new Color(1f, 0.96f, 0.88f), 1.7f);
            ViewmodelLight(camera, "Viewmodel Rim", new Vector3(0.75f, 0.35f, 1.45f),
                new Color(0.65f, 0.78f, 1f), 1.3f);
            ViewmodelLight(camera, "Viewmodel Top", new Vector3(0.1f, 0.9f, 0.7f),
                new Color(0.9f, 0.95f, 1f), 1.1f);
        }

        private static void ViewmodelLight(Transform camera, string name,
            Vector3 position, Color color, float intensity)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(camera, false);
            go.transform.localPosition = position;
            go.layer = GameLayers.Viewmodel;
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 3.5f;
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.cullingMask = 1 << GameLayers.Viewmodel;
        }

        private static Transform Root(string name, Transform camera, Vector3 position)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(camera, false);
            root.transform.localPosition = position;
            return root.transform;
        }

        private static Transform Muzzle(Transform parent, Vector3 position)
        {
            GameObject muzzle = new GameObject("Muzzle");
            muzzle.transform.SetParent(parent, false);
            muzzle.transform.localPosition = position;
            return muzzle.transform;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }
    }
}
