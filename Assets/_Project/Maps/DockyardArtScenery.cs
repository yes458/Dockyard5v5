using UnityEngine;

namespace FpsTraining.Maps
{
    internal static partial class DockyardArt
    {
        internal sealed partial class Session
        {
            /// <summary>
            /// The port around the walls: quay apron, sea, a berthed
            /// ship and two gantry cranes west, silos east, an office
            /// north-east, container stacks in the voids between lanes,
            /// spawn gantries, lamps and fences. Everything here is in
            /// ArtOverhead, so the minimap hides it whole. Stacks and
            /// lamp poles are admitted through ClearOfWalkable in
            /// code; buildings, ship, crane and gantry legs and fences
            /// are fixed coordinates whose footprints the cloud check
            /// (Tools/dockyard_beautify_check.py) proves clear of every
            /// walkable rect - the south gantry leg by 0.48 m, not the
            /// 0.65 m stack margin. Voids, never a lane.
            ///
            /// West is the tight side in the exe: the map sits at x 800,
            /// the range ground ends at world 750 (local -50) and its
            /// ridge stands at 640-725. The ship and cranes stop at
            /// local -49 and are tall and close, so from inside the map
            /// the west skyline is hull, stacks and crane lattice; the
            /// ridge crest can still show between the cranes from the
            /// platform, and the report says so rather than claiming a
            /// mask. No layer culling: the project owns two layers
            /// (IgnoreRaycast, Viewmodel) and the range scenery is on
            /// the default, so culling it would mean re-layering the
            /// range and switching camera masks on entry - a bigger
            /// risk than a distant hill.
            /// </summary>
            private void Scenery()
            {
                QuayAndSea();
                Ship();
                Crane(4f, 0);
                Crane(36f, 2);
                Stacks();
                Buildings();
                GantriesAndLamps();
            }

            private void QuayAndSea()
            {
                ArtBatch apron = B(High, Kit.Apron);
                apron.CastShadow = false;
                apron.Top(-40f, -59f, 40f, 62f, -0.035f,
                    -40f / 6f, -59f / 6f, 40f / 6f, 62f / 6f);
                ArtBatch sea = B(High, Kit.Sea);
                sea.CastShadow = false;
                // Four rectangles, no overlap to fight over.
                sea.Top(40f, -100f, 175f, 125f, -0.60f, 0f, 0f, 16f, 26f);
                sea.Top(-50f, -100f, 40f, -59f, -0.60f, 0f, 0f, 11f, 5f);
                sea.Top(-50f, 62f, 40f, 125f, -0.60f, 0f, 0f, 11f, 8f);
                sea.Top(-50f, -59f, -40f, 62f, -0.60f, 0f, 0f, 1.2f, 14f);
                // Quay edges, bollards, tyre fenders and painted crane
                // rails down the west apron.
                ArtBatch dark = B(High, Kit.SteelDark);
                dark.Box(-40.3f, -0.6f, -59f, -39.9f, 0.10f, 62f);
                dark.Box(39.9f, -0.6f, -59f, 40.3f, 0.10f, 62f);
                dark.Box(-40f, -0.6f, -59.3f, 40f, 0.10f, -58.9f);
                dark.Box(-40f, -0.6f, 61.9f, 40f, 0.10f, 62.3f);
                for (int i = 0; i < 16; i++)
                {
                    float z = -52f + i * 7.2f;
                    dark.Tube(new Vector3(-39.3f, 0f, z),
                        new Vector3(-39.3f, 0.75f, z), 0.20f, 8);
                    dark.Tube(new Vector3(39.3f, 0f, z),
                        new Vector3(39.3f, 0.75f, z), 0.20f, 8);
                    dark.Tube(new Vector3(-40.35f, -0.15f, z + 3.4f),
                        new Vector3(-40.05f, -0.15f, z + 3.4f), 0.55f, 10);
                }
                ArtBatch steel = B(High, Kit.Steel);
                steel.Box(-38.65f, 0f, -56f, -38.35f, 0.09f, 58f);
                steel.Box(-32.15f, 0f, -56f, -31.85f, 0.09f, 58f);
                // Breakwater and a beacon east, low and far.
                for (int i = 0; i < 22; i++)
                {
                    float z = -72f + i * 7f;
                    float w = 3.2f + (i % 3) * 0.7f;
                    B(High, Kit.Coping).Box(80f - w * 0.5f, -0.6f, z,
                        80f + w * 0.5f, 0.9f + (i % 4) * 0.22f, z + 6.2f);
                }
                B(High, Kit.White).Tube(new Vector3(80f, 0.8f, 78f),
                    new Vector3(80f, 7.5f, 78f), 0.85f, 12);
                B(High, Kit.Red).Tube(new Vector3(80f, 4.2f, 78f),
                    new Vector3(80f, 5.6f, 78f), 0.88f, 12);
                dark.Box(79.2f, 7.5f, 77.2f, 80.8f, 8.6f, 78.8f);
                B(High, Kit.LampGlow).Box(79.55f, 7.75f, 77.55f, 80.45f,
                    8.35f, 78.45f);
                // A second, distant ship east so the sea is not empty
                // from the defence yard.
                B(High, Kit.Hull).Box(96f, -0.6f, -6f, 104f, 4.5f, 52f);
                B(High, Kit.White).Box(97f, 4.5f, 42f, 103f, 13f, 50f);
                for (int i = 0; i < 5; i++)
                    Container(High, 97.5f, 2f + i * 7.5f, 102.5f,
                        8.5f + i * 7.5f, 4.5f, 2.6f, i);
            }

