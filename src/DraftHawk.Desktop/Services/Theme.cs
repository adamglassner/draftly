using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace DraftHawk.Desktop.Services;

/// <summary>
/// DraftHawk's colors, the same palette as the Windows app: light and dark, plus Hawkline's navy, lavender and
/// purple. Everything in the window uses these through DynamicResource, so switching theme is instant.
/// </summary>
public static class Theme
{
    public static bool IsDark { get; private set; }
    public static bool IsHawkline { get; private set; }
    /// <summary>The document page is dark (dark mode with "dark page in dark mode" on).</summary>
    public static bool IsDarkPage { get; private set; }

    private static Color C(string hex) => Color.Parse(hex);

    /// <summary>The accent colors you can choose: the same list as the Windows app.</summary>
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

    public static (string Name, Color Light, Color Dark) ResolveAccent(string? name, InterfaceStyle ui)
    {
        if (string.IsNullOrEmpty(name) || name == DefaultAccent) name = ui == InterfaceStyle.Hawkline ? "Purple" : "Indigo";
        var a = Accents.FirstOrDefault(x => x.Name == name);
        return a.Name == null ? Accents[0] : a;
    }

    public static bool SystemUsesDark() =>
        Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == Avalonia.Platform.PlatformThemeVariant.Dark;

