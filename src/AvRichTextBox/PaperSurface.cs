using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace AvRichTextBox;

/// <summary>
/// The page the document is shown on: white with black text, or (DraftHawk's "dark page in dark mode") dark grey
/// with light text, like the Windows app.
/// </summary>
/// <remarks>
/// The document paragraphs (EditableParagraph) derive from TextBlock. A theme that sets the TextBlock foreground
/// through a style wins over the foreground inherited from the RichTextBox, so a style that sits closer to the
/// paragraph sets the page's text colour for runs without their own colour.
///
/// Most documents store their ordinary text as explicit black, and editing copies a run's colour onto new text.
/// So on the dark page, "automatic" text (black, or no colour) and default blue links are shown in two reserved
/// colours, and turned back into black and blue whenever the document is saved, copied or printed. Text on a light
/// highlight stays black so it can still be read.
/// </remarks>
public static class PaperSurface
{
    public static readonly Color DarkPageBackground = Color.FromRgb(0x1F, 0x1F, 0x1F);
    /// <summary>Shown for automatic (black) text on the dark page. Reserved: it's never saved.</summary>
    public static readonly Color DarkPageText = Color.FromRgb(0xE8, 0xE8, 0xE7);
    /// <summary>Shown for default blue links on the dark page. Reserved: it's never saved.</summary>
    public static readonly Color DarkPageLink = Color.FromRgb(0x8A, 0xB4, 0xF7);
    private static readonly IBrush DarkTextBrush = new ImmutableSolidColorBrush(DarkPageText);
    private static readonly IBrush DarkLinkBrush = new ImmutableSolidColorBrush(DarkPageLink);
    private static readonly IBrush DarkSelection = new ImmutableSolidColorBrush(Color.FromArgb(0xFF, 0x2F, 0x4E, 0x7E));

    public static void ApplyBlackOnWhite(this RichTextBox richTextBox) => richTextBox.SetPageColors(dark: false);

    /// <summary>Is this the colour automatic text is shown in on the dark page?</summary>
    public static bool IsDarkPageText(IBrush? b) => b is ISolidColorBrush s && s.Color == DarkPageText;
    public static bool IsDarkPageLink(IBrush? b) => b is ISolidColorBrush s && s.Color == DarkPageLink;

    /// <summary>The colour a run really has (what's saved and printed): black and blue instead of the dark page's colours.</summary>
    public static IBrush ToPaper(IBrush? b) =>
        b == null || IsDarkPageText(b) ? Brushes.Black : IsDarkPageLink(b) ? Brushes.Blue : b;

    internal static bool IsAutomatic(IBrush? b) =>
        b == null || (b is ISolidColorBrush s && s.Color.A == 0xFF && s.Color.R < 0x10 && s.Color.G < 0x10 && s.Color.B < 0x10);

    internal static bool IsDefaultLinkBlue(IBrush? b) =>
        b is ISolidColorBrush s && (s.Color == Colors.Blue || s.Color == Color.FromRgb(0x05, 0x63, 0xC1));

    internal static bool IsLightHighlight(IBrush? b)
    {
        if (b is not ISolidColorBrush s || s.Color.A < 128) return false;
        double lum = (0.2126 * s.Color.R + 0.7152 * s.Color.G + 0.0722 * s.Color.B) / 255.0;
        return lum >= 0.45;
    }

    internal static void ApplySurface(RichTextBox box, bool dark)
    {
        var text = dark ? DarkTextBrush : Brushes.Black;
        box.Background = dark ? new ImmutableSolidColorBrush(DarkPageBackground) : Brushes.White;
        box.Foreground = text;
        box.CaretBrush = text;
        box.FlowDocument.SelectionBrush = dark ? DarkSelection : Brushes.LightSteelBlue;

        // A new style each time: changing the setter of a style that's already applied doesn't reach the paragraphs
        // (list bullets kept their old colour).
        if (box.PaperStyle != null) box.Styles.Remove(box.PaperStyle);
        box.PaperStyle = new Style(x => x.OfType<ItemsControl>().Name("DocIC").Descendant().Is<TextBlock>());
        box.PaperStyle.Setters.Add(new Setter(TextBlock.ForegroundProperty, text));
        box.Styles.Add(box.PaperStyle);
    }

    internal static IBrush DarkText => DarkTextBrush;
    internal static IBrush DarkLink => DarkLinkBrush;
}
