using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DraftHawk.Desktop.Controls;
using DraftHawk.Desktop.Services;

namespace DraftHawk.Desktop.Dialogs;

/// <summary>Settings: Appearance, Editor, Files, Updates and About — the same pages as the Windows app.</summary>
public sealed class SettingsWindow : Window
{
    public enum Page { Appearance, Editor, Files, Updates, About }

    private static AppSettings S => SettingsService.Current;
    private readonly ContentControl _content = new();
    private readonly StackPanel _nav = new() { Spacing = 2 };
    private Page _page;

    public SettingsWindow() : this(Page.Appearance) { }

    public SettingsWindow(Page page)
    {
        Title = "Settings";
        Width = 720;
        Height = 520;
        MinWidth = 600;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        MainWindow.Res(this, BackgroundProperty, "DialogBg");

        var navBorder = new Border { Child = new StackPanel { Children = { new TextBlock { Text = "Settings", FontSize = 20, FontWeight = FontWeight.Bold, Margin = new Thickness(12, 4, 0, 14) }, _nav } }, Width = 200, Padding = new Thickness(12, 18) };
        MainWindow.Res(navBorder, Border.BackgroundProperty, "ChromeBg");
        var grid = new DockPanel();
        DockPanel.SetDock(navBorder, Dock.Left);
        grid.Children.Add(navBorder);
        grid.Children.Add(new ScrollViewer { Content = _content, Padding = new Thickness(28, 22, 28, 22) });
        Content = grid;
        Show(page);
    }

