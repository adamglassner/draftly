using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using DraftHawk.Services;

namespace DraftHawk;

/// <summary>Self-test for the Hawkline interface.</summary>
public partial class MainWindow
{
    private async Task HawklineWorks()
    {
        var oldTabs = S.UseTabs;
        var state = WindowState;
        try
        {
            ResetDocument();
            S.UseTabs = true;
            S.Interface = InterfaceStyle.Hawkline;
            SettingsService.Commit();
            await Settle(250);

            // Only the Hawkline pieces are showing.
            Assert(HawkSidebar.IsVisible && _hawkHeader.IsVisible, "the sidebar or header isn't showing");
            Assert(!TabRow.IsVisible && !RibbonBorder.IsVisible, "the ribbon is still showing");
            Assert(_classicChrome == null || !_classicChrome.IsVisible, "the classic menus are showing");
            Assert(!DocTabsHost.IsVisible, "the tab strip shows as well as the sidebar list");
            Assert(StatusBar.IsVisible || !S.ShowStatusBar, "the status bar disappeared");
            var accent = (Color)FindResource("AccentColor");
            Assert(accent == (ThemeManager.IsDark ? Color.FromRgb(0x9C, 0x85, 0xFF) : Color.FromRgb(0x5B, 0x3F, 0xD9)), $"accent is {accent}, not Hawkline purple");

            // The accent you choose applies in Hawkline too (it used to be stuck on purple).
            var oldAccent = S.Accent;
            foreach (var name in new[] { "Teal", "Rose", "Indigo" })
            {
                S.Accent = name; SettingsService.Commit(); await Settle(100);
                var want = ThemeManager.Accents.First(a => a.Name == name);
                var got = (Color)FindResource("AccentColor");
                Assert(got == (ThemeManager.IsDark ? want.Dark : want.Light), $"Hawkline ignored the {name} accent (it's {got})");
                // The whole Hawkline theme follows: the sidebar and workspace take the accent's hue.
                var sidebar = (Color)FindResource("HawkSidebarColor");
                var workspace = (Color)FindResource("WindowBgColor");
                Assert(sidebar != Color.FromRgb(0x1A, 0x17, 0x30) && sidebar != Color.FromRgb(0x0B, 0x0A, 0x13), $"the sidebar stayed purple-navy with {name}");
                Assert(ThemeManager.TintToAccent(Color.FromRgb(0xF4, 0xF3, 0xF8), want.Light) == workspace || ThemeManager.IsDark, $"the workspace didn't take the {name} tint");
            }
            S.Accent = "Purple"; SettingsService.Commit(); await Settle(100);
            Assert((Color)FindResource("HawkSidebarColor") == (ThemeManager.IsDark ? Color.FromRgb(0x0B, 0x0A, 0x13) : Color.FromRgb(0x1A, 0x17, 0x30)),
                "the Purple accent changed Hawkline's own sidebar");
            S.Accent = oldAccent; SettingsService.Commit(); await Settle(100);

            // The sidebar lists the open documents, and clicking one switches to it.
            TypeText("first document");
            NewTab();
            TypeText("second document");
            await Settle();
            var items = _hawkDocs.Children.OfType<Button>().ToList();
            Assert(items.Count == _tabs.Count && items.Count >= 2, $"sidebar lists {items.Count} documents for {_tabs.Count} tabs");
            Assert(_hawkDirtyPill.IsVisible, "no \"Unsaved changes\" badge");
            Assert(_hawkTitle.Text == "Untitled", $"title says \"{_hawkTitle.Text}\"");
            items[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Settle();
            Assert(DocText() == "first document", "clicking the first document didn't switch to it");

            // The toolbar formats text and follows the selection.
            Editor.SelectAll();
            var bold = _hawkToggles.First(t => t.Ribbon == BoldBtn).Hawk;
            bold.IsChecked = true;
            bold.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Settle();
            Assert(Editor.Selection.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight w && w == FontWeights.Bold, "Hawkline Bold didn't make the text bold");
            Editor.CaretPosition = Editor.Document.ContentStart;
            Editor.SelectAll();
            UpdateFormattingUi();
            Assert(bold.IsChecked == true, "Hawkline Bold doesn't show the bold selection");
            Assert(_hawkFont.Text.Length > 0 && _hawkSize.Text.Length > 0, "font boxes are empty");

            // "…" holds every other command (checked in dark mode, where an unstyled menu is hardest to read).
            S.Theme = ThemeMode.Dark; SettingsService.Commit(); await Settle(150);
            var more = FindVisuals<Button>(_hawkHeader).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "More commands");
            more.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Settle(150);
            var tops = _hawkMoreMenu.Items.OfType<MenuItem>().Select(m => m.Header as string).ToList();
            Assert(new[] { "File", "Edit", "View", "Insert", "Format", "Help" }.All(tops.Contains), $"… menu has {string.Join(", ", tops)}");
            // Every item, including the ones inside File, Edit…, uses DraftHawk's own menu look (readable in dark mode).
            var file = _hawkMoreMenu.Items.OfType<MenuItem>().First();
            file.IsSubmenuOpen = true;
            await Settle(150);
            foreach (var mi in _hawkMoreMenu.Items.OfType<MenuItem>().Concat(file.Items.OfType<MenuItem>()))
            {
                mi.ApplyTemplate();
                Assert(mi.Template?.FindName("bd", mi) != null, $"\"{mi.Header}\" in the … menu uses Windows' plain menu style");
                Assert(mi.Foreground is SolidColorBrush fg && fg.Color == ((SolidColorBrush)FindResource(mi.IsEnabled ? "Text" : "TextDisabled")).Color,
                    $"\"{mi.Header}\" in the … menu has the wrong text color");
            }
            if (_shotDir != null)
            {
                Snapshot(_hawkMoreMenu, "menu-hawkline-more-dark");
                if (file.Template.FindName("PART_Popup", file) is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement sub })
                    Snapshot(sub, "menu-hawkline-file-dark");
            }
            file.IsSubmenuOpen = false;
            _hawkMoreMenu.IsOpen = false;
            S.Theme = ThemeMode.Light; SettingsService.Commit(); await Settle(150);

            // Fits a 1024-pixel-wide window: nothing on the toolbar is cut off.
            WindowState = WindowState.Normal;
            Width = 1024;
            await Settle(300);
            var card = (FrameworkElement)_hawkTools.Parent;
            foreach (FrameworkElement child in _hawkTools.Children)
            {
                var right = child.TranslatePoint(new Point(child.ActualWidth, 0), card).X;
                Assert(right <= card.ActualWidth + 0.5, $"a toolbar item is cut off at 1024 px ({right:0} > {card.ActualWidth:0})");
            }
            Assert(_hawkHeader.ActualWidth <= RootGrid.ActualWidth + 0.5, "the header is wider than the window");
            if (_shotDir != null) SnapshotWindow(this, "main-hawkline-1024");
            Width = 1280;
            await Settle(200);

            // At the default window size (1180 px) the toolbar is one row. The build machine's screen may be
            // smaller than that, so work it out from the space the toolbar has now.
            double needed = _hawkTools.Children.OfType<FrameworkElement>().Sum(c => c.DesiredSize.Width);
            double availableAt1180 = _hawkTools.ActualWidth + (1180 - ActualWidth);
            Assert(needed <= availableAt1180, $"the toolbar needs {needed:0} px but has {availableAt1180:0} px at 1180 px");

            // Dark mode from the sidebar.
            var wasDark = ThemeManager.IsDark;
            var themeButton = FindVisuals<Button>(HawkSidebar).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Switch between light and dark");
            themeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Settle(200);
            Assert(ThemeManager.IsDark != wasDark, "the sidebar's light/dark button didn't switch");
            S.Theme = ThemeMode.Light; SettingsService.Commit(); await Settle(150);

            // And back to the ribbon from the … menu.
            InvokeMore("View", "Interface", "Ribbon");
            await Settle(200);
            Assert(S.Interface == InterfaceStyle.Ribbon && TabRow.IsVisible && RibbonBorder.IsVisible && !HawkSidebar.IsVisible && !_hawkHeader.IsVisible, "… › View › Interface › Ribbon didn't switch back");
            Assert((Color)FindResource("AccentColor") != Color.FromRgb(0x5B, 0x3F, 0xD9), "the Hawkline accent stayed after switching back");
            UseHawkline_Click(this, new RoutedEventArgs());
            await Settle(150);
            Assert(S.Interface == InterfaceStyle.Hawkline && HawkSidebar.IsVisible, "View tab › Hawkline didn't switch");
        }
        finally
        {
            S.Interface = InterfaceStyle.Ribbon;
            S.UseTabs = oldTabs;
            SettingsService.Commit();
            FreshTabs();
            WindowState = state;
            await Settle(150);
        }
    }

    private void InvokeMore(params string[] path)
    {
        ItemsControl parent = _hawkMoreMenu;
        MenuItem found = null;
        foreach (var name in path)
        {
            found = parent.Items.OfType<MenuItem>().FirstOrDefault(m => (m.Header as string)?.Replace("_", "") == name);
            Assert(found != null, $"… menu item {string.Join(" › ", path)} is missing (no \"{name}\")");
            parent = found;
        }
        found.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }
}
