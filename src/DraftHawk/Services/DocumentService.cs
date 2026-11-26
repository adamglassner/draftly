using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace DraftHawk.Services;

public enum DocFormat { Rtf, Txt, Docx, Md }

public static class DocumentService
{
    static DocumentService()
    {
        // Enables Windows-1252 ("ANSI") and other legacy code pages.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public const string OpenFilter =
        "All supported documents (*.rtf;*.txt;*.md;*.docx)|*.rtf;*.txt;*.md;*.markdown;*.docx|" +
        "Rich Text Format (*.rtf)|*.rtf|" +
        "Text documents (*.txt)|*.txt|" +
        "Markdown (*.md)|*.md;*.markdown|" +
        "Word documents - import (*.docx)|*.docx|" +
        "All files (*.*)|*.*";

    /// <summary>Filter indexes: 1 RTF, 2 TXT, 3 Unicode TXT, 4 Markdown.</summary>
    public const string SaveFilter =
        "Rich Text Format (*.rtf)|*.rtf|" +
        "Text document (*.txt)|*.txt|" +
        "Unicode text document (*.txt)|*.txt|" +
        "Markdown (*.md)|*.md";

    public static DocFormat FormatFromPath(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".rtf" => DocFormat.Rtf,
            ".docx" => DocFormat.Docx,
            ".md" or ".markdown" => DocFormat.Md,
            _ => DocFormat.Txt,
        };
    }

    // ------------------------------------------------------------------ load

    public sealed class LoadResult
    {
        public FlowDocument Document;
        public DocFormat Format;
        public Encoding TextEncoding;   // for TXT and Markdown files
        public string LineEnding = "\r\n";  // for TXT and Markdown files: "\r\n", "\n" or "\r"
        public string Warning;          // shown in the info bar, if any
    }

    public static LoadResult Load(string path)
    {
        var fmt = FormatFromPath(path);

        // Sniff: a file named .txt that is actually RTF (and vice versa) should still open correctly.
        byte[] head = new byte[6];
        using (var fs = File.OpenRead(path)) fs.Read(head, 0, head.Length);
        bool looksRtf = Encoding.ASCII.GetString(head).StartsWith("{\\rtf");
        bool looksZip = head[0] == 'P' && head[1] == 'K';

        if (fmt == DocFormat.Docx || (looksZip && fmt != DocFormat.Rtf))
        {
            var doc = DocxImporter.Import(path, out var warn);
            return new LoadResult { Document = doc, Format = DocFormat.Docx, Warning = warn };
        }
        if (looksRtf)
            return new LoadResult { Document = LoadRtf(path), Format = DocFormat.Rtf };

        if (fmt == DocFormat.Rtf)
            throw new InvalidDataException("This file has an .rtf extension but does not contain Rich Text. It may be damaged.");

        var text = ReadText(path, out var enc);
        var nl = DetectLineEnding(text);
        if (fmt == DocFormat.Md)
            return new LoadResult { Document = MarkdownService.ToDocument(text), Format = DocFormat.Md, TextEncoding = enc, LineEnding = nl };
        return new LoadResult { Document = FromPlainText(text), Format = DocFormat.Txt, TextEncoding = enc, LineEnding = nl };
    }

    public static FlowDocument LoadRtf(string path)
    {
        var doc = NewDocument();
        var rtf = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        RtfBaseline.Load(new TextRange(doc.ContentStart, doc.ContentEnd), rtf, doc);
        return doc;
    }

