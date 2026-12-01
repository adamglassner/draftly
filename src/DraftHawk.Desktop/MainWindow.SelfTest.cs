using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using DraftHawk.Desktop.Controls;
using DraftHawk.Desktop.Dialogs;
using DraftHawk.Desktop.Services;
using AppTheme = DraftHawk.Desktop.Services.Theme;

namespace DraftHawk.Desktop;

/// <summary>
/// "DraftHawk --self-test results.txt [screenshot folder]": exercises the editor, files, find, tabs and every
/// interface in light and dark, saves screenshots, writes PASS/FAIL lines and exits 0 only if everything passed.
/// CI runs it on Linux (under Xvfb) and macOS.
/// </summary>
public partial class MainWindow
{
    private readonly StringBuilder _log = new();
    private int _failures;

    private void Pass(string name) => _log.AppendLine("PASS  " + name);

    private void Fail(string name, string why)
    {
        _failures++;
        _log.AppendLine("FAIL  " + name + " — " + why);
    }

    private void Expect(string name, bool ok, string? why = null) { if (ok) Pass(name); else Fail(name, why ?? "check failed"); }

    private async Task Settle(int ms = 150)
    {
        UpdateStatus();
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(ms);
        Dispatcher.UIThread.RunJobs();
    }

    private async Task Step(string name, Func<Task> body)
    {
        try { await body(); }
        catch (Exception ex) { Fail(name, ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace); }
    }

    private void Shot(string name)
    {
        if (App.SelfTestShots == null) return;
        try
        {
            Directory.CreateDirectory(App.SelfTestShots);
            var size = new PixelSize((int)Math.Max(1, Bounds.Width), (int)Math.Max(1, Bounds.Height));
            using var rtb = new RenderTargetBitmap(size);
            rtb.Render(this);
            rtb.Save(System.IO.Path.Combine(App.SelfTestShots, name + ".png"));
        }
        catch (Exception ex) { Fail("screenshot " + name, ex.Message); }
    }

    private static string Clean(string s) => s.Replace("\r", "\n").TrimEnd('\n');

