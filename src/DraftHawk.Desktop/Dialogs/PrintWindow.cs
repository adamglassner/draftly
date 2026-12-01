using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using AvRichTextBox;
using DraftHawk.Desktop.Controls;
using DraftHawk.Desktop.Services;

namespace DraftHawk.Desktop.Dialogs;

/// <summary>
/// Print and print preview in one window: the pages as they'll come out on the left; printer, copies, pages and
/// page setup (paper, orientation, margins, page numbers) on the right; Print and Save as PDF at the bottom.
/// </summary>
public sealed class PrintWindow : Window
{
    private static AppSettings S => SettingsService.Current;
    private const double PreviewDpi = 110;

    private readonly FlowDocument _doc;
    private readonly string _title;
    private PageLayout _layout;
    private List<Printing.Page> _pages = new();
    private int _page;

    private readonly Image _preview = new() { Stretch = Stretch.Uniform };
    private readonly Border _paper = new() { Background = Brushes.White, BoxShadow = BoxShadows.Parse("0 4 18 0 #40000000"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _pageLabel = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 110, TextAlignment = TextAlignment.Center };
    private readonly Button _prev = new() { Classes = { "flat", "tool" } };
    private readonly Button _next = new() { Classes = { "flat", "tool" } };

    private readonly ComboBox _printer = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _printerProblem = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false, FontSize = 12 };
    private readonly NumericUpDown _copies = new() { Minimum = 1, Maximum = 99, Value = 1, Increment = 1, FormatString = "0", HorizontalAlignment = HorizontalAlignment.Left, Width = 130 };
    private readonly RadioButton _allPages = new() { Content = "All pages", GroupName = "pages", IsChecked = true };
    private readonly RadioButton _somePages = new() { Content = "Pages", GroupName = "pages" };
    private readonly TextBox _range = new() { Watermark = "e.g. 1-3, 5", Width = 150, Margin = new Thickness(8, 0, 0, 0) };
    private readonly TextBlock _rangeError = new() { FontSize = 12, IsVisible = false, Text = "Type page numbers like 1-3, 5" };
    private readonly ComboBox _paperBox = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _orientation = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _margins = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _numbers = new() { Content = "Page numbers at the bottom" };
    private readonly Button _print = new() { Content = "Print", MinWidth = 96, IsDefault = true, Classes = { "accent" }, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly Button _savePdf = new() { Content = "Save as PDF…", HorizontalContentAlignment = HorizontalAlignment.Center, Padding = new Thickness(12, 5) };
    private readonly TextBlock _status = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    private bool _loading = true;
    private Printing.Printers _printers = new(new(), null, null);

    /// <summary>What happened, for the main window's info bar ("Sent 3 pages to …"). Null if cancelled.</summary>
    public string? Result { get; private set; }
    public int PageCount => _pages.Count;
    public int CurrentPage => _page;
    public PageLayout Layout => _layout;
    public bool CanPrint => _print.IsEnabled;
    public IReadOnlyList<string> PrinterNames => _printers.Names;

    private static readonly (string Name, double Inches)[] MarginChoices =
        { ("Narrow (0.5 in)", 0.5), ("Moderate (0.75 in)", 0.75), ("Normal (1 in)", 1.0), ("Wide (1.5 in)", 1.5) };

    public PrintWindow(FlowDocument doc, string title, bool previewFirst = false)
    {
        _doc = doc;
        _title = title;
        _layout = PageLayout.FromSettings(S);
        Title = previewFirst ? "Print preview" : "Print";
        Width = 1040;
        Height = 740;
        MinWidth = 760;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        MainWindow.Res(this, BackgroundProperty, "DialogBg");

        // ---- left: the preview
        _prev.Content = new Icon("ChevronLeft", 16);
        _next.Content = new Icon("ChevronRight", 16);
        ToolTip.SetTip(_prev, "Previous page");
        ToolTip.SetTip(_next, "Next page");
        _prev.Click += (_, _) => ShowPage(_page - 1);
        _next.Click += (_, _) => ShowPage(_page + 1);
        _paper.Child = _preview;
        var nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 6, Margin = new Thickness(0, 12, 0, 0), Children = { _prev, _pageLabel, _next } };
        var previewArea = new DockPanel { Margin = new Thickness(28, 24, 28, 16) };
        DockPanel.SetDock(nav, Dock.Bottom);
        previewArea.Children.Add(nav);
        previewArea.Children.Add(new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = _paper });
        var previewHost = new Border { Child = previewArea };
        MainWindow.Res(previewHost, Border.BackgroundProperty, "CanvasBg");
        previewHost.PointerWheelChanged += (_, e) => { if (e.Delta.Y != 0) ShowPage(_page + (e.Delta.Y < 0 ? 1 : -1)); };

