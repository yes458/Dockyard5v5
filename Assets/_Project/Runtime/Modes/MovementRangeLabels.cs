using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining
{
    // Own file, class name = file name: a scene-serialised MonoBehaviour anywhere else serialises as a missing script (measured 2026-12-16, level0 corrupted).
    /// <summary>The dynamic OS font, re-applied to every label when the
    /// range wakes: the exe's lazy copy already has it, a saved scene
    /// cannot hold it, and a blank sign is the one failure this range
    /// must never ship.</summary>
    public sealed class MovementRangeLabels : MonoBehaviour
    {
        private void Awake()
        {
            Font font = UiFont.Load();
            Text[] labels = GetComponentsInChildren<Text>(true);
            for (int i = 0; i < labels.Length; i++)
                labels[i].font = font;
        }
    }
}
