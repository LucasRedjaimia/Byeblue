using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace WinCrashDoctor
{
    public static class ThemeManager
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static AppThemeMode CurrentMode = AppThemeMode.SystemAuto;
        public static bool IsDark { get; private set; }

        private static ResourceDictionary _baseControlStyles;

        public static bool IsWindowsUsingLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val != null)
                            return Convert.ToInt32(val) != 0;
                    }
                }
            }
            catch (Exception ex) { Log.Warn(ex); }
            return true;
        }

        public static SolidColorBrush Hex(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        public static void ApplyTheme(Window win, AppThemeMode mode)
        {
            CurrentMode = mode;
            bool dark = (mode == AppThemeMode.Dark) || (mode == AppThemeMode.SystemAuto && !IsWindowsUsingLightTheme());
            IsDark = dark;

            EnsureControlStylesLoaded(win);

            ResourceDictionary r = win.Resources;
            HighContrastApplied = SystemParameters.HighContrast || ForceHighContrast;
            if (HighContrastApplied)
            {
                // Windows contrast theme: its colours win over the app's own (light / dark choice ignored).
                ApplyHighContrast(r);
                IsDark = Luminance(SystemColors.WindowColor) < 0.4;
                ApplyTitleBarTheme(win, IsDark);
                return;
            }
            // Windows 11 palette: neutral greys, translucent layers over the acrylic window, one accent.
            // BgShell is the solid window colour when Windows gives no transparency; ToastBg is for opaque flyouts.
            // The menu shows the window material, under a veil (see below) as thin as readable text allows over the brightest
            // desktop. BgLayer, behind the pages, keeps only a tint of it: that is where people read. The self-test checks both.
            if (dark)
            {
                r["BgShell"]       = Hex("#202020");
                r["BgLayer"]       = Hex("#B8262626");
                r["BgCard"]        = Hex("#0DFFFFFF");
                r["BgSubtle"]      = Hex("#0FFFFFFF");
                r["BgInput"]       = Hex("#0FFFFFFF");
                r["BorderCard"]    = Hex("#17FFFFFF");
                r["BorderStrong"]  = Hex("#33FFFFFF");
                r["TextPrimary"]   = Hex("#FFFFFF");
                r["TextSecondary"] = Hex("#D9D9D9");
                r["TextMuted"]     = Hex("#D0D0D0");
                r["Accent"]        = Hex("#60CDFF");
                r["AccentSoftBg"]  = Hex("#14FFFFFF");
                r["AccentText"]    = Hex("#99EBFF");
                r["OnAccent"]      = Hex("#000000");
                r["SuccessFg"]     = Hex("#7ED672");
                r["SuccessSoftBg"] = Hex("#393D1B");
                r["SuccessBorder"] = Hex("#17FFFFFF");
                r["WarnFg"]        = Hex("#FCD15B");
                r["WarnSoftBg"]    = Hex("#433519");
                r["WarnBorder"]    = Hex("#17FFFFFF");
                r["DangerFg"]      = Hex("#FFB3BB");
                r["DangerSoftBg"]  = Hex("#442726");
                r["DangerBorder"]  = Hex("#17FFFFFF");
                r["HoverOverlay"]  = Hex("#0FFFFFFF");
                r["PressOverlay"]  = Hex("#0AFFFFFF");
                r["FocusRing"]     = Hex("#FFFFFF");
                r["ToastBg"]       = Hex("#2C2C2C");
                r["ScrimBg"]       = Hex("#66000000");
            }
            else
            {
                r["BgShell"]       = Hex("#F3F3F3");
                r["BgLayer"]       = Hex("#B8F9F9F9");
                r["BgCard"]        = Hex("#80FFFFFF");
                r["BgSubtle"]      = Hex("#0A000000");
                r["BgInput"]       = Hex("#B3FFFFFF");
                r["BorderCard"]    = Hex("#12000000");
                r["BorderStrong"]  = Hex("#2B000000");
                r["TextPrimary"]   = Hex("#1B1B1B");
                r["TextSecondary"] = Hex("#4A4A4A");
                r["TextMuted"]     = Hex("#505050");
                r["Accent"]        = Hex("#005FB8");
                r["AccentSoftBg"]  = Hex("#0F000000");
                r["AccentText"]    = Hex("#003E92");
                r["OnAccent"]      = Hex("#FFFFFF");
                r["SuccessFg"]     = Hex("#0F6B0F");
                r["SuccessSoftBg"] = Hex("#DFF6DD");
                r["SuccessBorder"] = Hex("#12000000");
                r["WarnFg"]        = Hex("#8A5000");
                r["WarnSoftBg"]    = Hex("#FFF4CE");
                r["WarnBorder"]    = Hex("#12000000");
                r["DangerFg"]      = Hex("#B3261A");
                r["DangerSoftBg"]  = Hex("#FDE7E9");
                r["DangerBorder"]  = Hex("#12000000");
                r["HoverOverlay"]  = Hex("#0A000000");
                r["PressOverlay"]  = Hex("#12000000");
                r["FocusRing"]     = Hex("#1B1B1B");
                r["ToastBg"]       = Hex("#F9F9F9");
                r["ScrimBg"]       = Hex("#4D000000");
            }
            UseWindowsAccent(r, dark);
            r["Clear"] = Brushes.Transparent;
            r["Grain"] = MakeGrain(VisualTreeHelper.GetDpi(win).DpiScaleX);

            ApplyTitleBarTheme(win, dark);
        }

        /// <summary>Laid over the acrylic only: over the solid window colour there is nothing to calm down.</summary>
        internal static SolidColorBrush Veil(bool dark) { return Hex(dark ? "#9E0C0C0C" : "#80FFFFFF"); }

        /// <summary>
        /// Accent colour chosen in Windows (Settings › Personalisation › Colours), in the shades Windows itself uses:
        /// the app's blue stays when it cannot be read, or when a shade would make text hard to read.
        /// </summary>
        private static void UseWindowsAccent(ResourceDictionary r, bool dark)
        {
            try
            {
                byte[] p;
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                    p = key == null ? null : key.GetValue("AccentPalette") as byte[];
                if (p == null || p.Length < 28) return; // light 3, 2, 1, base, dark 1, 2, 3: 4 bytes each
                Func<int, Color> shade = i => Color.FromRgb(p[i * 4], p[i * 4 + 1], p[i * 4 + 2]);
                Color fill = shade(dark ? 1 : 4), text = shade(dark ? 0 : 5);
                Color onFill = ((SolidColorBrush)r["OnAccent"]).Color, window = ((SolidColorBrush)r["BgShell"]).Color;
                if (MainWindow.Contrast(onFill, fill) < 4.5 || MainWindow.Contrast(text, window) < 5.5) return;
                r["Accent"] = Frozen(new SolidColorBrush(fill));
                r["AccentText"] = Frozen(new SolidColorBrush(text));
            }
            catch (Exception ex) { Log.Warn(ex); }
        }

        /// <summary>
        /// Fine film grain laid over the window material, behind the content. Generated (same tile every time) rather
        /// than shipped as an image, one grain per physical pixel whatever the display scaling.
        /// </summary>
        private static Brush MakeGrain(double scale)
        {
            const int n = 256;
            var px = new byte[n * n * 4];
            var rnd = new Random(8);
            for (int i = 0; i < px.Length; i += 4)
            {
                bool white = rnd.Next(2) == 0;
                px[i] = px[i + 1] = px[i + 2] = (byte)(white ? 255 : 0);
                px[i + 3] = (byte)rnd.Next(2); // barely there: more than this hurts reading
            }
            var tile = System.Windows.Media.Imaging.BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4);
            tile.Freeze();
            double side = n / Math.Max(1, scale);
            var b = new ImageBrush(tile) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, side, side), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            b.Freeze();
            return b;
        }

        /// <summary>Capture harness only (--high-contrast): use the contrast palette with the current system colours.</summary>
        public static bool ForceHighContrast;

        /// <summary>True when the last ApplyTheme used the Windows contrast theme colours.</summary>
        public static bool HighContrastApplied { get; private set; }

        /// <summary>
        /// Palette from the Windows contrast theme (Settings › Accessibility › Contrast themes): every token maps
        /// to a system colour, so text, links, selection and borders keep the user's chosen pairs. Status colours
        /// (success / warning / danger) are not used to carry meaning there: icons and labels already do.
        /// </summary>
        private static void ApplyHighContrast(ResourceDictionary r)
        {
            Brush window = SystemColors.WindowBrush, text = SystemColors.WindowTextBrush;
            Brush highlight = SystemColors.HighlightBrush, onHighlight = SystemColors.HighlightTextBrush;
            Brush link = SystemColors.HotTrackBrush, button = SystemColors.ControlBrush;

            r["BgShell"] = window; r["BgLayer"] = window; r["Grain"] = Brushes.Transparent; r["Clear"] = window; r["BgCard"] = window;
            r["BgSubtle"] = button; r["BgInput"] = window;
            r["BorderCard"] = text; r["BorderStrong"] = text;

            r["TextPrimary"] = text; r["TextSecondary"] = text; r["TextMuted"] = text;

            r["Accent"] = highlight; r["AccentSoftBg"] = window; r["AccentText"] = link; r["OnAccent"] = onHighlight;

            foreach (string tone in new[] { "Success", "Warn", "Danger" })
            {
                r[tone + "Fg"] = text;
                r[tone + "SoftBg"] = window;
                r[tone + "Border"] = text;
            }

            Color hl = SystemColors.HighlightColor;
            r["HoverOverlay"] = Frozen(new SolidColorBrush(Color.FromArgb(0x40, hl.R, hl.G, hl.B)));
            r["PressOverlay"] = Frozen(new SolidColorBrush(Color.FromArgb(0x70, hl.R, hl.G, hl.B)));
            r["FocusRing"] = text;
            r["ToastBg"] = window;
            Color w = SystemColors.WindowColor;
            r["ScrimBg"] = Frozen(new SolidColorBrush(Color.FromArgb(0xB0, w.R, w.G, w.B)));
        }

        private static Brush Frozen(SolidColorBrush b) { b.Freeze(); return b; }

        private static double Luminance(Color c) { return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0; }

        public static void ApplyTitleBarTheme(Window win, bool dark)
        {
            try
            {
                // Dark caption attribute + acrylic / solid backdrop (no-op until the HWND exists).
                WindowShell.ApplyBackdrop(win);
            }
            catch (Exception ex) { Log.Warn(ex); }
        }

        private static void EnsureControlStylesLoaded(Window win)
        {
            if (_baseControlStyles != null) return;
            KeyboardCues.Install();

            _baseControlStyles = new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Byeblue;component/UI/Themes/Controls.xaml", UriKind.Absolute)
            };
            win.Resources.MergedDictionaries.Add(_baseControlStyles);
            win.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Byeblue;component/UI/Themes/Brand.xaml", UriKind.Absolute)
            });
        }
    }
}