    private void Show(Page page)
    {
        _page = page;
        _nav.Children.Clear();
        foreach (var (p, icon) in new[] { (Page.Appearance, "Sun"), (Page.Editor, "Font"), (Page.Files, "Document"), (Page.Updates, "Update"), (Page.About, "Info") })
        {
            var b = new Button
            {
                Classes = { "flat" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 8),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new Icon(icon, 16), new TextBlock { Text = p.ToString() } } },
            };
            if (p == page)
            {
                MainWindow.Res(b, BackgroundProperty, "AccentSoft");
                b.FontWeight = FontWeight.SemiBold;
            }
            b.Click += (_, _) => Show(p);
            _nav.Children.Add(b);
        }
        _content.Content = page switch
        {
            Page.Editor => EditorPage(),
            Page.Files => FilesPage(),
            Page.Updates => UpdatesPage(),
            Page.About => AboutPage(),
            _ => AppearancePage(),
        };
    }

    private static TextBlock Heading(string t) => new() { Text = t, FontSize = 20, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 14) };
    private static TextBlock Sub(string t) => new() { Text = t, FontSize = 14, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 14, 0, 6) };
    private static TextBlock Note(string t) => new() { Text = t, Classes = { "secondary" }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };

    private static Control Radios<T>(string group, (T Value, string Label)[] options, T current, Action<T> set)
    {
        var p = new StackPanel { Spacing = 4 };
        foreach (var (v, l) in options)
        {
            var r = new RadioButton { Content = l, GroupName = group, IsChecked = Equals(v, current) };
            r.IsCheckedChanged += (_, _) => { if (r.IsChecked == true) set(v); };
            p.Children.Add(r);
        }
        return p;
    }

    private Control AppearancePage() => new StackPanel
    {
        Children =
        {
            Heading("Appearance"),
            Sub("Theme"),
            Radios("theme", new[] { (ThemeMode.System, "Use system setting"), (ThemeMode.Light, "Light"), (ThemeMode.Dark, "Dark") }, S.Theme,
                v => { S.Theme = v; SettingsService.Commit(); }),
            Check("Dark page in dark mode (documents still save and print black on white)", S.DarkPageInDarkMode,
                v => { S.DarkPageInDarkMode = v; SettingsService.Commit(); }),
            Sub("Interface"),
            Radios("ui", new[]
            {
                (InterfaceStyle.Ribbon, "Ribbon — like WordPad"),
                (InterfaceStyle.Classic, "Classic — menus and toolbars"),
                (InterfaceStyle.Hawkline, "Hawkline — the Bytehawk sidebar look"),
            }, S.Interface, v => { S.Interface = v; SettingsService.Commit(); }),
            Sub("Status bar"),
            Check("Show the status bar (words, characters, zoom)", S.ShowStatusBar, v => { S.ShowStatusBar = v; SettingsService.Commit(); }),
        },
    };

    private static CheckBox Check(string text, bool value, Action<bool> set)
    {
        var c = new CheckBox { Content = text, IsChecked = value };
        c.IsCheckedChanged += (_, _) => set(c.IsChecked == true);
        return c;
    }

    private Control EditorPage()
    {
        var fonts = FontManager.Current.SystemFonts.Select(f => f.Name).Where(n => !n.StartsWith('.')).Distinct().OrderBy(n => n).ToList();
        fonts.Insert(0, "(Automatic)");
        var fontBox = new ComboBox { ItemsSource = fonts, Width = 260, SelectedItem = string.IsNullOrEmpty(S.DefaultFont) ? "(Automatic)" : S.DefaultFont, MaxDropDownHeight = 360 };
        fontBox.SelectionChanged += (_, _) =>
        {
            S.DefaultFont = fontBox.SelectedItem is string f && f != "(Automatic)" ? f : "";
            SettingsService.Save();
        };
        var sizes = new[] { 9.0, 10, 11, 12, 14, 16 };
        var sizeBox = new ComboBox { ItemsSource = sizes.Select(s => s.ToString()).ToList(), Width = 90, SelectedItem = S.DefaultFontSize.ToString() };
        sizeBox.SelectionChanged += (_, _) =>
        {
            if (sizeBox.SelectedItem is string s && double.TryParse(s, out var v)) { S.DefaultFontSize = v; SettingsService.Save(); }
        };
        return new StackPanel
        {
            Children =
            {
                Heading("Editor"),
                Sub("Font for new documents"),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { fontBox, sizeBox } },
                Note($"Automatic uses {Documents.DefaultFontAutomatic}. Applies to new documents and plain text files."),
            },
        };
    }

    private Control FilesPage() => new StackPanel
    {
        Children =
        {
            Heading("Files"),
            Check("Reopen my documents when DraftHawk starts", S.RestoreTabs, v => { S.RestoreTabs = v; SettingsService.Save(); }),
            Sub("Recent documents"),
            Note($"{S.RecentFiles.Count} recent document(s)."),
            ClearRecent(),
            Sub("Formats"),
            Note("DraftHawk opens and saves Rich Text (.rtf), plain text (.txt) and Markdown (.md). Word documents (.docx) open as a copy that you can save as Rich Text."),
        },
    };

    private Control ClearRecent()
    {
        var b = new Button { Content = "Clear recent documents", Margin = new Thickness(0, 8, 0, 0) };
        b.Click += (_, _) => { S.RecentFiles.Clear(); SettingsService.Commit(); Show(Page.Files); };
        return b;
    }

    private Control UpdatesPage()
    {
        var status = Note(S.LastUpdateCheck == default ? "Not checked yet." : $"Last checked {S.LastUpdateCheck.ToLocalTime():MMMM d, yyyy h:mm tt}.");
        var check = new Button { Content = "Check now", Margin = new Thickness(0, 10, 0, 0) };
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            status.Text = "Checking…";
            status.Text = await Updates.DescribeLatestAsync();
            check.IsEnabled = true;
        };
        return new StackPanel
        {
            Children =
            {
                Heading("Updates"),
                Check("Check for updates when DraftHawk starts", S.CheckForUpdates, v => { S.CheckForUpdates = v; SettingsService.Save(); }),
                Note($"You have DraftHawk {App.Version} for {App.PlatformName}."),
                check,
                status,
            },
        };
    }

    private Control AboutPage()
    {
        var logo = new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://DraftHawk/Assets/drafthawk-256.png"))), Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Left };
        var notes = new Button { Content = "What's new", Margin = new Thickness(0, 12, 0, 0) };
        notes.Click += (_, _) => _ = MessageDialog.ShowChangelog(this);
        return new StackPanel
        {
            Spacing = 2,
            Children =
            {
                logo,
                new TextBlock { Text = "DraftHawk", FontSize = 24, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 10, 0, 0) },
                Note($"Version {App.Version} for {App.PlatformName}"),
                Note("A simple word processor by Bytehawk Studio."),
                notes,
                Sub("Open-source software"),
                Note("Avalonia UI — MIT licence, © The Avalonia Project."),
                Note("AvRichTextBox — MIT licence, © Simplecto (included with changes by Bytehawk Studio)."),
                Note("Lucide icons — ISC licence, © Lucide Contributors."),
                Note("Inter typeface — SIL Open Font Licence."),
            },
        };
    }
}
