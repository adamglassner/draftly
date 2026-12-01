using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DraftHawk.Desktop.Controls;
using DraftHawk.Desktop.Services;
using AppTheme = DraftHawk.Desktop.Services.Theme;

namespace DraftHawk.Desktop;

/// <summary>The three interfaces: Ribbon (like WordPad), Classic (menus and toolbars) and Hawkline (the Bytehawk sidebar).</summary>
public partial class MainWindow
{
    private string _ribbonTab = "Home";

    private void ApplyInterface()
    {
        ResetFormattingRegistry();
        bool hawk = S.Interface == InterfaceStyle.Hawkline;
        HawkSidebar.IsVisible = hawk;
        DocTabsHost.IsVisible = !hawk;
        DocTabsHost.Margin = hawk ? new Thickness(0) : new Thickness(8, 0, 8, 4);
        switch (S.Interface)
        {
            case InterfaceStyle.Classic: BuildClassic(); break;
            case InterfaceStyle.Hawkline: BuildHawkline(); break;
            default: BuildRibbon(); break;
        }
    }

    private static TextBlock Label(string text, double size = 13, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, FontSize = size, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center };

    private static Bitmap? _logo;
    private static Bitmap Logo => _logo ??= new Bitmap(AssetLoader.Open(new Uri("avares://DraftHawk/Assets/drafthawk-256.png")));

    // ================================================================== Ribbon

