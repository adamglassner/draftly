using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using DraftHawk.Desktop.Controls;

namespace DraftHawk.Desktop.Dialogs;

public enum MessageKind { Info, Warning, Error, Question }

/// <summary>DraftHawk's message boxes, drawn in the app's own colours so they match light, dark and Hawkline.</summary>
public sealed class MessageDialog : Window
{
    /// <summary>The self-test answers dialogs itself: given the message, returns the button index.</summary>
    public static Func<string, int>? AutoAnswer { get; set; }
    public static readonly List<string> Shown = new();

    private int _result;

    private MessageDialog(string title, string text, MessageKind kind, string[] buttons, int defaultIndex, int cancelIndex, Control? extra = null)
    {
        Title = title;
        _result = cancelIndex;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        MinWidth = 380;
        MaxWidth = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        MainWindow.Res(this, BackgroundProperty, "DialogBg");

        string icon = kind switch { MessageKind.Warning or MessageKind.Error => "Warning", MessageKind.Question => "Help", _ => "Info" };
        var glyph = new Icon(icon, 28) { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 16, 0) };
        MainWindow.Res(glyph, TextBlock.ForegroundProperty, kind == MessageKind.Error ? "HawkWarmText" : "Accent");

        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14, MaxWidth = 440 });
        if (extra != null) body.Children.Add(extra);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            var b = new Button { Content = buttons[i], MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = i == defaultIndex, IsCancel = i == cancelIndex };
            if (i == defaultIndex) b.Classes.Add("accent");
            b.Click += (_, _) => { _result = index; Close(); };
            row.Children.Add(b);
        }

        var dock = new DockPanel { Margin = new Thickness(24, 22, 24, 20) };
        DockPanel.SetDock(row, Dock.Bottom);
        dock.Children.Add(row);
        DockPanel.SetDock(glyph, Dock.Left);
        dock.Children.Add(glyph);
        dock.Children.Add(body);
        Content = dock;
    }

    private static async Task<int> Run(Window owner, string title, string text, MessageKind kind, string[] buttons, int defaultIndex, int cancelIndex, Control? extra = null)
    {
        Shown.Add(text);
        if (AutoAnswer != null) return AutoAnswer(text);
        var d = new MessageDialog(title, text, kind, buttons, defaultIndex, cancelIndex, extra);
        await d.ShowDialog(owner);
        return d._result;
    }

    public static Task Show(Window owner, string title, string text, MessageKind kind = MessageKind.Info) =>
        Run(owner, title, text, kind, new[] { "OK" }, 0, 0);

    public static Task<int> Ask(Window owner, string title, string text, string[] buttons, int defaultIndex, int cancelIndex) =>
        Run(owner, title, text, MessageKind.Question, buttons, defaultIndex, cancelIndex);

    /// <summary>Choose one of several lines (the date and time formats). Null if cancelled.</summary>
    public static async Task<int?> Pick(Window owner, string title, string text, string[] choices)
    {
        var list = new ListBox { ItemsSource = choices, SelectedIndex = 0, MaxHeight = 300, MinWidth = 320 };
        int r = await Run(owner, title, text, MessageKind.Question, new[] { "Insert", "Cancel" }, 0, 1, list);
        if (AutoAnswer != null) return r == 0 ? 0 : null;
        return r == 0 && list.SelectedIndex >= 0 ? list.SelectedIndex : null;
    }

    public static string Changelog()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("CHANGELOG-desktop.md");
        return s == null ? "" : new StreamReader(s).ReadToEnd();
    }

    /// <summary>The release notes for this version.</summary>
    public static Task ShowChangelog(Window owner)
    {
        var text = Changelog();
        var notes = new ScrollViewer
        {
            MaxHeight = 380, Width = 460,
            Content = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13 },
        };
        return Run(owner, "What's new in DraftHawk", $"DraftHawk {App.Version} for {App.PlatformName}", MessageKind.Info, new[] { "Close" }, 0, 0, notes);
    }
}
