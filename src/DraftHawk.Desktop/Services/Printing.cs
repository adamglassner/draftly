using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using AvRichTextBox;
using SkiaSharp;
using Paragraph = AvRichTextBox.Paragraph;

namespace DraftHawk.Desktop.Services;

/// <summary>Paper, orientation, margins and page numbers: the same page setup as the Windows app.</summary>
public sealed record PageLayout(string Paper, bool Landscape, double MarginInches, bool PageNumbers)
{
    public const double Dpi = 96;

    public static string DefaultPaper =>
        RegionInfo.CurrentRegion.IsMetric && RegionInfo.CurrentRegion.TwoLetterISORegionName != "US" ? "A4" : "Letter";

    public static PageLayout FromSettings(AppSettings s) => new(
        s.PrintPaper is "Letter" or "A4" ? s.PrintPaper : DefaultPaper,
        s.PrintLandscape, Math.Clamp(s.PrintMargin, 0.25, 2.5), s.PrintPageNumbers);

    /// <summary>Page size in device-independent pixels (1/96 inch).</summary>
    public Size PageSize
    {
        get
        {
            var portrait = Paper == "A4" ? new Size(210 / 25.4 * Dpi, 297 / 25.4 * Dpi) : new Size(8.5 * Dpi, 11 * Dpi);
            return Landscape ? new Size(portrait.Height, portrait.Width) : portrait;
        }
    }

    public double Margin => MarginInches * Dpi;
    /// <summary>Room kept at the bottom for the page number.</summary>
    public double FooterHeight => PageNumbers ? 0.35 * Dpi : 0;
    public Size ContentSize => new(PageSize.Width - 2 * Margin, PageSize.Height - 2 * Margin - FooterHeight);
}

/// <summary>
/// Printing on macOS and Linux. The document is laid out onto pages (breaking only between lines), each page is
/// drawn at 300 dpi into a PDF, and the PDF goes to the printer through CUPS (lp), which both systems use.
/// The same PDF is what "Save as PDF" writes.
/// </summary>
public static class Printing
{
    public const double PrintDpi = 300;

    /// <summary>A slice of one block (paragraph, picture or table) placed on a page.</summary>
    public sealed record Fragment(Func<double, Control> Build, double ClipTop, double Height, double Y);

    public sealed class Page
    {
        public List<Fragment> Fragments { get; } = new();
        public double Used { get; set; }
    }

    // ================================================================== layout

    /// <summary>Splits the document into pages.</summary>
    public static List<Page> Paginate(FlowDocument doc, PageLayout layout)
    {
        var content = layout.ContentSize;
        var pages = new List<Page> { new() };
        var page = pages[0];

        foreach (var block in doc.Blocks.ToList())
        {
            Func<double, Control> build = w => BuildBlock(block, w);
            var probe = build(content.Width);
            var host = new Border { Width = content.Width, Child = probe };
            host.Measure(new Size(content.Width, double.PositiveInfinity));
            host.Arrange(new Rect(0, 0, content.Width, host.DesiredSize.Height));
            double total = host.DesiredSize.Height;
            var breaks = LineBreaks(host).Where(b => b > 0.5 && b < total - 0.5).Append(total).Distinct().OrderBy(b => b).ToList();

            double start = 0;
            while (start < total - 0.5)
            {
                double room = content.Height - page.Used;
                if (total - start <= room + 0.5)
                {
                    page.Fragments.Add(new Fragment(build, start, total - start, page.Used));
                    page.Used += total - start;
                    break;
                }
                // The furthest line end that still fits on this page.
                double cut = breaks.Where(b => b > start + 0.5 && b - start <= room + 0.5).DefaultIfEmpty(-1).Max();
                if (cut < 0)
                {
                    if (page.Fragments.Count > 0) { page = NewPage(pages); continue; }
                    cut = start + room;   // one line (or picture) taller than a page: cut it
                }
                page.Fragments.Add(new Fragment(build, start, cut - start, page.Used));
                page.Used += cut - start;
                start = cut;
                page = NewPage(pages);
            }
        }
        // A trailing empty page can be left by a block that ended exactly at the bottom.
        if (pages.Count > 1 && pages[^1].Fragments.Count == 0) pages.RemoveAt(pages.Count - 1);
        return pages;
    }

