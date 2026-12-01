using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using DraftHawk.Desktop.Controls;
using DraftHawk.Desktop.Dialogs;
using DraftHawk.Desktop.Services;
using AppTheme = DraftHawk.Desktop.Services.Theme;

namespace DraftHawk.Desktop;

/// <summary>
/// One set of menus, used three ways: the Classic menu bar, the ribbon's File button and Hawkline's "…" button.
/// </summary>
public partial class MainWindow
{
    private static KeyGesture? Gesture(string? keys)
    {
        if (keys == null) return null;
        try { return KeyGesture.Parse(keys.Replace("Cmd+", "Meta+")); } catch { return null; }
    }

    private static MenuItem Item(string header, Action? run, string? icon = null, string? keys = null, bool enabled = true)
    {
        var m = new MenuItem { Header = header, IsEnabled = enabled };
        if (icon != null) m.Icon = new Icon(icon, 16);
        if (Gesture(keys) is { } g) m.InputGesture = g;
        if (run != null) m.Click += (_, e) => { e.Handled = true; run(); };
        m.Tag = run;
        return m;
    }

    private static MenuItem Check(string header, bool isChecked, Action run, bool radio = false)
    {
        var m = new MenuItem
        {
            Header = header,
            ToggleType = radio ? MenuItemToggleType.Radio : MenuItemToggleType.CheckBox,
            IsChecked = isChecked,
        };
        m.Click += (_, e) => { e.Handled = true; run(); };
        m.Tag = run;
        return m;
    }

    private static MenuItem Sub(string header, string? icon, params object[] children)
    {
        var m = new MenuItem { Header = header };
        if (icon != null) m.Icon = new Icon(icon, 16);
        foreach (var c in children) m.Items.Add(c);
        return m;
    }

    private MenuItem RecentMenu()
    {
        var items = S.RecentFiles.Where(File.Exists).Take(10).Select(f =>
        {
            var m = Item(System.IO.Path.GetFileName(f), () => OpenFile(f));
            ToolTip.SetTip(m, f);
            return (object)m;
        }).ToList();
        if (items.Count == 0) items.Add(Item("No recent documents", null, enabled: false));
        else
        {
            items.Add(new Separator());
            items.Add(Item("Clear recent documents", () => { S.RecentFiles.Clear(); SettingsService.Commit(); }));
        }
        return Sub("Open recent", "Recent", items.ToArray());
    }

    private List<object> FileMenuItems() => new()
    {
        Item("New", () => NewTab(), "New", Key("N")),
        Item("Open…", () => _ = OpenDialog(), "Open", Key("O")),
        RecentMenu(),
        new Separator(),
        Item("Save", () => _ = Save(_tab), "Save", Key("S")),
        Sub("Save as", "Export",
            Item("Rich Text document (.rtf)…", () => _ = SaveAs(_tab, DocFormat.Rtf), "Document", Key("Shift+S")),
            Item("Plain text (.txt)…", () => _ = SaveAs(_tab, DocFormat.Txt), "TextFile"),
            Item("Markdown (.md)…", () => _ = SaveAs(_tab, DocFormat.Md), "Markdown")),
        new Separator(),
        Item("Print…", () => _ = Print(), "Print", Key("P")),
        Item("Print preview", () => _ = Print(preview: true), "PrintPreview"),
        new Separator(),
        Item("Close tab", () => _ = CloseTab(_tab), "Close", Key("W")),
        Item(OperatingSystem.IsMacOS() ? "Settings…" : "Settings", () => _ = OpenSettings(), "Settings", Key("OemComma")),
        new Separator(),
        Item(OperatingSystem.IsMacOS() ? "Quit DraftHawk" : "Exit", Close, null, OperatingSystem.IsMacOS() ? "Cmd+Q" : null),
    };

    /// <summary>A text box with the keyboard focus (the find bar's fields), which the Edit menu then acts on.</summary>
    private TextBox? FocusedTextBox() => FocusManager?.GetFocusedElement() as TextBox;

    private void EditCommand(Action<TextBox> inTextBox, Action inDocument)
    {
        if (FocusedTextBox() is { } tb) inTextBox(tb);
        else { inDocument(); RefreshAfterEdit(); }
    }

    private List<object> EditMenuItems() => new()
    {
        Item("Undo", () => EditCommand(t => t.Undo(), Undo), "Undo", Key("Z"), FocusedTextBox() != null || _tab.Box.CanUndo),
        Item("Redo", () => EditCommand(t => t.Redo(), Redo), "Redo", OperatingSystem.IsMacOS() ? "Cmd+Shift+Z" : Key("Y"), FocusedTextBox() != null || _tab.Box.CanRedo),
        new Separator(),
        Item("Cut", () => EditCommand(t => t.Cut(), _tab.Box.Cut), "Cut", Key("X")),
        Item("Copy", () => EditCommand(t => t.Copy(), _tab.Box.Copy), "Copy", Key("C")),
        Item("Paste", () => EditCommand(t => t.Paste(), () => _tab.Box.Paste()), "Paste", Key("V")),
        Item("Paste as plain text", () => EditCommand(t => t.Paste(), () => _tab.Box.Paste(plainTextOnly: true)), null, Key("Shift+V")),
        Item("Select all", () => EditCommand(t => t.SelectAll(), _tab.Box.SelectAll), "SelectAll", Key("A")),
        new Separator(),
        Item("Find…", () => ShowFind(false), "Find", Key("F")),
        Item("Replace…", () => ShowFind(true), "Replace", OperatingSystem.IsMacOS() ? "Cmd+Shift+F" : Key("H")),
    };

