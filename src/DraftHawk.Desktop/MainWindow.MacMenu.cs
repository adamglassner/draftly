using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using DraftHawk.Desktop.Dialogs;
using DraftHawk.Desktop.Services;

namespace DraftHawk.Desktop;

/// <summary>
/// On a Mac the menus live in the menu bar at the top of the screen, as in every Mac app: the DraftHawk menu
/// (About, Check for Updates, Settings, Hide, Quit) followed by File, Edit, Insert, Format, View, Window and Help.
/// They're the same menus the Classic interface shows in the window, turned into native menus, and they're
/// rebuilt each time one opens so checkmarks and recent files are current.
/// </summary>
public partial class MainWindow
{
    /// <summary>True on macOS.</summary>
    public static bool UsesMacMenuBar => OperatingSystem.IsMacOS();

    public NativeMenu? MacMenu { get; private set; }
    private static bool _appMenuSet;

    private static readonly string[] MacMenuTitles = { "File", "Edit", "Insert", "Format", "View", "Window", "Help" };

    private void SetUpMacMenuBar()
    {
        if (!UsesMacMenuBar) return;
        var bar = new NativeMenu();
        foreach (var title in MacMenuTitles)
        {
            var sub = new NativeMenu();
            FillMacMenu(sub, title);
            sub.NeedsUpdate += (_, _) => FillMacMenu(sub, title);
            bar.Items.Add(new NativeMenuItem(title) { Menu = sub });
        }
        NativeMenu.SetMenu(this, bar);
        MacMenu = bar;

        // The application menu (shown in bold as "DraftHawk"), in place of Avalonia's "About Avalonia".
        // Avalonia adds Services, Hide DraftHawk, Hide Others, Show All and Quit after these.
        if (Application.Current is { } app && !_appMenuSet)
        {
            _appMenuSet = true;
            var appMenu = new NativeMenu();
            appMenu.Items.Add(MacItem("About DraftHawk", () => _ = new SettingsWindow(SettingsWindow.Page.About).ShowDialog(this)));
            appMenu.Items.Add(MacItem("Check for Updates…", () => _ = Updates.CheckNowAsync(this)));
            appMenu.Items.Add(new NativeMenuItemSeparator());
            appMenu.Items.Add(MacItem("Settings…", () => _ = OpenSettings(), Gesture("Cmd+OemComma")));
            NativeMenu.SetMenu(app, appMenu);
        }
    }

    /// <summary>The items of one Mac menu. File and Help leave out what the DraftHawk menu already has.</summary>
    public List<object> MacMenuItems(string title)
    {
        var items = title switch
        {
            "Window" => WindowMenuItems(),
            "Help" => new List<object>
            {
                Item("What's New in DraftHawk", () => _ = MessageDialog.ShowChangelog(this)),
            },
            _ => AllMenus().First(m => m.Title == title).Items,
        };
        if (title == "File")
            items = items.Where(i => i is not MenuItem m || (m.Header as string) is not ("Settings…" or "Quit DraftHawk" or "Settings" or "Exit")).ToList();
        return TidySeparators(items);
    }

    private List<object> WindowMenuItems()
    {
        var items = new List<object>
        {
            Item("Minimize", () => WindowState = WindowState.Minimized, null, "Cmd+M"),
            Item("Zoom", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized),
            new Separator(),
            Item("Show Next Tab", () => NextTab(+1), null, "Ctrl+Tab"),
            Item("Show Previous Tab", () => NextTab(-1), null, "Ctrl+Shift+Tab"),
            new Separator(),
        };
        // The open documents, with a check by the one you're looking at.
        foreach (var t in _tabs)
            items.Add(Check(t.Name + (t.Dirty ? " •" : ""), t == _tab, () => ActivateTab(t), radio: true));
        return items;
    }

    /// <summary>No separator first, last or twice in a row (left behind when items are taken out).</summary>
    private static List<object> TidySeparators(List<object> items)
    {
        var result = new List<object>();
        foreach (var i in items)
        {
            if (i is Separator && (result.Count == 0 || result[^1] is Separator)) continue;
            result.Add(i);
        }
        while (result.Count > 0 && result[^1] is Separator) result.RemoveAt(result.Count - 1);
        return result;
    }

    private void FillMacMenu(NativeMenu menu, string title)
    {
        menu.Items.Clear();
        if (_tab == null) return;   // filled when it opens
        foreach (var i in MacMenuItems(title)) menu.Items.Add(ToNative(i));
    }

    /// <summary>A Classic menu item as a native one: same text, shortcut, checkmark and action.</summary>
    private NativeMenuItemBase ToNative(object item)
    {
        if (item is not MenuItem m) return new NativeMenuItemSeparator();
        var n = new NativeMenuItem(m.Header as string ?? "") { IsEnabled = m.IsEnabled };
        if (m.InputGesture != null) n.Gesture = m.InputGesture;
        if (m.ToggleType != MenuItemToggleType.None)
        {
            n.ToggleType = m.ToggleType;
            n.IsChecked = m.IsChecked;
        }
        var children = m.Items.OfType<object>().Where(c => c is MenuItem or Separator).ToList();
        if (children.Count > 0)
        {
            var sub = new NativeMenu();
            foreach (var c in children) sub.Items.Add(ToNative(c));
            n.Menu = sub;
        }
        else if (m.Tag is Action run)
        {
            bool hasShortcut = n.Gesture != null;
            n.Click += (_, _) =>
            {
                // The window may already have carried out this shortcut from the keyboard.
                if (hasShortcut && ShortcutJustRan()) return;
                if (hasShortcut) NoteMenuRan();
                run();
            };
        }
        return n;
    }

    private static NativeMenuItem MacItem(string header, Action run, KeyGesture? gesture = null)
    {
        var n = new NativeMenuItem(header);
        if (gesture != null) n.Gesture = gesture;
        n.Click += (_, _) => run();
        return n;
    }

    // A shortcut such as ⌘S can reach both the menu bar and the window. Whichever runs it first wins.
    private long _shortcutAt, _menuAt;
    private const long SameKeyPress = 350;   // ms
    private void NoteShortcut() => _shortcutAt = Environment.TickCount64;
    private void NoteMenuRan() => _menuAt = Environment.TickCount64;
    private bool ShortcutJustRan() => Environment.TickCount64 - _shortcutAt < SameKeyPress;
    private bool MenuJustRan() => Environment.TickCount64 - _menuAt < SameKeyPress;

    /// <summary>For the self-test: choose a menu item as if it were clicked in the menu bar.</summary>
    public bool ClickMacMenuItem(string menu, params string[] path)
    {
        var top = MacMenu?.Items.OfType<NativeMenuItem>().FirstOrDefault(i => i.Header == menu)?.Menu;
        if (top == null) return false;
        Raise(top, "RaiseNeedsUpdate");
        NativeMenu? current = top;
        NativeMenuItem? found = null;
        foreach (var name in path)
        {
            found = current?.Items.OfType<NativeMenuItem>().FirstOrDefault(i => i.Header == name);
            if (found == null) return false;
            current = found.Menu;
        }
        if (found == null || !found.IsEnabled) return false;
        Raise(found, "RaiseClicked");
        return true;
    }

    /// <summary>Calls one of Avalonia's menu "bridge" methods (what the Mac menu bar calls when a menu opens or an item is chosen).</summary>
    private static void Raise(object target, string method)
    {
        foreach (var iface in target.GetType().GetInterfaces())
        {
            var m = iface.GetMethod(method, Type.EmptyTypes);
            if (m != null) { m.Invoke(target, null); return; }
        }
        throw new MissingMethodException(target.GetType().Name, method);
    }
}
