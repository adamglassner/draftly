using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvRichTextBox;
using DraftHawk.Desktop.Controls;
using DraftHawk.Desktop.Dialogs;
using DraftHawk.Desktop.Services;
using RichTextBox = AvRichTextBox.RichTextBox;

namespace DraftHawk.Desktop;

/// <summary>One open document: its own editor (so undo stays with it), file and saved state.</summary>
public sealed class DocTab
{
    public required RichTextBox Box { get; init; }
    public string? Path { get; set; }
    public DocFormat Format { get; set; } = DocFormat.Rtf;
    public int SavedStamp { get; set; }
    public bool Dirty => Box.ChangeStamp != SavedStamp;
    public string Name => Path != null ? System.IO.Path.GetFileName(Path) : "Untitled";
    public void MarkSaved() => SavedStamp = Box.ChangeStamp;
}

public partial class MainWindow : Window
{
    private static AppSettings S => SettingsService.Current;

    private readonly List<DocTab> _tabs = new();
    private DocTab _tab = null!;
    private readonly DispatcherTimer _statusTimer;
    private bool _closingConfirmed;
    private bool _updatingUi;

    /// <summary>Cmd on macOS, Ctrl elsewhere.</summary>
    private static readonly KeyModifiers Primary = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
    private static string Key(string rest) => (OperatingSystem.IsMacOS() ? "Cmd+" : "Ctrl+") + rest;

    public MainWindow() : this(new List<string>()) { }