    public static string ReadText(string path, out Encoding encoding)
    {
        var bytes = File.ReadAllBytes(path);

        // BOMs
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        { encoding = new UTF8Encoding(true); return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3); }
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        { encoding = Encoding.Unicode; return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2); }
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        { encoding = Encoding.BigEndianUnicode; return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2); }

        // Valid UTF-8 without BOM?
        try
        {
            var strict = new UTF8Encoding(false, true);
            var s = strict.GetString(bytes);
            encoding = new UTF8Encoding(false);
            return s;
        }
        catch (DecoderFallbackException)
        {
            encoding = Encoding.GetEncoding(1252);
            return encoding.GetString(bytes);
        }
    }

    /// <summary>Which line ending a text file mostly uses (Windows CRLF, Unix LF or old Mac CR).</summary>
    public static string DetectLineEnding(string text)
    {
        int crlf = 0, lf = 0, cr = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r') { if (i + 1 < text.Length && text[i + 1] == '\n') { crlf++; i++; } else cr++; }
            else if (text[i] == '\n') lf++;
        }
        if (lf > crlf && lf >= cr) return "\n";
        if (cr > crlf && cr > lf) return "\r";
        return "\r\n";
    }

    public static string LineEndingLabel(string nl) => nl switch
    {
        "\n" => "Unix (LF)",
        "\r" => "Macintosh (CR)",
        _ => "Windows (CRLF)",
    };

    public static FlowDocument FromPlainText(string text)
    {
        var doc = NewDocument();
        doc.Blocks.Clear();
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = text.Split('\n');
        foreach (var line in lines)
        {
            var p = new Paragraph { Margin = new Thickness(0) };
            if (line.Length > 0) p.Inlines.Add(new Run(line));
            doc.Blocks.Add(p);
        }
        if (doc.Blocks.Count == 0) doc.Blocks.Add(new Paragraph { Margin = new Thickness(0) });
        return doc;
    }

    /// <summary>A blank document with the user's default font and tight paragraph spacing.</summary>
    public static FlowDocument NewDocument()
    {
        var s = SettingsService.Current;
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily(s.DefaultFontFamily),
            FontSize = PointsToDips(s.DefaultFontSize),
            TextAlignment = TextAlignment.Left,
        };
        doc.Blocks.Add(new Paragraph { Margin = new Thickness(0) });
        return doc;
    }

    // ------------------------------------------------------------------ save

    /// <summary>
    /// Saves the document. In dark mode the page shows light text, but "automatic" text is always
    /// written to disk as black so the file looks right in WordPad, Word, etc.
    /// </summary>
    public static void Save(FlowDocument doc, string path, DocFormat format, Encoding textEncoding = null, string lineEnding = "\r\n", bool markdownSource = false)
    {
        var tmp = path + ".draftly-tmp";
        try
        {
            if (format == DocFormat.Rtf)
            {
                string rtf = null;
                WithBlackText(doc, () => rtf = RtfBaseline.ToRtf(new TextRange(doc.ContentStart, doc.ContentEnd), doc));
                File.WriteAllBytes(tmp, Encoding.Latin1.GetBytes(rtf));
            }
            else if (format == DocFormat.Md && !markdownSource)
            {
                var enc = textEncoding ?? new UTF8Encoding(false);
                File.WriteAllText(tmp, MarkdownService.FromDocument(doc, lineEnding ?? "\r\n"), enc);
            }
            else
            {
                // Plain text, or a Markdown file shown as source: the text is written as it is.
                var enc = textEncoding ?? (format == DocFormat.Md ? new UTF8Encoding(false) : EncodingFor(SettingsService.Current.TextEncoding));
                var text = GetPlainText(doc);
                if (lineEnding != null && lineEnding != "\r\n") text = text.Replace("\r\n", lineEnding);
                File.WriteAllText(tmp, text, enc);
            }

            if (File.Exists(path) && SettingsService.Current.KeepBackupOnSave)
                File.Copy(path, path + ".bak", true);

            // Write-then-swap so a crash mid-save never destroys the original file.
            if (File.Exists(path)) File.Replace(tmp, path, null, true);
            else File.Move(tmp, path);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    /// <summary>
    /// Runs an action with "automatic" text temporarily black and links in Word's standard link blue
    /// (for saving, copying and printing), whatever the on-screen theme is.
    /// </summary>
    public static void WithBlackText(FlowDocument doc, Action action)
    {
        var local = doc.ReadLocalValue(TextElement.ForegroundProperty);
        var links = Walk(doc.Blocks).OfType<Hyperlink>().Select(h => (h, h.ReadLocalValue(TextElement.ForegroundProperty))).ToList();
        try
        {
            doc.Foreground = Brushes.Black;
            foreach (var (h, _) in links) h.Foreground = PrintLinkBrush;
            action();
        }
        finally
        {
            if (local == DependencyProperty.UnsetValue) doc.ClearValue(TextElement.ForegroundProperty);
            else doc.SetValue(TextElement.ForegroundProperty, local);
            foreach (var (h, v) in links)
            {
                if (v == DependencyProperty.UnsetValue) h.ClearValue(TextElement.ForegroundProperty);
                else h.SetValue(TextElement.ForegroundProperty, v);
            }
        }
    }

    private static readonly SolidColorBrush PrintLinkBrush = FrozenBrush(0x05, 0x63, 0xC1);
    private static readonly SolidColorBrush DarkLinkBrush = FrozenBrush(0x6C, 0xB4, 0xFF);
    private static SolidColorBrush FrozenBrush(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    /// <summary>Gives links a colour that's readable on the current page (blue on white, light blue on the dark page).</summary>
    public static void ApplyLinkColors(FlowDocument doc, bool darkPage)
    {
        foreach (var h in Walk(doc.Blocks).OfType<Hyperlink>())
        {
            h.Foreground = darkPage ? DarkLinkBrush : PrintLinkBrush;
            // Text inside the link that was saved with the link colour shouldn't override it.
            foreach (var r in DescendantRuns(h.Inlines))
                if (r.Foreground is SolidColorBrush b && r.ReadLocalValue(TextElement.ForegroundProperty) != DependencyProperty.UnsetValue && b.Color.B > 0x90 && b.Color.R < 0x70)
                    r.ClearValue(TextElement.ForegroundProperty);
        }
    }

    private static IEnumerable<Run> DescendantRuns(InlineCollection inlines)
    {
        foreach (var i in inlines)
        {
            if (i is Run r) yield return r;
            else if (i is Span s) foreach (var x in DescendantRuns(s.Inlines)) yield return x;
        }
    }

    public static string GetPlainText(FlowDocument doc)
    {
        var text = new TextRange(doc.ContentStart, doc.ContentEnd).Text;
        // TextRange always ends with a paragraph break; drop the final one.
        if (text.EndsWith("\r\n")) text = text[..^2];
        return text;
    }

    public static Encoding EncodingFor(TxtEncoding e) => e switch
    {
        TxtEncoding.Utf8Bom => new UTF8Encoding(true),
        TxtEncoding.Ansi => Encoding.GetEncoding(1252),
        TxtEncoding.Utf16 => Encoding.Unicode,
        _ => new UTF8Encoding(false),
    };

    public static string EncodingLabel(Encoding e)
    {
        if (e == null) return "";
        if (e is UTF8Encoding u) return u.GetPreamble().Length > 0 ? "UTF-8 with BOM" : "UTF-8";
        if (e.CodePage == 1200) return "UTF-16 LE";
        if (e.CodePage == 1201) return "UTF-16 BE";
        if (e.CodePage == 1252) return "ANSI";
        return e.EncodingName;
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>
    /// Underline/strikethrough as WPF's own built-in collections. WPF's RTF writer only recognises those,
    /// so building new collections would silently lose the formatting when saving.
    /// </summary>
    public static TextDecorationCollection Decorations(bool underline, bool strike)
    {
        if (underline && strike) return BothDecorations;
        if (underline) return TextDecorations.Underline;
        if (strike) return TextDecorations.Strikethrough;
        return null;
    }

    private static readonly TextDecorationCollection BothDecorations = MakeBoth();
    private static TextDecorationCollection MakeBoth()
    {
        var c = new TextDecorationCollection();
        foreach (var d in TextDecorations.Underline) c.Add(d);
        foreach (var d in TextDecorations.Strikethrough) c.Add(d);
        c.Freeze();
        return c;
    }

    public static double PointsToDips(double pt) => pt * 96.0 / 72.0;
    public static double DipsToPoints(double dip) => Math.Round(dip * 72.0 / 96.0 * 2, MidpointRounding.AwayFromZero) / 2;

    /// <summary>Serialise a FlowDocument to an in-memory XAML package (keeps images) and back. Used for print and recovery.</summary>
    public static FlowDocument Clone(FlowDocument source)
    {
        var copy = new FlowDocument
        {
            FontFamily = source.FontFamily,
            FontSize = source.FontSize,
        };
        using var ms = new MemoryStream();
        new TextRange(source.ContentStart, source.ContentEnd).Save(ms, DataFormats.XamlPackage);
        ms.Position = 0;
        new TextRange(copy.ContentStart, copy.ContentEnd).Load(ms, DataFormats.XamlPackage);
        return copy;
    }

    /// <summary>
    /// After loading a file, text that is explicitly black is really "automatic" colour in most RTF
    /// files. Clearing it lets the text follow the theme, so it stays readable on a dark page.
    /// </summary>
    public static void NormaliseAutomaticColour(FlowDocument doc)
    {
        foreach (var el in Walk(doc.Blocks))
        {
            if (el.ReadLocalValue(TextElement.ForegroundProperty) is SolidColorBrush b &&
                b.Color.R < 0x10 && b.Color.G < 0x10 && b.Color.B < 0x10 && b.Color.A == 0xFF)
            {
                el.ClearValue(TextElement.ForegroundProperty);
            }
        }
    }

    /// <summary>
    /// RTF files (and WPF's own RTF reader) often put underline, strikethrough or highlight on a Span or
    /// Paragraph that wraps the text. Moving them onto the text runs themselves lets the toolbar show
    /// them and turn them off again.
    /// </summary>
    public static void PushDownDecorations(IEnumerable<Block> blocks)
    {
        foreach (var el in Walk(blocks).ToList())
        {
            if (el is Run || (el is not Span && el is not Paragraph)) continue;
            IEnumerable<Run> runs = el switch
            {
                Paragraph p => Descendants(p.Inlines).OfType<Run>(),
                Span sp => Descendants(sp.Inlines).OfType<Run>(),
                _ => Enumerable.Empty<Run>(),
            };

            var decoProp = el is Paragraph ? Paragraph.TextDecorationsProperty : Inline.TextDecorationsProperty;
            if (el.ReadLocalValue(decoProp) is TextDecorationCollection deco && deco.Count > 0)
            {
                bool u = deco.Any(d => d.Location == TextDecorationLocation.Underline);
                bool st = deco.Any(d => d.Location == TextDecorationLocation.Strikethrough);
                foreach (var run in runs.ToList())
                {
                    var own = run.TextDecorations;
                    bool ru = u || (own?.Any(d => d.Location == TextDecorationLocation.Underline) ?? false);
                    bool rs = st || (own?.Any(d => d.Location == TextDecorationLocation.Strikethrough) ?? false);
                    run.TextDecorations = Decorations(ru, rs);
                }
                el.ClearValue(decoProp);
            }

            // Highlight on a Span (a Paragraph's background is paragraph shading, so it stays).
            if (el is Span && el.ReadLocalValue(TextElement.BackgroundProperty) is Brush bg)
            {
                foreach (var run in runs.ToList())
                    if (run.ReadLocalValue(TextElement.BackgroundProperty) == DependencyProperty.UnsetValue)
                        run.Background = bg;
                el.ClearValue(TextElement.BackgroundProperty);
            }
        }
    }

    private static IEnumerable<Inline> Descendants(InlineCollection inlines)
    {
        foreach (var i in inlines)
        {
            yield return i;
            if (i is Span s) foreach (var x in Descendants(s.Inlines)) yield return x;
        }
    }

    /// <summary>
    /// Text on a light highlight must be dark to stay readable on the dark page, so "automatic" text
    /// inside a light highlight is set to black (which is what it prints and saves as anyway).
    /// </summary>
    public static void FixHighlightContrast(IEnumerable<TextElement> elements)
    {
        foreach (var el in elements)
        {
            if (el is not Inline inl) continue;
            if (inl.Background is not SolidColorBrush bg || bg.Color.A < 128) continue;
            double lum = (0.2126 * bg.Color.R + 0.7152 * bg.Color.G + 0.0722 * bg.Color.B) / 255.0;
            if (lum < 0.45) continue;
            if (HasExplicitForeground(inl)) continue;
            inl.Foreground = Brushes.Black;
        }
    }

    private static bool HasExplicitForeground(TextElement el)
    {
        for (DependencyObject d = el; d is TextElement t && d is not FlowDocument; d = t.Parent)
        {
            if (t.ReadLocalValue(TextElement.ForegroundProperty) != DependencyProperty.UnsetValue) return true;
            if (t is Block) break;
        }
        return false;
    }

    public static IEnumerable<TextElement> Walk(IEnumerable<Block> blocks)
    {
        foreach (var b in blocks)
        {
            yield return b;
            switch (b)
            {
                case Paragraph p:
                    foreach (var i in WalkInlines(p.Inlines)) yield return i;
                    break;
                case List l:
                    foreach (var li in l.ListItems)
                    {
                        yield return li;
                        foreach (var x in Walk(li.Blocks)) yield return x;
                    }
                    break;
                case Section s:
                    foreach (var x in Walk(s.Blocks)) yield return x;
                    break;
                case Table t:
                    foreach (var g in t.RowGroups)
                        foreach (var r in g.Rows)
                            foreach (var c in r.Cells)
                            {
                                yield return c;
                                foreach (var x in Walk(c.Blocks)) yield return x;
                            }
                    break;
            }
        }
    }

    private static IEnumerable<TextElement> WalkInlines(InlineCollection inlines)
    {
        foreach (var i in inlines)
        {
            yield return i;
            if (i is Span s)
                foreach (var x in WalkInlines(s.Inlines)) yield return x;
        }
    }
}
