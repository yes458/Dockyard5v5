using UnityEditor;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Deterministic first-import settings for the Blender viewmodels, so
    /// nobody hand-edits an FBX .meta or trusts Unity defaults (Codex hard
    /// list). Generic rig, hierarchy preserved, Optimize Game Objects OFF -
    /// it would strip the bone and socket Transforms the rig is built on -
    /// no imported animation, cameras, lights or materials (the project
    /// vertex-colour shader is assigned by ViewmodelBuilder), file scale
    /// honoured with no extra factor: axes and metres were converted once,
    /// in the bpy script, and nothing here compensates a second time.
    /// </summary>
    public sealed class ViewmodelImportPostprocessor : AssetPostprocessor
    {
        private bool IsViewmodel
        {
            get
            {
                return assetPath.StartsWith(
                           "Assets/_Project/Models/Viewmodels/") ||
                       assetPath.StartsWith(
                           "Assets/_Project/Resources/ViewmodelTP/");
            }
        }

        private void OnPreprocessModel()
        {
            if (!IsViewmodel)
                return;
            ModelImporter importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            importer.importAnimation = false;
            importer.optimizeGameObjects = false;
            importer.preserveHierarchy = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            // Unity 2022.3 ModelImporter has no importVertexColors
            // property (CS1061 measured 2026-12-16); FBX vertex colours
            // are imported unconditionally, verified by the import audit.
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.generateSecondaryUV = false;
            importer.swapUVChannels = false;
            importer.isReadable = true;   // slot decoding and counts read it
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!IsViewmodel)
                return;
            // Read-back, printed once per import: the next-boot checklist
            // compares this against the bpy export manifest.
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            int triangles = 0;
            for (int i = 0; i < renderers.Length; i++)
                triangles += ViewmodelMeshData.TriangleCount(
                    ViewmodelMeshData.MeshOf(renderers[i]));
            Debug.Log("[Viewmodels] Imported " + assetPath + ": " + triangles
                + " triangles, " + renderers.Length + " renderers, scale "
                + root.transform.localScale + ".");
        }
    }
}