    public MainWindow(List<string> files)
    {
        InitializeComponent();
        Width = S.WindowWidth;
        Height = S.WindowHeight;
        if (S.WindowMaximized) WindowState = WindowState.Maximized;

        InfoClose.Content = new Icon("Close", 14);
        InfoClose.Click += (_, _) => HideInfo();
        ZoomOutBtn.Content = new Icon("Minus", 14);
        ZoomInBtn.Content = new Icon("Plus", 14);
        ZoomOutBtn.Click += (_, _) => SetZoom(S.Zoom - 0.1);
        ZoomInBtn.Click += (_, _) => SetZoom(S.Zoom + 0.1);
        ZoomSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty && !_updatingUi) SetZoom(ZoomSlider.Value / 100.0);
        };
        CanvasHost.SizeChanged += (_, _) => UpdatePageWidth();

        AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Tunnel);
        Closing += MainWindow_Closing;
        SettingsService.Changed += ApplySettings;

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _statusTimer.Start();

        NewTab();
        ApplySettings();
        SetUpMacMenuBar();   // after the first tab: the menus look at the current document

        Opened += async (_, _) =>
        {
            if (App.IsSelfTest) { await RunSelfTestAsync(); return; }
            if (S.RestoreTabs)
                foreach (var f in S.OpenFiles.Where(File.Exists)) OpenFile(f);
            foreach (var f in files) OpenFile(f);
            _tab.Box.Focus();
            _ = Updates.CheckOnStartupAsync(this);
        };
    }

    /// <summary>Binds a property to one of the theme's colours, so it follows light/dark and Hawkline.</summary>
    internal static T Res<T>(T target, AvaloniaProperty property, string key) where T : AvaloniaObject
    {
        target.Bind(property, Application.Current!.GetResourceObservable(key));
        return target;
    }

    // ================================================================== documents and tabs

    private RichTextBox CreateEditor()
    {
        var box = new RichTextBox
        {
            BorderThickness = new Thickness(0),
            Zoom = S.Zoom,
            LineBreakOnShiftEnter = true,
        };
        box.SetPageColors(Services.Theme.IsDarkPage);
        box.DocumentSelectionChanged += () => Dispatcher.UIThread.Post(UpdateFormattingUi);
        return box;
    }

    /// <summary>Opens a new, empty document in its own tab.</summary>
    public DocTab NewTab()
    {
        var tab = new DocTab { Box = CreateEditor() };
        Documents.NewDocument(tab.Box);
        tab.MarkSaved();
        _tabs.Insert(_tab == null ? _tabs.Count : _tabs.IndexOf(_tab) + 1, tab);
        ActivateTab(tab);
        return tab;
    }

    private void ActivateTab(DocTab tab)
    {
        _tab = tab;
        PageHost.Content = tab.Box;
        RefreshTabs();
        UpdateTitle();
        UpdateFormattingUi();
        UpdateStatus();
        Dispatcher.UIThread.Post(() => tab.Box.Focus(), DispatcherPriority.Background);
    }

    /// <summary>A tab nobody has typed in yet (a file opens into it instead of adding a tab).</summary>
    private static bool IsBlank(DocTab t) => t.Path == null && !t.Dirty && t.Box.DocumentText.Trim('\r', '\n').Length == 0;

    public bool OpenFile(string path)
    {
        try { path = System.IO.Path.GetFullPath(path); } catch { }
        var existing = _tabs.FirstOrDefault(t => t.Path != null && string.Equals(t.Path, path, StringComparison.Ordinal));
        if (existing != null) { ActivateTab(existing); return true; }

        var tab = IsBlank(_tab) ? _tab : null;
        bool created = tab == null;
        tab ??= new DocTab { Box = CreateEditor() };
        try
        {
            Documents.Load(tab.Box, path);
        }
        catch (Exception ex)
        {
            _ = MessageDialog.Show(this, "Open", $"DraftHawk couldn't open \"{System.IO.Path.GetFileName(path)}\".\n\n{ex.Message}", MessageKind.Error);
            return false;
        }
        var format = Documents.FormatOf(path);
        tab.Format = format == DocFormat.Docx ? DocFormat.Rtf : format;
        tab.Path = format == DocFormat.Docx ? null : path;   // Word files open as a copy, saved as RTF
        tab.MarkSaved();
        if (created) _tabs.Insert(_tabs.IndexOf(_tab) + 1, tab);
        SettingsService.AddRecent(path);
        ActivateTab(tab);
        if (format == DocFormat.Docx)
            ShowInfo($"\"{System.IO.Path.GetFileName(path)}\" is a Word document. DraftHawk opened a copy; save it as Rich Text to keep your changes.");
        return true;
    }

    /// <summary>Closes a tab, asking to save first. False if the user cancelled.</summary>
    public async Task<bool> CloseTab(DocTab tab)
    {
        if (tab.Dirty)
        {
            ActivateTab(tab);
            if (!await ConfirmDiscard(tab)) return false;
        }
        int i = _tabs.IndexOf(tab);
        _tabs.Remove(tab);
        if (_tabs.Count == 0) { _tab = null!; NewTab(); }
        else if (tab == _tab) ActivateTab(_tabs[Math.Min(i, _tabs.Count - 1)]);
        else RefreshTabs();
        return true;
    }

    private void NextTab(int dir)
    {
        if (_tabs.Count < 2) return;
        ActivateTab(_tabs[(_tabs.IndexOf(_tab) + dir + _tabs.Count) % _tabs.Count]);
    }

    /// <summary>"Save changes to …?" Returns false if the user cancelled.</summary>
    private async Task<bool> ConfirmDiscard(DocTab tab)
    {
        var answer = await MessageDialog.Ask(this, "DraftHawk", $"Do you want to save changes to {tab.Name}?",
            new[] { "Save", "Don't save", "Cancel" }, defaultIndex: 0, cancelIndex: 2);
        return answer switch
        {
            0 => await Save(tab),
            1 => true,
            _ => false,
        };
    }

    // ================================================================== the tab strip

    private void RefreshTabs()
    {
        var strip = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var t in _tabs) strip.Children.Add(TabHeader(t));
        var add = new Button { Classes = { "flat", "tool" }, Content = new Icon("Plus", 14), Width = 30, Height = 30 };
        ToolTip.SetTip(add, $"New tab ({Key("T")})");
        add.Click += (_, _) => NewTab();
        strip.Children.Add(add);
        DocTabsHost.Child = strip;
        DocTabsHost.IsVisible = S.Interface != InterfaceStyle.Hawkline;
        RefreshHawkline();
    }

    private Control TabHeader(DocTab t)
    {
        var dot = new TextBlock { Text = "●", FontSize = 9, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = t.Dirty };
        Res(dot, TextBlock.ForegroundProperty, "Accent");
        var close = new Button { Classes = { "flat" }, Content = new Icon("Close", 11), Width = 22, Height = 22, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0) };
        ToolTip.SetTip(close, $"Close ({Key("W")})");
        close.Click += async (_, e) => { e.Handled = true; await CloseTab(t); };
        var dock = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        dock.Children.Add(close);
        dock.Children.Add(dot);
        dock.Children.Add(new TextBlock { Text = t.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var b = new Button { Classes = { "flat", "docTab" }, Content = dock, Margin = new Thickness(0, 0, 4, 0), Tag = t };
        if (t == _tab) b.Classes.Add("active");
        ToolTip.SetTip(b, t.Path ?? t.Name);
        b.Click += (_, _) => ActivateTab(t);
        b.PointerReleased += async (_, e) => { if (e.InitialPressMouseButton == MouseButton.Middle) await CloseTab(t); };
        return b;
    }

    private bool _lastDirty;
    private DocTab? _lastDirtyTab;

    private void UpdateTitle()
    {
        Title = (_tab.Dirty ? "*" : "") + _tab.Name + " - DraftHawk";
    }

    // ================================================================== status bar, zoom and page

    private void UpdateStatus()
    {
        if (_tab == null) return;
        // Unsaved state changes as you type: refresh the title and tab markers when it flips.
        if (_tab.Dirty != _lastDirty || _tab != _lastDirtyTab)
        {
            _lastDirty = _tab.Dirty;
            _lastDirtyTab = _tab;
            UpdateTitle();
            RefreshTabs();
        }
        var text = _tab.Box.DocumentText;
        int words = CountWords(text);
        int chars = text.Count(c => c != '\r' && c != '\n');
        WordInfo.Text = words == 1 ? "1 word" : $"{words:N0} words";
        CharInfo.Text = _tab.Box.SelectionLength > 0
            ? $"{_tab.Box.SelectedText.Count(c => c != '\r' && c != '\n'):N0} of {chars:N0} characters"
            : chars == 1 ? "1 character" : $"{chars:N0} characters";
        FormatInfo.Text = Documents.FormatName(_tab.Format);
        UpdateHawkStatus();
    }

    public static int CountWords(string text)
    {
        int n = 0;
        bool inWord = false;
        foreach (var c in text)
        {
            bool w = !char.IsWhiteSpace(c) && c != ' ';
            if (w && !inWord) n++;
            inWord = w;
        }
        return n;
    }

    private void SetZoom(double zoom)
    {
        zoom = Math.Clamp(Math.Round(zoom, 2), 0.25, 3.0);
        S.Zoom = zoom;
        SettingsService.Save();
        foreach (var t in _tabs) t.Box.Zoom = zoom;
        _updatingUi = true;
        ZoomSlider.Value = zoom * 100;
        _updatingUi = false;
        ZoomLabel.Text = $"{zoom * 100:0}%";
        UpdatePageWidth();
    }

    private void UpdatePageWidth()
    {
        double want = Documents.PageWidth * S.Zoom;
        double room = Math.Max(240, CanvasHost.Bounds.Width - 32);
        PageFrame.Width = Math.Min(want, room);
    }

    // ================================================================== info bar

    private Action? _infoAction;

    public void ShowInfo(string text, string? actionLabel = null, Action? action = null)
    {
        InfoText.Text = text;
        _infoAction = action;
        InfoAction.IsVisible = action != null;
        InfoAction.Content = actionLabel;
        InfoAction.Click -= InfoAction_Click;
        InfoAction.Click += InfoAction_Click;
        InfoBar.IsVisible = true;
    }

    private void InfoAction_Click(object? sender, RoutedEventArgs e) { var a = _infoAction; HideInfo(); a?.Invoke(); }

    public void HideInfo() { InfoBar.IsVisible = false; _infoAction = null; }

    // ================================================================== settings

    private void ApplySettings()
    {
        ApplyInterface();
        foreach (var t in _tabs)
            if (t.Box.DarkPage != Services.Theme.IsDarkPage) t.Box.SetPageColors(Services.Theme.IsDarkPage);
        StatusBar.IsVisible = S.ShowStatusBar;
        SetZoom(S.Zoom);
        RefreshTabs();
        UpdateFormattingUi();
    }

    // ================================================================== keyboard

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        // A shortcut the Mac menu bar has just carried out mustn't run a second time here.
        if (UsesMacMenuBar && (e.KeyModifiers & KeyModifiers.Meta) != 0 && MenuJustRan()) { e.Handled = true; return; }
        Window_KeyDownCore(e);
        if (e.Handled) NoteShortcut();
    }

    private async void Window_KeyDownCore(KeyEventArgs e)
    {
        var mods = e.KeyModifiers;
        bool primary = mods == Primary;
        bool primaryShift = mods == (Primary | KeyModifiers.Shift);
        var box = _tab.Box;
        bool inEditor = box.IsKeyboardFocusWithin;

        bool Do(Action a) { a(); e.Handled = true; return true; }

        if (primary)
        {
            switch (e.Key)
            {
                case Avalonia.Input.Key.N or Avalonia.Input.Key.T: Do(() => NewTab()); return;
                case Avalonia.Input.Key.O: e.Handled = true; await OpenDialog(); return;
                case Avalonia.Input.Key.S: e.Handled = true; await Save(_tab); return;
                case Avalonia.Input.Key.W: e.Handled = true; await CloseTab(_tab); return;
                case Avalonia.Input.Key.F: Do(() => ShowFind(false)); return;
                case Avalonia.Input.Key.P: e.Handled = true; await Print(); return;
                case Avalonia.Input.Key.H when !OperatingSystem.IsMacOS(): Do(() => ShowFind(true)); return;
                case Avalonia.Input.Key.OemComma: Do(() => _ = OpenSettings()); return;
                case Avalonia.Input.Key.OemPlus or Avalonia.Input.Key.Add: Do(() => SetZoom(S.Zoom + 0.1)); return;
                case Avalonia.Input.Key.OemMinus or Avalonia.Input.Key.Subtract: Do(() => SetZoom(S.Zoom - 0.1)); return;
                case Avalonia.Input.Key.D0 or Avalonia.Input.Key.NumPad0: Do(() => SetZoom(1)); return;
                case Avalonia.Input.Key.Tab: Do(() => NextTab(+1)); return;
            }
            if (inEditor)
                switch (e.Key)
                {
                    case Avalonia.Input.Key.B: Do(Bold); return;
                    case Avalonia.Input.Key.I: Do(Italic); return;
                    case Avalonia.Input.Key.U: Do(Underline); return;
                    case Avalonia.Input.Key.C: Do(box.Copy); return;
                    case Avalonia.Input.Key.X: Do(box.Cut); return;
                    case Avalonia.Input.Key.V: Do(() => box.Paste()); return;
                    case Avalonia.Input.Key.Z: Do(Undo); return;
                    case Avalonia.Input.Key.Y: Do(Redo); return;
                    case Avalonia.Input.Key.A: Do(box.SelectAll); return;
                    case Avalonia.Input.Key.L: Do(() => Align(TextAlignment.Left)); return;
                    case Avalonia.Input.Key.E: Do(() => Align(TextAlignment.Center)); return;
                    case Avalonia.Input.Key.R: Do(() => Align(TextAlignment.Right)); return;
                    case Avalonia.Input.Key.J: Do(() => Align(TextAlignment.Justify)); return;
                }
        }
        else if (primaryShift)
        {
            switch (e.Key)
            {
                case Avalonia.Input.Key.S: e.Handled = true; await SaveAs(_tab, null); return;
                case Avalonia.Input.Key.Tab: Do(() => NextTab(-1)); return;
                case Avalonia.Input.Key.Z when inEditor: Do(Redo); return;
                case Avalonia.Input.Key.V when inEditor: Do(() => box.Paste(plainTextOnly: true)); return;
                case Avalonia.Input.Key.L when inEditor: Do(() => ToggleList("bullet")); return;
                case Avalonia.Input.Key.F when OperatingSystem.IsMacOS(): Do(() => ShowFind(true)); return;
            }
        }
        else if (mods == (Primary | KeyModifiers.Alt) && inEditor)
        {
            switch (e.Key)
            {
                case Avalonia.Input.Key.D0: Do(() => ApplyStyle("Normal")); return;
                case Avalonia.Input.Key.D1: Do(() => ApplyStyle("Heading 1")); return;
                case Avalonia.Input.Key.D2: Do(() => ApplyStyle("Heading 2")); return;
                case Avalonia.Input.Key.D3: Do(() => ApplyStyle("Heading 3")); return;
                case Avalonia.Input.Key.T: Do(() => ApplyStyle("Title")); return;
            }
        }
        else if (mods == KeyModifiers.None)
        {
            if (e.Key == Avalonia.Input.Key.Enter && inEditor) { if (HandleEnterAfterHeading()) e.Handled = true; }
            else if (e.Key == Avalonia.Input.Key.F5 && inEditor) Do(InsertNowTimeDate);
            else if (e.Key == Avalonia.Input.Key.Escape && FindHost.IsVisible) Do(HideFind);
            else if (e.Key == Avalonia.Input.Key.F3) Do(() => FindNext(forward: true));
        }
    }

    // ================================================================== closing

    private async void MainWindow_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (_closingConfirmed || !_tabs.Any(t => t.Dirty)) { SaveWindowState(); return; }
        e.Cancel = true;
        foreach (var t in _tabs.Where(x => x.Dirty).ToList())
        {
            ActivateTab(t);
            if (!await ConfirmDiscard(t)) return;
        }
        _closingConfirmed = true;
        Close();
    }

    private void SaveWindowState()
    {
        S.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) { S.WindowWidth = Width; S.WindowHeight = Height; }
        S.OpenFiles = _tabs.Where(t => t.Path != null).Select(t => t.Path!).ToList();
        SettingsService.Save();
    }
}
