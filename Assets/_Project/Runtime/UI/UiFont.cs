using System;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// A font that can actually draw Chinese.
    ///
    /// Unity's built-in LegacyRuntime/Arial has no CJK glyphs, so a Chinese
    /// menu built on it renders as boxes or blanks in a Windows player.
    /// Bundling a CJK font would add ten megabytes and a licence to a
    /// source-only project, so instead this asks the OS what is installed
    /// and builds a dynamic font from the best Chinese face present -
    /// Microsoft YaHei on any normal Chinese Windows, SimHei or Noto Sans
    /// CJK elsewhere - with the built-in font only as a last resort so the
    /// game still opens (in English-looking boxes) on a machine with no
    /// Chinese font at all. The chosen name is logged, because "the menu
    /// is blank" should be a one-line diagnosis.
    /// </summary>
    public static class UiFont
    {
        private static readonly string[] Preferred =
        {
            "Microsoft YaHei UI", "Microsoft YaHei", "微软雅黑",
            "SimHei", "黑体", "Noto Sans CJK SC", "Noto Sans SC",
            "Microsoft JhengHei UI", "Microsoft JhengHei", "SimSun", "宋体",
            "PingFang SC", "Hiragino Sans GB", "WenQuanYi Micro Hei"
        };

        private static Font _cached;

        public static Font Load()
        {
            if (_cached != null)
                return _cached;

            string chosen = null;
            try
            {
                string[] installed = Font.GetOSInstalledFontNames();
                if (installed != null)
                {
                    for (int i = 0; i < Preferred.Length && chosen == null; i++)
                    {
                        for (int j = 0; j < installed.Length; j++)
                        {
                            if (string.Equals(installed[j], Preferred[i],
                                    StringComparison.OrdinalIgnoreCase))
                            {
                                chosen = installed[j];
                                break;
                            }
                        }
                    }
                    // Regional variants ("Microsoft YaHei UI Light" and kin).
                    if (chosen == null)
                    {
                        for (int j = 0; j < installed.Length; j++)
                        {
                            string name = installed[j];
                            if (name.IndexOf("YaHei", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("SimHei", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("CJK", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                chosen = name;
                                break;
                            }
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Stage4] Could not list OS fonts: " + exception.Message);
            }

            if (chosen != null)
            {
                // The array form keeps a fallback chain inside the dynamic
                // font itself, for any glyph the first face lacks.
                _cached = Font.CreateDynamicFontFromOSFont(
                    new[] { chosen, "Microsoft YaHei", "SimHei", "Arial" }, 32);
            }
            if (_cached == null)
            {
                _cached = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" }, 32);
                chosen = "OS fallback chain";
            }
            if (_cached == null)
            {
                _cached = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_cached == null)
                    _cached = Resources.GetBuiltinResource<Font>("Arial.ttf");
                chosen = "built-in (no Chinese glyphs - install a Chinese font)";
            }

            Debug.Log("[Stage4] UI font: " + chosen);
            return _cached;
        }
    }
}
