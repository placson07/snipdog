using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SnipDog
{
    public sealed class ThemePalette
    {
        public string Name { get; set; }
        public bool IsDark { get; set; }
        public bool IsHighContrast { get; set; }

        public Color WindowBg { get; set; }
        public Color TopBarBg { get; set; }
        public Color GroupBg { get; set; }
        public Color GroupBorder { get; set; }
        public Color Divider { get; set; }
        public Color CanvasBg { get; set; }
        public Color CanvasFrame { get; set; }
        public Color StatusBg { get; set; }
        public Color StatusFg { get; set; }
        public Color InputBg { get; set; }
        public Color InputFg { get; set; }

        public Color TextPrimary { get; set; }
        public Color TextSecondary { get; set; }
        public Color GroupTitleFg { get; set; }
        public Color ErrorFg { get; set; }

        public Color ButtonBg { get; set; }
        public Color ButtonFg { get; set; }
        public Color ButtonBorder { get; set; }
        public Color ButtonHoverBg { get; set; }
        public Color ButtonDownBg { get; set; }

        public Color SelectedBg { get; set; }
        public Color SelectedFg { get; set; }
        public Color SelectedBorder { get; set; }

        public Color PrimaryBg { get; set; }
        public Color PrimaryFg { get; set; }
        public Color SuccessBg { get; set; }
        public Color SuccessFg { get; set; }
        public Color AccentBg { get; set; }
        public Color AccentFg { get; set; }

        public Color DisabledFg { get; set; }
        public Color ToastBg { get; set; }
        public Color ToastFg { get; set; }
        public Color BannerBg { get; set; }
        public Color BannerFg { get; set; }
        public Color BannerBtnBg { get; set; }
        public Color BannerBtnFg { get; set; }
    }

    public static class ThemeManager
    {
        public const string ModeSystem = "system";
        public const string ModeLight = "light";
        public const string ModeDark = "dark";

        public static string NormalizeMode(string mode)
        {
            string m = (mode ?? ModeSystem).Trim().ToLowerInvariant();
            if (m == ModeLight || m == ModeDark || m == ModeSystem) return m;
            return ModeSystem;
        }

        public static bool IsSystemDarkMode()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val != null)
                        {
                            return Convert.ToInt32(val) == 0;
                        }
                    }
                }
            }
            catch { }
            return true;
        }

        public static ThemePalette Resolve(string mode)
        {
            if (SystemInformation.HighContrast)
                return CreateHighContrast();

            string norm = NormalizeMode(mode);
            if (norm == ModeLight) return CreateLight();
            if (norm == ModeDark) return CreateDark();
            return IsSystemDarkMode() ? CreateDark() : CreateLight();
        }

        public static ThemePalette CreateLight()
        {
            return new ThemePalette
            {
                Name = "Light",
                IsDark = false,
                WindowBg = H("#F1F5F9"),
                TopBarBg = H("#FFFFFF"),
                GroupBg = H("#FFFFFF"),
                GroupBorder = H("#CBD5E1"),
                Divider = H("#CBD5E1"),
                CanvasBg = H("#E2E8F0"),
                CanvasFrame = H("#94A3B8"),
                StatusBg = H("#E2E8F0"),
                StatusFg = H("#475569"),
                InputBg = H("#FFFFFF"),
                InputFg = H("#111827"),
                TextPrimary = H("#111827"),
                TextSecondary = H("#475569"),
                GroupTitleFg = H("#1E40AF"),
                ErrorFg = H("#B91C1C"),
                ButtonBg = H("#FFFFFF"),
                ButtonFg = H("#111827"),
                ButtonBorder = H("#CBD5E1"),
                ButtonHoverBg = H("#E2E8F0"),
                ButtonDownBg = H("#CBD5E1"),
                SelectedBg = H("#DBEAFE"),
                SelectedFg = H("#1E40AF"),
                SelectedBorder = H("#1D4ED8"),
                PrimaryBg = H("#B91C1C"),
                PrimaryFg = H("#FFFFFF"),
                SuccessBg = H("#15803D"),
                SuccessFg = H("#FFFFFF"),
                AccentBg = H("#1D4ED8"),
                AccentFg = H("#FFFFFF"),
                DisabledFg = H("#94A3B8"),
                ToastBg = H("#111827"),
                ToastFg = H("#F8FAFC"),
                BannerBg = H("#FEF3C7"),
                BannerFg = H("#78350F"),
                BannerBtnBg = H("#B45309"),
                BannerBtnFg = H("#FFFFFF")
            };
        }

        public static ThemePalette CreateDark()
        {
            return new ThemePalette
            {
                Name = "Dark",
                IsDark = true,
                WindowBg = H("#0F172A"),
                TopBarBg = H("#1E293B"),
                GroupBg = H("#1E293B"),
                GroupBorder = H("#475569"),
                Divider = H("#475569"),
                CanvasBg = H("#0B1120"),
                CanvasFrame = H("#334155"),
                StatusBg = H("#111827"),
                StatusFg = H("#CBD5E1"),
                InputBg = H("#111827"),
                InputFg = H("#F8FAFC"),
                TextPrimary = H("#F8FAFC"),
                TextSecondary = H("#CBD5E1"),
                GroupTitleFg = H("#93C5FD"),
                ErrorFg = H("#FCA5A5"),
                ButtonBg = H("#1E293B"),
                ButtonFg = H("#F8FAFC"),
                ButtonBorder = H("#475569"),
                ButtonHoverBg = H("#334155"),
                ButtonDownBg = H("#374151"),
                SelectedBg = H("#1E3A8A"),
                SelectedFg = H("#DBEAFE"),
                SelectedBorder = H("#93C5FD"),
                PrimaryBg = H("#B91C1C"),
                PrimaryFg = H("#FFFFFF"),
                SuccessBg = H("#15803D"),
                SuccessFg = H("#FFFFFF"),
                AccentBg = H("#1D4ED8"),
                AccentFg = H("#FFFFFF"),
                DisabledFg = H("#64748B"),
                ToastBg = H("#020617"),
                ToastFg = H("#F8FAFC"),
                BannerBg = H("#78350F"),
                BannerFg = H("#FEF3C7"),
                BannerBtnBg = H("#F59E0B"),
                BannerBtnFg = H("#111827")
            };
        }

        public static ThemePalette CreateHighContrast()
        {
            return new ThemePalette
            {
                Name = "HighContrast",
                IsDark = true,
                IsHighContrast = true,
                WindowBg = SystemColors.Window,
                TopBarBg = SystemColors.Control,
                GroupBg = SystemColors.Control,
                GroupBorder = SystemColors.WindowText,
                Divider = SystemColors.WindowText,
                CanvasBg = SystemColors.AppWorkspace,
                CanvasFrame = SystemColors.WindowText,
                StatusBg = SystemColors.Control,
                StatusFg = SystemColors.ControlText,
                InputBg = SystemColors.Window,
                InputFg = SystemColors.WindowText,
                TextPrimary = SystemColors.WindowText,
                TextSecondary = SystemColors.ControlText,
                GroupTitleFg = SystemColors.Highlight,
                ErrorFg = SystemColors.Highlight,
                ButtonBg = SystemColors.Control,
                ButtonFg = SystemColors.ControlText,
                ButtonBorder = SystemColors.WindowText,
                ButtonHoverBg = SystemColors.Highlight,
                ButtonDownBg = SystemColors.Highlight,
                SelectedBg = SystemColors.Highlight,
                SelectedFg = SystemColors.HighlightText,
                SelectedBorder = SystemColors.HighlightText,
                PrimaryBg = SystemColors.Highlight,
                PrimaryFg = SystemColors.HighlightText,
                SuccessBg = SystemColors.Highlight,
                SuccessFg = SystemColors.HighlightText,
                AccentBg = SystemColors.Highlight,
                AccentFg = SystemColors.HighlightText,
                DisabledFg = SystemColors.GrayText,
                ToastBg = SystemColors.Info,
                ToastFg = SystemColors.InfoText,
                BannerBg = SystemColors.Highlight,
                BannerFg = SystemColors.HighlightText,
                BannerBtnBg = SystemColors.Control,
                BannerBtnFg = SystemColors.ControlText
            };
        }

        public static bool IsLightColor(Color c)
        {
            double luma = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
            return luma > 0.6;
        }

        private static Color H(string hex)
        {
            return ColorTranslator.FromHtml(hex);
        }
    }
}