        // ---- right: settings
        foreach (var (name, _) in new[] { ("Letter (8.5 × 11 in)", "Letter"), ("A4 (210 × 297 mm)", "A4") }) _paperBox.Items.Add(name);
        _paperBox.SelectedIndex = _layout.Paper == "A4" ? 1 : 0;
        _orientation.Items.Add("Portrait");
        _orientation.Items.Add("Landscape");
        _orientation.SelectedIndex = _layout.Landscape ? 1 : 0;
        foreach (var (name, _) in MarginChoices) _margins.Items.Add(name);
        _margins.SelectedIndex = Array.FindIndex(MarginChoices, m => Math.Abs(m.Inches - _layout.MarginInches) < 0.01) is int mi and >= 0 ? mi : 2;
        _numbers.IsChecked = _layout.PageNumbers;
        _paperBox.SelectionChanged += (_, _) => LayoutChanged();
        _orientation.SelectionChanged += (_, _) => LayoutChanged();
        _margins.SelectionChanged += (_, _) => LayoutChanged();
        _numbers.IsCheckedChanged += (_, _) => LayoutChanged();
        _range.GotFocus += (_, _) => _somePages.IsChecked = true;
        _range.TextChanged += (_, _) => { _somePages.IsChecked = true; ValidateRange(); };
        _allPages.IsCheckedChanged += (_, _) => ValidateRange();
        MainWindow.Res(_printerProblem, TextBlock.ForegroundProperty, "HawkWarmText");
        MainWindow.Res(_rangeError, TextBlock.ForegroundProperty, "HawkWarmText");
        MainWindow.Res(_status, TextBlock.ForegroundProperty, "TextSecondary");

