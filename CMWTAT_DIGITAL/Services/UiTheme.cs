using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace CMWTAT_DIGITAL.Services
{
    public enum ThemeMode
    {
        System = 0,
        Dark = 1,
        Light = 2
    }

    /// <summary>
    /// 应用的极简主题：黑白蓝配色、纯扁平（无阴影）。主题切换时直接替换 App 级画刷资源，
    /// 界面里全部用 DynamicResource 引用，切换后实时生效。
    /// </summary>
    public static class UiTheme
    {
        private static readonly Dictionary<string, string> LightPalette = new Dictionary<string, string>
        {
            { "BgBrush",            "#FFFFFF" },
            { "SurfaceBrush",       "#FFFFFF" },
            { "SubtleBrush",        "#F4F5F7" },
            { "TrackBrush",         "#F1F3F5" },
            { "ElevatedBrush",      "#FFFFFF" },
            { "BorderBrush",        "#E6E8EC" },
            { "BorderStrongBrush",  "#D3D7DE" },
            { "TextPrimaryBrush",   "#0B0C0E" },
            { "TextSecondaryBrush", "#6B7280" },
            { "AccentBrush",        "#2563EB" },
            { "AccentHoverBrush",   "#1D4ED8" },
            { "AccentPressedBrush", "#1E3A8A" },
            { "AccentSoftBrush",    "#EEF4FF" },
            { "AccentSoftBorderBrush", "#BFD3FF" },
            { "OnAccentBrush",      "#FFFFFF" },
            { "OverlayBrush",       "#66000000" }
        };

        private static readonly Dictionary<string, string> DarkPalette = new Dictionary<string, string>
        {
            { "BgBrush",            "#0B0D10" },
            { "SurfaceBrush",       "#111419" },
            { "SubtleBrush",        "#1A1E26" },
            { "TrackBrush",         "#15181E" },
            { "ElevatedBrush",      "#242A35" },
            { "BorderBrush",        "#222731" },
            { "BorderStrongBrush",  "#313846" },
            { "TextPrimaryBrush",   "#F5F6F8" },
            { "TextSecondaryBrush", "#8C95A6" },
            { "AccentBrush",        "#3B82F6" },
            { "AccentHoverBrush",   "#60A5FA" },
            { "AccentPressedBrush", "#2563EB" },
            { "AccentSoftBrush",    "#16233C" },
            { "AccentSoftBorderBrush", "#1E3A8A" },
            { "OnAccentBrush",      "#FFFFFF" },
            { "OverlayBrush",       "#A6000000" }
        };

        public static bool IsSystemDark()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object value = key.GetValue("AppsUseLightTheme");
                        if (value is int)
                        {
                            return (int)value == 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static bool ResolveDark(ThemeMode mode)
        {
            if (mode == ThemeMode.Dark) return true;
            if (mode == ThemeMode.Light) return false;
            return IsSystemDark();
        }

        private static SolidColorBrush MakeBrush(string hex)
        {
            Color color = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>把调色板写入 Application.Resources（覆盖 App.xaml / UiStyles.xaml 里的默认值）。</summary>
        public static void Apply(ThemeMode mode)
        {
            if (Application.Current == null) return;
            Dictionary<string, string> palette = ResolveDark(mode) ? DarkPalette : LightPalette;
            foreach (KeyValuePair<string, string> pair in palette)
            {
                Application.Current.Resources[pair.Key] = MakeBrush(pair.Value);
            }
        }

        /// <summary>维吾尔语、哈萨克语（阿拉伯字母）都是从右到左书写。</summary>
        public static bool IsRtlLanguage(string langCode)
        {
            if (string.IsNullOrEmpty(langCode)) return false;
            string code = langCode.ToLowerInvariant();
            return code == "ug" || code == "kk" || code == "ar" || code == "fa" || code == "ur";
        }

        /// <summary>按语言选择字体（带逐字形回退）。</summary>
        public static string GetFontFamilyName(string langCode)
        {
            string code = (langCode ?? "").ToLowerInvariant();
            switch (code)
            {
                case "ug":
                case "kk":
                    return "Microsoft Uighur, Tahoma, Segoe UI";
                case "zh":
                    return "Segoe UI, Microsoft YaHei UI";
                case "ja":
                    return "Segoe UI, Yu Gothic UI";
                default:
                    return "Segoe UI";
            }
        }
    }
}
