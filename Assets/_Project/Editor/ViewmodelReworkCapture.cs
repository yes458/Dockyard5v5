using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// The rework's screenshot matrix, for the next time the laptop is on.
    /// Written cloud-side 2026-12-16 and never run: no Unity, no imported
    /// model and no resolved Animation Rigging package existed when it
    /// was written, so nothing here is evidence of anything yet.
    ///
    ///   Unity -batchmode -quit -projectPath . -executeMethod
    ///     FpsTraining.EditorTools.ViewmodelReworkCapture.CaptureAll
    ///     [-captureOutput &lt;folder&gt;]
    ///
    /// Per weapon: FPS hip, 45 degree, ADS at the configured position
    /// (never aligned by ADSPoint - the low gun body is the acceptance),
    /// wrist and elbow close-ups where the bones exist, every clip the
    /// weapon has at 25/50/75 percent, and a socket-marker shot. Plus a
    /// text report: sockets present or missing, bones, renderer triangle
    /// counts split weapon/arms, and the clip durations against the
    /// WeaponData assets.
    ///
    /// Honest limit, stated in the report too: edit-mode renders do not
    /// evaluate the Animator or the RigBuilder graph, so these frames
    /// judge model, root pose, sockets and framing. IK behaviour, finger
    /// pose timing, one-frame target latency and clipping in motion need
    /// Play mode or the Viewer on the real machine.
    /// </summary>
    public static class ViewmodelReworkCapture
    {
        private const int Width = 1280;
        private const int Height = 720;
        private static readonly string[] Names =
            { "Vandal", "Phantom", "Operator", "Ghost", "Sheriff", "Knife" };
        private static readonly ViewmodelAnimationKind[] Kinds =
        {
            ViewmodelAnimationKind.Equip, ViewmodelAnimationKind.Holster,
            ViewmodelAnimationKind.Fire, ViewmodelAnimationKind.Reload,
            ViewmodelAnimationKind.ReloadEmpty, ViewmodelAnimationKind.Bolt,
            ViewmodelAnimationKind.Inspect, ViewmodelAnimationKind.Run,
            ViewmodelAnimationKind.KnifeLight, ViewmodelAnimationKind.KnifeHeavy
        };

        public static void CaptureAll()
        {
            Stage4Build.SetupProject();
            string output = ViewmodelCapture.GetCommandLineValue("-captureOutput");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(Directory.GetCurrentDirectory(),
                    "PreviewChecksUnity", "viewmodel-rework");
            Directory.CreateDirectory(output);

            GameObject overlayGo = GameObject.Find("Viewmodel Camera");
            if (overlayGo == null)
                throw new InvalidOperationException("Viewmodel Camera not in the generated scene.");
            Camera overlayCamera = overlayGo.GetComponent<Camera>();
            Transform overlay = overlayGo.transform;

            Camera camera = BuildCamera();
            RenderTexture target = new RenderTexture(Width, Height, 24,
                RenderTextureFormat.ARGB32);
            target.antiAliasing = 4;
            camera.targetTexture = target;
            StringBuilder report = new StringBuilder();
            report.AppendLine("Viewmodel rework capture - edit mode. Animator/RigBuilder");
            report.AppendLine("NOT evaluated: IK, finger timing and motion clipping need Play mode.");
            int shots = 0;
            List<GameObject> markers = new List<GameObject>();
            try
            {
                Transform[] roots = new Transform[Names.Length];
                for (int i = 0; i < Names.Length; i++)
                    roots[i] = WeaponViewmodels.FindDeep(overlay, Names[i] + " Viewmodel")
                        ?? WeaponViewmodels.FindDeep(overlay, Names[i]);

                for (int i = 0; i < Names.Length; i++)
                {
                    Transform root = roots[i];
                    report.AppendLine();
                    report.AppendLine("== " + Names[i] + (root == null ? "  ROOT MISSING" : ""));
                    if (root == null)
                        continue;
                    for (int j = 0; j < roots.Length; j++)
                        if (roots[j] != null)
                            roots[j].gameObject.SetActive(j == i);
                    WeaponData data = AssetDatabase.LoadAssetAtPath<WeaponData>(
                        "Assets/_Project/Config/" + Names[i] + ".asset");
                    Vector3 basePosition = root.localPosition;
                    Quaternion baseRotation = root.localRotation;
                    string prefix = Names[i].ToLowerInvariant();

                    ReportStructure(report, root, overlay, data, i);

                    PlaceAtOverlay(camera, overlay, overlayCamera);
                    camera.Render(); // discarded warm render, as the old capture
                    Save(camera, target, Path.Combine(output, prefix + "-fps-hip.png")); shots++;

                    // 45 degrees: the root turned, lens unchanged.
                    root.localRotation = baseRotation * Quaternion.Euler(0f, -45f, 0f);
                    Save(camera, target, Path.Combine(output, prefix + "-45.png")); shots++;
                    root.localRotation = baseRotation;

                    if (i != ViewmodelAnimationLogic.Knife &&
                        i != ViewmodelAnimationLogic.Operator)
                    {
                        // ADS position comes from the rig's serialised array
                        // (the configured position); ADSPoint aligns nothing.
                        root.localPosition = AdsPosition(overlayGo, i, basePosition);
                        root.localRotation = Quaternion.identity;
                        Save(camera, target, Path.Combine(output, prefix + "-ads.png")); shots++;
                        root.localPosition = basePosition;
                        root.localRotation = baseRotation;
                    }

                    shots += Closeup(camera, target, overlay, root,
                        new[] { "Hand_R", "Hand_L" }, output, prefix + "-wrist.png");
                    shots += Closeup(camera, target, overlay, root,
                        new[] { "Forearm_R", "Forearm_L" }, output, prefix + "-elbow.png");
                    PlaceAtOverlay(camera, overlay, overlayCamera);

                    for (int k = 0; k < Kinds.Length; k++)
                    {
                        if (!ViewmodelAnimationLogic.Has(i, Kinds[k], data))
                            continue;
                        float seconds = ViewmodelAnimationLogic.Duration(Kinds[k], data);
                        float[] at = { 0.25f, 0.5f, 0.75f };
                        for (int f = 0; f < at.Length; f++)
                        {
                            ViewmodelPose pose = ViewmodelAnimationLogic.Sample(
                                i, Kinds[k], seconds > 0f ? seconds * at[f] : at[f], data);
                            root.localPosition = basePosition + pose.Position;
                            root.localRotation = baseRotation * Quaternion.Euler(pose.Euler);
                            Save(camera, target, Path.Combine(output,
                                prefix + "-" + Kinds[k].ToString().ToLowerInvariant() +
                                "-" + (int)(at[f] * 100f) + ".png"));
                            shots++;
                        }
                    }
                    root.localPosition = basePosition;
                    root.localRotation = baseRotation;

                    for (int s = 0; s < WeaponViewmodels.SocketNames.Length; s++)
                    {
                        Transform socket = WeaponViewmodels.FindDeep(root,
                            WeaponViewmodels.SocketNames[s]);
                        if (socket == null)
                            continue;
                        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        marker.name = "CaptureSocket_" + WeaponViewmodels.SocketNames[s];
                        marker.layer = GameLayers.Viewmodel;
                        UnityEngine.Object.DestroyImmediate(marker.GetComponent<Collider>());
                        marker.transform.position = socket.position;
                        marker.transform.localScale = Vector3.one * 0.012f;
                        markers.Add(marker);
                    }
                    Save(camera, target, Path.Combine(output, prefix + "-sockets.png")); shots++;
                    for (int m = 0; m < markers.Count; m++)
                        UnityEngine.Object.DestroyImmediate(markers[m]);
                    markers.Clear();
                }
            }
            finally
            {
                for (int m = 0; m < markers.Count; m++)
                    if (markers[m] != null)
                        UnityEngine.Object.DestroyImmediate(markers[m]);
                report.AppendLine();
                report.AppendLine("shots: " + shots);
                report.AppendLine("Still owed on the real machine: Play-mode IK/finger/clipping,");
                report.AppendLine("Viewer by hand, Bot TP, GC and frame time, human feel.");
                File.WriteAllText(Path.Combine(output, "viewmodel-rework-capture.txt"),
                    report.ToString());
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }
            Debug.Log("[Stage4] Viewmodel rework capture: " + shots + " shots in " + output);
        }

        private static void ReportStructure(StringBuilder report, Transform root,
            Transform overlay, WeaponData data, int weapon)
        {
            for (int s = 0; s < WeaponViewmodels.SocketNames.Length; s++)
            {
                Transform socket = WeaponViewmodels.FindDeep(root,
                    WeaponViewmodels.SocketNames[s]);
                report.AppendLine("  socket " + WeaponViewmodels.SocketNames[s] +
                    (socket == null ? " MISSING"
                        : " " + root.InverseTransformPoint(socket.position).ToString("0.000")));
            }
            // Arms are the shared GloveArmsRoot sibling, not a weapon child.
            Transform arms = WeaponViewmodels.FindDeep(overlay, "GloveArmsRoot");
            string[] bones = GloveArmRig.AllBoneNames();
            for (int b = 0; b < bones.Length; b++)
                if (arms == null || WeaponViewmodels.FindDeep(arms, bones[b]) == null)
                    report.AppendLine("  bone " + bones[b] + " MISSING");
            int weaponTris = 0, armTris = 0;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Mesh mesh = null;
                SkinnedMeshRenderer skinned = renderers[r] as SkinnedMeshRenderer;
                MeshFilter filter = renderers[r].GetComponent<MeshFilter>();
                if (skinned != null) mesh = skinned.sharedMesh;
                else if (filter != null) mesh = filter.sharedMesh;
                if (mesh == null) continue;
                weaponTris += ViewmodelMeshData.TriangleCount(mesh);
            }
            if (arms != null)
                armTris = ViewmodelMeshData.Measure(arms).Triangles;
            report.AppendLine("  triangles weapon=" + weaponTris + " arms=" + armTris +
                " (imported renderer meshes, the final count)");
            if (data == null)
            {
                report.AppendLine("  WeaponData MISSING");
                return;
            }
            for (int k = 0; k < Kinds.Length; k++)
                if (ViewmodelAnimationLogic.Has(weapon, Kinds[k], data))
                    report.AppendLine("  clip " + Kinds[k] + " " +
                        ViewmodelAnimationLogic.Duration(Kinds[k], data).ToString("0.000") + "s");
            report.AppendLine("  data equip=" + data.EquipTime + " reload=" + data.ReloadTime +
                " interval=" + data.FireInterval.ToString("0.000") + " bolt=" + data.BoltTime);
        }

        private static Vector3 AdsPosition(GameObject overlayGo, int index, Vector3 fallback)
        {
            WeaponViewmodels rig = overlayGo.GetComponent<WeaponViewmodels>();
            if (rig != null)
            {
                SerializedObject so = new SerializedObject(rig);
                SerializedProperty ads = so.FindProperty("_adsPositions");
                if (ads != null && index < ads.arraySize)
                    return ads.GetArrayElementAtIndex(index).vector3Value;
            }
            return fallback;
        }

        private static int Closeup(Camera camera, RenderTexture target, Transform overlay,
            Transform root, string[] boneNames, string output, string file)
        {
            Transform bone = null;
            for (int i = 0; i < boneNames.Length && bone == null; i++)
                bone = WeaponViewmodels.FindDeep(root, boneNames[i])
                    ?? WeaponViewmodels.FindDeep(overlay, boneNames[i]);
            if (bone == null)
                return 0;
            camera.transform.position = bone.position +
                overlay.TransformDirection(new Vector3(-0.10f, 0.06f, -0.16f));
            camera.transform.LookAt(bone.position, overlay.up);
            camera.fieldOfView = 35f;
            Save(camera, target, Path.Combine(output, file));
            return 1;
        }

        private static Camera BuildCamera()
        {
            GameObject go = new GameObject("Viewmodel Rework Capture Camera");
            Camera camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.36f, 0.42f, 0.47f);
            camera.cullingMask = 1 << GameLayers.Viewmodel;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 10f;
            camera.allowHDR = true;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Base;
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            return camera;
        }

        private static void PlaceAtOverlay(Camera camera, Transform overlay, Camera overlayCamera)
        {
            camera.transform.position = overlay.position;
            camera.transform.rotation = overlay.rotation;
            camera.fieldOfView = overlayCamera.fieldOfView;
            camera.nearClipPlane = overlayCamera.nearClipPlane;
            camera.farClipPlane = overlayCamera.farClipPlane;
        }

        private static void Save(Camera camera, RenderTexture target, string path)
        {
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
            RenderTexture.active = previous;
            Color marker = new Color(0f, 1f, 0.85f);
            for (int d = -9; d <= 9; d++)
            {
                if (Mathf.Abs(d) < 3) continue;
                image.SetPixel(Width / 2 + d, Height / 2, marker);
                image.SetPixel(Width / 2, Height / 2 + d, marker);
            }
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            Debug.Log("[Stage4] Captured " + path);
        }
    }
}
