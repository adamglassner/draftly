using Avalonia.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using DraftHawk.Desktop.Controls;
using DraftHawk.Desktop.Dialogs;
using DraftHawk.Desktop.Services;
using AppTheme = DraftHawk.Desktop.Services.Theme;

namespace DraftHawk.Desktop;

/// <summary>Everything the ribbon, the classic menus and Hawkline share: one implementation of each command.</summary>
public partial class MainWindow
{
    // ================================================================== files

    private static readonly FilePickerFileType RtfType = new("Rich Text Document") { Patterns = new[] { "*.rtf" }, MimeTypes = new[] { "application/rtf", "text/rtf" }, AppleUniformTypeIdentifiers = new[] { "public.rtf" } };
    private static readonly FilePickerFileType TxtType = new("Plain Text") { Patterns = new[] { "*.txt" }, MimeTypes = new[] { "text/plain" }, AppleUniformTypeIdentifiers = new[] { "public.plain-text" } };
    private static readonly FilePickerFileType MdType = new("Markdown") { Patterns = new[] { "*.md", "*.markdown" }, MimeTypes = new[] { "text/markdown" }, AppleUniformTypeIdentifiers = new[] { "net.daringfireball.markdown" } };
    private static readonly FilePickerFileType DocxType = new("Word Document") { Patterns = new[] { "*.docx" }, AppleUniformTypeIdentifiers = new[] { "org.openxmlformats.wordprocessingml.document" } };
    private static readonly FilePickerFileType AllDocsType = new("All documents") { Patterns = new[] { "*.rtf", "*.txt", "*.md", "*.markdown", "*.docx" } };