            private void Ship()
            {
                // Berthed west, bow south. Hull to 5 m, deck stacks to
                // about 11, superstructure to 17: over the 5 m walls
                // from anywhere in A, under the crane booms.
                ArtBatch hull = B(High, Kit.Hull);
                hull.Box(-49f, -0.6f, -6f, -41f, 5f, 52f);
                // Tapered bow as two quads and a deck triangle.
                hull.Quad(new Vector3(-41f, -0.6f, -6f),
                    new Vector3(-45f, -0.6f, -15f),
                    new Vector3(-45f, 5f, -15f), new Vector3(-41f, 5f, -6f),
                    Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
                hull.Quad(new Vector3(-45f, -0.6f, -15f),
                    new Vector3(-49f, -0.6f, -6f),
                    new Vector3(-49f, 5f, -6f), new Vector3(-45f, 5f, -15f),
                    Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
                B(High, Kit.SteelDark).Quad(new Vector3(-49f, 5f, -6f),
                    new Vector3(-45f, 5f, -15f), new Vector3(-41f, 5f, -6f),
                    new Vector3(-41f, 5f, -6f),
                    Vector2.zero, Vector2.right, Vector2.one, Vector2.one);
                B(High, Kit.Red).Box(-49.05f, 0.4f, -6f, -40.95f, 1.15f, 52f);
                B(High, Kit.SteelDark).Top(-49f, -6f, -41f, 52f, 5.02f,
                    0f, 0f, 1f, 1f);
                for (int bay = 0; bay < 6; bay++)
                {
                    float z = -2f + bay * 7.2f;
                    int levels = bay % 3 == 1 ? 2 : 3;
                    for (int level = 0; level < levels; level++)
                    {
                        Container(High, -48.6f, z, -46.2f, z + 6.2f,
                            5f + level * 2.62f, 2.6f, bay + level);
                        Container(High, -45.6f, z, -43.2f, z + 6.2f,
                            5f + level * 2.62f, 2.6f, bay + level + 2);
                    }
                }
                // Superstructure, bridge glass, funnel, mast, lifeboat.
                B(High, Kit.White).Box(-48.5f, 5f, 43f, -41.5f, 15.5f, 50.5f);
                B(High, Kit.SteelDark).Box(-48.7f, 13.6f, 42.8f, -41.3f,
                    15.0f, 43.4f);
                B(High, Kit.WindowGlow).Box(-48.4f, 13.8f, 42.72f, -41.6f,
                    14.8f, 42.85f);
                for (int i = 0; i < 4; i++)
                    B(High, Kit.SteelDark).Box(-41.45f, 7f + i * 1.8f,
                        44f, -41.35f, 7.7f + i * 1.8f, 49.5f);
                B(High, Kit.Teal).Box(-47f, 15.5f, 47.5f, -43f, 19f, 50f);
                B(High, Kit.SteelDark).Tube(new Vector3(-45f, 15.5f, 44f),
                    new Vector3(-45f, 22f, 44f), 0.09f, 8);
                B(High, Kit.Orange).Box(-41.4f, 10.5f, 45f, -40.5f, 12f, 49f);
                Text(High, "HARBOR LINE", new Vector3(-40.88f, 3.4f, 20f),
                    -90f, new Color(0.92f, 0.94f, 0.95f), 1.5f);
            }

            /// <summary>Ship-to-shore gantry: four legs on the quay
            /// rails, lattice boom over the ship, trolley, cables and a
            /// container on the spreader. The boom's east end stops at
            /// x -30, outside the west wall; nothing hangs over a lane.</summary>
            private void Crane(float z, int livery)
            {
                ArtBatch frame = B(High, Kit.SteelPale);
                ArtBatch accent = B(High, Kit.Teal);
                ArtBatch dark = B(High, Kit.SteelDark);
                float[] xs = { -38.5f, -32f };
                float[] zs = { z - 3.2f, z + 3.2f };
                const float top = 19f;
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        frame.Box(xs[i] - 0.32f, 0f, zs[j] - 0.32f,
                            xs[i] + 0.32f, top, zs[j] + 0.32f);
                        dark.Box(xs[i] - 0.8f, 0f, zs[j] - 0.5f,
                            xs[i] + 0.8f, 0.7f, zs[j] + 0.5f);
                    }
                // Portal bracing on both faces and across the top.
                for (int j = 0; j < 2; j++)
                {
                    frame.Beam(new Vector3(xs[0], 2f, zs[j]),
                        new Vector3(xs[1], 10f, zs[j]), 0.22f);
                    frame.Beam(new Vector3(xs[1], 2f, zs[j]),
                        new Vector3(xs[0], 10f, zs[j]), 0.22f);
                    frame.Beam(new Vector3(xs[0], 10f, zs[j]),
                        new Vector3(xs[1], 18f, zs[j]), 0.22f);
                    frame.Box(xs[0], 9.8f, zs[j] - 0.16f, xs[1], 10.2f,
                        zs[j] + 0.16f);
                }
                for (int i = 0; i < 2; i++)
                {
                    frame.Beam(new Vector3(xs[i], 3f, zs[0]),
                        new Vector3(xs[i], 12f, zs[1]), 0.20f);
                    frame.Beam(new Vector3(xs[i], 3f, zs[1]),
                        new Vector3(xs[i], 12f, zs[0]), 0.20f);
                    frame.Box(xs[i] - 0.18f, top - 0.4f, zs[0], xs[i] + 0.18f,
                        top, zs[1]);
                }
                // Machinery house and A-frame.
                accent.Box(-37.5f, top, z - 2.4f, -32.5f, top + 2.2f, z + 2.4f);
                frame.Beam(new Vector3(-38.5f, top, z - 3.2f),
                    new Vector3(-35.2f, top + 6.5f, z), 0.26f);
                frame.Beam(new Vector3(-38.5f, top, z + 3.2f),
                    new Vector3(-35.2f, top + 6.5f, z), 0.26f);
                frame.Beam(new Vector3(-32f, top, z - 3.2f),
                    new Vector3(-35.2f, top + 6.5f, z), 0.26f);
                frame.Beam(new Vector3(-32f, top, z + 3.2f),
                    new Vector3(-35.2f, top + 6.5f, z), 0.26f);
                // Lattice boom, ship side to quay side.
                const float boomY = 20.6f, x0 = -49f, x1 = -30f;
                for (int s = -1; s <= 1; s += 2)
                {
                    frame.Box(x0, boomY - 0.14f, z + s * 0.85f - 0.12f, x1,
                        boomY + 0.14f, z + s * 0.85f + 0.12f);
                    frame.Box(x0, boomY + 1.15f, z + s * 0.85f - 0.10f, x1,
                        boomY + 1.38f, z + s * 0.85f + 0.10f);
                    for (int i = 0; i < 10; i++)
                    {
                        float x = Mathf.Lerp(x0, x1, i / 10f);
                        float nx = Mathf.Lerp(x0, x1, (i + 1) / 10f);
                        dark.Beam(new Vector3(x, boomY, z + s * 0.85f),
                            new Vector3(nx, boomY + 1.27f, z + s * 0.85f),
                            0.09f);
                        dark.Beam(new Vector3(x, boomY + 1.27f, z + s * 0.85f),
                            new Vector3(nx, boomY, z + s * 0.85f), 0.09f);
                    }
                }
                // Tie rods from the A-frame apex.
                dark.Beam(new Vector3(-35.2f, top + 6.5f, z),
                    new Vector3(-48.5f, boomY + 1.3f, z), 0.07f);
                dark.Beam(new Vector3(-35.2f, top + 6.5f, z),
                    new Vector3(-30.5f, boomY + 1.3f, z), 0.07f);
                // Trolley, cab, cables, spreader and its container,
                // over the quay at x -35.
                dark.Box(-36.2f, boomY - 0.55f, z - 1f, -33.8f, boomY, z + 1f);
                accent.Box(-33.6f, boomY - 2.2f, z + 0.7f, -32.2f,
                    boomY - 0.5f, z + 2.0f);
                B(High, Kit.WindowGlow).Box(-33.5f, boomY - 1.9f, z + 0.78f,
                    -32.3f, boomY - 1.1f, z + 1.92f);
                const float loadY = 11.5f;
                float[] cx = { -35.9f, -34.1f };
                float[] cz = { z - 2.6f, z + 2.6f };
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 2; j++)
                        dark.Beam(new Vector3(-35f, boomY - 0.5f, z),
                            new Vector3(cx[i], loadY + 2.85f, cz[j]), 0.035f);
                B(High, Kit.Yellow).Box(-36.1f, loadY + 2.62f, z - 2.9f,
                    -33.9f, loadY + 2.92f, z + 2.9f);
                Container(High, -36.2f, z - 3.1f, -33.8f, z + 3.1f, loadY,
                    2.6f, livery);
            }

