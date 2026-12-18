using System;
using System.Collections.Generic;
using System.IO;
using FpsTraining.Maps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// One-click Dockyard validation: a fresh empty scene, the map
    /// built at the origin by the same builder, a NavMesh bake, the
    /// eight MapValidatorCore checks, and the text report on disk.
    ///
    ///   Unity -batchmode -quit -projectPath . -executeMethod
    ///     FpsTraining.EditorTools.MapValidatorWindow.RunBatch
    ///     [-dockyardValidationOutput &lt;path&gt;]
    ///
    /// Without the flag the report lands in Tools/dockyard-validation.txt
    /// beside the project. RunBatch writes the report first and then
    /// throws on any failure or unverified check, so a red map fails
    /// the run instead of scrolling past in a log.
    ///
    /// Honesty, from both plan reviews: this bakes in the Editor.
    /// NavMeshBuilder and AddNavMeshData are runtime APIs and the
    /// queries may well answer here, but the authoritative bake,
    /// carving and route evidence is the PlayMode
    /// DockyardRuntimeCapture report and the exe itself; if the Editor
    /// bake produces nothing, the NavMesh checks say NotVerified and
    /// RunBatch fails rather than calling that a pass. The validation
    /// scene is never saved.
    /// </summary>
    public sealed class MapValidatorWindow : EditorWindow
    {
        private string _report = "Not run yet. Validation replaces the " +
            "open scene with an unsaved Dockyard at the origin.";
        private Vector2 _scroll;

        [MenuItem("FpsTraining/Dockyard Map Validator")]
        public static void Open()
        {
            GetWindow<MapValidatorWindow>("Dockyard Validator");
        }

        [MenuItem("FpsTraining/Validate Dockyard And Export Report")]
        public static void ValidateFromMenu()
        {
            string path;
            MapValidationReport report = Run(out path);
            Debug.Log("[Dockyard] Validation " +
                (report.AllPassed ? "PASS" : report.HasFailures
                    ? "FAIL" : "NOT FULLY VERIFIED") + ": " + path + "\n" +
                report.ToText());
        }

        /// <summary>The batchmode door. Exact name for -executeMethod:
        /// FpsTraining.EditorTools.MapValidatorWindow.RunBatch</summary>
        public static void RunBatch()
        {
            string path;
            MapValidationReport report = Run(out path);
            Debug.Log("[Dockyard] Validation report written to " + path +
                "\n" + report.ToText());
            if (!report.AllPassed)
                throw new InvalidOperationException(
                    "[Dockyard] Validation " + (report.HasFailures
                        ? "FAILED" : "NOT FULLY VERIFIED") +
                    "; see " + path);
        }

        private static MapValidationReport Run(out string path)
        {
            if (!Application.isBatchMode &&
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException(
                    "[Dockyard] Validation cancelled at the save prompt.");
            SurfaceCatalog catalog = DockyardSceneBuilder.EnsureConfigs();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            MapInstance map = DockyardBuilder.Build(null, Vector3.zero,
                new MapBuildOptions
                {
                    DebugMarkers = true,
                    BarriersEnabled = false,
                    InteriorLights = false,
                    StaticGeometry = true
                });
            // The barrier contract: Validate never switches them.
            // This map was just built with barriers open and is baked
            // that way, so nothing was switched after the bake and no
            // carving settle is owed; the state found is still
            // restored below, so the window leaves what it found.
            bool barriersFound = map.BarriersEnabled;
            MapNavMesh navMesh = MapNavMesh.Bake(map.Root, Vector3.zero);
            try
            {
                MapValidationReport report = MapValidatorCore.Validate(
                    map, navMesh, new MapValidationOptions
                    {
                        Catalog = catalog
                    });
                // Forbidden wallbang lines need the Runtime solver,
                // so they append here rather than in MapValidatorCore
                // (Maps must not reference Runtime): spawn-to-spawn
                // and out-of-bounds zero at High, plus the
                // Medium-and-below usable line list for the report.
                WallbangLines.ForbiddenReport forbidden =
                    WallbangLines.ForbiddenLines(map);
                MapCheckResult penetrationLines = new MapCheckResult
                {
                    Id = "PENETRATION_LINES",
                    Name = "Forbidden wallbang lines and " +
                           "Medium-and-below lines",
                    Status = forbidden.Passed
                        ? CheckStatus.Pass : CheckStatus.Fail,
                    Detail = forbidden.Summary() +
                             ". Sampled lines; the annotation " +
                             "table (spawn/bounds walls " +
                             "impenetrable) is the construction."
                };
                penetrationLines.Lines.AddRange(
                    forbidden.Violations);
                List<WallbangLines.ListedLine> mediumBelow =
                    WallbangLines.MediumAndBelowLines(map);
                penetrationLines.Lines.Add(
                    "Medium-and-below usable lines (top " +
                    mediumBelow.Count + "):");
                for (int i = 0; i < mediumBelow.Count; i++)
                    penetrationLines.Lines.Add("  " + mediumBelow[i]);
                report.Checks.Add(penetrationLines);
                report.Header += ". Editor bake (" +
                    (navMesh.IsBaked ? navMesh.SourceCount + " sources"
                        : "NO DATA") +
                    "); PlayMode and the exe are the runtime evidence. " +
                    "Unity " + Application.unityVersion + ".";
                path = OutputPath();
                Directory.CreateDirectory(Path.GetDirectoryName(
                    Path.GetFullPath(path)));
                File.WriteAllText(path, report.ToText());
                return report;
            }
            finally
            {
                map.SetBarriersEnabled(barriersFound);
                navMesh.Dispose();
            }
        }

        private static string OutputPath()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-dockyardValidationOutput")
                    return args[i + 1];
            return Path.Combine(Directory.GetCurrentDirectory(), "Tools",
                "dockyard-validation.txt");
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Dockyard greybox, eight checks",
                EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Builds at the origin in an unsaved scene, bakes, " +
                "validates, exports Tools/dockyard-validation.txt. " +
                "Editor bake; PlayMode is the runtime evidence.",
                EditorStyles.wordWrappedLabel);
            if (GUILayout.Button("Validate Dockyard"))
            {
                try
                {
                    string path;
                    MapValidationReport report = Run(out path);
                    _report = "Written to " + path + "\n\n" + report.ToText();
                }
                catch (Exception exception)
                {
                    _report = "Validation did not run: " + exception.Message;
                }
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.TextArea(_report, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }
    }
}