    public async Task OpenDialog()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open",
            AllowMultiple = true,
            FileTypeFilter = new[] { AllDocsType, RtfType, TxtType, MdType, DocxType, FilePickerFileTypes.All },
        });
        foreach (var f in files)
            if (f.TryGetLocalPath() is { } p) OpenFile(p);
    }

    public async Task<bool> Save(DocTab tab)
    {
        if (tab.Path == null) return await SaveAs(tab, null);
        return SaveTo(tab, tab.Path, tab.Format);
    }

    /// <summary>Save As; with a format, the dialog starts in that format (Save as › Plain text, say).</summary>
    public async Task<bool> SaveAs(DocTab tab, DocFormat? format)
    {
        var fmt = format ?? tab.Format;
        var types = fmt switch
        {
            DocFormat.Txt => new[] { TxtType, RtfType, MdType },
            DocFormat.Md => new[] { MdType, RtfType, TxtType },
            _ => new[] { RtfType, TxtType, MdType },
        };
        string ext = fmt switch { DocFormat.Txt => "txt", DocFormat.Md => "md", _ => "rtf" };
        string baseName = tab.Path != null ? System.IO.Path.GetFileNameWithoutExtension(tab.Path) : "Document";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save As",
            SuggestedFileName = baseName + "." + ext,
            DefaultExtension = ext,
            FileTypeChoices = types,
            ShowOverwritePrompt = true,
        });
        if (file?.TryGetLocalPath() is not { } path) return false;
        if (string.IsNullOrEmpty(System.IO.Path.GetExtension(path))) path += "." + ext;
        var chosen = Documents.FormatOf(path);
        if (chosen == DocFormat.Docx) { chosen = DocFormat.Rtf; path = System.IO.Path.ChangeExtension(path, "rtf"); }
        return SaveTo(tab, path, chosen);
    }

    private bool SaveTo(DocTab tab, string path, DocFormat format)
    {
        try
        {
            Documents.Save(tab.Box, path, format);
        }
        catch (Exception ex)
        {
            _ = MessageDialog.Show(this, "Save", $"DraftHawk couldn't save \"{System.IO.Path.GetFileName(path)}\".\n\n{ex.Message}", MessageKind.Error);
            return false;
        }
        bool losesFormatting = format != DocFormat.Rtf && tab.Format == DocFormat.Rtf;
        tab.Path = path;
        tab.Format = format;
        tab.MarkSaved();
        SettingsService.AddRecent(path);
        SavedInfo.Text = "Saved " + DateTime.Now.ToString("h:mm tt");
        UpdateTitle();
        RefreshTabs();
        UpdateStatus();
        if (losesFormatting)
            ShowInfo(format == DocFormat.Txt
                ? "Saved as plain text: fonts, colours and pictures aren't kept in .txt files."
                : "Saved as Markdown: colours, fonts and alignment aren't kept in .md files.");
        return true;
    }

    // ================================================================== editing

    private void Undo() { if (_tab.Box.CanUndo) _tab.Box.Undo(); RefreshAfterEdit(); }
    private void Redo() { if (_tab.Box.CanRedo) _tab.Box.Redo(); RefreshAfterEdit(); }

    private void RefreshAfterEdit()
    {
        UpdateFormattingUi();
        UpdateStatus();
    }

    private void Bold() { _tab.Box.BoldCommand(); RefreshAfterEdit(); }
    private void Italic() { _tab.Box.ItalicCommand(); RefreshAfterEdit(); }
    private void Underline() { _tab.Box.UnderlineCommand(); RefreshAfterEdit(); }
    private void Strikethrough() { _tab.Box.StrikethroughCommand(); RefreshAfterEdit(); }
    private void Align(TextAlignment a) { _tab.Box.SetAlignment(a); RefreshAfterEdit(); }
    private void LineSpacing(double m) { _tab.Box.SetLineSpacing(m); RefreshAfterEdit(); }

    private void ToggleList(string kind)
    {
        _tab.Box.SetList(_tab.Box.CurrentListKind() == kind ? null : kind);
        RefreshAfterEdit();
    }

    public static readonly string[] StyleNames = { "Normal", "Title", "Heading 1", "Heading 2", "Heading 3" };

    /// <summary>Paragraph styles: Title and headings are just bigger, bold text, as in WordPad documents.</summary>
    private void ApplyStyle(string name)
    {
        double body = S.DefaultFontSize;
        (double pt, bool bold) = name switch
        {
            "Title" => (26.0, true),
            "Heading 1" => (20.0, true),
            "Heading 2" => (16.0, true),
            "Heading 3" => (13.0, true),
            _ => (body, false),
        };
        _tab.Box.ApplyParagraphLook(Pt(pt), bold);
        RefreshAfterEdit();
    }

    /// <summary>Pressing Enter at the end of a Title or heading starts a Normal paragraph, as in Word (and the Windows app).</summary>
    private bool HandleEnterAfterHeading()
    {
        var box = _tab.Box;
        if (box.IsReadOnly || !box.CaretAtParagraphEnd || CurrentStyleName() == "Normal") return false;
        box.InsertParagraphBreak();
        ApplyStyle("Normal");
        return true;
    }

    private string CurrentStyleName()
    {
        var (size, bold) = _tab.Box.CurrentParagraphLook();
        if (!bold) return "Normal";
        double pt = Math.Round(size * 72 / 96);
        return pt switch { 26 => "Title", 20 => "Heading 1", 16 => "Heading 2", 13 => "Heading 3", _ => "Normal" };
    }

    private static double Pt(double points) => points * 96.0 / 72.0;

    private void SetFontFamily(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        _tab.Box.ApplyRunFormat(Inline.FontFamilyProperty, new FontFamily(name));
        _tab.Box.Focus();
        RefreshAfterEdit();
    }

    private void SetFontSize(double points)
    {
        if (points < 1 || points > 1638) return;
        _tab.Box.ApplyRunFormat(Inline.FontSizeProperty, Pt(points));
        _tab.Box.Focus();
        RefreshAfterEdit();
    }

    private void GrowFont(int dir)
    {
        double now = _tab.Box.GetRunFormat(Inline.FontSizeProperty) is double px ? px * 72 / 96 : S.DefaultFontSize;
        var sizes = FontSizes;
        double next = dir > 0 ? sizes.FirstOrDefault(s => s > now + 0.1, now + 2) : sizes.LastOrDefault(s => s < now - 0.1, Math.Max(1, now - 2));
        SetFontSize(next);
    }

    private void SetTextColor(Color? c)
    {
        // Black ("automatic") on the dark page is shown light; it's still saved and printed as black.
        bool automatic = c == null || c == Colors.Black;
        _tab.Box.ApplyRunFormat(Inline.ForegroundProperty,
            new SolidColorBrush(automatic && _tab.Box.DarkPage ? AvRichTextBox.PaperSurface.DarkPageText : c ?? Colors.Black));
        _tab.Box.RefreshPageColors();
        _tab.Box.Focus();
        RefreshAfterEdit();
    }

    private void SetHighlight(Color? c)
    {
        _tab.Box.ApplyRunFormat(Inline.BackgroundProperty, c is { } col ? new SolidColorBrush(col) : Brushes.Transparent);
        _tab.Box.RefreshPageColors();   // text on a light highlight stays dark on the dark page
        _tab.Box.Focus();
        RefreshAfterEdit();
    }

    private void InsertNowTimeDate()
    {
        _tab.Box.InsertTextAtCaret(DateTime.Now.ToString("h:mm tt M/d/yyyy"));
        RefreshAfterEdit();
    }

    private async Task InsertDateTimeDialog()
    {
        var now = DateTime.Now;
        var formats = new[] { "M/d/yyyy", "dddd, MMMM d, yyyy", "MMMM d, yyyy", "yyyy-MM-dd", "d MMMM yyyy", "h:mm tt", "h:mm:ss tt", "h:mm tt M/d/yyyy" };
        var choice = await MessageDialog.Pick(this, "Date and time", "Choose a format:", formats.Select(f => now.ToString(f)).ToArray());
        if (choice is { } i)
        {
            _tab.Box.InsertTextAtCaret(now.ToString(formats[i]));
            RefreshAfterEdit();
        }
        _tab.Box.Focus();
    }

    private async Task InsertPicture()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Insert picture",
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        try
        {
            using var stream = File.OpenRead(path);
            var bmp = new Bitmap(stream);
            _tab.Box.InsertImage(bmp);
        }
        catch (Exception ex)
        {
            await MessageDialog.Show(this, "Insert picture", $"DraftHawk couldn't read that picture.\n\n{ex.Message}", MessageKind.Error);
        }
        RefreshAfterEdit();
    }

    private async Task OpenSettings()
    {
        await new SettingsWindow().ShowDialog(this);
    }

    /// <summary>The print window (preview on the left, printer and page setup on the right).</summary>
    public PrintWindow? PrintDialog { get; private set; }

    private async Task Print(bool preview = false)
    {
        if (PrintDialog != null) { PrintDialog.Activate(); return; }
        PrintWindow win;
        try
        {
            win = new PrintWindow(_tab.Box.FlowDocument, _tab.Name, preview);
        }
        catch (Exception ex)
        {
            await MessageDialog.Show(this, "Print", "DraftHawk couldn't lay out the pages.\n\n" + ex.Message, MessageKind.Error);
            return;
        }
        PrintDialog = win;
        try
        {
            if (App.IsSelfTest) { win.Show(this); return; }   // the self-test drives it and closes it
            await win.ShowDialog(this);
        }
        finally
        {
            if (!App.IsSelfTest) PrintDialog = null;
        }
        if (win.Result != null) ShowInfo(win.Result);
        _tab.Box.Focus();
    }

    private void SetInterface(InterfaceStyle style)
    {
        if (S.Interface == style) return;
        S.Interface = style;
        SettingsService.Commit();   // re-applies the theme (Hawkline has its own colours) and rebuilds the chrome
    }

    private void SetTheme(ThemeMode mode)
    {
        S.Theme = mode;
        SettingsService.Commit();
    }

    private void ToggleTheme() => SetTheme(AppTheme.IsDark ? ThemeMode.Light : ThemeMode.Dark);

    private void ToggleStatusBar()
    {
        S.ShowStatusBar = !S.ShowStatusBar;
        SettingsService.Commit();
    }

    private void ZoomToPageWidth()
    {
        double room = CanvasHost.Bounds.Width - 48;
        if (room > 100) SetZoom(room / Documents.PageWidth);
    }

    // ================================================================== fonts

    private static readonly double[] FontSizes = { 8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72 };

    private static List<string>? _fontNames;
    private static List<string> FontNames => _fontNames ??= FontManager.Current.SystemFonts
        .Select(f => f.Name).Where(n => !n.StartsWith('.')).Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

    // ================================================================== formatting state (toolbar buttons that light up)

    private readonly List<(ToggleButton Button, Func<bool> IsOn)> _toggles = new();
    private readonly List<ComboBox> _fontBoxes = new();
    private readonly List<ComboBox> _sizeBoxes = new();
    private readonly List<Action> _stateUpdaters = new();

    private void ResetFormattingRegistry()
    {
        _toggles.Clear();
        _fontBoxes.Clear();
        _sizeBoxes.Clear();
        _stateUpdaters.Clear();
    }

    private bool IsBold() => _tab.Box.GetRunFormat(Inline.FontWeightProperty) is FontWeight w && w >= FontWeight.SemiBold;
    private bool IsItalic() => _tab.Box.GetRunFormat(Inline.FontStyleProperty) is FontStyle s && s != FontStyle.Normal;

    private void UpdateFormattingUi()
    {
        if (_tab == null) return;
        _updatingUi = true;
        try
        {
            foreach (var (b, on) in _toggles)
            {
                bool v;
                try { v = on(); } catch { v = false; }
                b.IsChecked = v;
            }
            string? font = (_tab.Box.GetRunFormat(Inline.FontFamilyProperty) as FontFamily)?.Name;
            foreach (var box in _fontBoxes) { box.SelectedItem = font != null && FontNames.Contains(font) ? font : null; box.PlaceholderText = font ?? ""; }
            // The caret's run, else its paragraph, else the document default (an empty run at the start can have no size).
            static bool Ok(double v) => double.IsFinite(v) && v > 0;
            double sizePx = _tab.Box.GetRunFormat(Inline.FontSizeProperty) is double px && Ok(px) ? px : _tab.Box.CurrentParagraphLook().Size;
            if (!Ok(sizePx)) sizePx = SettingsService.Current.DefaultFontSize * 96 / 72;
            string size = sizePx > 0 ? FormatPoints(sizePx * 72 / 96) : "";
            foreach (var box in _sizeBoxes)
            {
                // Pick the matching list entry when there is one (that's what the box shows), otherwise type it in.
                // a size that isn't in the list (a Title's 26.5, say) joins it, so the box can always select it.
                var items = FontSizes.Select(FormatPoints).ToList();
                if (size != "" && !items.Contains(size))
                {
                    items.Add(size);
                    items = items.OrderBy(i => double.Parse(i)).ToList();
                }
                if (!(box.ItemsSource is List<string> cur && cur.SequenceEqual(items))) box.ItemsSource = items;
                box.SelectedItem = size == "" ? null : size;
                box.Text = size;
            }
            foreach (var u in _stateUpdaters) u();
        }
        finally { _updatingUi = false; }
    }

    private static string FormatPoints(double pt) => Math.Abs(pt - Math.Round(pt)) < 0.05 ? Math.Round(pt).ToString() : pt.ToString("0.#");

    /// <summary>The font name box used by every interface.</summary>
    private ComboBox MakeFontBox(double width)
    {
        var box = new ComboBox { Classes = { "toolbar" }, Width = width, ItemsSource = FontNames, MaxDropDownHeight = 420 };
        ToolTip.SetTip(box, "Font");
        box.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((name, _) =>
            new TextBlock { Text = name, FontFamily = new FontFamily(name ?? "Inter"), FontSize = 14 });
        box.SelectionChanged += (_, _) => { if (!_updatingUi && box.SelectedItem is string f) SetFontFamily(f); };
        _fontBoxes.Add(box);
        return box;
    }

    /// <summary>The font size box: pick from the list or type a size and press Enter.</summary>
    private ComboBox MakeSizeBox(double width)
    {
        var box = new ComboBox { Classes = { "toolbar" }, Width = width, ItemsSource = FontSizes.Select(FormatPoints).ToList(), IsEditable = true };
        ToolTip.SetTip(box, "Font size");
        box.SelectionChanged += (_, _) =>
        {
            if (!_updatingUi && box.SelectedItem is string s && double.TryParse(s, out var pt)) SetFontSize(pt);
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter && double.TryParse(box.Text, out var pt)) { e.Handled = true; SetFontSize(pt); }
        };
        // A box made while the interface is rebuilt gets its template later; show the current size once it has one.
        box.TemplateApplied += (_, _) => Dispatcher.UIThread.Post(UpdateFormattingUi);
        _sizeBoxes.Add(box);
        return box;
    }

    /// <summary>Paragraph style picker (Normal, Title, Heading 1–3).</summary>
    private ComboBox MakeStyleBox(double width)
    {
        var box = new ComboBox { Classes = { "toolbar" }, Width = width, ItemsSource = StyleNames };
        ToolTip.SetTip(box, "Paragraph style");
        box.SelectionChanged += (_, _) => { if (!_updatingUi && box.SelectedItem is string s) { ApplyStyle(s); _tab.Box.Focus(); } };
        _stateUpdaters.Add(() => box.SelectedItem = CurrentStyleName());
        return box;
    }

    private ToggleButton Toggle(string icon, string tip, Action click, Func<bool> isOn, double size = 16)
    {
        var b = new ToggleButton { Classes = { "flat", "tool" }, Content = new Icon(icon, size) };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => { click(); _tab.Box.Focus(); };
        _toggles.Add((b, isOn));
        return b;
    }

    private Button Tool(string icon, string tip, Action click, double size = 16)
    {
        var b = new Button { Classes = { "flat", "tool" }, Content = new Icon(icon, size) };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    private static readonly Color[] TextColors =
    {
        Color.Parse("#000000"), Color.Parse("#7F7F7F"), Color.Parse("#880015"), Color.Parse("#ED1C24"),
        Color.Parse("#FF7F27"), Color.Parse("#FFC90E"), Color.Parse("#22B14C"), Color.Parse("#00A2E8"),
        Color.Parse("#3F48CC"), Color.Parse("#A349A4"), Color.Parse("#FFFFFF"), Color.Parse("#C3C3C3"),
        Color.Parse("#B97A57"), Color.Parse("#FFAEC9"), Color.Parse("#99D9EA"), Color.Parse("#7092BE"),
    };

    private static readonly Color[] HighlightColors =
    {
        Color.Parse("#FFFF00"), Color.Parse("#00FF00"), Color.Parse("#00FFFF"), Color.Parse("#FF00FF"),
        Color.Parse("#FFC000"), Color.Parse("#FF8080"), Color.Parse("#B4C7E7"), Color.Parse("#D9D9D9"),
    };

    /// <summary>A colour button with its palette: text colour or highlight.</summary>
    private Button ColorButton(bool highlight)
    {
        var b = new Button { Classes = { "flat", "tool" }, Content = new Icon(highlight ? "Highlight" : "TextColor", 16), Width = 40 };
        ToolTip.SetTip(b, highlight ? "Highlight colour" : "Text colour");
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        var grid = new WrapPanel { Width = 8 * 26, Margin = new Thickness(4) };
        foreach (var c in highlight ? HighlightColors : TextColors)
        {
            var swatch = new Button
            {
                Width = 22, Height = 22, Margin = new Thickness(2), Padding = new Thickness(0), CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(c), BorderBrush = new SolidColorBrush(Color.Parse("#40000000")), BorderThickness = new Thickness(1),
            };
            ToolTip.SetTip(swatch, c.ToString());
            swatch.Click += (_, _) => { flyout.Hide(); if (highlight) SetHighlight(c); else SetTextColor(c); };
            grid.Children.Add(swatch);
        }
        var none = new Button { Classes = { "flat" }, Content = highlight ? "No highlight" : "Automatic (black)", Margin = new Thickness(2, 6, 2, 2), HorizontalAlignment = HorizontalAlignment.Stretch };
        none.Click += (_, _) => { flyout.Hide(); if (highlight) SetHighlight(null); else SetTextColor(null); };
        flyout.Content = new StackPanel { Children = { grid, none } };
        b.Flyout = flyout;
        return b;
    }

    // ================================================================== find and replace

    private TextBox? _findBox, _replaceBox;
    private CheckBox? _matchCase;
    private StackPanel? _replaceRow;
    private TextBlock? _findStatus;

    public void ShowFind(bool replace)
    {
        if (_findBox == null) BuildFindBar();
        _replaceRow!.IsVisible = replace;
        FindHost.IsVisible = true;
        if (_tab.Box.SelectionLength is > 0 and < 200 && !_tab.Box.SelectedText.Contains('\r'))
            _findBox!.Text = _tab.Box.SelectedText;
        _findBox!.Focus();
        _findBox.SelectAll();
    }

    public void HideFind()
    {
        FindHost.IsVisible = false;
        _tab.Box.Focus();
    }

    private void BuildFindBar()
    {
        _findBox = new TextBox { Width = 260, PlaceholderText = "Find", VerticalContentAlignment = VerticalAlignment.Center };
        _replaceBox = new TextBox { Width = 260, PlaceholderText = "Replace with", VerticalContentAlignment = VerticalAlignment.Center };
        _matchCase = new CheckBox { Content = "Match case", Margin = new Thickness(8, 0, 0, 0) };
        _findStatus = new TextBlock { Classes = { "secondary" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        _findBox.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter) { e.Handled = true; FindNext(!e.KeyModifiers.HasFlag(KeyModifiers.Shift)); }
            else if (e.Key == Avalonia.Input.Key.Escape) { e.Handled = true; HideFind(); }
        };
        _replaceBox.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter) { e.Handled = true; ReplaceOne(); }
            else if (e.Key == Avalonia.Input.Key.Escape) { e.Handled = true; HideFind(); }
        };

        Button Text(string label, Action a)
        {
            var b = new Button { Content = label, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.Click += (_, _) => a();
            return b;
        }

        var findRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
        findRow.Children.Add(_findBox);
        findRow.Children.Add(Tool("ChevronDown", "Next (Enter)", () => FindNext(true)));
        var prev = Tool("ChevronDown", "Previous (Shift+Enter)", () => FindNext(false));
        prev.RenderTransform = new RotateTransform(180);
        findRow.Children.Add(prev);
        findRow.Children.Add(_matchCase);
        findRow.Children.Add(_findStatus);

        _replaceRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        _replaceRow.Children.Add(_replaceBox);
        _replaceRow.Children.Add(Text("Replace", ReplaceOne));
        _replaceRow.Children.Add(Text("Replace all", () => ReplaceAll()));

        var close = Tool("Close", "Close (Esc)", HideFind, 14);
        var dock = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        dock.Children.Add(close);
        dock.Children.Add(new StackPanel { Children = { findRow, _replaceRow } });
        FindHost.Child = Res(Res(new Border
        {
            Child = dock, Padding = new Thickness(10, 8), Margin = new Thickness(8, 0, 8, 6), CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
        }, Border.BackgroundProperty, "RibbonBg"), Border.BorderBrushProperty, "RibbonBorder");
    }

    private StringComparison Comparison => _matchCase?.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>Finds the next (or previous) match after the selection, wrapping round the document.</summary>
    public bool FindNext(bool forward)
    {
        var needle = _findBox?.Text;
        if (string.IsNullOrEmpty(needle)) { if (!FindHost.IsVisible) ShowFind(false); return false; }
        var text = _tab.Box.DocumentText;
        int start = _tab.Box.SelectionStart, len = _tab.Box.SelectionLength;
        int at;
        if (forward)
        {
            at = text.IndexOf(needle, Math.Min(text.Length, start + len), Comparison);
            if (at < 0) at = text.IndexOf(needle, 0, Comparison);
        }
        else
        {
            at = start > 0 ? text.LastIndexOf(needle, start - 1, Comparison) : -1;
            if (at < 0) at = text.LastIndexOf(needle, Comparison);
        }
        if (_findStatus != null) _findStatus.Text = at < 0 ? "No matches" : "";
        if (at < 0) return false;
        _tab.Box.SelectRange(at, needle.Length);
        return true;
    }

    private void ReplaceOne()
    {
        var needle = _findBox?.Text;
        if (string.IsNullOrEmpty(needle)) return;
        if (string.Equals(_tab.Box.SelectedText, needle, Comparison))
        {
            _tab.Box.ReplaceSelection(_replaceBox?.Text ?? "");
            RefreshAfterEdit();
        }
        FindNext(true);
    }

    /// <summary>Replaces every match; returns how many.</summary>
    public int ReplaceAll()
    {
        var needle = _findBox?.Text;
        if (string.IsNullOrEmpty(needle)) return 0;
        var replacement = _replaceBox?.Text ?? "";
        var text = _tab.Box.DocumentText;
        var hits = new List<int>();
        for (int i = text.IndexOf(needle, Comparison); i >= 0; i = text.IndexOf(needle, i + needle.Length, Comparison)) hits.Add(i);
        // Back to front, so the earlier positions stay valid.
        for (int k = hits.Count - 1; k >= 0; k--)
        {
            _tab.Box.SelectRange(hits[k], needle.Length);
            _tab.Box.ReplaceSelection(replacement);
        }
        if (_findStatus != null) _findStatus.Text = hits.Count == 1 ? "1 replacement" : $"{hits.Count} replacements";
        RefreshAfterEdit();
        return hits.Count;
    }
}