            private void Stack(float x, float z, bool alongX, int levels,
                int livery)
            {
                float x1 = alongX ? x + 6.2f : x + 2.45f;
                float z1 = alongX ? z + 2.45f : z + 6.2f;
                if (!ClearOfWalkable(x, z, x1, z1, 0.65f))
                {
                    Debug.LogWarning("[Dockyard] Art stack at " + x + "," + z +
                        " touches the walkable union and was skipped.");
                    return;
                }
                for (int i = 0; i < levels; i++)
                    Container(High, x, z, x1, z1, i * 2.62f, 2.6f,
                        livery + i);
            }

            private void Stacks()
            {
                // West void between A Long and A Short: the skyline the
                // Long is fought under.
                Stack(-22.7f, -24f, false, 3, 0);
                Stack(-19.2f, -23f, false, 2, 1);
                Stack(-22.7f, -15f, false, 2, 2);
                Stack(-19.2f, -14f, false, 3, 3);
                Stack(-22.7f, -6f, false, 3, 1);
                Stack(-19.2f, -5f, false, 2, 0);
                Stack(-22.7f, 1.8f, false, 2, 3);
                // South-west and south-east yards.
                Stack(-27f, -45f, true, 3, 1);
                Stack(-19.5f, -45f, true, 2, 0);
                Stack(-27f, -40f, true, 2, 2);
                Stack(-20.5f, -39f, true, 3, 3);
                Stack(-26f, -35f, true, 2, 0);
                Stack(15f, -45f, true, 2, 2);
                Stack(22.5f, -44f, true, 3, 1);
                Stack(21f, -38f, true, 2, 3);
                Stack(14.5f, -37.5f, false, 2, 0);
                // Mid voids, lower: mid should feel built, not walled in
                // by towers.
                Stack(-12.2f, 1f, false, 2, 2);
                Stack(-8.5f, 0.5f, false, 3, 0);
                Stack(4.2f, 0.5f, false, 2, 1);
                Stack(8f, 1f, false, 3, 3);
                Stack(-4f, -25f, true, 2, 3);
                Stack(-4f, -20f, true, 3, 1);
                Stack(12.5f, -24f, false, 3, 0);
                Stack(16f, -18f, false, 2, 2);
                Stack(-12.5f, -25f, false, 2, 1);
                // North-west and the quay rows.
                Stack(-28f, 28f, false, 3, 0);
                Stack(-24.5f, 27f, false, 2, 2);
                Stack(-28f, 37f, false, 2, 1);
                Stack(-24.5f, 38f, false, 3, 3);
                Stack(-27f, 46f, true, 2, 2);
                Stack(22f, 44f, true, 2, 1);
                Stack(-36f, -34f, false, 3, 2);
                Stack(-36f, -20f, false, 2, 0);
                Stack(-36f, 14f, false, 2, 3);
                Stack(-36f, 48f, false, 3, 1);
                Stack(32f, -30f, false, 3, 3);
                Stack(32f, -14f, false, 2, 1);
                Stack(32f, 34f, false, 2, 0);
                // A terminal tractor and trailer on the west quay.
                ArtBatch white = B(High, Kit.White);
                white.Box(-34.5f, 0.5f, -12f, -32.3f, 2.6f, -9.4f);
                B(High, Kit.SteelDark).Box(-34.4f, 1.6f, -9.5f, -32.4f,
                    2.5f, -9.35f);
                B(High, Kit.SteelDark).Box(-34.3f, 0.45f, -18.5f, -32.5f,
                    0.75f, -12.2f);
                Container(High, -34.55f, -18.4f, -32.15f, -12.3f, 0.75f,
                    2.6f, 2);
                float[] wheels = { -10f, -13f, -17.4f };
                for (int i = 0; i < wheels.Length; i++)
                {
                    B(High, Kit.SteelDark).Tube(
                        new Vector3(-34.7f, 0.55f, wheels[i]),
                        new Vector3(-34.3f, 0.55f, wheels[i]), 0.55f, 12);
                    B(High, Kit.SteelDark).Tube(
                        new Vector3(-32.5f, 0.55f, wheels[i]),
                        new Vector3(-32.1f, 0.55f, wheels[i]), 0.55f, 12);
                }
            }