    private static Page NewPage(List<Page> pages) { var p = new Page(); pages.Add(p); return p; }

    /// <summary>Where each line of text ends, measured from the top of the block: the places a page may break.</summary>
    private static IEnumerable<double> LineBreaks(Control root)
    {
        foreach (var tb in Descendants(root).OfType<TextBlock>())
        {
            if (tb.Tag as string != "body") continue;
            var origin = tb.TranslatePoint(new Point(0, 0), root) ?? new Point(0, 0);
            double y = origin.Y + tb.Padding.Top;
            foreach (var line in tb.TextLayout.TextLines)
            {
                y += line.Height;
                yield return y;
            }
        }
    }

    private static IEnumerable<Control> Descendants(Control c)
    {
        yield return c;
        IEnumerable<Control> kids = c switch
        {
            Panel p => p.Children,
            Decorator d when d.Child != null => new[] { d.Child },
            ContentControl cc when cc.Content is Control k => new[] { k },
            _ => Array.Empty<Control>(),
        };
        foreach (var k in kids)
            foreach (var d in Descendants(k)) yield return d;
    }

    /// <summary>A block drawn the way the editor draws it (see the paragraph template in AvRichTextBox).</summary>
    private static Control BuildBlock(Block block, double width) => block switch
    {
        Paragraph p => BuildParagraph(p),
        Table t => BuildTable(t),
        _ => new Border(),
    };

    private static Control BuildParagraph(Paragraph p)
    {
        var body = new TextBlock
        {
            Tag = "body",
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = p.TextAlignment,
            FontFamily = p.FontFamily,
            FontSize = p.FontSize > 0 ? p.FontSize : 14.67,
            FontWeight = p.FontWeight,
            Foreground = Brushes.Black,
        };
        if (p.LineHeight > 0) body.LineHeight = p.LineHeight;
        var inlines = new InlineCollection();
        foreach (var ied in p.GetInlines)
        {
            switch (ied)
            {
                case EditableLineBreak:
                    inlines.Add(new LineBreak());
                    break;
                case EditableRun r:
                    var run = new Run(r.Text ?? "")
                    {
                        FontFamily = r.FontFamily,
                        FontSize = r.FontSize > 0 ? r.FontSize : body.FontSize,
                        FontWeight = r.FontWeight,
                        FontStyle = r.FontStyle,
                        TextDecorations = r.TextDecorations,
                        BaselineAlignment = r.BaselineAlignment,
                        // The real colour: the dark page's light text and links print black and blue.
                        Foreground = r.IsSet(TextElement.ForegroundProperty) ? PaperSurface.ToPaper(r.Foreground) : Brushes.Black,
                    };
                    if (r.Background != null) run.Background = r.Background;
                    inlines.Add(run);
                    break;
                case EditableInlineUIContainer ui when ui.GetChild() is Image img:
                    inlines.Add(new InlineUIContainer(new Image
                    {
                        Source = img.Source,
                        Width = img.Width,
                        Height = img.Height,
                        Stretch = img.Stretch,
                    }));
                    break;
            }
        }
        body.Inlines = inlines;

        var dock = new DockPanel { Margin = p.IndentMargin };
        if (p.HasListMarker)
        {
            var marker = new TextBlock
            {
                Text = p.ListMarker,
                VerticalAlignment = VerticalAlignment.Top,
                FontFamily = p.ListMarkerFontFamily,
                FontSize = p.ListMarkerFontSize > 0 ? p.ListMarkerFontSize : body.FontSize,
                Foreground = Brushes.Black,
            };
            if (!double.IsNaN(p.ListMarkerWidth)) marker.Width = p.ListMarkerWidth;
            if (p.LineHeight > 0) marker.LineHeight = p.LineHeight;
            DockPanel.SetDock(marker, Dock.Left);
            dock.Children.Add(marker);
        }
        dock.Children.Add(body);
        return new Border
        {
            Margin = p.Margin,
            Background = p.Background is ISolidColorBrush { Color.A: > 0 } ? p.Background : null,
            BorderBrush = p.BorderBrush,
            BorderThickness = p.BorderThickness,
            Child = dock,
        };
    }

