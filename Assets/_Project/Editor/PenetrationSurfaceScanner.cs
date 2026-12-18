using System;
using System.Collections.Generic;
using FpsTraining.Maps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// One-click penetration annotation scan. Three doors:
    ///
    /// - Scan Open Scene: audit every collider in the open scene
    ///   (PenetrationAnnotation.Audit). Missing PenetrationSurface,
    ///   undefined class, non-positive fixed thickness and penetrable
    ///   non-convex MeshColliders are errors, listed with hierarchy
    ///   paths. Triggers and spawn barriers are exempt by contract.
    /// - Fix Up Open Scene: stamp the annotation table onto
    ///   unannotated colliders that carry a SurfaceTag (the table
    ///   needs the surface type and geometry id; a collider with
    ///   neither is reported, never guessed). Undoable.
    /// - Scan Built Dockyard: fresh unsaved scene, DockyardBuilder
    ///   at the origin with art on (the shipping shape), audit, plus
    ///   the design-point data check. Batchmode door throws on any
    ///   problem so a red map fails the run.
    ///
    ///   Unity -batchmode -quit -projectPath . -executeMethod
    ///     FpsTraining.EditorTools.PenetrationSurfaceScanner.RunBatch
    /// </summary>
    public static class PenetrationSurfaceScanner
    {
        [MenuItem("FpsTraining/Penetration/Scan Open Scene")]
        public static void ScanOpenScene()
        {
            PenetrationAnnotation.AuditResult result = AuditScene();
            Report("open scene", result);
        }

        [MenuItem("FpsTraining/Penetration/Fix Up Open Scene")]
        public static void FixUpOpenScene()
        {
            int stamped = 0;
            List<string> unfixable = new List<string>();
            Collider[] colliders =
                UnityEngine.Object.FindObjectsOfType<Collider>();
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (collider.isTrigger ||
                    collider.GetComponent<BarrierVolume>() != null ||
                    collider.GetComponent<PenetrationSurface>() != null)
                    continue;
                SurfaceTag tag =
                    collider.GetComponent<SurfaceTag>();
                if (tag == null)
                {
                    unfixable.Add(collider.name +
                        ": no SurfaceTag, cannot infer annotation");
                    continue;
                }
                Undo.RecordObject(collider.gameObject,
                    "Stamp PenetrationSurface");
                PenetrationAnnotation.Stamp(collider.gameObject,
                    tag.GeometryId, tag.Surface, false);
                EditorUtility.SetDirty(collider.gameObject);
                stamped++;
            }
            Debug.Log("[Penetration] fix-up stamped " + stamped +
                      " colliders, " + unfixable.Count +
                      " unfixable" +
                      (unfixable.Count > 0
                          ? ":\n" + string.Join("\n",
                                unfixable.ToArray())
                          : ""));
            ScanOpenScene();
        }

        [MenuItem("FpsTraining/Penetration/Scan Built Dockyard")]
        public static void ScanBuiltDockyard()
        {
            PenetrationAnnotation.AuditResult result =
                BuildAndAudit();
            Report("built Dockyard", result);
        }

        /// <summary>Batchmode door: throws on any audit problem or
        /// design-point data problem.</summary>
        public static void RunBatch()
        {
            PenetrationAnnotation.AuditResult result =
                BuildAndAudit();
            Report("built Dockyard (batch)", result);
            List<string> design =
                PenetrationDesignPoints.Problems();
            if (design.Count > 0)
                throw new InvalidOperationException(
                    "[Penetration] design point problems:\n" +
                    string.Join("\n", design.ToArray()));
            if (!result.Passed)
                throw new InvalidOperationException(
                    "[Penetration] audit failed: " + result.Summary());
        }

        private static PenetrationAnnotation.AuditResult AuditScene()
        {
            PenetrationAnnotation.AuditResult total =
                new PenetrationAnnotation.AuditResult();
            GameObject[] roots = UnityEngine.SceneManagement
                .SceneManager.GetActiveScene().GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                PenetrationAnnotation.AuditResult part =
                    PenetrationAnnotation.Audit(roots[i].transform);
                total.CollidersChecked += part.CollidersChecked;
                total.Annotated += part.Annotated;
                total.Penetrable += part.Penetrable;
                total.Impenetrable += part.Impenetrable;
                total.Exempt += part.Exempt;
                total.Problems.AddRange(part.Problems);
            }
            return total;
        }

        private static PenetrationAnnotation.AuditResult BuildAndAudit()
        {
            if (!Application.isBatchMode &&
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException(
                    "[Penetration] scan cancelled at the save prompt.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            MapInstance map = DockyardBuilder.Build(null, Vector3.zero,
                new MapBuildOptions
                {
                    DebugMarkers = true,
                    BarriersEnabled = false,
                    InteriorLights = false,
                    StaticGeometry = true,
                    Art = true
                });
            return PenetrationAnnotation.Audit(map.Root);
        }

        private static void Report(string where,
            PenetrationAnnotation.AuditResult result)
        {
            string text = "[Penetration] " + where + ": " +
                          result.Summary() +
                          (result.Problems.Count > 0
                              ? "\n" + string.Join("\n",
                                    result.Problems.ToArray())
                              : "");
            if (result.Passed)
                Debug.Log(text);
            else
                Debug.LogError(text);
        }
    }
}