            private void Buildings()
            {
                // Port office north-east: facade, parapet, roof plant,
                // an antenna. Defence side, cool, and the tall landmark
                // the defence spawn turns its back on and A sees over
                // the yard.
                const float x0 = 20.5f, x1 = 29.5f, z0 = 30f, z1 = 41f;
                const float h = 11.5f;
                ArtBatch office = B(High, Kit.Office);
                office.MinusX(x0, z0, z1, 0f, h, 0f, 1f, 0f, 1f);
                office.PlusX(x1, z0, z1, 0f, h, 0f, 1f, 0f, 1f);
                office.MinusZ(z0, x0, x1, 0f, h, 0f, 0.8f, 0f, 1f);
                office.PlusZ(z1, x0, x1, 0f, h, 0f, 0.8f, 0f, 1f);
                B(High, Kit.Roof).Top(x0, z0, x1, z1, h + 0.02f, 0f, 0f, 3f, 4f);
                B(High, Kit.SteelDark).Box(x0 - 0.15f, h, z0 - 0.15f,
                    x1 + 0.15f, h + 0.45f, z0 + 0.1f);
                B(High, Kit.SteelDark).Box(x0 - 0.15f, h, z1 - 0.1f,
                    x1 + 0.15f, h + 0.45f, z1 + 0.15f);
                B(High, Kit.SteelPale).Box(22f, h, 32f, 25f, h + 1.2f, 34f);
                B(High, Kit.SteelPale).Box(26f, h, 36f, 28.4f, h + 0.9f, 38f);
                B(High, Kit.SteelDark).Tube(new Vector3(27.5f, h, 39.5f),
                    new Vector3(27.5f, h + 5.5f, 39.5f), 0.06f, 6);
                B(High, Kit.Red).BoxC(new Vector3(27.5f, h + 5.6f, 39.5f),
                    new Vector3(0.22f, 0.22f, 0.22f));
                // Entrance canopy and air-conditioning units on the
                // yard face, all outside the walls.
                B(High, Kit.Teal).Box(x0 - 1.2f, 3.1f, 34f, x0, 3.35f, 37f);
                for (int i = 0; i < 4; i++)
                    B(High, Kit.SteelPale).Box(x0 - 0.45f, 4.6f + (i % 2) * 3.4f,
                        31.5f + i * 2.2f, x0, 5.5f + (i % 2) * 3.4f,
                        32.7f + i * 2.2f);
                Text(High, "PORT OFFICE", new Vector3(x0 - 0.12f, 10.6f, 35.5f),
                    90f, new Color(0.16f, 0.30f, 0.42f), 0.95f);

                // Silos east of the B warehouse, with a gallery bridge.
                float[] silos = { 12f, 17.5f, 23f };
                for (int i = 0; i < silos.Length; i++)
                {
                    B(High, Kit.SteelPale).Tube(new Vector3(34.5f, 0f, silos[i]),
                        new Vector3(34.5f, 12.5f, silos[i]), 2.3f, 18);
                    B(High, Kit.Steel).Tube(new Vector3(34.5f, 12.5f, silos[i]),
                        new Vector3(34.5f, 13.6f, silos[i]), 1.2f, 18);
                    B(High, Kit.Blue).Tube(new Vector3(34.5f, 8.6f, silos[i]),
                        new Vector3(34.5f, 9.3f, silos[i]), 2.34f, 18);
                }
                B(High, Kit.Steel).Box(33.9f, 12.2f, 11f, 35.1f, 13.4f, 24f);
                B(High, Kit.SteelDark).Beam(new Vector3(34f, 12.4f, 17.5f),
                    new Vector3(28.8f, 6.2f, 17.5f), 0.35f);

                // Low annex south-east and a gatehouse south-west.
                B(High, Kit.WarehouseWall).Box(30f, 0f, -6f, 37f, 6.5f, 6f, 6f);
                B(High, Kit.Roof).Top(29.7f, -6.3f, 37.3f, 6.3f, 6.62f,
                    0f, 0f, 3f, 4f);
                B(High, Kit.Office).Box(-20f, 0f, -52f, -12f, 4.2f, -47.5f);
                B(High, Kit.SteelDark).Box(-20.3f, 4.2f, -52.3f, -11.7f,
                    4.55f, -47.2f);
            }