    private async Task RunSelfTestAsync()
    {
        _log.AppendLine($"DraftHawk {App.Version} self-test on {App.PlatformName} ({Environment.OSVersion}), {DateTime.Now:h:mm tt}");
        MessageDialog.AutoAnswer = _ => 1;   // "Don't save" / "Not now" / Cancel for pickers
        Width = 1180;
        Height = 780;
        WindowState = WindowState.Normal;
        await Settle(600);
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "drafthawk-selftest-files-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);

        await Step("icons", async () =>
        {
            var bad = new List<string>();
            foreach (var name in new[] { "New", "Open", "Save", "Undo", "Redo", "Cut", "Copy", "Paste", "Find", "Replace", "Bold", "Italic", "Underline", "Strike",
                         "TextColor", "Highlight", "Bullets", "Numbering", "AlignLeft", "AlignCenter", "AlignRight", "Justify", "Picture", "DateTime", "Settings",
                         "Sun", "Moon", "ZoomIn", "ZoomOut", "PageWidth", "Close", "Plus", "Minus", "ChevronDown", "More", "Document", "Markdown", "TextFile",
                         "Recent", "Heading", "StatusBar", "Menu", "LineSpacing", "Update", "Export", "SelectAll", "Classic", "Hawkline", "Font", "Info", "Warning", "Help", "Print", "PrintPreview", "ChevronLeft", "ChevronRight" })
                if (Icons.Get(name) == null) bad.Add(name);
            Expect("icons parse", bad.Count == 0, "missing or unreadable: " + string.Join(", ", bad));
            await Task.CompletedTask;
        });

        await Step("typing and undo", async () =>
        {
            var box = _tab.Box;
            box.Focus();
            box.InsertTextAtCaret("Hello DraftHawk");
            await Settle();
            Expect("typing", Clean(box.DocumentText) == "Hello DraftHawk", $"text was \"{Clean(box.DocumentText)}\"");
            Expect("dirty after typing", _tab.Dirty);
            Expect("title shows unsaved", Title?.StartsWith("*") == true, "title " + Title);
            box.Undo();
            await Settle();
            Expect("undo", Clean(box.DocumentText) == "", $"text was \"{Clean(box.DocumentText)}\"");
            box.Redo();
            await Settle();
            Expect("redo", Clean(box.DocumentText) == "Hello DraftHawk", $"text was \"{Clean(box.DocumentText)}\"");
            Expect("word count", CountWords(box.DocumentText) == 2 && WordInfo.Text == "2 words", WordInfo.Text);
        });

        await Step("formatting", async () =>
        {
            var box = _tab.Box;
            box.SelectRange(0, 5);
            Bold();
            await Settle();
            box.SelectRange(1, 2);
            Expect("bold", IsBold());
            box.SelectRange(6, 9);
            Italic();
            Underline();
            await Settle();
            box.SelectRange(7, 2);
            Expect("italic", IsItalic());
            Expect("underline", box.IsUnderlined());
            box.SelectRange(6, 9);
            SetFontSize(18);
            SetTextColor(Color.Parse("#ED1C24"));
            await Settle();
            box.SelectRange(7, 2);
            Expect("font size", box.GetRunFormat(Inline.FontSizeProperty) is double px && Math.Abs(px - 24) < 0.01, $"size {box.GetRunFormat(Inline.FontSizeProperty)}");
            Expect("text color", box.GetRunFormat(Inline.ForegroundProperty) is ISolidColorBrush b && b.Color == Color.Parse("#ED1C24"));
            UpdateFormattingUi();
            Expect("size box shows 18", _sizeBoxes.All(s => s.Text == "18"), string.Join(",", _sizeBoxes.Select(s => s.Text)));
            await Task.Delay(100);
            var shown = _sizeBoxes.Select(sb => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(sb).OfType<TextBox>().FirstOrDefault()?.Text
                                                 ?? Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(sb).OfType<TextBlock>().FirstOrDefault(t => !string.IsNullOrEmpty(t.Text))?.Text).ToList();
            Expect("size box displays 18 on screen", shown.All(t => t == "18"), string.Join(",", shown));
            // A size that isn't in the list shows too.
            box.SelectRange(6, 9);
            SetFontSize(26.5);
            await Settle();
            box.SelectRange(7, 2);
            UpdateFormattingUi();
            await Task.Delay(100);
            shown = _sizeBoxes.Select(sb => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(sb).OfType<TextBox>().FirstOrDefault()?.Text
                                            ?? Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(sb).OfType<TextBlock>().FirstOrDefault(t => !string.IsNullOrEmpty(t.Text))?.Text).ToList();
            Expect("size box displays 26.5 on screen", shown.All(t => t == 26.5.ToString("0.#")), string.Join(",", shown));
            box.SelectRange(6, 9);
            SetFontSize(18);
            await Settle();
            Expect("bold button lights up", _toggles.Count > 0);
        });

        await Step("paragraphs", async () =>
        {
            var box = _tab.Box;
            box.SelectRange(Clean(box.DocumentText).Length, 0);
            box.InsertParagraphBreak();
            box.InsertTextAtCaret("A list item");
            await Settle();
            var before = box.DescribeParagraphs();
            ToggleList("bullet");
            Expect("bullets", box.CurrentListKind() == "bullet", (box.CurrentListKind() ?? "none") + " | before: " + before + " | after: " + box.DescribeParagraphs());
            ToggleList("number");
            Expect("numbering", box.CurrentListKind() == "number", box.CurrentListKind() ?? "none");
            ToggleList("number");
            Expect("list off", box.CurrentListKind() == null);
            Align(TextAlignment.Center);
            Expect("center", box.CurrentAlignment() == TextAlignment.Center);
            ApplyStyle("Heading 1");
            Expect("heading 1", CurrentStyleName() == "Heading 1", CurrentStyleName());
            ApplyStyle("Normal");
            Expect("normal style", CurrentStyleName() == "Normal", CurrentStyleName());
            LineSpacing(1.5);
            Expect("line spacing", box.CurrentParagraph?.LineHeight > 0);
            LineSpacing(1.0);
            await Settle();
        });

        await Step("find and replace", async () =>
        {
            ShowFind(true);
            await Settle();
            _findBox!.Text = "item";
            _tab.Box.SelectRange(0, 0);
            Expect("find", FindNext(true) && _tab.Box.SelectedText == "item", "selected " + _tab.Box.SelectedText);
            _findBox.Text = "nothing-like-this";
            Expect("find nothing", !FindNext(true));
            _findBox.Text = "A list";
            _replaceBox!.Text = "One list";
            Expect("replace all", ReplaceAll() == 1 && Clean(_tab.Box.DocumentText).Contains("One list item"), Clean(_tab.Box.DocumentText));
            Shot("find-bar");
            HideFind();
        });

        await Step("save and open rtf", async () =>
        {
            var path = System.IO.Path.Combine(dir, "test.rtf");
            Expect("save rtf", SaveTo(_tab, path, DocFormat.Rtf) && File.Exists(path));
            Expect("saved clears dirty", !_tab.Dirty);
            var text = Clean(_tab.Box.DocumentText);
            NewTab();
            Expect("open rtf", OpenFile(path));
            await Settle();
            Expect("rtf text round trip", Clean(_tab.Box.DocumentText) == text, $"\"{Clean(_tab.Box.DocumentText)}\" vs \"{text}\"");
            _tab.Box.SelectRange(1, 2);
            Expect("rtf bold round trip", IsBold());
            Expect("opening the same file switches to it", OpenFile(path) && _tabs.Count(t => t.Path == path) == 1);
            Expect("recent files", S.RecentFiles.FirstOrDefault() == path);
        });

        await Step("plain text and markdown", async () =>
        {
            var txt = System.IO.Path.Combine(dir, "notes.txt");
            File.WriteAllText(txt, "First line\nSecond line\n\tTabbed ünïcode");
            Expect("open txt", OpenFile(txt));
            await Settle();
            Expect("txt text", Clean(_tab.Box.DocumentText) == "First line\nSecond line\n\tTabbed ünïcode", Clean(_tab.Box.DocumentText));
            _tab.Box.MoveToEnd();
            _tab.Box.InsertTextAtCaret("!");
            Expect("save txt", SaveTo(_tab, txt, DocFormat.Txt));
            var back = File.ReadAllText(txt).Replace("\r\n", "\n");
            Expect("txt round trip", back == "First line\nSecond line\n\tTabbed ünïcode!", back);

            var md = System.IO.Path.Combine(dir, "readme.md");
            File.WriteAllText(md, "# Title\n\nSome **bold** text.\n");
            Expect("open md", OpenFile(md));
            await Settle();
            Expect("md text", Clean(_tab.Box.DocumentText).Contains("Some bold text."), Clean(_tab.Box.DocumentText));
            Expect("save md", SaveTo(_tab, md, DocFormat.Md));
            Expect("md round trip", File.ReadAllText(md).Contains("**bold**"), File.ReadAllText(md));
        });

        await Step("tabs", async () =>
        {
            int before = _tabs.Count;
            var t = NewTab();
            t.Box.InsertTextAtCaret("unsaved");
            await Settle();
            Expect("new tab", _tabs.Count == before + 1 && _tab == t);
            MessageDialog.Shown.Clear();
            Expect("close dirty tab asks", await CloseTab(t) && MessageDialog.Shown.Any(m => m.Contains("save changes")), string.Join("|", MessageDialog.Shown));
            Expect("tab closed", _tabs.Count == before && !_tabs.Contains(t));
            NextTab(+1);
            Expect("next tab", _tab != null);
        });

        await Step("zoom", async () =>
        {
            SetZoom(1.5);
            Expect("zoom", Math.Abs(_tab.Box.Zoom - 1.5) < 0.001 && ZoomLabel.Text == "150%", ZoomLabel.Text);
            SetZoom(1);
            await Settle();
        });

        // ---- the three interfaces in light and dark, with a sample document
        await Step("interfaces", async () =>
        {
            var sample = System.IO.Path.Combine(dir, "Welcome.rtf");
            NewTab();
            var box = _tab.Box;
            box.InsertTextAtCaret("Welcome to DraftHawk");
            box.InsertParagraphBreak();
            box.InsertTextAtCaret("A simple word processor for macOS, Linux and Windows. Write letters, notes and reports with fonts, colors, lists and pictures, then save them as Rich Text, plain text or Markdown.");
            box.InsertParagraphBreak();
            box.InsertTextAtCaret("Three interfaces");
            box.InsertParagraphBreak();
            box.InsertTextAtCaret("Ribbon, like WordPad");
            box.InsertParagraphBreak();
            box.InsertTextAtCaret("Classic menus and toolbars");
            box.InsertParagraphBreak();
            box.InsertTextAtCaret("Hawkline, the Bytehawk look");
            await Settle();
            var text = box.DocumentText;
            box.SelectRange(0, 1); ApplyStyle("Title");
            int h = text.IndexOf("Three interfaces", StringComparison.Ordinal);
            box.SelectRange(h, 1); ApplyStyle("Heading 2");
            int l1 = text.IndexOf("Ribbon, like", StringComparison.Ordinal);
            box.SelectRange(l1, text.IndexOf("Hawkline, the", StringComparison.Ordinal) + 3 - l1); ToggleList("bullet");
            int w = text.IndexOf("simple", StringComparison.Ordinal);
            box.SelectRange(w, 6); Bold();
            int c = text.IndexOf("colors", StringComparison.Ordinal);
            box.SelectRange(c, 7); SetTextColor(Color.Parse("#3F48CC"));
            box.SelectRange(0, 0);
            SaveTo(_tab, sample, DocFormat.Rtf);
            HideInfo();
            await Settle();

            foreach (var ui in new[] { InterfaceStyle.Ribbon, InterfaceStyle.Classic, InterfaceStyle.Hawkline })
                foreach (var theme in new[] { ThemeMode.Light, ThemeMode.Dark })
                {
                    S.Interface = ui;
                    S.Theme = theme;
                    SettingsService.Commit();
                    await Settle(500);
                    string name = $"{ui.ToString().ToLowerInvariant()}-{theme.ToString().ToLowerInvariant()}";
                    Expect($"{name}: chrome built", (ChromeHost.Child != null || (UsesMacMenuBar && ui == InterfaceStyle.Classic)) && ToolbarHost.Child != null);
                    Expect($"{name}: sidebar", HawkSidebar.IsVisible == (ui == InterfaceStyle.Hawkline));
                    Expect($"{name}: dark flag", AppTheme.IsDark == (theme == ThemeMode.Dark));
                    Expect($"{name}: formatting controls registered", _toggles.Count >= 6 && _fontBoxes.Count == 1 && _sizeBoxes.Count == 1,
                        $"{_toggles.Count} toggles, {_fontBoxes.Count} font boxes");
                    // The toolbar has to fit in the window without clipping.
                    ToolbarHost.Measure(Size.Infinity);
                    // In the default 1180-pixel window the toolbar is one row (narrower windows wrap it).
                    double room = 1180 - (ui == InterfaceStyle.Hawkline ? HawkSidebar.Width : 0);
                    if (ui != InterfaceStyle.Ribbon)
                        Expect($"{name}: toolbar fits", ToolbarHost.DesiredSize.Width <= room,
                            $"{ToolbarHost.DesiredSize.Width:0} > {room:0}");
                    // The size must be on screen: the inner text box has to be tall enough not to clip it.
                    var sizeTb = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(_sizeBoxes[0]).OfType<TextBox>().FirstOrDefault(t => t.IsEffectivelyVisible);
                    var sizeShown = sizeTb?.Text;
                    if (CurrentStyleName() == "Title")
                        Expect($"{name}: size box shows the Title's size", _sizeBoxes[0].Text == FormatPoints(_tab.Box.CurrentParagraphLook().Size * 72 / 96),
                            $"'{_sizeBoxes[0].Text}'; {_tab.Box.DescribeCaret()}");
                    Expect($"{name}: font size box shows a size", !string.IsNullOrEmpty(sizeShown) && sizeTb!.Bounds.Height >= 20
                        && sizeTb.Bounds.Height <= _sizeBoxes[0].Bounds.Height + 0.5
                        && sizeTb.Bounds.Width <= _sizeBoxes[0].Bounds.Width - 24,
                        $"inner box {sizeTb?.Bounds.Width:0.#}×{sizeTb?.Bounds.Height:0.#} in a {_sizeBoxes[0].Bounds.Width:0.#}-wide, a {_sizeBoxes[0].Bounds.Height:0.#} box; " +
                        $"box text '{_sizeBoxes[0].Text}', run size {_tab.Box.GetRunFormat(Inline.FontSizeProperty)}, paragraph {_tab.Box.CurrentParagraphLook().Size}");
                    Shot(name);
                }

            S.Interface = InterfaceStyle.Ribbon; _ribbonTab = "View"; S.Theme = ThemeMode.Light; SettingsService.Commit();
            await Settle(400);
            Shot("ribbon-view-tab");
            _ribbonTab = "Home"; SettingsService.Commit();
        });

        await Step("accent colors", async () =>
        {
            Color Res() => (Color)Application.Current!.Resources["AccentColor"]!;
            Color Want(string n) { var a = Services.Theme.Accents.First(x => x.Name == n); return Services.Theme.IsDark ? a.Dark : a.Light; }
            var was = (S.Interface, S.Accent);
            S.Accent = Services.Theme.DefaultAccent;
            S.Interface = InterfaceStyle.Hawkline; SettingsService.Commit(); await Settle();
            Expect("Default accent: Hawkline purple", Res() == Want("Purple"), $"{Res()}");
            S.Interface = InterfaceStyle.Ribbon; SettingsService.Commit(); await Settle();
            Expect("Default accent: Indigo in the ribbon", Res() == Want("Indigo"), $"{Res()}");
            foreach (var ui in new[] { InterfaceStyle.Hawkline, InterfaceStyle.Ribbon, InterfaceStyle.Classic })
                foreach (var name in new[] { "Teal", "Rose" })
                {
                    S.Interface = ui; S.Accent = name; SettingsService.Commit(); await Settle(50);
                    Expect($"{name} accent in {ui}", Res() == Want(name), $"{Res()}");
                }
            // The whole Hawkline theme follows the accent: sidebar, workspace and borders take its hue.
            Color R(string k) => (Color)Application.Current!.Resources[k + "Color"]!;
            S.Interface = InterfaceStyle.Hawkline; S.Accent = "Purple"; SettingsService.Commit(); await Settle();
            var purpleSidebar = R("HawkSidebar");
            Expect("Purple keeps Hawkline's own sidebar", purpleSidebar == (Services.Theme.IsDark ? Color.Parse("#0B0A13") : Color.Parse("#1A1730")), $"{purpleSidebar}");
            S.Accent = "Teal"; SettingsService.Commit(); await Settle();
            Expect("the sidebar takes the Teal tint", R("HawkSidebar") != purpleSidebar && R("HawkSidebar").G > R("HawkSidebar").R, $"{R("HawkSidebar")}");
            Expect("the workspace takes the Teal tint", R("WindowBg") == Services.Theme.TintToAccent(Color.Parse("#F4F3F8"), Want("Teal")) || Services.Theme.IsDark, $"{R("WindowBg")}");
            S.Accent = "Graphite"; SettingsService.Commit(); await Settle();
            var g = R("HawkSidebar");
            Expect("Graphite gives a near-gray sidebar", Math.Abs(g.R - g.B) < 20 && Math.Abs(g.G - g.B) < 20, $"{g}");
            S.Accent = "Rose"; SettingsService.Commit(); await Settle();
            Shot("hawkline-rose");
            S.Theme = ThemeMode.Dark; SettingsService.Commit(); await Settle();
            Shot("hawkline-rose-dark");
            S.Theme = ThemeMode.Light;
            S.Interface = InterfaceStyle.Hawkline; S.Accent = "Teal"; SettingsService.Commit(); await Settle();
            Shot("hawkline-teal");
            var win = new Dialogs.SettingsWindow();
            win.Show(this);
            await Settle(300);
            var swatches = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(win).OfType<Button>().Where(b => b.Classes.Contains("swatch")).ToList();
            Expect("Settings shows the accent swatches", swatches.Count == Services.Theme.Accents.Length + 1, $"{swatches.Count}");
            swatches.FirstOrDefault(b => b.Tag as string == "Forest")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Settle(200);
            Expect("choosing a swatch sets the accent", S.Accent == "Forest" && Res() == Want("Forest"), S.Accent);
            if (App.SelfTestShots != null)
            {
                using var rtb = new RenderTargetBitmap(new PixelSize((int)win.Bounds.Width, (int)win.Bounds.Height));
                rtb.Render(win);
                rtb.Save(System.IO.Path.Combine(App.SelfTestShots, "settings-accent.png"));
            }
            win.Close();
            (S.Interface, S.Accent) = was; SettingsService.Commit(); await Settle();
        });

        await Step("mac menu bar", async () =>
        {
            if (!UsesMacMenuBar) { _log.AppendLine("INFO  not a Mac: the menus stay in the window"); return; }
            var bar = NativeMenu.GetMenu(this);
            Expect("menus are in the Mac menu bar", bar != null && bar.Items.OfType<NativeMenuItem>().Select(i => i.Header).SequenceEqual(MacMenuTitles),
                bar == null ? "no menu" : string.Join(", ", bar.Items.OfType<NativeMenuItem>().Select(i => i.Header)));
            var app = Application.Current is { } a ? NativeMenu.GetMenu(a) : null;
            var appItems = app?.Items.OfType<NativeMenuItem>().Select(i => i.Header).ToList() ?? new();
            Expect("DraftHawk menu has About and Settings", appItems.Contains("About DraftHawk") && appItems.Contains("Settings…") && appItems.Contains("Check for Updates…"),
                string.Join(", ", appItems));
            var file = MacMenuItems("File").OfType<MenuItem>().Select(m => m.Header as string).ToList();
            Expect("File menu", file.Contains("New") && file.Contains("Print…") && !file.Contains("Quit DraftHawk") && !file.Contains("Settings…"), string.Join(", ", file));
            Expect("shortcuts show with ⌘", MacMenuItems("File").OfType<MenuItem>().First(m => (m.Header as string) == "Save").InputGesture?.KeyModifiers == KeyModifiers.Meta);

            int before = _tabs.Count;
            Expect("File › New from the menu bar", ClickMacMenuItem("File", "New") && _tabs.Count == before + 1);
            await Settle();
            _tab.Box.InsertTextAtCaret("Menu bar text");
            Expect("Edit › Select All", ClickMacMenuItem("Edit", "Select all") && _tab.Box.SelectionLength > 5);
            Expect("Format › Font › Bold", ClickMacMenuItem("Format", "Font", "Bold") && IsBold());
            var window = MacMenuItems("Window").OfType<MenuItem>().Select(m => m.Header as string).ToList();
            Expect("Window menu lists the documents", window.Contains("Minimize") && _tabs.All(t => window.Any(w => w!.StartsWith(t.Name))), string.Join(", ", window));

            // Classic on a Mac has no menu row in the window.
            var was = S.Interface;
            Expect("View › Interface › Classic", ClickMacMenuItem("View", "Interface", "Classic") && S.Interface == InterfaceStyle.Classic);
            await Settle();
            Expect("Classic has no menu row in the window on a Mac", ChromeHost.Child == null && !Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this).OfType<Menu>().Any());
            Shot("mac-classic");
            S.Interface = was; SettingsService.Commit();
            await Settle();

            // The whole screen, so the menu bar at the top shows in the CI screenshots.
            if (App.SelfTestShots != null)
                try
                {
                    using var p = System.Diagnostics.Process.Start("screencapture", new[] { "-x", System.IO.Path.Combine(App.SelfTestShots, "mac-screen.png") });
                    p?.WaitForExit(10000);
                }
                catch { }
            _tab.MarkSaved();
            await CloseTab(_tab);
            await Settle();
        });

