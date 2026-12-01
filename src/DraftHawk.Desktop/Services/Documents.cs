using System.Text;
using Avalonia;
using Avalonia.Media;
using AvRichTextBox;

namespace DraftHawk.Desktop.Services;

public enum DocFormat { Rtf, Txt, Md, Docx }

/// <summary>Opening and saving documents: Rich Text (.rtf), plain text (.txt), Markdown (.md) and Word (.docx, opened as a copy).</summary>
public static class Documents
{
    /// <summary>The page margins on screen (an inch at 96 dpi, less a little so it isn't cramped).</summary>
    public static readonly Thickness PageMargins = new(72, 64, 72, 64);
    public const double PageWidth = 816;   // 8.5 inches

    public static DocFormat FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".txt" or ".text" or ".log" or ".csv" or ".ini" => DocFormat.Txt,
        ".md" or ".markdown" => DocFormat.Md,
        ".docx" => DocFormat.Docx,
        _ => DocFormat.Rtf,
    };

    public static string FormatName(DocFormat f) => f switch
    {
        DocFormat.Txt => "Plain text",
        DocFormat.Md => "Markdown",
        DocFormat.Docx => "Word (opened as a copy)",
        _ => "Rich Text",
    };

    /// <summary>The font new documents start in: one every Mac or Linux desktop has.</summary>
    public static string DefaultFont
    {
        get
        {
            var chosen = SettingsService.Current.DefaultFont;
            return string.IsNullOrWhiteSpace(chosen) ? DefaultFontAutomatic : chosen;
        }
    }

    /// <summary>The automatic choice: Helvetica Neue on a Mac, the desktop's usual sans-serif on Linux.</summary>
    public static string DefaultFontAutomatic
    {
        get
        {
            if (OperatingSystem.IsMacOS()) return "Helvetica Neue";
            var installed = new HashSet<string>(FontManager.Current.SystemFonts.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var f in new[] { "Noto Sans", "Cantarell", "Ubuntu", "DejaVu Sans", "Liberation Sans" })
                if (installed.Contains(f)) return f;
            return "Inter";
        }
    }

    /// <summary>A blank document in the default font and size.</summary>
    public static void NewDocument(RichTextBox box)
    {
        box.LoadRtf(PlainTextToRtf("", DefaultFont, SettingsService.Current.DefaultFontSize));
        // An empty RTF has no text to carry the font, so set it on the empty paragraph directly.
        box.SetDocumentFont(new FontFamily(DefaultFont), SettingsService.Current.DefaultFontSize * 96.0 / 72.0);
        Prepare(box);
    }

    public static void Load(RichTextBox box, string path)
    {
        switch (FormatOf(path))
        {
            case DocFormat.Txt:
                box.LoadRtf(PlainTextToRtf(ReadText(path), DefaultFont, SettingsService.Current.DefaultFontSize));
                break;
            case DocFormat.Md:
                box.LoadMarkdownDoc(path);
                break;
            case DocFormat.Docx:
                box.LoadWordDoc(path);
                break;
            default:
                box.LoadRtfDoc(path);
                break;
        }
        Prepare(box);
    }

    public static void Save(RichTextBox box, string path, DocFormat format)
    {
        var tmp = path + ".drafthawk-saving";
        // Saved with the document's real colours (black text), whatever the page looks like on screen.
        box.WithPaperColors(() =>
        {
            switch (format)
            {
                case DocFormat.Txt:
                    File.WriteAllText(tmp, PlainText(box), new UTF8Encoding(false));
                    break;
                case DocFormat.Md:
                    File.WriteAllText(tmp, box.SaveMarkdown(), new UTF8Encoding(false));
                    break;
                default:
                    box.SaveRtfDoc(tmp);
                    break;
            }
        });
        // Replace the old file only once the new one is complete.
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>The document's text with the system's line endings.</summary>
    public static string PlainText(RichTextBox box)
    {
        var text = box.DocumentText;
        if (text.EndsWith('\r')) text = text[..^1];   // every paragraph ends with \r, including the last
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine);
    }

    private static void Prepare(RichTextBox box)
    {
        box.PagePadding = PageMargins;
        box.RefreshPageColors();   // black text shows light on the dark page
        box.ClearHistory();
        box.SelectRange(0, 0);
    }

    private static string ReadText(string path)
    {
        using var reader = new StreamReader(path, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>Builds RTF for plain text, so plain text opens through the same path as Rich Text.</summary>
    public static string PlainTextToRtf(string text, string font, double points)
    {
        var sb = new StringBuilder();
        sb.Append(@"{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0\fnil ").Append(Escape(font)).Append(@";}}");
        sb.Append(@"\f0\fs").Append((int)Math.Round(points * 2)).Append(' ');
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            sb.Append(Escape(lines[i]).Replace("\t", "\\tab "));
            sb.Append(i < lines.Length - 1 ? "\\par\n" : "");
        }
        sb.Append('}');
        return sb.ToString();
    }

    private static string Escape(string s)
    {
        var sb = new StringBuilder(s.Length + 8);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c is '\\' or '{' or '}') sb.Append('\\').Append(c);
            else if (c > 127) sb.Append(@"\u").Append((short)c).Append('?');
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
