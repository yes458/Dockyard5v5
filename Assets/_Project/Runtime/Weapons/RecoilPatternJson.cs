using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// A weapon's recoil pattern as JSON, for the calibration wall: export
    /// the steps in hand, edit or keep them beside a reference spray, and
    /// import them back. Import replaces the asset's step array in memory
    /// (in the editor that is the asset itself, dirty until saved; in a
    /// player it lasts the session), and because the firing path reads
    /// the array on every shot, the next shot already uses it.
    ///
    /// The file says which weapon it came from and import refuses a
    /// mismatch, an empty pattern and non-finite numbers whole - a bad
    /// file changes nothing rather than half a pattern.
    /// </summary>
    public static class RecoilPatternJson
    {
        [Serializable]
        public sealed class PatternFile
        {
            public string weapon = "";
            public bool flipRecoilYaw;
            public RecoilStep[] steps = new RecoilStep[0];
        }

        public static string Export(WeaponData weapon)
        {
            if (weapon == null)
                return "";
            PatternFile file = new PatternFile
            {
                weapon = weapon.DisplayName,
                flipRecoilYaw = weapon.FlipRecoilYaw,
                steps = weapon.RecoilSteps ?? new RecoilStep[0]
            };
            return JsonUtility.ToJson(file, true);
        }

        /// <returns>True only when the whole file was accepted.</returns>
        public static bool Import(WeaponData weapon, string json)
        {
            if (weapon == null || string.IsNullOrWhiteSpace(json))
                return false;
            PatternFile file;
            try
            {
                file = JsonUtility.FromJson<PatternFile>(json);
            }
            catch (Exception)
            {
                return false;
            }
            if (file == null || file.steps == null || file.steps.Length == 0 ||
                file.steps.Length > 200 ||
                !string.Equals(file.weapon, weapon.DisplayName,
                    StringComparison.Ordinal))
                return false;
            for (int i = 0; i < file.steps.Length; i++)
            {
                if (!IsFinite(file.steps[i].pitchKick) ||
                    !IsFinite(file.steps[i].yawKick))
                    return false;
            }
            weapon.RecoilSteps = file.steps;
            weapon.FlipRecoilYaw = file.flipRecoilYaw;
            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) &&
                Mathf.Abs(value) <= 30f;
        }
    }
}