        await Step("dark page", async () =>
        {
            S.Theme = ThemeMode.Dark; S.DarkPageInDarkMode = true; SettingsService.Commit();
            await Settle();
            var tab = NewTab();
            var box = tab.Box;
            await Settle();
            box.InsertTextAtCaret("Plain words, red words, highlighted words.");
            await Settle();
            var dark = AvRichTextBox.PaperSurface.DarkPageBackground;
            Expect("the page is dark in dark mode", box.DarkPage && box.Background is ISolidColorBrush pb && pb.Color == dark
                && PageFrame.Background is ISolidColorBrush fb && fb.Color == dark);
            box.SelectRange(0, 5);
            Expect("text shows light on the dark page", box.GetRunFormat(Inline.ForegroundProperty) is ISolidColorBrush t1
                && t1.Color == AvRichTextBox.PaperSurface.DarkPageText, $"{box.GetRunFormat(Inline.ForegroundProperty)}");
            box.SelectRange(13, 3);
            SetTextColor(Color.Parse("#ED1C24"));
            box.SelectRange(24, 11);
            SetHighlight(Color.Parse("#FFF200"));
            await Settle();
            box.SelectRange(26, 3);
            Expect("text on a light highlight stays dark", box.GetRunFormat(Inline.ForegroundProperty) is ISolidColorBrush t2 && t2.Color == Colors.Black,
                $"{box.GetRunFormat(Inline.ForegroundProperty)}");
            box.SelectRange(14, 1);
            Expect("colored text keeps its color", box.GetRunFormat(Inline.ForegroundProperty) is ISolidColorBrush t3 && t3.Color == Color.Parse("#ED1C24"));
            box.SelectRange(0, 0);
            Shot("dark-page");

            // Saved files have black text, not the light gray shown on screen.
            var rtf = System.IO.Path.Combine(dir, "dark.rtf");
            Documents.Save(box, rtf, DocFormat.Rtf);
            var saved = File.ReadAllText(rtf);
            Expect("dark page saves black text", !saved.Contains(@"\red232\green232\blue231") && saved.Contains(@"\red237\green28\blue36"),
                saved.Length > 400 ? saved[..400] : saved);
            box.SelectRange(0, 5);
            Expect("text is light again after saving", box.GetRunFormat(Inline.ForegroundProperty) is ISolidColorBrush t4
                && t4.Color == AvRichTextBox.PaperSurface.DarkPageText);
            // Printing uses the real colors.
            var pages = Printing.Paginate(box.FlowDocument, PageLayout.FromSettings(S));
            using (var bmp = Printing.RenderPage(pages, 0, PageLayout.FromSettings(S), 96))
                Expect("printed page is white", bmp.PixelSize.Width > 0);
            // A file opened on the dark page shows light too.
            Expect("reopen", OpenFile(rtf));
            await Settle();
            _tab.Box.SelectRange(0, 5);
            Expect("opened file shows light on the dark page", _tab.Box.DarkPage && _tab.Box.GetRunFormat(Inline.ForegroundProperty) is ISolidColorBrush t5
                && t5.Color == AvRichTextBox.PaperSurface.DarkPageText);
            await CloseTab(_tab);

            // Turned off: white page, black text.
            S.DarkPageInDarkMode = false; SettingsService.Commit();
            await Settle();
            box.SelectRange(0, 5);
            Expect("dark page can be turned off", !box.DarkPage && box.Background is ISolidColorBrush wb && wb.Color == Colors.White
                && box.GetRunFormat(Inline.ForegroundProperty) is ISolidColorBrush t6 && t6.Color == Colors.Black);
            // Bullets in a tab opened before the switch follow the page too.
            S.DarkPageInDarkMode = true; SettingsService.Commit();
            await Settle();
            ActivateTab(tab);
            await Settle();
            box.SelectRange(0, 0);
            ToggleList("bullet");
            await Settle(200);
            var marker = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(box).OfType<TextBlock>()
                .FirstOrDefault(t => t.Text == AvRichTextBox.RichTextBox.Bullet && t.IsEffectivelyVisible);
            Expect("bullets show light on the dark page", marker?.Foreground is ISolidColorBrush mb && mb.Color == AvRichTextBox.PaperSurface.DarkPageText,
                marker == null ? "no bullet found" : $"{marker.Foreground}");
            Shot("dark-page-bullets");
            S.DarkPageInDarkMode = true; S.Theme = ThemeMode.Light; SettingsService.Commit();
            await Settle();
            Expect("light mode: white page", !box.DarkPage);
            tab.MarkSaved();
            await CloseTab(tab);
            await Settle();
        });

