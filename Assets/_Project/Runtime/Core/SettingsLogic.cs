using System;
using System.Globalization;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Pure parsing and clamping for the settings screens. Kept free of
    /// PlayerPrefs and uGUI so setup-time validation can prove that typed
    /// numbers keep their decimals, bad text is rejected instead of
    /// crashing, and every crosshair value lands inside its real range.
    /// </summary>
    /// <summary>How the right mouse button aims. Click is 0 on purpose:
    /// it is the default, and an old player with no stored key (or a junk
    /// value) lands on click. Applies to ADS and the Operator scope alike;
    /// the knife's right click stays the heavy attack either way.</summary>
    public enum AimInputMode
    {
        Click = 0,
        Hold = 1
    }

    public static class SettingsInput
    {
        /// <summary>Only a stored 1 means hold; missing or junk is click.</summary>
        public static AimInputMode AimInputModeFromStored(int stored)
        {
            return stored == (int)AimInputMode.Hold
                ? AimInputMode.Hold : AimInputMode.Click;
        }

        /// <summary>Parse a typed decimal and clamp it. Invariant culture on
        /// purpose: "0.35" must mean the same thing on every Windows locale.
        /// Empty text, letters, NaN and infinity are rejected.</summary>
        public static bool TryParseClamped(string text, float min, float max, out float value)
        {
            value = 0f;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            float parsed;
            if (!float.TryParse(text.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out parsed))
                return false;
            if (float.IsNaN(parsed) || float.IsInfinity(parsed))
                return false;
            value = Mathf.Clamp(parsed, min, max);
            return true;
        }

        public static string Format(float value, int decimals)
        {
            return value.ToString("F" + Mathf.Clamp(decimals, 0, 6),
                CultureInfo.InvariantCulture);
        }

        /// <summary>Accept "#33FF99" or "33ff99"; always hand back the
        /// canonical upper-case form with the hash.</summary>
        public static bool TryParseHexColour(string text, out string canonical, out Color colour)
        {
            canonical = null;
            colour = Color.white;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string hex = text.Trim();
            if (hex.StartsWith("#", StringComparison.Ordinal))
                hex = hex.Substring(1);
            if (hex.Length != 6)
                return false;
            int rgb;
            if (!int.TryParse(hex, NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out rgb))
                return false;
            canonical = "#" + hex.ToUpperInvariant();
            colour = new Color(
                ((rgb >> 16) & 0xFF) / 255f,
                ((rgb >> 8) & 0xFF) / 255f,
                (rgb & 0xFF) / 255f, 1f);
            return true;
        }

        public static Color ColourFromHex(string text, Color fallback)
        {
            string canonical;
            Color colour;
            return TryParseHexColour(text, out canonical, out colour) ? colour : fallback;
        }

        /// <summary>The player's aim multiplier rides on top of the weapon's
        /// built-in one, so 1.0000 is exactly the old feel and the Operator
        /// scope stays slower than a rifle ADS at the same user value.</summary>
        public static float AimSensitivity(float weaponMultiplier, float userMultiplier)
        {
            return Mathf.Clamp(weaponMultiplier * Mathf.Clamp(userMultiplier, 0.1f, 3f),
                0.01f, 4f);
        }
    }

    /// <summary>
    /// One crosshair, in reference pixels at 1920x1080. Offsets are the gap
    /// from the centre to the inner edge of a line, opacities are percent.
    /// Every field here is drawn by CrosshairView; there are no decorative
    /// switches that do nothing in game.
    /// </summary>
    [Serializable]
    public sealed class CrosshairSettings
    {
        public const string DefaultColourHex = "#33FF99";

        public string ColourHex = DefaultColourHex;
        public bool ShowDynamicSpread = true;

        public bool DotEnabled = true;
        public float DotSize = 2f;
        public float DotOpacity = 95f;

        public bool InnerEnabled = true;
        public float InnerLength = 12f;
        public float InnerThickness = 2f;
        public float InnerOffset = 6f;
        public float InnerOpacity = 95f;

        public bool OuterEnabled = false;
        public float OuterLength = 8f;
        public float OuterThickness = 2f;
        public float OuterOffset = 26f;
        public float OuterOpacity = 60f;

        public bool OutlineEnabled = true;
        public float OutlineThickness = 1f;
        public float OutlineOpacity = 80f;

        public Color Colour
        {
            get { return SettingsInput.ColourFromHex(ColourHex, new Color(0.2f, 1f, 0.6f)); }
        }

        public static CrosshairSettings Defaults()
        {
            return new CrosshairSettings();
        }

        public void CopyFrom(CrosshairSettings other)
        {
            if (other == null)
                return;
            ColourHex = other.ColourHex;
            ShowDynamicSpread = other.ShowDynamicSpread;
            DotEnabled = other.DotEnabled;
            DotSize = other.DotSize;
            DotOpacity = other.DotOpacity;
            InnerEnabled = other.InnerEnabled;
            InnerLength = other.InnerLength;
            InnerThickness = other.InnerThickness;
            InnerOffset = other.InnerOffset;
            InnerOpacity = other.InnerOpacity;
            OuterEnabled = other.OuterEnabled;
            OuterLength = other.OuterLength;
            OuterThickness = other.OuterThickness;
            OuterOffset = other.OuterOffset;
            OuterOpacity = other.OuterOpacity;
            OutlineEnabled = other.OutlineEnabled;
            OutlineThickness = other.OutlineThickness;
            OutlineOpacity = other.OutlineOpacity;
            Clamp();
        }

        public void Clamp()
        {
            string canonical;
            Color colour;
            ColourHex = SettingsInput.TryParseHexColour(ColourHex, out canonical, out colour)
                ? canonical : DefaultColourHex;
            DotSize = Mathf.Clamp(DotSize, 1f, 12f);
            DotOpacity = Mathf.Clamp(DotOpacity, 0f, 100f);
            InnerLength = Mathf.Clamp(InnerLength, 1f, 40f);
            InnerThickness = Mathf.Clamp(InnerThickness, 1f, 12f);
            InnerOffset = Mathf.Clamp(InnerOffset, 0f, 60f);
            InnerOpacity = Mathf.Clamp(InnerOpacity, 0f, 100f);
            OuterLength = Mathf.Clamp(OuterLength, 1f, 40f);
            OuterThickness = Mathf.Clamp(OuterThickness, 1f, 12f);
            OuterOffset = Mathf.Clamp(OuterOffset, 0f, 90f);
            OuterOpacity = Mathf.Clamp(OuterOpacity, 0f, 100f);
            OutlineThickness = Mathf.Clamp(OutlineThickness, 0f, 6f);
            OutlineOpacity = Mathf.Clamp(OutlineOpacity, 0f, 100f);
        }
    }

    /// <summary>
    /// Own compact crosshair code: FPSX1;RRGGBB;dynamic;dot...;inner...;
    /// outer...;outline... with 0/1 switches and invariant decimals.
    /// Strict field count and finite numbers; out-of-range values clamp
    /// through CrosshairSettings.Clamp, junk is rejected whole.
    /// </summary>
    public static class CrosshairCode
    {
        public const string Header = "FPSX1";
        private const int FieldCount = 19;

        public static string Export(CrosshairSettings c)
        {
            if (c == null) c = CrosshairSettings.Defaults();
            c.Clamp();
            return string.Join(";", new[]
            {
                Header, c.ColourHex.Substring(1), Bit(c.ShowDynamicSpread),
                Bit(c.DotEnabled), Num(c.DotSize), Num(c.DotOpacity),
                Bit(c.InnerEnabled), Num(c.InnerLength), Num(c.InnerThickness),
                Num(c.InnerOffset), Num(c.InnerOpacity),
                Bit(c.OuterEnabled), Num(c.OuterLength), Num(c.OuterThickness),
                Num(c.OuterOffset), Num(c.OuterOpacity),
                Bit(c.OutlineEnabled), Num(c.OutlineThickness), Num(c.OutlineOpacity)
            });
        }

        public static bool TryImport(string text, out CrosshairSettings result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string[] f = text.Trim().Split(';');
            if (f.Length != FieldCount ||
                !string.Equals(f[0].Trim(), Header, StringComparison.OrdinalIgnoreCase))
                return false;
            string canonical; Color colour;
            if (!SettingsInput.TryParseHexColour(f[1], out canonical, out colour))
                return false;
            bool[] bits = new bool[5];
            int[] bitAt = { 2, 3, 6, 11, 16 };
            for (int i = 0; i < bitAt.Length; i++)
            {
                string v = f[bitAt[i]].Trim();
                if (v != "0" && v != "1") return false;
                bits[i] = v == "1";
            }
            float[] n = new float[FieldCount];
            int[] numAt = { 4, 5, 7, 8, 9, 10, 12, 13, 14, 15, 17, 18 };
            for (int i = 0; i < numAt.Length; i++)
            {
                float v;
                if (!float.TryParse(f[numAt[i]].Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out v) ||
                    float.IsNaN(v) || float.IsInfinity(v))
                    return false;
                n[numAt[i]] = v;
            }
            CrosshairSettings c = new CrosshairSettings
            {
                ColourHex = canonical, ShowDynamicSpread = bits[0],
                DotEnabled = bits[1], DotSize = n[4], DotOpacity = n[5],
                InnerEnabled = bits[2], InnerLength = n[7], InnerThickness = n[8],
                InnerOffset = n[9], InnerOpacity = n[10],
                OuterEnabled = bits[3], OuterLength = n[12], OuterThickness = n[13],
                OuterOffset = n[14], OuterOpacity = n[15],
                OutlineEnabled = bits[4], OutlineThickness = n[17], OutlineOpacity = n[18]
            };
            c.Clamp();
            result = c;
            return true;
        }

        private static string Bit(bool value) { return value ? "1" : "0"; }
        private static string Num(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
