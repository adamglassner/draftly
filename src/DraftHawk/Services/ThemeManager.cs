using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace DraftHawk.Services;

/// <summary>
/// Builds the color palette in code and swaps it into Application.Resources.
/// Every control uses DynamicResource, so switching is instant.
/// </summary>
public static class ThemeManager
{
    public static bool IsDark { get; private set; }

    public static readonly (string Name, Color Light, Color Dark)[] Accents =
    {
        ("Indigo",   C("#4F5BD5"), C("#8C96F7")),
        ("Ocean",    C("#0B6FB8"), C("#5EB3F0")),
        ("Teal",     C("#0E7C7E"), C("#4CC7C9")),
        ("Forest",   C("#2E7D32"), C("#7CCB80")),
        ("Rose",     C("#B5245E"), C("#F07AA6")),
        ("Amber",    C("#A35A00"), C("#FFB55C")),
        ("Graphite", C("#4A5568"), C("#A9B4C6")),
        ("Purple",   C("#5B3FD9"), C("#9C85FF")),   // Hawkline's own purple
    };

    /// <summary>The accent setting that means "each interface's own": Indigo for Ribbon and Classic, purple for Hawkline.</summary>
    public const string DefaultAccent = "Default";

    /// <summary>The accent a setting stands for in an interface (resolving "Default").</summary>
    public static (string Name, Color Light, Color Dark) ResolveAccent(string? name, InterfaceStyle ui)
    {
        if (string.IsNullOrEmpty(name) || name == DefaultAccent) name = ui == InterfaceStyle.Hawkline ? "Purple" : "Indigo";
        var a = Accents.FirstOrDefault(x => x.Name == name);
        return a.Name == null ? Accents[0] : a;
    }

    public static event Action ThemeChanged;

    private static ResourceDictionary _current;