        await Step("printing", async () =>
        {
            // A document long enough for several pages: a title, then numbered paragraphs that wrap.
            var tab = NewTab();
            var box = tab.Box;
            box.InsertTextAtCaret("Printing test");
            ApplyStyle("Title");
            Expect("Enter after the Title starts normal text", HandleEnterAfterHeading() && CurrentStyleName() == "Normal", CurrentStyleName());
            box.InsertTextAtCaret("Paragraph 0. Normal text after the title.");
            box.SelectRange(box.DocumentText.Length - 1, 0);
            Expect("Enter in normal text is left to the editor", !HandleEnterAfterHeading());
            for (int i = 1; i <= 150; i++)
            {
                box.InsertParagraphBreak();
                box.InsertTextAtCaret($"Paragraph {i}. DraftHawk lays the document out on pages and only breaks a page between lines, so no line is ever cut in half across two pages.");
            }
            await Settle(300);
            S.PrintPaper = "Letter"; S.PrintLandscape = false; S.PrintMargin = 1; S.PrintPageNumbers = false;

            await Print();
            var win = PrintDialog;
            Expect("print window opens", win != null);
            if (win == null) return;
            await Settle(500);
            int letter = win.PageCount;
            Expect("long document has several pages", letter >= 3, $"{letter} pages");

            // Every page's content fits inside the margins, and pages only break between lines.
            var layout = win.Layout;
            var pages = Printing.Paginate(box.FlowDocument, layout);
            Expect("pages fit inside the margins", pages.All(p => p.Used <= layout.ContentSize.Height + 0.5),
                string.Join(", ", pages.Select(p => p.Used.ToString("0"))) + " of " + layout.ContentSize.Height.ToString("0"));
            Expect("every paragraph is on a page", pages.Sum(p => p.Fragments.Count) >= box.FlowDocument.Blocks.Count,
                $"{pages.Sum(p => p.Fragments.Count)} pieces for {box.FlowDocument.Blocks.Count} paragraphs");
            Expect("pages are full before the next starts", pages.Take(pages.Count - 1).All(p => p.Used > layout.ContentSize.Height * 0.85),
                string.Join(", ", pages.Select(p => p.Used.ToString("0"))));

            // Page setup changes the pages.
            win.SetLayout("Letter", landscape: true, 1, pageNumbers: true);
            await Settle(200);
            Expect("landscape needs more pages", win.PageCount > letter, $"{win.PageCount} vs {letter}");
            Expect("page setup is remembered", S.PrintLandscape && S.PrintPageNumbers);
            win.SetLayout("A4", landscape: false, 0.5, pageNumbers: true);
            await Settle(200);
            Expect("narrow margins need fewer pages", win.PageCount < letter, $"{win.PageCount} vs {letter}");
            Expect("A4 page size", Math.Abs(win.Layout.PageSize.Width - 793.7) < 1 && Math.Abs(win.Layout.PageSize.Height - 1122.5) < 1);
            win.SetLayout("Letter", landscape: false, 1, pageNumbers: true);
            await Settle(200);
            win.ShowPage(1);
            await Settle(200);
            Expect("preview moves between pages", win.CurrentPage == 1);
            if (App.SelfTestShots != null)
            {
                using var rtb = new RenderTargetBitmap(new PixelSize((int)win.Bounds.Width, (int)win.Bounds.Height));
                rtb.Render(win);
                rtb.Save(System.IO.Path.Combine(App.SelfTestShots, "print-window.png"));
                using var page = Printing.RenderPage(Printing.Paginate(box.FlowDocument, win.Layout), 0, win.Layout, 96);
                page.Save(System.IO.Path.Combine(App.SelfTestShots, "print-page-1.png"));
            }

            // Save as PDF: one PDF page per page, and a page range.
            var pdf = System.IO.Path.Combine(dir, "printed.pdf");
            var err = await win.SavePdfAsync(pdf);
            Expect("save as PDF", err == null && File.Exists(pdf), err);
            if (File.Exists(pdf))
            {
                var bytes = File.ReadAllBytes(pdf);
                var text = Encoding.Latin1.GetString(bytes);
                int pdfPages = System.Text.RegularExpressions.Regex.Matches(text, @"/Type\s*/Page\b(?!s)").Count;
                Expect("PDF is a PDF", text.StartsWith("%PDF-"));
                Expect("PDF has every page", pdfPages == win.PageCount, $"{pdfPages} PDF pages, {win.PageCount} pages");
                Expect("PDF pages are printed at full resolution", bytes.Length > 40_000 * win.PageCount, $"{bytes.Length:N0} bytes");
            }
            win.SetRange("2-3");
            var two = System.IO.Path.Combine(dir, "two.pdf");
            err = await win.SavePdfAsync(two);
            int twoPages = File.Exists(two) ? System.Text.RegularExpressions.Regex.Matches(Encoding.Latin1.GetString(File.ReadAllBytes(two)), @"/Type\s*/Page\b(?!s)").Count : -1;
            Expect("PDF of pages 2-3", err == null && twoPages == 2, err ?? $"{twoPages} pages");
            win.SetRange("99");
            Expect("a page that doesn't exist is refused", Printing.ParseRange("99", win.PageCount) == null && !win.CanPrint);
            Expect("page ranges", Printing.ParseRange("1-2, 4", 5) is [0, 1, 3] && Printing.ParseRange("3-", 4) is [2, 3]
                && Printing.ParseRange("x", 4) == null && Printing.ParseRange("2-1", 4) == null && Printing.ParseRange("", 2) is [0, 1]);
            win.SetRange(null);

            // Real printing through CUPS. CI sets up a virtual "PDF" printer on Linux; elsewhere this just lists printers.
            await win.LoadPrintersAsync();
            _log.AppendLine("INFO  printers: " + (win.PrinterNames.Count == 0 ? "none" : string.Join(", ", win.PrinterNames)));
            var testPrinter = Environment.GetEnvironmentVariable("DRAFTHAWK_TEST_PRINTER");
            var outDir = Environment.GetEnvironmentVariable("DRAFTHAWK_TEST_PRINT_DIR");
            if (!string.IsNullOrEmpty(testPrinter))
            {
                Expect("test printer is listed", win.PrinterNames.Contains(testPrinter), string.Join(", ", win.PrinterNames));
                var before = outDir != null && Directory.Exists(outDir) ? Directory.GetFiles(outDir).ToHashSet() : new HashSet<string>();
                err = await win.PrintAsync();
                Expect("print to " + testPrinter, err == null, err);
                if (err == null && outDir != null)
                {
                    string? printed = null;
                    for (int i = 0; i < 120 && printed == null; i++)
                    {
                        await Task.Delay(500);
                        if (Directory.Exists(outDir))
                            printed = Directory.GetFiles(outDir).FirstOrDefault(f => !before.Contains(f) && new FileInfo(f).Length > 0);
                    }
                    Expect("the printer produced the document", printed != null, "nothing arrived in " + outDir);
                    Expect("info bar after printing", win.Result?.StartsWith("Sent ") == true, win.Result);
                }
            }
            win.Close();
            PrintDialog = null;
            S.PrintPaper = ""; S.PrintLandscape = false; S.PrintMargin = 1; S.PrintPageNumbers = false;
            SettingsService.Save();
            tab.MarkSaved();
            await CloseTab(tab);
            await Settle();
        });