    public static void Apply(AppSettings s)
    {
        var app = Application.Current!;
        IsDark = s.Theme switch { ThemeMode.Dark => true, ThemeMode.Light => false, _ => SystemUsesDark() };
        IsHawkline = s.Interface == InterfaceStyle.Hawkline;
        app.RequestedThemeVariant = IsDark ? ThemeVariant.Dark : ThemeVariant.Light;

        var r = app.Resources;
        void B(string key, Color c) { r[key] = new SolidColorBrush(c); r[key + "Color"] = c; }

        if (!IsDark)
        {
            B("WindowBg", C("#F3F3F3")); B("ChromeBg", C("#F3F3F3")); B("RibbonBg", C("#FBFBFB")); B("RibbonBorder", C("#E3E3E3"));
            B("Text", C("#1B1B1B")); B("TextSecondary", C("#5C5C5C")); B("TextDisabled", C("#A0A0A0"));
            B("ControlHoverBg", C("#0F000000")); B("ControlPressedBg", C("#1A000000")); B("ControlBorder", C("#D6D6D6"));
            B("InputBg", C("#FFFFFF")); B("InputBorder", C("#C8C8C8")); B("ButtonBg", C("#FFFFFF")); B("ButtonHoverBg", C("#F6F6F6"));
            B("CanvasBg", C("#E6E7EB")); B("PageShadow", C("#33000000")); B("StatusBg", C("#F3F3F3")); B("Divider", C("#E0E0E0"));
            B("MenuBg", C("#FCFCFC")); B("MenuHover", C("#EDEDED")); B("DialogBg", C("#F9F9F9")); B("CardBg", C("#FFFFFF"));
        }
        else
        {
            B("WindowBg", C("#202020")); B("ChromeBg", C("#202020")); B("RibbonBg", C("#2B2B2B")); B("RibbonBorder", C("#3A3A3A"));
            B("Text", C("#F2F2F2")); B("TextSecondary", C("#BDBDBD")); B("TextDisabled", C("#6E6E6E"));
            B("ControlHoverBg", C("#18FFFFFF")); B("ControlPressedBg", C("#26FFFFFF")); B("ControlBorder", C("#4A4A4A"));
            B("InputBg", C("#1C1C1C")); B("InputBorder", C("#555555")); B("ButtonBg", C("#373737")); B("ButtonHoverBg", C("#424242"));
            B("CanvasBg", C("#161616")); B("PageShadow", C("#66000000")); B("StatusBg", C("#202020")); B("Divider", C("#3A3A3A"));
            B("MenuBg", C("#2C2C2C")); B("MenuHover", C("#3D3D3D")); B("DialogBg", C("#262626")); B("CardBg", C("#2E2E2E"));
        }

        if (!IsDark)
        {
            B("HawkSidebar", C("#1A1730")); B("HawkSidebarText", C("#FFFFFF")); B("HawkSidebarMuted", C("#BDB8D3"));
            B("HawkSidebarHover", C("#24203D")); B("HawkSidebarSelected", C("#2D2849")); B("HawkSidebarCard", C("#24203D"));
            B("HawkAmber", C("#F2A93B")); B("HawkWarmBg", C("#FDF1DE")); B("HawkWarmText", C("#A15C07"));
        }
        else
        {
            B("HawkSidebar", C("#0B0A13")); B("HawkSidebarText", C("#FFFFFF")); B("HawkSidebarMuted", C("#ADA8C4"));
            B("HawkSidebarHover", C("#17151F")); B("HawkSidebarSelected", C("#211E2E")); B("HawkSidebarCard", C("#16141F"));
            B("HawkAmber", C("#F5B95A")); B("HawkWarmBg", C("#3A2C14")); B("HawkWarmText", C("#F5B95A"));
        }

        // The accent you choose applies in every interface; "Default" gives Hawkline its purple and the others Indigo.
        var accent = ResolveAccent(s.Accent, s.Interface);
        Color acc = IsDark ? accent.Dark : accent.Light;
        if (IsHawkline)
        {
            if (!IsDark)
            {
                foreach (var k in new[] { "WindowBg", "ChromeBg", "CanvasBg" }) B(k, C("#F4F3F8"));
                B("StatusBg", C("#FFFFFF")); B("RibbonBg", C("#FFFFFF")); B("RibbonBorder", C("#E3E0EC")); B("Divider", C("#E3E0EC"));
                B("Text", C("#1A1730")); B("TextSecondary", C("#5E5A73")); B("ControlBorder", C("#E3E0EC"));
                B("InputBorder", C("#D9D5E6")); B("CardBg", C("#FFFFFF"));
            }
            else
            {
                foreach (var k in new[] { "WindowBg", "ChromeBg", "CanvasBg" }) B(k, C("#110F1C"));
                B("StatusBg", C("#1A1828")); B("RibbonBg", C("#1A1828")); B("RibbonBorder", C("#2D2A40")); B("Divider", C("#2D2A40"));
                B("Text", C("#E9E7F2")); B("TextSecondary", C("#A29DB8")); B("ControlBorder", C("#2D2A40"));
                B("InputBg", C("#15131F")); B("InputBorder", C("#3A3652")); B("CardBg", C("#1A1828"));
                B("ButtonBg", C("#232033")); B("ButtonHoverBg", C("#2B2840")); B("MenuBg", C("#1A1828")); B("MenuHover", C("#2A2742"));
            }
        }

        IsDarkPage = IsDark && s.DarkPageInDarkMode;
        B("PageBg", IsDarkPage ? AvRichTextBox.PaperSurface.DarkPageBackground : Colors.White);

        B("Accent", acc);
        B("AccentHover", Blend(acc, IsDark ? Colors.White : Colors.Black, 0.12));
        B("AccentText", IsDark ? C("#120F22") : Colors.White);
        B("AccentSoft", Color.FromArgb((byte)(IsDark ? 0x40 : 0x26), acc.R, acc.G, acc.B));
        B("AccentSoftHover", Color.FromArgb((byte)(IsDark ? 0x55 : 0x38), acc.R, acc.G, acc.B));

        // Tint the built-in controls (check boxes, combo boxes, focus) with the same accent.
        foreach (var style in app.Styles.OfType<FluentTheme>())
        {
            style.Palettes[ThemeVariant.Light] = new ColorPaletteResources { Accent = IsDark ? C("#4F5BD5") : acc };
            style.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = IsDark ? acc : C("#8C96F7") };
        }
        r["SystemAccentColor"] = acc;
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromArgb(a.A,
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}
