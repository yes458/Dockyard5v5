using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FpsTraining.Maps;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FpsTraining
{
    /// <summary>
    /// Wallbang_Range: the penetration calibration scene's whole
    /// content, built in code so the scene file stays a camera, a
    /// light and this component (Editor/WallbangRangeSceneBuilder).
    ///
    /// Layout: material rows (Soft / Hard / Metal / Impenetrable)
    /// crossed with thickness columns 0.1/0.2/0.3/0.4/0.6/0.9/1.2 m,
    /// each cell a real annotated panel with a standing and a
    /// crouching target behind it. Firing lanes south of the matrix
    /// are marked at 5/10/20/30 m and at 0/30/60 degree incidence,
    /// so a shot's panel, distance and angle are readable off the
    /// floor. Every shot (polled from WeaponController.ShotEvents
    /// when one is assigned, or fed through RecordShot) is traced
    /// with the shipping solver and listed on the panel: material,
    /// thickness, ceiling, retention, penetrated or stopped.
    /// Entry/exit decal previews and debug rays show where the
    /// bullet went; F6 writes the full analytic scan (material x
    /// thickness x tier x angle) as CSV, F7 toggles debug rays,
    /// F8 clears previews.
    ///
    /// The scan is PenetrationLogic arithmetic, not 252 live shots:
    /// it states what the config predicts, and live shots on the
    /// panels are how a human checks the prediction. Both read the
    /// same PenetrationConfig, so tuning the asset moves both.
    /// </summary>
    public sealed class WallbangRange : MonoBehaviour
    {
        public static readonly float[] Thicknesses =
            { 0.1f, 0.2f, 0.3f, 0.4f, 0.6f, 0.9f, 1.2f };
        public static readonly PenetrationMaterialClass[] Materials =
        {
            PenetrationMaterialClass.Soft,
            PenetrationMaterialClass.Hard,
            PenetrationMaterialClass.Metal,
            PenetrationMaterialClass.Impenetrable
        };
        public static readonly float[] Distances = { 5f, 10f, 20f, 30f };
        public static readonly float[] Angles = { 0f, 30f, 60f };

        private const float CellWidth = 3f;
        private const float RowDepth = 6f;
        private const float PanelHeight = 2.4f;

        [SerializeField] private WeaponController _weapons;
        private readonly List<string> _shotLines = new List<string>();
        private readonly List<GameObject> _previews =
            new List<GameObject>();
        private readonly List<Vector3[]> _rays = new List<Vector3[]>();
        private readonly PenetrationTrace _trace =
            new PenetrationTrace();
        private long _cursor;
        private bool _showRays = true;
        private string _status = "Shoot a panel. F6 scan CSV, " +
                                 "F7 debug rays, F8 clear previews.";
        private Material _decalEntry;
        private Material _decalExit;

        public int RecordedShots { get; private set; }
        public string Status { get { return _status; } }

        public static string ExportDirectory
        {
            get
            {
                return Path.Combine(Application.persistentDataPath,
                    "WallbangRange");
            }
        }

        public void Configure(WeaponController weapons)
        {
            _weapons = weapons;
            _cursor = weapons != null
                ? weapons.ShotEvents.LatestSequence : 0;
        }

        private void Awake()
        {
            Build();
            if (_weapons == null)
                _weapons = FindObjectOfType<WeaponController>();
            if (_weapons != null)
                _cursor = _weapons.ShotEvents.LatestSequence;
        }

        // ---- construction ------------------------------------------------

        /// <summary>Build the matrix under this transform. Idempotent
        /// per instance: a second call is ignored, so the scene
        /// builder and Awake cannot double-build.</summary>
        private bool _built;
        public void Build()
        {
            if (_built)
                return;
            _built = true;
            _decalEntry = FlatMaterial(new Color(0.95f, 0.85f, 0.2f));
            _decalExit = FlatMaterial(new Color(0.3f, 0.9f, 0.45f));

            // Floor slab, impenetrable ground.
            Box("Floor", new Vector3(0f, -0.13f, -8f),
                new Vector3(30f, 0.25f, 70f),
                new Color(0.45f, 0.46f, 0.48f), true,
                PenetrationMaterialClass.Impenetrable,
                PenetrationThicknessMode.Measured, 0f, false);

            for (int row = 0; row < Materials.Length; row++)
            {
                float z = row * RowDepth;
                Label(Materials[row].ToString(),
                    new Vector3(-13.5f, 1.6f, z), 0.5f);
                for (int col = 0; col < Thicknesses.Length; col++)
                {
                    float x = (col - 3) * CellWidth;
                    float t = Thicknesses[col];
                    string id = "Panel_" + Materials[row] + "_" +
                                t.ToString("0.0",
                                    CultureInfo.InvariantCulture);
                    Box(id, new Vector3(x, PanelHeight * 0.5f, z),
                        new Vector3(2.2f, PanelHeight, t),
                        ColourFor(Materials[row]), true,
                        Materials[row],
                        PenetrationThicknessMode.Measured, 0f,
                        Materials[row] !=
                            PenetrationMaterialClass.Impenetrable);
                    Label(t.ToString("0.0",
                            CultureInfo.InvariantCulture) + "m",
                        new Vector3(x, PanelHeight + 0.35f, z), 0.32f);
                    // Standing target left, crouching right, 1.5 m
                    // behind the panel face. No Hitbox: these are
                    // calibration dummies the trace reports reaching,
                    // not actors in a damage system.
                    Target(new Vector3(x - 0.55f, 0f, z + 1.5f), false);
                    Target(new Vector3(x + 0.55f, 0f, z + 1.5f), true);
                }
            }

            // Distance lanes south of the matrix (negative Z is the
            // firing side), angle lanes fanning from the Soft row.
            for (int i = 0; i < Distances.Length; i++)
            {
                float z = -Distances[i];
                Box("Distance_" + Distances[i],
                    new Vector3(0f, 0.02f, z),
                    new Vector3(24f, 0.04f, 0.18f),
                    new Color(0.9f, 0.9f, 0.9f), false,
                    PenetrationMaterialClass.Impenetrable,
                    PenetrationThicknessMode.Measured, 0f, false);
                Label(Distances[i].ToString("0",
                        CultureInfo.InvariantCulture) + "m",
                    new Vector3(-12.6f, 0.4f, z), 0.4f);
            }
            for (int i = 0; i < Angles.Length; i++)
            {
                float yaw = Angles[i] * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(yaw), 0f,
                    -Mathf.Cos(yaw));
                GameObject lane = Box("Angle_" + Angles[i],
                    dir * 7.5f + new Vector3(0f, 0.03f, 0f),
                    new Vector3(0.14f, 0.04f, 15f),
                    new Color(0.95f, 0.6f, 0.2f), false,
                    PenetrationMaterialClass.Impenetrable,
                    PenetrationThicknessMode.Measured, 0f, false);
                lane.transform.localRotation =
                    Quaternion.Euler(0f, Angles[i], 0f);
                Label(Angles[i].ToString("0",
                        CultureInfo.InvariantCulture) + "deg",
                    dir * 15.5f + new Vector3(0f, 0.4f, 0f), 0.4f);
            }
            Physics.SyncTransforms();
        }

        private static Color ColourFor(
            PenetrationMaterialClass material)
        {
            switch (material)
            {
                case PenetrationMaterialClass.Soft:
                    return new Color(0.72f, 0.55f, 0.35f);
                case PenetrationMaterialClass.Hard:
                    return new Color(0.68f, 0.68f, 0.66f);
                case PenetrationMaterialClass.Metal:
                    return new Color(0.35f, 0.45f, 0.60f);
                default:
                    return new Color(0.30f, 0.30f, 0.33f);
            }
        }

        private Material FlatMaterial(Color colour)
        {
            Shader shader = Shader.Find(
                "Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");
            Material material = new Material(shader);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", colour);
            material.color = colour;
            return material;
        }

        private GameObject Box(string name, Vector3 localCentre,
            Vector3 size, Color colour, bool collider,
            PenetrationMaterialClass material,
            PenetrationThicknessMode mode, float fixedThickness,
            bool penetrable)
        {
            GameObject go = GameObject.CreatePrimitive(
                PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localCentre;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial =
                FlatMaterial(colour);
            if (!collider)
            {
                Collider box = go.GetComponent<Collider>();
                if (Application.isPlaying)
                    Destroy(box);
                else
                    DestroyImmediate(box);
                return go;
            }
            PenetrationSurface pen =
                go.AddComponent<PenetrationSurface>();
            pen.Configure(material, mode, fixedThickness, penetrable);
            return go;
        }

        private void Target(Vector3 localBase, bool crouching)
        {
            float bodyHeight = crouching ? 0.75f : 1.25f;
            Color colour = crouching
                ? new Color(0.85f, 0.45f, 0.25f)
                : new Color(0.85f, 0.75f, 0.30f);
            Box(crouching ? "TargetCrouch" : "TargetStand",
                localBase + new Vector3(0f, bodyHeight * 0.5f, 0f),
                new Vector3(0.5f, bodyHeight, 0.3f), colour, false,
                PenetrationMaterialClass.Impenetrable,
                PenetrationThicknessMode.Measured, 0f, false);
            Box("TargetHead",
                localBase + new Vector3(0f, bodyHeight + 0.16f, 0f),
                new Vector3(0.26f, 0.3f, 0.26f), colour, false,
                PenetrationMaterialClass.Impenetrable,
                PenetrationThicknessMode.Measured, 0f, false);
        }

        private void Label(string text, Vector3 local, float size)
        {
            GameObject go = new GameObject("Label " + text);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = local;
            go.transform.localRotation =
                Quaternion.Euler(0f, 180f, 0f);
            TextMesh mesh = go.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.fontSize = 64;
            mesh.characterSize = size * 10f / 64f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.color = Color.white;
        }

        // ---- shots ---------------------------------------------------------

        private void Update()
        {
            DrainShots();
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;
            if (keyboard.f6Key.wasPressedThisFrame)
                ExportScanCsv();
            if (keyboard.f7Key.wasPressedThisFrame)
                _showRays = !_showRays;
            if (keyboard.f8Key.wasPressedThisFrame)
                ClearPreviews();
            if (_showRays)
                for (int i = 0; i < _rays.Count; i++)
                    Debug.DrawLine(_rays[i][0], _rays[i][1],
                        Color.yellow);
        }

        private void DrainShots()
        {
            if (_weapons == null)
                return;
            ShotEventBuffer shots = _weapons.ShotEvents;
            while (_cursor < shots.LatestSequence)
            {
                _cursor++;
                ShotEvent shot;
                if (!shots.TryGet(_cursor, out shot))
                    continue;
                PenetrationTier tier = PenetrationTier.None;
                string weaponId = shot.WeaponName;
                WeaponData[] all = _weapons.AllWeapons;
                if (all != null && shot.WeaponIndex >= 0 &&
                    shot.WeaponIndex < all.Length &&
                    all[shot.WeaponIndex] != null)
                {
                    tier = all[shot.WeaponIndex].PenetrationTier;
                    weaponId = all[shot.WeaponIndex].WeaponId;
                }
                RecordShot(shot.Origin, shot.Direction, tier,
                    weaponId);
            }
        }

        /// <summary>Trace one shot through the range and record it:
        /// panel line for the HUD, entry/exit decal previews, debug
        /// ray. Public so a probe or the scene builder's capture can
        /// feed shots without a player.</summary>
        public string RecordShot(Vector3 origin, Vector3 direction,
            PenetrationTier tier, string weaponId)
        {
            WeaponData probe =
                ScriptableObject.CreateInstance<WeaponData>();
            probe.hideFlags = HideFlags.DontSave;
            probe.PenetrationTier = tier;
            probe.PenetrationDamageMultiplier = 1f;
            PenetrationSolver.Trace(_trace, origin,
                direction.normalized, 80f, probe,
                PenetrationConfig.Current, null, float.MaxValue,
                HitZone.Body);
            DestroyImmediate(probe);
            RecordedShots++;

            StringBuilder line = new StringBuilder();
            line.Append("#").Append(RecordedShots).Append(' ')
                .Append(string.IsNullOrEmpty(weaponId)
                    ? tier.ToString() : weaponId)
                .Append(" (").Append(tier).Append("): ");
            if (_trace.SegmentCount == 0)
            {
                line.Append("no surface met");
            }
            for (int i = 0; i < _trace.SegmentCount; i++)
            {
                PenetrationSegment segment = _trace.Segments[i];
                if (i > 0)
                    line.Append(" -> ");
                line.Append(segment.MaterialClass).Append(' ')
                    .Append(segment.Thickness.ToString("0.00",
                        CultureInfo.InvariantCulture))
                    .Append("m ceiling ")
                    .Append(segment.Ceiling.ToString("0.00",
                        CultureInfo.InvariantCulture))
                    .Append(segment.Penetrated
                        ? " THROUGH retention " +
                          segment.Retention.ToString("0.00",
                              CultureInfo.InvariantCulture)
                        : " STOPPED (" + segment.DecalKind + ")");
                DecalPreview(segment.EntryPoint, segment.EntryNormal,
                    true);
                if (segment.Penetrated && segment.HasExit)
                    DecalPreview(segment.ExitPoint,
                        segment.ExitNormal, false);
            }
            line.Append(" | final x")
                .Append(_trace.FinalMultiplier.ToString("0.00",
                    CultureInfo.InvariantCulture));
            string text = line.ToString();
            _shotLines.Add(text);
            if (_shotLines.Count > 14)
                _shotLines.RemoveAt(0);
            _rays.Add(new[] { origin, _trace.EndPoint });
            if (_rays.Count > 64)
                _rays.RemoveAt(0);
            _status = text;
            return text;
        }

        private void DecalPreview(Vector3 point, Vector3 normal,
            bool entry)
        {
            GameObject disc = GameObject.CreatePrimitive(
                PrimitiveType.Cylinder);
            disc.name = entry ? "DecalEntryPreview"
                              : "DecalExitPreview";
            disc.transform.SetParent(transform, false);
            disc.transform.position = point + normal * 0.012f;
            disc.transform.rotation = Quaternion.FromToRotation(
                Vector3.up, normal.sqrMagnitude > 0.001f
                    ? normal.normalized : Vector3.forward);
            disc.transform.localScale =
                new Vector3(0.09f, 0.006f, 0.09f);
            disc.GetComponent<Renderer>().sharedMaterial =
                entry ? _decalEntry : _decalExit;
            Collider collider = disc.GetComponent<Collider>();
            if (Application.isPlaying)
                Destroy(collider);
            else
                DestroyImmediate(collider);
            _previews.Add(disc);
            if (_previews.Count > 256)
            {
                Destroy(_previews[0]);
                _previews.RemoveAt(0);
            }
        }

        public void ClearPreviews()
        {
            for (int i = 0; i < _previews.Count; i++)
                if (_previews[i] != null)
                    Destroy(_previews[i]);
            _previews.Clear();
            _rays.Clear();
            _status = "Previews cleared.";
        }

        // ---- analytic scan ---------------------------------------------------

        public struct ScanRow
        {
            public PenetrationMaterialClass Material;
            public float ThicknessMetres;
            public PenetrationTier Tier;
            public float AngleDegrees;
            public float EffectiveThicknessMetres;
            public float CeilingMetres;
            public bool Penetrates;
            public float Retention;
        }

        /// <summary>Every material x thickness x tier x angle cell
        /// the config predicts. Effective thickness is the measured
        /// span at incidence (t / cos), matching what the solver
        /// measures on the angled lanes.</summary>
        public static List<ScanRow> ScanRows(
            PenetrationConfig config = null)
        {
            if (config == null)
                config = PenetrationConfig.Current;
            PenetrationTier[] tiers =
            {
                PenetrationTier.Low, PenetrationTier.Medium,
                PenetrationTier.High
            };
            List<ScanRow> rows = new List<ScanRow>();
            for (int m = 0; m < Materials.Length; m++)
                for (int t = 0; t < Thicknesses.Length; t++)
                    for (int tier = 0; tier < tiers.Length; tier++)
                        for (int a = 0; a < Angles.Length; a++)
                        {
                            float effective = Thicknesses[t] /
                                Mathf.Cos(Angles[a] * Mathf.Deg2Rad);
                            float ceiling = config.MaxThickness(
                                Materials[m], tiers[tier]);
                            bool passes = PenetrationLogic.CanPass(
                                config, tiers[tier], Materials[m],
                                effective);
                            rows.Add(new ScanRow
                            {
                                Material = Materials[m],
                                ThicknessMetres = Thicknesses[t],
                                Tier = tiers[tier],
                                AngleDegrees = Angles[a],
                                EffectiveThicknessMetres = effective,
                                CeilingMetres = ceiling,
                                Penetrates = passes,
                                Retention = passes
                                    ? PenetrationLogic.Retention(
                                        config, effective, ceiling)
                                    : 0f
                            });
                        }
            return rows;
        }

        public static string ScanCsv(PenetrationConfig config = null)
        {
            StringBuilder csv = new StringBuilder();
            csv.AppendLine("material,thickness_m,tier,angle_deg," +
                           "effective_thickness_m,ceiling_m," +
                           "penetrates,retention");
            List<ScanRow> rows = ScanRows(config);
            for (int i = 0; i < rows.Count; i++)
            {
                ScanRow r = rows[i];
                csv.Append(r.Material).Append(',')
                    .Append(F(r.ThicknessMetres)).Append(',')
                    .Append(r.Tier).Append(',')
                    .Append(F(r.AngleDegrees)).Append(',')
                    .Append(F(r.EffectiveThicknessMetres)).Append(',')
                    .Append(F(r.CeilingMetres)).Append(',')
                    .Append(r.Penetrates ? "1" : "0").Append(',')
                    .Append(F(r.Retention)).AppendLine();
            }
            return csv.ToString();
        }

        private static string F(float value)
        {
            return value.ToString("0.000",
                CultureInfo.InvariantCulture);
        }

        /// <summary>One-key scan export (F6): CSV under
        /// persistentDataPath/WallbangRange, path on the panel.</summary>
        public string ExportScanCsv()
        {
            Directory.CreateDirectory(ExportDirectory);
            string path = Path.Combine(ExportDirectory,
                "wallbang-scan.csv");
            File.WriteAllText(path, ScanCsv());
            _status = "Scan CSV written: " + path;
            return path;
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12f, 12f, 760f, 420f));
            GUILayout.Label("Wallbang_Range - " + _status);
            for (int i = 0; i < _shotLines.Count; i++)
                GUILayout.Label(_shotLines[i]);
            GUILayout.EndArea();
        }
    }
}