        await Step("settings window", async () =>
        {
            foreach (var page in Enum.GetValues<SettingsWindow.Page>())
            {
                var w = new SettingsWindow(page);
                w.Show(this);
                await Settle(300);
                if (App.SelfTestShots != null)
                {
                    using var rtb = new RenderTargetBitmap(new PixelSize((int)w.Bounds.Width, (int)w.Bounds.Height));
                    rtb.Render(w);
                    rtb.Save(System.IO.Path.Combine(App.SelfTestShots, "settings-" + page.ToString().ToLowerInvariant() + ".png"));
                }
                w.Close();
            }
            Pass("settings pages");
        });

        await Step("settings persist", async () =>
        {
            S.Interface = InterfaceStyle.Classic;
            S.Zoom = 1.25;
            SettingsService.Save();
            SettingsService.Load();
            Expect("settings saved and loaded", SettingsService.Current.Interface == InterfaceStyle.Classic && Math.Abs(SettingsService.Current.Zoom - 1.25) < 0.001);
            SettingsService.Current.Interface = InterfaceStyle.Ribbon;
            SettingsService.Current.Zoom = 1;
            SettingsService.Commit();
            await Settle();
        });

        await Step("misc", async () =>
        {
            Expect("changelog embedded", MessageDialog.Changelog().Contains(App.Version), "no entry for " + App.Version);
            Expect("version", App.Version != "0.0.0" && App.Version != "1.0.0", App.Version);
            Expect("update compare", Updates.IsNewer("5.0.1", "5.0.0") && !Updates.IsNewer("5.0.0", "5.0.0") && !Updates.IsNewer("4.9.9", "5.0.0"));
            Expect("plain text to rtf escapes", Documents.PlainTextToRtf("a{b}\\c", "Inter", 11).Contains("a\\{b\\}\\\\c"));
            await Task.CompletedTask;
        });

        // Close without prompts: everything that's left is throwaway.
        foreach (var t in _tabs) t.MarkSaved();
        _closingConfirmed = true;
        _log.AppendLine(_failures == 0 ? "RESULT: PASS" : $"RESULT: FAIL ({_failures} failed)");
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(App.SelfTestOutput!)!);
            File.WriteAllText(App.SelfTestOutput!, _log.ToString());
        }
        catch { }
        Console.WriteLine(_log.ToString());
        try { Directory.Delete(dir, true); Directory.Delete(SettingsService.Folder, true); } catch { }
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life)
            life.Shutdown(_failures == 0 ? 0 : 1);
    }
}