    private void BuildRibbon()
    {
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(8, 6, 8, 0) };
        var file = new Button { Classes = { "fileButton" }, Content = "File", Margin = new Thickness(0, 0, 6, 0) };
        file.Flyout = LiveFlyout(FileMenuItems);
        tabs.Children.Add(file);
        foreach (var name in new[] { "Home", "View" })
        {
            var t = new ToggleButton { Classes = { "flat", "ribbonTab" }, Content = name, IsChecked = _ribbonTab == name, CornerRadius = new CornerRadius(6, 6, 0, 0) };
            t.Click += (_, _) => { _ribbonTab = name; ApplyInterface(); UpdateFormattingUi(); };
            tabs.Children.Add(t);
        }
        var dock = new DockPanel();
        var more = Tool("More", "All menus", () => { });
        more.Flyout = LiveFlyout(AllMenusAsSubmenus);
        var theme = Tool(AppTheme.IsDark ? "Sun" : "Moon", AppTheme.IsDark ? "Light mode" : "Dark mode", ToggleTheme);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 8, 0), Children = { theme, more } };
        DockPanel.SetDock(right, Dock.Right);
        dock.Children.Add(right);
        dock.Children.Add(tabs);
        ChromeHost.Child = dock;

        var groups = new StackPanel { Orientation = Orientation.Horizontal };
        if (_ribbonTab == "View") BuildViewGroups(groups); else BuildHomeGroups(groups);
        var ribbon = new Border
        {
            Child = new ScrollViewer { Content = groups, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled },
            Margin = new Thickness(8, 0, 8, 8), Padding = new Thickness(4, 6, 4, 2), CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1), Height = 112,
        };
        Res(ribbon, Border.BackgroundProperty, "RibbonBg");
        Res(ribbon, Border.BorderBrushProperty, "RibbonBorder");
        ToolbarHost.Child = ribbon;
    }

    private Control Group(string label, Control content)
    {
        var stack = new DockPanel { Margin = new Thickness(6, 0, 6, 0) };
        var l = new TextBlock { Text = label, Classes = { "groupLabel" } };
        DockPanel.SetDock(l, Dock.Bottom);
        stack.Children.Add(l);
        stack.Children.Add(new Border { Child = content, VerticalAlignment = VerticalAlignment.Center });
        var b = new Border { Child = stack, BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(0, 0, 4, 0), Margin = new Thickness(0, 0, 4, 0) };
        Res(b, Border.BorderBrushProperty, "Divider");
        return b;
    }

    private Button Large(string icon, string text, Action click, string? tip = null)
    {
        var b = new Button
        {
            Classes = { "flat", "large" },
            Content = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new Icon(icon, 28) { HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = text, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, FontSize = 12 },
                },
            },
        };
        ToolTip.SetTip(b, tip ?? text);
        b.Click += (_, _) => click();
        return b;
    }

    private ToggleButton LargeToggle(string icon, string text, Action click, Func<bool> isOn)
    {
        var b = new ToggleButton
        {
            Classes = { "flat", "large" },
            Width = 64, Height = 74, Padding = new Thickness(2, 6, 2, 4), VerticalContentAlignment = VerticalAlignment.Top, HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new Icon(icon, 28) { HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = text, TextAlignment = TextAlignment.Center, FontSize = 12 },
                },
            },
        };
        b.Click += (_, _) => { click(); };
        _toggles.Add((b, isOn));
        return b;
    }

    private Button Small(string icon, string text, Action click, string? tip = null)
    {
        var b = new Button
        {
            Classes = { "flat", "small" },
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Icon(icon, 16), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } },
        };
        if (tip != null) ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    private Button LineSpacingButton()
    {
        var b = Tool("LineSpacing", "Line spacing", () => { });
        b.Flyout = LiveFlyout(() => new List<object>
        {
            Item("1.0", () => LineSpacing(1.0)), Item("1.15", () => LineSpacing(1.15)),
            Item("1.5", () => LineSpacing(1.5)), Item("2.0", () => LineSpacing(2.0)),
        });
        return b;
    }

    /// <summary>A toolbar row that wraps onto a second line in a narrow window instead of being cut off.</summary>
    private static WrapPanel WrapRow(params Control[] children)
    {
        var p = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 2, LineSpacing = 4 };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    private StackPanel Row(params Control[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    private void BuildHomeGroups(StackPanel g)
    {
        // Clipboard
        var paste = Large("Paste", "Paste", () => { _tab.Box.Paste(); RefreshAfterEdit(); }, $"Paste ({Key("V")})");
        var clip = new StackPanel
        {
            Children =
            {
                Small("Cut", "Cut", () => { _tab.Box.Cut(); RefreshAfterEdit(); }, Key("X")),
                Small("Copy", "Copy", _tab.Box.Copy, Key("C")),
                Small("Paste", "Plain text", () => { _tab.Box.Paste(plainTextOnly: true); RefreshAfterEdit(); }, "Paste as plain text"),
            },
        };
        g.Children.Add(Group("Clipboard", Row(paste, clip)));

        // Font
        var font = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                Row(MakeFontBox(170), MakeSizeBox(70), Tool("ZoomIn", "Bigger", () => GrowFont(+1)), Tool("ZoomOut", "Smaller", () => GrowFont(-1))),
                Row(Toggle("Bold", $"Bold ({Key("B")})", Bold, IsBold),
                    Toggle("Italic", $"Italic ({Key("I")})", Italic, IsItalic),
                    Toggle("Underline", $"Underline ({Key("U")})", Underline, () => _tab.Box.IsUnderlined()),
                    Toggle("Strike", "Strikethrough", Strikethrough, () => _tab.Box.IsStrikethrough()),
                    ColorButton(false), ColorButton(true)),
            },
        };
        g.Children.Add(Group("Font", font));

        // Paragraph
        var para = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                Row(Toggle("Bullets", $"Bullets ({Key("Shift+L")})", () => ToggleList("bullet"), () => _tab.Box.CurrentListKind() == "bullet"),
                    Toggle("Numbering", "Numbering", () => ToggleList("number"), () => _tab.Box.CurrentListKind() == "number"),
                    LineSpacingButton(), MakeStyleBox(116)),
                Row(Toggle("AlignLeft", $"Align left ({Key("L")})", () => Align(TextAlignment.Left), () => _tab.Box.CurrentAlignment() == TextAlignment.Left),
                    Toggle("AlignCenter", $"Center ({Key("E")})", () => Align(TextAlignment.Center), () => _tab.Box.CurrentAlignment() == TextAlignment.Center),
                    Toggle("AlignRight", $"Align right ({Key("R")})", () => Align(TextAlignment.Right), () => _tab.Box.CurrentAlignment() == TextAlignment.Right),
                    Toggle("Justify", $"Justify ({Key("J")})", () => Align(TextAlignment.Justify), () => _tab.Box.CurrentAlignment() == TextAlignment.Justify)),
            },
        };
        g.Children.Add(Group("Paragraph", para));

        // Insert
        g.Children.Add(Group("Insert", Row(
            Large("Picture", "Picture", () => _ = InsertPicture()),
            Large("DateTime", "Date and time", () => _ = InsertDateTimeDialog()))));

        // Editing
        g.Children.Add(Group("Editing", new StackPanel
        {
            Children =
            {
                Small("Find", "Find", () => ShowFind(false), Key("F")),
                Small("Replace", "Replace", () => ShowFind(true)),
                Small("SelectAll", "Select all", _tab.Box.SelectAll, Key("A")),
            },
        }));
    }

    private void BuildViewGroups(StackPanel g)
    {
        g.Children.Add(Group("Zoom", Row(
            Large("ZoomIn", "Zoom in", () => SetZoom(S.Zoom + 0.1)),
            Large("ZoomOut", "Zoom out", () => SetZoom(S.Zoom - 0.1)),
            Large("Document", "100%", () => SetZoom(1)),
            Large("PageWidth", "Page width", ZoomToPageWidth))));
        g.Children.Add(Group("Show", Row(
            LargeToggle("StatusBar", "Status bar", ToggleStatusBar, () => S.ShowStatusBar))));
        g.Children.Add(Group("Interface", Row(
            LargeToggle("Menu", "Ribbon", () => SetInterface(InterfaceStyle.Ribbon), () => S.Interface == InterfaceStyle.Ribbon),
            LargeToggle("Classic", "Classic", () => SetInterface(InterfaceStyle.Classic), () => S.Interface == InterfaceStyle.Classic),
            LargeToggle("Hawkline", "Hawkline", () => SetInterface(InterfaceStyle.Hawkline), () => S.Interface == InterfaceStyle.Hawkline))));
        g.Children.Add(Group("Theme", Row(
            LargeToggle("Sun", "Light", () => SetTheme(ThemeMode.Light), () => S.Theme == ThemeMode.Light),
            LargeToggle("Moon", "Dark", () => SetTheme(ThemeMode.Dark), () => S.Theme == ThemeMode.Dark),
            LargeToggle("Settings", "System", () => SetTheme(ThemeMode.System), () => S.Theme == ThemeMode.System))));
        g.Children.Add(Group("Options", Large("Settings", "Settings", () => _ = OpenSettings())));
    }

    // ================================================================== Classic

    private void BuildClassic()
    {
        var theme = Tool(AppTheme.IsDark ? "Sun" : "Moon", AppTheme.IsDark ? "Light mode" : "Dark mode", ToggleTheme);
        if (UsesMacMenuBar)
        {
            // The menus are in the Mac's menu bar at the top of the screen; the theme button joins the toolbar.
            ChromeHost.Child = null;
        }
        else
        {
            var bar = BuildMenuBar();
            var dock = new DockPanel();
            DockPanel.SetDock(theme, Dock.Right);
            theme.Margin = new Thickness(0, 0, 8, 0);
            dock.Children.Add(theme);
            dock.Children.Add(bar);
            ChromeHost.Child = dock;
        }

        Control Sep()
        {
            var r = new Border { Width = 1, Height = 20, Margin = new Thickness(6, 0) };
            Res(r, Border.BackgroundProperty, "Divider");
            return r;
        }

        var row1 = WrapRow(
            Tool("New", $"New ({Key("N")})", () => NewTab()),
            Tool("Open", $"Open ({Key("O")})", () => _ = OpenDialog()),
            Tool("Save", $"Save ({Key("S")})", () => _ = Save(_tab)),
            Tool("Print", $"Print ({Key("P")})", () => _ = Print()),
            Tool("PrintPreview", "Print preview", () => _ = Print(preview: true)),
            Sep(),
            Tool("Cut", "Cut", () => { _tab.Box.Cut(); RefreshAfterEdit(); }),
            Tool("Copy", "Copy", _tab.Box.Copy),
            Tool("Paste", "Paste", () => { _tab.Box.Paste(); RefreshAfterEdit(); }),
            Sep(),
            Tool("Undo", $"Undo ({Key("Z")})", Undo),
            Tool("Redo", "Redo", Redo),
            Sep(),
            Tool("Find", "Find", () => ShowFind(false)),
            Tool("Replace", "Replace", () => ShowFind(true)),
            Sep(),
            Tool("Picture", "Insert picture", () => _ = InsertPicture()),
            Tool("DateTime", "Insert date and time", () => _ = InsertDateTimeDialog()));
        if (UsesMacMenuBar) { row1.Children.Add(Sep()); row1.Children.Add(theme); }
        var row2 = WrapRow(
            MakeStyleBox(116), MakeFontBox(170), MakeSizeBox(66),
            Sep(),
            Toggle("Bold", "Bold", Bold, IsBold),
            Toggle("Italic", "Italic", Italic, IsItalic),
            Toggle("Underline", "Underline", Underline, () => _tab.Box.IsUnderlined()),
            Toggle("Strike", "Strikethrough", Strikethrough, () => _tab.Box.IsStrikethrough()),
            ColorButton(false), ColorButton(true),
            Sep(),
            Toggle("AlignLeft", "Align left", () => Align(TextAlignment.Left), () => _tab.Box.CurrentAlignment() == TextAlignment.Left),
            Toggle("AlignCenter", "Center", () => Align(TextAlignment.Center), () => _tab.Box.CurrentAlignment() == TextAlignment.Center),
            Toggle("AlignRight", "Align right", () => Align(TextAlignment.Right), () => _tab.Box.CurrentAlignment() == TextAlignment.Right),
            Toggle("Justify", "Justify", () => Align(TextAlignment.Justify), () => _tab.Box.CurrentAlignment() == TextAlignment.Justify),
            Sep(),
            Toggle("Bullets", "Bullets", () => ToggleList("bullet"), () => _tab.Box.CurrentListKind() == "bullet"),
            Toggle("Numbering", "Numbering", () => ToggleList("number"), () => _tab.Box.CurrentListKind() == "number"),
            LineSpacingButton());
        row1.VerticalAlignment = row2.VerticalAlignment = VerticalAlignment.Center;
        foreach (var r in new[] { row1, row2 })
            foreach (var c in r.Children) c.VerticalAlignment = VerticalAlignment.Center;
        var bars = new Border
        {
            Child = new StackPanel { Spacing = 4, Children = { row1, row2 } },
            Padding = new Thickness(8, 4), Margin = new Thickness(0, 0, 0, 8), BorderThickness = new Thickness(0, 1, 0, 1),
        };
        Res(bars, Border.BackgroundProperty, "RibbonBg");
        Res(bars, Border.BorderBrushProperty, "RibbonBorder");
        ToolbarHost.Child = bars;
    }

    // ================================================================== Hawkline

    private StackPanel? _hawkDocs, _hawkRecent;
    private TextBlock? _hawkTitle;
    private Border? _hawkFormatPill, _hawkUnsavedPill;
    private Button? _hawkUndo, _hawkRedo;

    private void BuildHawkline()
    {
        // ---- sidebar
        var side = new DockPanel { Margin = new Thickness(14, 16, 14, 14) };
        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(6, 0, 0, 18),
            Children =
            {
                new Image { Source = Logo, Width = 30, Height = 30 },
                Res(new TextBlock { Text = "DraftHawk", FontSize = 18, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center }, TextBlock.ForegroundProperty, "HawkSidebarText"),
            },
        };
        DockPanel.SetDock(brand, Dock.Top);
        side.Children.Add(brand);

        var bottom = new StackPanel { Spacing = 2 };
        bottom.Children.Add(HawkNav(AppTheme.IsDark ? "Sun" : "Moon", AppTheme.IsDark ? "Light mode" : "Dark mode", ToggleTheme));
        bottom.Children.Add(HawkNav("Settings", "Settings", () => _ = OpenSettings()));
        DockPanel.SetDock(bottom, Dock.Bottom);
        side.Children.Add(bottom);

        var nav = new StackPanel { Spacing = 2 };
        var newDoc = new Button
        {
            Classes = { "hawkPrimary" }, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 10),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new Icon("Plus", 16), new TextBlock { Text = "New document" } } },
        };
        ToolTip.SetTip(newDoc, $"New document ({Key("N")})");
        newDoc.Click += (_, _) => NewTab();
        nav.Children.Add(newDoc);
        nav.Children.Add(HawkNav("Open", "Open…", () => _ = OpenDialog()));
        nav.Children.Add(HawkNav("Find", "Find and replace", () => ShowFind(true)));
        nav.Children.Add(HawkSection("OPEN DOCUMENTS"));
        _hawkDocs = new StackPanel { Spacing = 2 };
        nav.Children.Add(_hawkDocs);
        nav.Children.Add(HawkSection("RECENT"));
        _hawkRecent = new StackPanel { Spacing = 2 };
        nav.Children.Add(_hawkRecent);
        side.Children.Add(new ScrollViewer { Content = nav, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        HawkSidebar.Child = side;

        // ---- header: document name, pills, undo/redo/save
        _hawkTitle = new TextBlock { FontSize = 22, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 420 };
        _hawkFormatPill = Pill("", "AccentSoft", "Accent");
        _hawkUnsavedPill = Pill("Unsaved changes", "HawkWarmBg", "HawkWarmText");
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _hawkTitle, _hawkFormatPill, _hawkUnsavedPill } };
        _hawkUndo = HawkCard("Undo", "Undo", Undo);
        _hawkRedo = HawkCard("Redo", "Redo", Redo);
        var save = new Button
        {
            Classes = { "hawkPrimary" },
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new Icon("Save", 16), new TextBlock { Text = "Save" } } },
        };
        ToolTip.SetTip(save, $"Save ({Key("S")})");
        save.Click += (_, _) => _ = Save(_tab);
        var print = new Button
        {
            Classes = { "hawkCard" },
            Height = 38,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new Icon("Print", 16), new TextBlock { Text = "Print", VerticalAlignment = VerticalAlignment.Center } } },
        };
        ToolTip.SetTip(print, $"Print ({Key("P")})");
        print.Click += (_, _) => _ = Print();
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _hawkUndo, _hawkRedo, print, save } };
        var header = new DockPanel { Margin = new Thickness(20, 16, 20, 10) };
        DockPanel.SetDock(right, Dock.Right);
        header.Children.Add(right);
        header.Children.Add(left);
        ChromeHost.Child = header;

        // ---- toolbar card
        var styles = new Button
        {
            Classes = { "hawkStyles" },
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Icon("Heading", 15), new TextBlock { Text = "Styles" }, new Icon("ChevronDown", 13) } },
        };
        styles.Flyout = LiveFlyout(() => StyleNames.Select(n => (object)Check(n, CurrentStyleName() == n, () => ApplyStyle(n), radio: true)).ToList());

        Control Sep()
        {
            var r = new Border { Width = 1, Height = 22, Margin = new Thickness(6, 0) };
            Res(r, Border.BackgroundProperty, "Divider");
            return r;
        }

        var more = Tool("More", "More: every menu", () => { });
        more.Flyout = LiveFlyout(AllMenusAsSubmenus);
        var tools = WrapRow(
            styles, Sep(), MakeFontBox(150), MakeSizeBox(64), Sep(),
            Toggle("Bold", $"Bold ({Key("B")})", Bold, IsBold),
            Toggle("Italic", $"Italic ({Key("I")})", Italic, IsItalic),
            Toggle("Underline", $"Underline ({Key("U")})", Underline, () => _tab.Box.IsUnderlined()),
            Toggle("Strike", "Strikethrough", Strikethrough, () => _tab.Box.IsStrikethrough()),
            ColorButton(false), ColorButton(true), Sep(),
            Toggle("AlignLeft", "Align left", () => Align(TextAlignment.Left), () => _tab.Box.CurrentAlignment() == TextAlignment.Left),
            Toggle("AlignCenter", "Center", () => Align(TextAlignment.Center), () => _tab.Box.CurrentAlignment() == TextAlignment.Center),
            Toggle("AlignRight", "Align right", () => Align(TextAlignment.Right), () => _tab.Box.CurrentAlignment() == TextAlignment.Right),
            Sep(),
            Toggle("Bullets", "Bullets", () => ToggleList("bullet"), () => _tab.Box.CurrentListKind() == "bullet"),
            Toggle("Numbering", "Numbering", () => ToggleList("number"), () => _tab.Box.CurrentListKind() == "number"),
            Tool("Picture", "Insert picture", () => _ = InsertPicture()),
            Sep(), more);
        foreach (var c in tools.Children) c.VerticalAlignment = VerticalAlignment.Center;
        var card = new Border
        {
            Child = tools, Padding = new Thickness(8, 6), Margin = new Thickness(20, 0, 20, 12), CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left,
            BoxShadow = BoxShadows.Parse("0 1 3 0 #14000000"),
        };
        Res(card, Border.BackgroundProperty, "CardBg");
        Res(card, Border.BorderBrushProperty, "RibbonBorder");
        ToolbarHost.Child = card;
        RefreshHawkline();
    }

    private Button HawkNav(string icon, string text, Action click, bool selected = false)
    {
        var b = new Button
        {
            Classes = { "hawkNav" },
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10,
                Children = { new Icon(icon, 16), new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 160 } },
            },
        };
        if (selected) b.Classes.Add("selected");
        b.Click += (_, _) => click();
        return b;
    }

    private static Control HawkSection(string text) =>
        Res(new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeight.SemiBold, Margin = new Thickness(12, 18, 0, 6), LetterSpacing = 0.8 },
            TextBlock.ForegroundProperty, "HawkSidebarMuted");

    private static Border Pill(string text, string bg, string fg)
    {
        var t = Res(new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold }, TextBlock.ForegroundProperty, fg);
        var b = new Border { Child = t, Padding = new Thickness(10, 3), CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center };
        return Res(b, Border.BackgroundProperty, bg);
    }

    private static Button HawkCard(string icon, string tip, Action click)
    {
        var b = new Button { Classes = { "hawkCard" }, Content = new Icon(icon, 16), Width = 40, Height = 38, HorizontalContentAlignment = HorizontalAlignment.Center };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Refreshes Hawkline's lists of open and recent documents.</summary>
    private void RefreshHawkline()
    {
        if (S.Interface != InterfaceStyle.Hawkline || _hawkDocs == null || _tab == null) return;
        _hawkDocs.Children.Clear();
        foreach (var t in _tabs)
        {
            var b = HawkNav(t.Dirty ? "Document" : "Document", (t.Dirty ? "● " : "") + t.Name, () => ActivateTab(t), t == _tab);
            ToolTip.SetTip(b, t.Path ?? t.Name);
            _hawkDocs.Children.Add(b);
        }
        _hawkRecent!.Children.Clear();
        var recent = S.RecentFiles.Where(File.Exists).Where(f => _tabs.All(t => t.Path != f)).Take(5).ToList();
        if (recent.Count == 0)
            _hawkRecent.Children.Add(Res(new TextBlock { Text = "Nothing yet", FontSize = 13, Margin = new Thickness(12, 2) }, TextBlock.ForegroundProperty, "HawkSidebarMuted"));
        foreach (var f in recent)
        {
            var b = HawkNav("Recent", System.IO.Path.GetFileName(f), () => OpenFile(f));
            ToolTip.SetTip(b, f);
            _hawkRecent.Children.Add(b);
        }
        UpdateHawkStatus();
    }

    private void UpdateHawkStatus()
    {
        if (S.Interface != InterfaceStyle.Hawkline || _hawkTitle == null || _tab == null) return;
        _hawkTitle.Text = _tab.Path != null ? System.IO.Path.GetFileNameWithoutExtension(_tab.Path) : "Untitled";
        ((TextBlock)_hawkFormatPill!.Child!).Text = Documents.FormatName(_tab.Format);
        _hawkUnsavedPill!.IsVisible = _tab.Dirty;
        _hawkUndo!.IsEnabled = _tab.Box.CanUndo;
        _hawkRedo!.IsEnabled = _tab.Box.CanRedo;
    }
}