    public static bool SystemUsesDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var v = key?.GetValue("AppsUseLightTheme");
            if (v is int i) return i == 0;
        }
        catch { }
        return false;
    }

    public static void Apply(AppSettings s)
    {
        IsDark = s.Theme switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            _ => SystemUsesDark(),
        };

        // The accent you choose applies in every interface; "Default" gives Hawkline its purple and the others Indigo.
        var accent = ResolveAccent(s.Accent, s.Interface);
        var acc = IsDark ? accent.Dark : accent.Light;

        var d = new ResourceDictionary();
        void B(string key, Color c) { var b = new SolidColorBrush(c); b.Freeze(); d[key] = b; d[key + "Color"] = c; }

        if (!IsDark)
        {
            B("WindowBg", C("#F3F3F3"));
            B("ChromeBg", C("#F3F3F3"));
            B("RibbonBg", C("#FBFBFB"));
            B("RibbonBorder", C("#E3E3E3"));
            B("Text", C("#1B1B1B"));
            B("TextSecondary", C("#5C5C5C"));
            B("TextDisabled", C("#A0A0A0"));
            B("ControlBg", C("#00FFFFFF"));
            B("ControlHoverBg", C("#0F000000"));
            B("ControlPressedBg", C("#1A000000"));
            B("ControlBorder", C("#D6D6D6"));
            B("InputBg", C("#FFFFFF"));
            B("InputBorder", C("#C8C8C8"));
            B("ButtonBg", C("#FFFFFF"));
            B("ButtonHoverBg", C("#F6F6F6"));
            B("CanvasBg", C("#E6E7EB"));
            B("PageShadow", C("#33000000"));
            B("RulerBg", C("#FFFFFF"));
            B("RulerMargin", C("#E2E3E7"));
            B("RulerText", C("#5C5C5C"));
            B("StatusBg", C("#F3F3F3"));
            B("Divider", C("#E0E0E0"));
            B("MenuBg", C("#FCFCFC"));
            B("MenuHover", C("#EDEDED"));
            B("ToolTipBg", C("#FAFAFA"));
            B("ScrollThumb", C("#8A8A8A"));
            B("ScrollThumbHover", C("#5E5E5E"));
            B("DialogBg", C("#F9F9F9"));
            B("CardBg", C("#FFFFFF"));
            B("DangerText", C("#C42B1C"));
        }
        else
        {
            B("WindowBg", C("#202020"));
            B("ChromeBg", C("#202020"));
            B("RibbonBg", C("#2B2B2B"));
            B("RibbonBorder", C("#3A3A3A"));
            B("Text", C("#F2F2F2"));
            B("TextSecondary", C("#BDBDBD"));
            B("TextDisabled", C("#6E6E6E"));
            B("ControlBg", C("#00FFFFFF"));
            B("ControlHoverBg", C("#18FFFFFF"));
            B("ControlPressedBg", C("#26FFFFFF"));
            B("ControlBorder", C("#4A4A4A"));
            B("InputBg", C("#1C1C1C"));
            B("InputBorder", C("#555555"));
            B("ButtonBg", C("#373737"));
            B("ButtonHoverBg", C("#424242"));
            B("CanvasBg", C("#161616"));
            B("PageShadow", C("#66000000"));
            B("RulerBg", C("#2B2B2B"));
            B("RulerMargin", C("#202020"));
            B("RulerText", C("#C8C8C8"));
            B("StatusBg", C("#202020"));
            B("Divider", C("#3A3A3A"));
            B("MenuBg", C("#2C2C2C"));
            B("MenuHover", C("#3D3D3D"));
            B("ToolTipBg", C("#2C2C2C"));
            B("ScrollThumb", C("#8A8A8A"));
            B("ScrollThumbHover", C("#BBBBBB"));
            B("DialogBg", C("#262626"));
            B("CardBg", C("#2E2E2E"));
            B("DangerText", C("#FF99A4"));
        }

        // Hawkline's palette takes the accent's hue (see TintToAccent).
        void H(string key, Color c) => B(key, TintToAccent(c, accent.Light));

        // Hawkline: the Bytehawk Studio look (dark sidebar, lavender workspace, purple accent), as in NoteHawk and GuardHawk.
        bool hawk = s.Interface == InterfaceStyle.Hawkline;
        IsHawkline = hawk;
        if (!IsDark)
        {
            H("HawkSidebar", C("#1A1730")); H("HawkSidebarText", C("#FFFFFF")); H("HawkSidebarMuted", C("#BDB8D3"));
            H("HawkSidebarHover", C("#24203D")); H("HawkSidebarSelected", C("#2D2849")); H("HawkSidebarCard", C("#24203D"));
            H("HawkHighlight", C("#B7A6FF")); B("HawkAmber", C("#F2A93B")); B("HawkWarmBg", C("#FDF1DE")); B("HawkWarmText", C("#A15C07"));
        }
        else
        {
            H("HawkSidebar", C("#0B0A13")); H("HawkSidebarText", C("#FFFFFF")); H("HawkSidebarMuted", C("#ADA8C4"));
            H("HawkSidebarHover", C("#17151F")); H("HawkSidebarSelected", C("#211E2E")); H("HawkSidebarCard", C("#16141F"));
            H("HawkHighlight", C("#C4B6FF")); B("HawkAmber", C("#F5B95A")); B("HawkWarmBg", C("#3A2C14")); B("HawkWarmText", C("#F5B95A"));
        }
        if (hawk)
        {
            if (!IsDark)
            {
                foreach (var k in new[] { "WindowBg", "ChromeBg", "CanvasBg" }) H(k, C("#F4F3F8"));
                H("StatusBg", C("#FFFFFF"));
                H("RibbonBg", C("#FFFFFF")); H("RibbonBorder", C("#E3E0EC")); H("Divider", C("#E3E0EC"));
                H("Text", C("#1A1730")); H("TextSecondary", C("#5E5A73"));
                H("ControlBorder", C("#E3E0EC")); H("InputBorder", C("#D9D5E6")); H("CardBg", C("#FFFFFF"));
                H("RulerBg", C("#F4F3F8")); H("RulerMargin", C("#E8E5F0"));
            }
            else
            {
                foreach (var k in new[] { "WindowBg", "ChromeBg", "CanvasBg" }) H(k, C("#110F1C"));
                H("StatusBg", C("#1A1828"));
                H("RibbonBg", C("#1A1828")); H("RibbonBorder", C("#2D2A40")); H("Divider", C("#2D2A40"));
                H("Text", C("#E9E7F2")); H("TextSecondary", C("#A29DB8"));
                H("ControlBorder", C("#2D2A40")); H("InputBg", C("#15131F")); H("InputBorder", C("#3A3652")); H("CardBg", C("#1A1828"));
                H("ButtonBg", C("#232033")); H("ButtonHoverBg", C("#2B2840")); H("MenuBg", C("#1A1828")); H("MenuHover", C("#2A2742"));
                H("RulerBg", C("#110F1C")); H("RulerMargin", C("#1A1828"));
            }
        }

        // The document page: dark in dark mode (unless the user prefers a white page).
        bool darkPage = IsDark && s.DarkPageInDarkMode;
        B("PageBg", darkPage ? C("#1F1F1F") : C("#FFFFFF"));
        B("PageText", darkPage ? C("#E8E8E8") : C("#000000"));
        B("PageBorder", darkPage ? C("#383838") : C("#D9D9D9"));
        IsDarkPage = darkPage;

        B("Accent", acc);
        B("AccentHover", Blend(acc, IsDark ? Colors.White : Colors.Black, 0.12));
        B("AccentText", IsDark ? (hawk ? C("#120F22") : C("#111111")) : Colors.White);
        B("AccentSoft", Color.FromArgb((byte)(IsDark ? 0x40 : 0x26), acc.R, acc.G, acc.B));
        B("AccentSoftHover", Color.FromArgb((byte)(IsDark ? 0x55 : 0x38), acc.R, acc.G, acc.B));
        B("Selection", Color.FromArgb(0x66, acc.R, acc.G, acc.B));
        B("FocusRing", acc);

        var app = Application.Current;
        if (_current != null) app.Resources.MergedDictionaries.Remove(_current);
        app.Resources.MergedDictionaries.Insert(0, d);
        _current = d;

        foreach (Window w in app.Windows) ApplyTitleBar(w);
        ThemeChanged?.Invoke();
    }

    public static bool IsDarkPage { get; private set; }
    public static bool IsHawkline { get; private set; }

    // ---------- native dark title bar ----------
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void ApplyTitleBar(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        int on = IsDark ? 1 : 0;
        // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE (Win10 20H1+ / Win11); 19 on older Win10 builds.
        if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));
        // Nudge Windows 10 to repaint the non-client area.
        if (w.IsVisible && Environment.OSVersion.Version.Build < 22000)
        {
            var s = w.WindowState;
            if (s == WindowState.Normal) { w.Width += 1; w.Width -= 1; }
        }
    }

    /// <summary>Call from each window so it picks up the title bar color once it has a handle.</summary>
    public static void Attach(Window w)
    {
        w.SourceInitialized += (_, _) => ApplyTitleBar(w);
    }

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static readonly Color HawklinePurple = C("#5B3FD9");

    /// <summary>
    /// Hawkline's navy sidebar, lavender workspace and borders are tinted with its purple. With another accent they
    /// take that accent's hue instead (and less color for a grayish accent such as Graphite), at the same lightness,
    /// so the whole Hawkline look matches the accent. Purple (and Default in Hawkline) leaves them exactly as they were.
    /// </summary>
    public static Color TintToAccent(Color c, Color accentLight)
    {
        if (accentLight == HawklinePurple) return c;
        var (h, s, l) = ToHsl(c);
        if (s < 0.02) return c;   // white, black and grays stay as they are
        var (ah, aS, _) = ToHsl(accentLight);
        var (ph, pS, _) = ToHsl(HawklinePurple);
        double hue = (h + (ah - ph) + 360) % 360;
        return FromHsl(hue, s * Math.Min(1.0, aS / pS), l, c.A);
    }

    private static (double H, double S, double L) ToHsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min;
        if (d < 1e-9) return (0, 0, l);
        double s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, s, l);
    }

    private static Color FromHsl(double h, double s, double l, byte a)
    {
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        double Ch(double t)
        {
            t = (t % 1 + 1) % 1;
            return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
        }
        byte B(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
        h /= 360;
        return Color.FromArgb(a, B(Ch(h + 1.0 / 3)), B(Ch(h)), B(Ch(h - 1.0 / 3)));
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromArgb(a.A,
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}