        var form = new StackPanel { Spacing = 6 };
        form.Children.Add(new TextBlock { Text = "Print", FontSize = 22, FontWeight = FontWeight.Bold });
        var docName = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 10) };
        MainWindow.Res(docName, TextBlock.ForegroundProperty, "TextSecondary");
        form.Children.Add(docName);
        form.Children.Add(Label("Printer"));
        form.Children.Add(_printer);
        form.Children.Add(_printerProblem);
        form.Children.Add(Label("Copies"));
        form.Children.Add(_copies);
        form.Children.Add(Label("Pages"));
        form.Children.Add(_allPages);
        form.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { _somePages, _range } });
        form.Children.Add(_rangeError);
        var setup = new TextBlock { Text = "Page setup", FontSize = 15, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 16, 0, 0) };
        form.Children.Add(setup);
        form.Children.Add(Label("Paper"));
        form.Children.Add(_paperBox);
        form.Children.Add(Label("Orientation"));
        form.Children.Add(_orientation);
        form.Children.Add(Label("Margins"));
        form.Children.Add(_margins);
        form.Children.Add(new Border { Height = 4 });
        form.Children.Add(_numbers);

        var cancel = new Button { Content = "Cancel", MinWidth = 80, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel.Click += (_, _) => Close();
        _print.Click += async (_, _) => await PrintAsync();
        _savePdf.Click += async (_, _) => await SavePdfDialogAsync();
        var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, _print } };
        DockPanel.SetDock(right, Dock.Right);
        buttons.Children.Add(right);
        buttons.Children.Add(_savePdf);

        var side = new DockPanel { Width = 360 };
        var bottom = new StackPanel { Margin = new Thickness(24, 0, 24, 20), Children = { _status, buttons } };
        DockPanel.SetDock(bottom, Dock.Bottom);
        side.Children.Add(bottom);
        side.Children.Add(new ScrollViewer { Content = form, Padding = new Thickness(24, 22, 24, 8) });
        var sideHost = new Border { Child = side, BorderThickness = new Thickness(1, 0, 0, 0) };
        MainWindow.Res(sideHost, Border.BackgroundProperty, "ChromeBg");
        MainWindow.Res(sideHost, Border.BorderBrushProperty, "Divider");

        var root = new DockPanel();
        DockPanel.SetDock(sideHost, Dock.Right);
        root.Children.Add(sideHost);
        root.Children.Add(previewHost);
        Content = root;

        KeyDown += (_, e) =>
        {
            if (e.Source is TextBox or NumericUpDown) return;
            if (e.Key is Key.PageDown or Key.Right) { ShowPage(_page + 1); e.Handled = true; }
            else if (e.Key is Key.PageUp or Key.Left) { ShowPage(_page - 1); e.Handled = true; }
        };

        Repaginate();
        _loading = false;
        Opened += async (_, _) => await LoadPrintersAsync();
    }

    private static TextBlock Label(string text) => new() { Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) };

    // ================================================================== printers

    private Task? _printersLoading;

    /// <summary>Finds the printers once; everyone who asks waits for the same answer.</summary>
    public Task LoadPrintersAsync() => _printersLoading ??= LoadPrintersCoreAsync();

    private async Task LoadPrintersCoreAsync()
    {
        _printer.IsEnabled = false;
        _printer.Items.Clear();
        _printer.Items.Add("Looking for printers…");
        _printer.SelectedIndex = 0;
        _printers = await Printing.GetPrintersAsync();
        _printer.Items.Clear();
        foreach (var n in _printers.Names) _printer.Items.Add(n);
        if (_printers.Names.Count > 0)
        {
            string pick = _printers.Names.Contains(S.LastPrinter) ? S.LastPrinter : _printers.Default ?? _printers.Names[0];
            _printer.SelectedItem = pick;
            _printer.IsEnabled = true;
        }
        else
        {
            _printer.Items.Add("No printers");
            _printer.SelectedIndex = 0;
        }
        _printerProblem.Text = _printers.Problem;
        _printerProblem.IsVisible = _printers.Problem != null;
        UpdateButtons();
    }

    // ================================================================== layout and preview

    private void LayoutChanged()
    {
        if (_loading) return;
        _layout = new PageLayout(
            _paperBox.SelectedIndex == 1 ? "A4" : "Letter",
            _orientation.SelectedIndex == 1,
            MarginChoices[Math.Max(0, _margins.SelectedIndex)].Inches,
            _numbers.IsChecked == true);
        S.PrintPaper = _layout.Paper;
        S.PrintLandscape = _layout.Landscape;
        S.PrintMargin = _layout.MarginInches;
        S.PrintPageNumbers = _layout.PageNumbers;
        SettingsService.Save();
        Repaginate();
    }

    /// <summary>For the self-test: change the page setup as if the boxes were used.</summary>
    public void SetLayout(string paper, bool landscape, double marginInches, bool pageNumbers)
    {
        _loading = true;
        _paperBox.SelectedIndex = paper == "A4" ? 1 : 0;
        _orientation.SelectedIndex = landscape ? 1 : 0;
        _margins.SelectedIndex = Math.Max(0, Array.FindIndex(MarginChoices, m => Math.Abs(m.Inches - marginInches) < 0.01));
        _numbers.IsChecked = pageNumbers;
        _loading = false;
        LayoutChanged();
    }

    public void SetRange(string? text)
    {
        if (text == null) _allPages.IsChecked = true;
        else { _range.Text = text; _somePages.IsChecked = true; }
        ValidateRange();
    }

    private void Repaginate()
    {
        _pages = Printing.Paginate(_doc, _layout);
        ShowPage(Math.Min(_page, _pages.Count - 1));
        ValidateRange();
    }

    public void ShowPage(int index)
    {
        if (_pages.Count == 0) return;
        index = Math.Clamp(index, 0, _pages.Count - 1);
        _page = index;
        var old = _preview.Source as IDisposable;
        var bmp = Printing.RenderPage(_pages, index, _layout, PreviewDpi);
        _preview.Source = bmp;
        old?.Dispose();
        _paper.Width = _layout.PageSize.Width;
        _paper.Height = _layout.PageSize.Height;
        _pageLabel.Text = $"Page {index + 1} of {_pages.Count}";
        _prev.IsEnabled = index > 0;
        _next.IsEnabled = index < _pages.Count - 1;
    }

    private List<int>? ChosenPages() => Printing.ParseRange(_somePages.IsChecked == true ? _range.Text : null, _pages.Count);

    private void ValidateRange()
    {
        bool bad = _somePages.IsChecked == true && !string.IsNullOrWhiteSpace(_range.Text) && ChosenPages() == null;
        _rangeError.Text = $"Type page numbers from 1 to {_pages.Count}, like 1-3, 5";
        _rangeError.IsVisible = bad;
        UpdateButtons();
    }

    private bool _busy;

    private void UpdateButtons()
    {
        bool rangeOk = ChosenPages() != null;
        _print.IsEnabled = !_busy && rangeOk && _printers.Names.Count > 0;
        _savePdf.IsEnabled = !_busy && rangeOk;
    }

    // ================================================================== print and save

    /// <summary>Prints to the chosen printer. Returns null on success, otherwise the problem.</summary>
    public async Task<string?> PrintAsync()
    {
        var which = ChosenPages();
        if (which == null || _printer.SelectedItem is not string printer || !_printers.Names.Contains(printer)) return "Choose a printer and pages.";
        int copies = (int)(_copies.Value ?? 1);
        var tmp = Path.Combine(Path.GetTempPath(), $"DraftHawk-print-{Guid.NewGuid():N}.pdf");
        string? error;
        SetBusy(true, which.Count == 1 ? "Preparing the page…" : $"Preparing {which.Count} pages…");
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);   // show the message first
            Printing.WritePdf(tmp, _pages, _layout, which, _title);
            _status.Text = $"Sending to {printer}…";
            error = await Printing.SendToPrinterAsync(tmp, printer, copies, _layout, _title);
        }
        catch (Exception ex) { error = ex.Message; }
        finally
        {
            try { File.Delete(tmp); } catch { }
            SetBusy(false, "");
        }
        if (error != null)
        {
            _status.Text = "";
            if (!App.IsSelfTest) await MessageDialog.Show(this, "Print", $"DraftHawk couldn't print to {printer}.\n\n{error}", MessageKind.Error);
            return error;
        }
        S.LastPrinter = printer;
        SettingsService.Save();
        int sheets = which.Count;
        Result = $"Sent {(sheets == 1 ? "1 page" : $"{sheets} pages")}{(copies > 1 ? $" × {copies} copies" : "")} to {printer}.";
        if (!App.IsSelfTest) Close();
        return null;
    }

    private async Task SavePdfDialogAsync()
    {
        var baseName = Path.GetFileNameWithoutExtension(_title);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save as PDF",
            SuggestedFileName = (string.IsNullOrWhiteSpace(baseName) ? "Untitled" : baseName) + ".pdf",
            DefaultExtension = "pdf",
            FileTypeChoices = new[] { new FilePickerFileType("PDF document") { Patterns = new[] { "*.pdf" }, MimeTypes = new[] { "application/pdf" } } },
            ShowOverwritePrompt = true,
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        if (!path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) path += ".pdf";
        var error = await SavePdfAsync(path);
        if (error != null) await MessageDialog.Show(this, "Save as PDF", $"DraftHawk couldn't save the PDF.\n\n{error}", MessageKind.Error);
        else { Result = $"Saved \"{Path.GetFileName(path)}\"."; Close(); }
    }

    /// <summary>Writes the chosen pages to a PDF. Null on success, otherwise the problem.</summary>
    public async Task<string?> SavePdfAsync(string path)
    {
        var which = ChosenPages();
        if (which == null) return "Choose which pages to save.";
        SetBusy(true, "Saving the PDF…");
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Printing.WritePdf(path, _pages, _layout, which, _title);
            return null;
        }
        catch (Exception ex) { return ex.Message; }
        finally { SetBusy(false, ""); }
    }

    private void SetBusy(bool busy, string message)
    {
        _busy = busy;
        _status.Text = message;
        Cursor = busy ? new Cursor(StandardCursorType.Wait) : Cursor.Default;
        UpdateButtons();
    }
}