            private void Gantry(float z, string sign, float yaw, Material accent)
            {
                // Legs outside the spawn mouth, beam at 7.6 m: a gate
                // you run under, never a post in a lane.
                ArtBatch steel = B(High, Kit.Steel);
                for (int s = -1; s <= 1; s += 2)
                {
                    steel.Box(s * 8.9f - 0.22f, 0f, z - 0.22f,
                        s * 8.9f + 0.22f, 7.9f, z + 0.22f);
                    steel.Beam(new Vector3(s * 8.9f, 1f, z),
                        new Vector3(s * 7.4f, 7.4f, z), 0.12f);
                }
                steel.Box(-9.2f, 7.45f, z - 0.18f, 9.2f, 7.9f, z + 0.18f);
                B(High, Kit.SteelDark).Box(-4.6f, 6.35f, z - 0.10f, 4.6f,
                    7.45f, z + 0.10f);
                B(High, accent).Box(-4.6f, 7.22f, z - 0.12f, 4.6f, 7.45f,
                    z + 0.12f);
                Text(High, sign,
                    new Vector3(0f, 6.88f, z + (yaw == 0f ? -0.16f : 0.16f)),
                    yaw, new Color(0.94f, 0.95f, 0.96f), 0.85f);
            }

            private void GantriesAndLamps()
            {
                Gantry(-39.7f, "DOCKYARD", 0f, Kit.Orange);
                Gantry(42.7f, "NORTH GATE", 180f, Kit.Blue);
                float[,] lamps =
                {
                    { -30.3f, -20f }, { -30.3f, 12f }, { -30.3f, 27f },
                    { 30.2f, -22f }, { 30.2f, 28f }, { -14f, -49.5f },
                    { 14f, -49.5f }, { -14f, 52.5f }, { 12f, 52.5f },
                    { -6f, 12f }, { 7f, -9f }, { -20f, 52.5f }
                };
                for (int i = 0; i < lamps.GetLength(0); i++)
                {
                    float x = lamps[i, 0], z = lamps[i, 1];
                    if (!ClearOfWalkable(x - 0.3f, z - 0.3f, x + 0.3f,
                            z + 0.3f, 0.55f))
                        continue;
                    Lamp(x, z, 0f, 9f, i * 40f);
                }
                // Perimeter fence along the south and north apron:
                // posts and two rails, no alpha-cutout mesh to shimmer.
                ArtBatch steel = B(High, Kit.Steel);
                float[] fenceZ = { -54f, 57f };
                for (int f = 0; f < fenceZ.Length; f++)
                {
                    for (int i = 0; i <= 20; i++)
                    {
                        float x = -38f + i * 3.8f;
                        steel.Box(x - 0.05f, 0f, fenceZ[f] - 0.05f,
                            x + 0.05f, 2.6f, fenceZ[f] + 0.05f);
                    }
                    steel.Box(-38f, 2.45f, fenceZ[f] - 0.035f, 38f, 2.58f,
                        fenceZ[f] + 0.035f);
                    steel.Box(-38f, 1.25f, fenceZ[f] - 0.03f, 38f, 1.36f,
                        fenceZ[f] + 0.03f);
                }
            }