    private static Control BuildTable(Table t)
    {
        var cells = t.GetCells.ToList();
        int cols = Math.Max(1, cells.Select(c => c.ColNo + Math.Max(1, c.ColSpan)).DefaultIfEmpty(1).Max());
        int rows = Math.Max(1, cells.Select(c => c.RowNo + Math.Max(1, c.RowSpan)).DefaultIfEmpty(1).Max());
        var grid = new Grid { Margin = t.Margin };
        for (int i = 0; i < cols; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (int i = 0; i < rows; i++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        foreach (var cell in cells)
        {
            var stack = new StackPanel();
            foreach (var b in cell.GetCellBlocks)
                if (b is Paragraph cp) stack.Children.Add(BuildParagraph(cp));
            var border = new Border
            {
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(0.75),
                Padding = new Thickness(4),
                Background = cell.CellBackground is ISolidColorBrush { Color.A: > 0 } ? cell.CellBackground : null,
                Child = stack,
            };
            Grid.SetColumn(border, cell.ColNo);
            Grid.SetRow(border, cell.RowNo);
            Grid.SetColumnSpan(border, Math.Max(1, cell.ColSpan));
            Grid.SetRowSpan(border, Math.Max(1, cell.RowSpan));
            grid.Children.Add(border);
        }
        foreach (var tb in Descendants(grid).OfType<TextBlock>()) tb.Tag = null;   // tables move to the next page whole
        return grid;
    }

    // ================================================================== drawing a page

    /// <summary>One finished page: white paper with its slices of the document, and the page number if wanted.</summary>
    public static Control BuildPage(List<Page> pages, int index, PageLayout layout)
    {
        var size = layout.PageSize;
        var content = layout.ContentSize;
        var paper = new Canvas { Width = size.Width, Height = size.Height, Background = Brushes.White };
        TextElement.SetForeground(paper, Brushes.Black);
        foreach (var f in pages[index].Fragments)
        {
            var block = f.Build(content.Width);
            block.Width = content.Width;
            var window = new Canvas { Width = content.Width, Height = f.Height, ClipToBounds = true };
            Canvas.SetTop(block, -f.ClipTop);
            window.Children.Add(block);
            Canvas.SetLeft(window, layout.Margin);
            Canvas.SetTop(window, layout.Margin + f.Y);
            paper.Children.Add(window);
        }
        if (layout.PageNumbers)
        {
            var number = new TextBlock
            {
                Text = (index + 1).ToString(CultureInfo.CurrentCulture),
                FontFamily = new FontFamily(Documents.DefaultFont),
                FontSize = 12,
                Foreground = Brushes.Black,
                Width = size.Width,
                TextAlignment = TextAlignment.Center,
            };
            Canvas.SetTop(number, size.Height - layout.Margin - 0.2 * PageLayout.Dpi);
            paper.Children.Add(number);
        }
        paper.Measure(size);
        paper.Arrange(new Rect(size));
        return paper;
    }

    /// <summary>A page as a picture: for the preview (low dpi) and for the PDF (300 dpi).</summary>
    public static RenderTargetBitmap RenderPage(List<Page> pages, int index, PageLayout layout, double dpi)
    {
        var page = BuildPage(pages, index, layout);
        var size = layout.PageSize;
        var px = new PixelSize((int)Math.Ceiling(size.Width * dpi / 96), (int)Math.Ceiling(size.Height * dpi / 96));
        var bmp = new RenderTargetBitmap(px, new Vector(dpi, dpi));
        bmp.Render(page);
        return bmp;
    }

    // ================================================================== PDF

    /// <summary>"1-3, 5" → page indexes (0-based) within the document. Null for a range that doesn't make sense.</summary>
    public static List<int>? ParseRange(string? text, int pageCount)
    {
        if (string.IsNullOrWhiteSpace(text)) return Enumerable.Range(0, pageCount).ToList();
        var result = new SortedSet<int>();
        foreach (var raw in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = raw.Split('-', StringSplitOptions.TrimEntries);
            if (parts.Length > 2 || !int.TryParse(parts[0], out int a)) return null;
            int b = a;
            if (parts.Length == 2)
            {
                if (parts[1].Length == 0) b = pageCount;            // "3-" means to the end
                else if (!int.TryParse(parts[1], out b)) return null;
            }
            if (a < 1 || b < a || a > pageCount) return null;
            for (int i = a; i <= Math.Min(b, pageCount); i++) result.Add(i - 1);
        }
        return result.Count == 0 ? null : result.ToList();
    }

    /// <summary>Writes the chosen pages to a PDF, one 300-dpi picture per page.</summary>
    public static void WritePdf(string path, List<Page> pages, PageLayout layout, IEnumerable<int> which, string title)
    {
        var size = layout.PageSize;
        float wPt = (float)(size.Width * 72 / 96), hPt = (float)(size.Height * 72 / 96);
        var tmp = path + ".drafthawk-saving";
        using (var stream = File.Create(tmp))
        using (var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
               {
                   Title = title,
                   Creator = "DraftHawk",
                   Producer = "DraftHawk",
                   RasterDpi = (float)PrintDpi,
                   Creation = DateTime.Now,
                   Modified = DateTime.Now,
               }))
        {
            foreach (int i in which)
            {
                using var bmp = RenderPage(pages, i, layout, PrintDpi);
                using var image = ToSkImage(bmp);
                var canvas = doc.BeginPage(wPt, hPt);
                canvas.Scale(wPt / image.Width, hPt / image.Height);
                canvas.DrawImage(image, 0, 0);
                doc.EndPage();
            }
            doc.Close();
        }
        File.Move(tmp, path, overwrite: true);
    }

    private static SKImage ToSkImage(RenderTargetBitmap bmp)
    {
        // Through PNG, so the pixel layout (BGRA or RGBA, which differs between systems) is always read right.
        using var ms = new MemoryStream();
        bmp.Save(ms);
        return SKImage.FromEncodedData(ms.ToArray());
    }

    // ================================================================== printers (CUPS)

    public sealed record Printers(List<string> Names, string? Default, string? Problem);

    /// <summary>The printers set up on this computer (System Settings › Printers on a Mac, CUPS on Linux).</summary>
    public static async Task<Printers> GetPrintersAsync()
    {
        var (code, names, err) = await RunAsync("lpstat", "-e");
        if (code == -1)
            return new Printers(new(), null, OperatingSystem.IsMacOS()
                ? "Printing isn't available on this Mac."
                : "Printing isn't set up on this computer (CUPS isn't installed). You can still save a PDF.");
        var list = names.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
        var (_, def, _) = await RunAsync("lpstat", "-d");
        string? d = null;
        int colon = def.IndexOf(':');
        if (colon > 0) d = def[(colon + 1)..].Trim();
        if (d != null && !list.Contains(d)) d = null;
        return new Printers(list, d, list.Count == 0 ? "No printers are set up. Add one in your system's printer settings, or save a PDF." : null);
    }

    /// <summary>Sends a PDF to a printer. Returns null when the printer accepted it, otherwise what went wrong.</summary>
    public static async Task<string?> SendToPrinterAsync(string pdf, string printer, int copies, PageLayout layout, string title)
    {
        var args = new List<string>
        {
            "-d", printer,
            "-n", Math.Clamp(copies, 1, 999).ToString(CultureInfo.InvariantCulture),
            "-t", title,
            "-o", "media=" + layout.Paper,
            "-o", layout.Landscape ? "orientation-requested=4" : "orientation-requested=3",
            "-o", "fit-to-page",
            pdf,
        };
        var (code, output, err) = await RunAsync("lp", args.ToArray());
        if (code == 0) return null;
        if (code == -1) return "The print command (lp) couldn't be started.";
        var msg = (err + "\n" + output).Trim();
        return msg.Length > 0 ? msg : $"The printer didn't accept the document (lp exited with {code}).";
    }

    private static async Task<(int code, string output, string error)> RunAsync(string file, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.Environment["LANG"] = "C";   // English messages, so "system default destination:" parses
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await p.WaitForExitAsync(cts.Token);
            return (p.ExitCode, await output, await error);
        }
        catch (Exception) { return (-1, "", ""); }
    }
}