    private List<object> InsertMenuItems() => new()
    {
        Item("Picture…", () => _ = InsertPicture(), "Picture"),
        Item("Date and time…", () => _ = InsertDateTimeDialog(), "DateTime", "F5"),
    };

    private List<object> FormatMenuItems() => new()
    {
        Sub("Font", "Font",
            Item("Bold", Bold, "Bold", Key("B")),
            Item("Italic", Italic, "Italic", Key("I")),
            Item("Underline", Underline, "Underline", Key("U")),
            Item("Strikethrough", Strikethrough, "Strike"),
            new Separator(),
            Item("Bigger", () => GrowFont(+1), "ZoomIn"),
            Item("Smaller", () => GrowFont(-1), "ZoomOut")),
        Sub("Paragraph style", "Heading", StyleNames.Select(n => (object)Check(n, CurrentStyleName() == n, () => ApplyStyle(n), radio: true)).ToArray()),
        Sub("Alignment", "AlignLeft",
            Item("Left", () => Align(TextAlignment.Left), "AlignLeft", Key("L")),
            Item("Center", () => Align(TextAlignment.Center), "AlignCenter", Key("E")),
            Item("Right", () => Align(TextAlignment.Right), "AlignRight", Key("R")),
            Item("Justify", () => Align(TextAlignment.Justify), "Justify", Key("J"))),
        Check("Bullets", _tab.Box.CurrentListKind() == "bullet", () => ToggleList("bullet")),
        Check("Numbering", _tab.Box.CurrentListKind() == "number", () => ToggleList("number")),
        Sub("Line spacing", "LineSpacing",
            Item("1.0", () => LineSpacing(1.0)),
            Item("1.15", () => LineSpacing(1.15)),
            Item("1.5", () => LineSpacing(1.5)),
            Item("2.0", () => LineSpacing(2.0))),
    };

    private List<object> ViewMenuItems() => new()
    {
        Item("Zoom in", () => SetZoom(S.Zoom + 0.1), "ZoomIn", Key("OemPlus")),
        Item("Zoom out", () => SetZoom(S.Zoom - 0.1), "ZoomOut", Key("OemMinus")),
        Item("Actual size (100%)", () => SetZoom(1), "Zoom100", Key("D0")),
        Item("Page width", ZoomToPageWidth, "PageWidth"),
        new Separator(),
        Check("Status bar", S.ShowStatusBar, ToggleStatusBar),
        Sub("Interface", "Sidebar",
            Check("Ribbon", S.Interface == InterfaceStyle.Ribbon, () => SetInterface(InterfaceStyle.Ribbon), radio: true),
            Check("Classic", S.Interface == InterfaceStyle.Classic, () => SetInterface(InterfaceStyle.Classic), radio: true),
            Check("Hawkline", S.Interface == InterfaceStyle.Hawkline, () => SetInterface(InterfaceStyle.Hawkline), radio: true)),
        Sub("Theme", AppTheme.IsDark ? "Moon" : "Sun",
            Check("Use system setting", S.Theme == ThemeMode.System, () => SetTheme(ThemeMode.System), radio: true),
            Check("Light", S.Theme == ThemeMode.Light, () => SetTheme(ThemeMode.Light), radio: true),
            Check("Dark", S.Theme == ThemeMode.Dark, () => SetTheme(ThemeMode.Dark), radio: true)),
    };

    private List<object> HelpMenuItems() => new()
    {
        Item("Check for updates", () => _ = Updates.CheckNowAsync(this), "Update"),
        Item("What's new", () => _ = MessageDialog.ShowChangelog(this), "Info"),
        Item("About DraftHawk", () => _ = new SettingsWindow(SettingsWindow.Page.About).ShowDialog(this), "Help"),
    };

    /// <summary>All the menus, as (title, items) — built fresh each time so checks and recent files are current.</summary>
    private List<(string Title, List<object> Items)> AllMenus() => new()
    {
        ("File", FileMenuItems()),
        ("Edit", EditMenuItems()),
        ("Insert", InsertMenuItems()),
        ("Format", FormatMenuItems()),
        ("View", ViewMenuItems()),
        ("Help", HelpMenuItems()),
    };

    /// <summary>A flyout that rebuilds its items every time it opens.</summary>
    private MenuFlyout LiveFlyout(Func<List<object>> items)
    {
        var flyout = new MenuFlyout();
        flyout.Opening += (_, _) =>
        {
            flyout.Items.Clear();
            foreach (var i in items()) flyout.Items.Add(i);
        };
        foreach (var i in items()) flyout.Items.Add(i);
        return flyout;
    }

    /// <summary>The classic menu bar. Each menu rebuilds when opened.</summary>
    private Menu BuildMenuBar()
    {
        var bar = new Menu { Padding = new Avalonia.Thickness(4, 2) };
        foreach (var (title, _) in AllMenus())
        {
            var top = new MenuItem { Header = title };
            top.Items.Add(new MenuItem());   // so it shows as a submenu before the first open
            top.SubmenuOpened += (_, _) =>
            {
                var fresh = AllMenus().First(m => m.Title == title).Items;
                top.Items.Clear();
                foreach (var i in fresh) top.Items.Add(i);
            };
            bar.Items.Add(top);
        }
        return bar;
    }

    /// <summary>Hawkline's "…" and the ribbon's overflow: every menu as a submenu.</summary>
    private List<object> AllMenusAsSubmenus() =>
        AllMenus().Select(m => (object)Sub(m.Title, null, m.Items.ToArray())).ToList();
}