            private void Signs()
            {
                // Wayfinding above the head line, depth-tested, on wall
                // runs that exist. Lane names where a new player turns.
                Color warm = new Color(0.85f, 0.42f, 0.16f);
                Color cool = new Color(0.20f, 0.45f, 0.80f);
                Color teal = new Color(0.16f, 0.52f, 0.54f);
                Text(Low, "A LONG", new Vector3(-16.5f, 4.35f, -26.14f),
                    0f, warm, 0.62f);
                Text(Low, "B TUNNEL", new Vector3(17.5f, 4.35f, -26.14f),
                    0f, cool, 0.62f);
                Text(Low, "MID", new Vector3(-6f, 4.35f, -27.14f), 0f,
                    teal, 0.62f);
                Text(Low, "MID LINK", new Vector3(8.5f, 4.35f, -0.64f),
                    0f, teal, 0.62f);
                Text(Low, "SITE A", new Vector3(-19.5f, 4.35f, 9.14f),
                    180f, warm, 0.55f);
                Text(Low, "BAY B", new Vector3(12.14f, 3.85f, 17.5f),
                    -90f, cool, 0.6f);
                Text(Low, "BAY A", new Vector3(-11.14f, 4.35f, 18f),
                    90f, warm, 0.6f);
                Text(Low, "TUNNEL", new Vector3(20.64f, 3.9f, -4f),
                    -90f, teal, 0.5f);
            }
        }
    }
}
