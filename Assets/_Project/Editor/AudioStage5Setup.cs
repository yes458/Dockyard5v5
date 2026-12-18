using UnityEditor;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>
    /// Stage-5D AudioManager values, applied on the real machine where
    /// ProjectSettings/AudioManager.asset actually exists (the cloud
    /// project carries only ProjectVersion.txt, so nothing here could
    /// be verified or pre-written there).
    ///
    /// DSP buffer: 256 requested, the same "best latency" Stage4Build
    /// already writes - deliberately not lowered. 256 is Unity's own
    /// low-latency preset; below the device floor the result is
    /// crackle, and only the REQUESTED size is written, never the
    /// granted m_DSPBufferSize Unity owns. The player log prints the
    /// granted size (AudioBus5).
    ///
    /// Real Voice Count: raised to 40 so the 40-source pool is 40 real
    /// voices instead of the common default 32 real + virtualised
    /// rest. Virtual voices are left alone. Every field is null-guarded
    /// and logged with its old value: if a Unity version renames one,
    /// this warns and changes nothing rather than failing a build.
    /// Not auto-run on load - the integrator calls Apply() from setup
    /// or the menu, once, on the real machine, and records the log.
    /// </summary>
    public static class AudioStage5Setup
    {
        public const int RequestedDspBuffer = 256;
        public const int RealVoices = 40;

        [MenuItem("FpsTraining/Stage 5/Apply Audio Settings (DSP 256, 40 real voices)")]
        public static void Apply()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(
                "ProjectSettings/AudioManager.asset");
            if (assets == null || assets.Length == 0 || assets[0] == null)
            {
                Debug.LogWarning("[Stage5] AudioManager.asset not found; " +
                                 "audio settings unchanged.");
                return;
            }
            SerializedObject so = new SerializedObject(assets[0]);
            SetInt(so, "m_RequestedDSPBufferSize", RequestedDspBuffer);
            SetInt(so, "m_RealVoiceCount", RealVoices);
            so.ApplyModifiedProperties();
            AudioConfiguration c = AudioSettings.GetConfiguration();
            Debug.Log("[Stage5] AudioManager applied. Editor now reports " +
                "DSP " + c.dspBufferSize + ", real voices " +
                c.numRealVoices + ", virtual " + c.numVirtualVoices +
                " (a restart may be needed before the editor honours it; " +
                "the player log is the evidence that counts).");
        }

        private static void SetInt(SerializedObject so, string name, int value)
        {
            SerializedProperty p = so.FindProperty(name);
            if (p == null)
            {
                Debug.LogWarning("[Stage5] AudioManager field " + name +
                                 " not found; left alone.");
                return;
            }
            Debug.Log("[Stage5] AudioManager " + name + ": " + p.intValue +
                      " -> " + value);
            p.intValue = value;
        }
    }
}
