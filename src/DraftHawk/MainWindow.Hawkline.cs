using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DraftHawk.Services;

namespace DraftHawk;

/// <summary>
/// The Hawkline interface: the Bytehawk Studio look shared by NoteHawk, GuardHawk and the other Hawk apps.
/// A dark sidebar (new, open, find, your open documents), a header with the document's name and Save,
/// and one toolbar card with the everyday formatting. Same features as the ribbon and the classic menus,
/// just laid out differently. Switch in Settings › Appearance, View › Interface, or the "…" menu.
/// </summary>
public partial class MainWindow
{
    private FrameworkElement _hawkHeader;
    private TextBlock _hawkTitle;
    private Border _hawkFormatPill, _hawkDirtyPill;
    private TextBlock _hawkFormatText;
    private StackPanel _hawkDocs, _hawkRecent;
    private TextBlock _hawkRecentHeader;
    private TextBlock _hawkThemeGlyph, _hawkThemeLabel;
    private Button _hawkUndo, _hawkRedo, _hawkStyles;
    private ComboBox _hawkFont, _hawkSize;
    private Rectangle _hawkTextSwatch, _hawkHighlightSwatch;
    private WrapPanel _hawkTools;
    private ContextMenu _hawkMoreMenu;
    private readonly List<(ToggleButton Hawk, ToggleButton Ribbon)> _hawkToggles = new();

    // ================================================================== building

    private void BuildHawkline()
    {
        BuildHawkSidebar();
        BuildHawkHeader();
        UpdateRibbonDensity();
    }

    private static TextBlock Glyph(string glyph, double size = 16, double width = double.NaN)
    {
        var t = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center, Width = width, TextAlignment = TextAlignment.Center };
        t.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        return t;
    }

    private void BuildHawkSidebar()
    {
        var dock = new DockPanel { Margin = new Thickness(14, 16, 14, 12) };

        // Logo
        var logo = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 18) };
        DockPanel.SetDock(logo, Dock.Top);
        logo.Children.Add(new Image
        {
            Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/draftly-256.png")),
            Width = 32, Height = 32, Margin = new Thickness(0, 0, 10, 0),
        });
        RenderOptions.SetBitmapScalingMode(logo.Children[0], BitmapScalingMode.HighQuality);
        var name = new TextBlock { Text = "DraftHawk", FontSize = 21, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI") };
        name.SetResourceReference(TextBlock.ForegroundProperty, "HawkSidebarText");
        logo.Children.Add(name);
        dock.Children.Add(logo);

        // New document
        var newDoc = new Button { Style = (Style)FindResource("HawkPrimaryButton"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 8), ToolTip = "New document (Ctrl+N)" };
        var nd = new DockPanel();
        nd.Children.Add(Glyph("", 15, 26));
        nd.Children.Add(new TextBlock { Text = "New document", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
        newDoc.Content = nd;
        AutomationName(newDoc, "New document");
        newDoc.Click += (_, _) => NewDocument();
        DockPanel.SetDock(newDoc, Dock.Top);
        dock.Children.Add(newDoc);

        // Open and Find, as sidebar cards
        Button Card(string glyph, string text, string keys, Action click, string tip)
        {
            var b = new Button { Style = (Style)FindResource("HawkNavButton"), Margin = new Thickness(0, 0, 0, 6), ToolTip = tip };
            b.SetResourceReference(BackgroundProperty, "HawkSidebarCard");
            var p = new DockPanel();
            var k = new TextBlock { Text = keys, FontSize = 11, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(k, Dock.Right);
            p.Children.Add(k);
            p.Children.Add(Glyph(glyph, 14, 26));
            p.Children.Add(new TextBlock { Text = text, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            b.Content = p;
            AutomationName(b, text);
            b.Click += (_, _) => click();
            DockPanel.SetDock(b, Dock.Top);
            return b;
        }
        dock.Children.Add(Card("", "Open…", "Ctrl+O", OpenDocument, "Open a document (Ctrl+O)"));
        var find = Card("", "Find", "Ctrl+F", () => OpenFind(false), "Find text in this document (Ctrl+F)");
        find.Margin = new Thickness(0, 0, 0, 14);
        dock.Children.Add(find);

        // Bottom: theme and settings
        var bottom = new StackPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        var theme = new Button { Style = (Style)FindResource("HawkNavButton") };
        _hawkThemeGlyph = Glyph("", 16, 28);
        _hawkThemeLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        theme.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { _hawkThemeGlyph, _hawkThemeLabel } };
        theme.Click += (_, _) =>
        {
            S.Theme = ThemeManager.IsDark ? ThemeMode.Light : ThemeMode.Dark;
            SettingsService.Commit();
            Editor.Focus();
        };
        AutomationName(theme, "Switch between light and dark");
        bottom.Children.Add(theme);
        var settings = new Button { Style = (Style)FindResource("HawkNavButton"), ToolTip = "Settings (Ctrl+,)" };
        settings.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Glyph("", 16, 28), new TextBlock { Text = "Settings", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) } } };
        settings.Click += (_, _) => OpenSettings();
        AutomationName(settings, "Settings");
        bottom.Children.Add(settings);
        dock.Children.Add(bottom);

        // Open documents and recent files (scrolls if the window is short)
        var lists = new StackPanel();
        lists.Children.Add(SectionHeader("OPEN DOCUMENTS"));
        _hawkDocs = new StackPanel();
        lists.Children.Add(_hawkDocs);
        _hawkRecentHeader = SectionHeader("RECENT");
        _hawkRecentHeader.Margin = new Thickness(12, 18, 4, 6);
        lists.Children.Add(_hawkRecentHeader);
        _hawkRecent = new StackPanel();
        lists.Children.Add(_hawkRecent);
        dock.Children.Add(new ScrollViewer
        {
            Content = lists, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false, Margin = new Thickness(0, 0, 0, 8),
        });

        HawkSidebar.Child = dock;
    }

    private static TextBlock SectionHeader(string text)
    {
        var t = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 4, 4, 6) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "HawkSidebarMuted");
        return t;
    }

    private void BuildHawkHeader()
    {
        var root = new StackPanel { Margin = new Thickness(18, 12, 18, 10) };

        // Title row: name and badges on the left, Undo / Redo / Print / Save on the right.
        var titleRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(actions, Dock.Right);
        Button CardButton(UIElement content, string tip, Action click)
        {
            var b = new Button { Style = (Style)FindResource("HawkCardButton"), Content = content, ToolTip = tip, Margin = new Thickness(6, 0, 0, 0) };
            AutomationName(b, tip);
            b.Click += (_, _) => { click(); Editor.Focus(); };
            return b;
        }
        _hawkUndo = CardButton(Glyph("", 14), "Undo (Ctrl+Z)", () => { if (Editor.CanUndo) Editor.Undo(); UpdateFormattingUi(); });
        _hawkRedo = CardButton(Glyph("", 14), "Redo (Ctrl+Y)", () => { if (Editor.CanRedo) Editor.Redo(); UpdateFormattingUi(); });
        actions.Children.Add(_hawkUndo);
        actions.Children.Add(_hawkRedo);
        actions.Children.Add(CardButton(new StackPanel { Orientation = Orientation.Horizontal, Children = { Glyph("", 14), new TextBlock { Text = "Print", Margin = new Thickness(8, 0, 0, 0) } } }, "Print (Ctrl+P)", Print));
        var save = new Button { Style = (Style)FindResource("HawkPrimaryButton"), ToolTip = "Save (Ctrl+S)", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(14, 7, 14, 7), FontSize = 13.5 };
        save.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Glyph("", 14), new TextBlock { Text = "Save", Margin = new Thickness(8, 0, 0, 0) } } };
        AutomationName(save, "Save");
        save.Click += (_, _) => { Save(); Editor.Focus(); };
        actions.Children.Add(save);
        titleRow.Children.Add(actions);

        var titleLine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _hawkTitle = new TextBlock { FontSize = 22, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 520 };
        _hawkTitle.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        titleLine.Children.Add(_hawkTitle);
        _hawkFormatText = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold };
        _hawkFormatText.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        _hawkFormatPill = Pill(_hawkFormatText, "AccentSoft");
        titleLine.Children.Add(_hawkFormatPill);
        var dirty = new TextBlock { Text = "Unsaved changes", FontSize = 11.5, FontWeight = FontWeights.SemiBold };
        dirty.SetResourceReference(TextBlock.ForegroundProperty, "HawkWarmText");
        _hawkDirtyPill = Pill(dirty, "HawkWarmBg");
        titleLine.Children.Add(_hawkDirtyPill);
        titleRow.Children.Add(titleLine);
        root.Children.Add(titleRow);

        // The toolbar card: everyday formatting, then "…" for everything else.
        var card = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(8, 5, 6, 5) };
        card.SetResourceReference(Border.BackgroundProperty, "RibbonBg");
        card.SetResourceReference(Border.BorderBrushProperty, "RibbonBorder");
        var cardDock = new DockPanel();
        var more = new Button { Style = (Style)FindResource("IconButton"), Content = "", ToolTip = "More: open, save as, page setup, insert, view and every other command", VerticalAlignment = VerticalAlignment.Center };
        AutomationName(more, "More commands");
        more.Click += (_, _) => ShowHawkMoreMenu(more);
        DockPanel.SetDock(more, Dock.Right);
        cardDock.Children.Add(more);
        _hawkTools = BuildHawkTools();
        cardDock.Children.Add(_hawkTools);
        card.Child = cardDock;
        root.Children.Add(card);

        Grid.SetRow(root, 1);
        RootGrid.Children.Add(root);
        _hawkHeader = root;
    }

    private static Border Pill(UIElement content, string bgKey)
    {
        var b = new Border { Child = content, CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(10, 3, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        b.SetResourceReference(Border.BackgroundProperty, bgKey);
        return b;
    }

    private ToggleButton HawkToggle(UIElement content, string tip, ToggleButton ribbonTwin, RoutedEventHandler handler, string tag = null)
    {
        var t = new ToggleButton { Style = (Style)FindResource("IconToggle"), Content = content, ToolTip = tip, Tag = tag };
        AutomationName(t, tip);
        t.Click += handler;
        _hawkToggles.Add((t, ribbonTwin));
        return t;
    }

    private WrapPanel BuildHawkTools()
    {
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };

        // Paragraph style (Normal, Heading 1…)
        _hawkStyles = new Button { Style = (Style)FindResource("HawkCardButton"), ToolTip = "Paragraph style: headings, title, quote and code", Margin = new Thickness(0, 1, 4, 1), MinWidth = 116, Padding = new Thickness(10, 5, 8, 5) };
        _hawkStyles.SetResourceReference(BackgroundProperty, "AccentSoft");
        _hawkStyles.SetResourceReference(ForegroundProperty, "Accent");
        _hawkStyles.BorderBrush = Brushes.Transparent;
        AutomationName(_hawkStyles, "Paragraph style");
        _hawkStyles.Click += StylesBtn_Click;
        row.Children.Add(_hawkStyles);
        row.Children.Add(Divider());

        _hawkFont = new ComboBox
        {
            Width = 150, IsEditable = true, IsTextSearchEnabled = true, MaxDropDownHeight = 420, ToolTip = "Font",
            ItemsSource = FontFamilyBox.ItemsSource, ItemTemplate = FontFamilyBox.ItemTemplate, Margin = new Thickness(2, 1, 2, 1), VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationName(_hawkFont, "Font");
        _hawkFont.SelectionChanged += FontFamilyBox_SelectionChanged;
        _hawkFont.KeyDown += FontFamilyBox_KeyDown;
        _hawkFont.LostKeyboardFocus += FontFamilyBox_LostFocus;
        row.Children.Add(_hawkFont);
        _hawkSize = new ComboBox { Width = 62, IsEditable = true, ToolTip = "Font size", Margin = new Thickness(2, 1, 2, 1), VerticalAlignment = VerticalAlignment.Center };
        AutomationName(_hawkSize, "Font size");
        foreach (var size in StandardSizes) _hawkSize.Items.Add(size.ToString(CultureInfo.CurrentCulture));
        _hawkSize.SelectionChanged += FontSizeBox_SelectionChanged;
        _hawkSize.KeyDown += FontSizeBox_KeyDown;
        _hawkSize.LostKeyboardFocus += FontSizeBox_LostFocus;
        row.Children.Add(_hawkSize);
        row.Children.Add(Divider());

        row.Children.Add(HawkToggle(Letter("B", FontWeights.Bold, font: "Georgia", size: 16), "Bold (Ctrl+B)", BoldBtn, Bold_Click));
        row.Children.Add(HawkToggle(Letter("I", style: FontStyles.Italic, font: "Georgia", size: 16), "Italic (Ctrl+I)", ItalicBtn, Italic_Click));
        row.Children.Add(HawkToggle(Letter("U", deco: TextDecorations.Underline, font: "Georgia", size: 16), "Underline (Ctrl+U)", UnderlineBtn, Underline_Click));
        row.Children.Add(HawkToggle(Letter("abc", deco: TextDecorations.Strikethrough, size: 13), "Strikethrough", StrikeBtn, Strike_Click));
        row.Children.Add(Divider());

        _hawkTextSwatch = new Rectangle { Height = 4, VerticalAlignment = VerticalAlignment.Bottom, RadiusX = 1, RadiusY = 1, Fill = TextColorSwatch.Fill };
        var textIcon = new Grid { Width = 18, Height = 20 };
        textIcon.Children.Add(new TextBlock { Text = "A", FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -1, 0, 0), FontFamily = new FontFamily("Segoe UI") });
        textIcon.Children.Add(_hawkTextSwatch);
        row.Children.Add(ToolButton(textIcon, "Text colour", () => TextColor_Click(this, NoArgs)));
        var textDrop = new Button { Style = (Style)FindResource("ChevronButton"), ToolTip = "Choose text colour" };
        AutomationName(textDrop, "Choose text colour");
        textDrop.Click += TextColorDrop_Click;
        row.Children.Add(textDrop);
        _hawkHighlightSwatch = new Rectangle { Height = 4, VerticalAlignment = VerticalAlignment.Bottom, RadiusX = 1, RadiusY = 1, Fill = HighlightSwatch.Fill };
        var hlIcon = new Grid { Width = 18, Height = 20 };
        hlIcon.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = "", FontSize = 14, VerticalAlignment = VerticalAlignment.Top });
        hlIcon.Children.Add(_hawkHighlightSwatch);
        row.Children.Add(ToolButton(hlIcon, "Highlight", () => Highlight_Click(this, NoArgs)));
        var hlDrop = new Button { Style = (Style)FindResource("ChevronButton"), ToolTip = "Choose highlight colour" };
        AutomationName(hlDrop, "Choose highlight colour");
        hlDrop.Click += HighlightDrop_Click;
        row.Children.Add(hlDrop);
        row.Children.Add(Divider());

        row.Children.Add(HawkToggle(new TextBlock { Style = (Style)FindResource("Icon"), Text = "" }, "Bullets (Ctrl+Shift+L)", BulletsBtn, Bullets_Click));
        var numbering = new Grid { Width = 16, Height = 17 };
        numbering.Children.Add(LineIcon("GeoNumberLines"));
        var digits = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var d in new[] { "1", "2", "3" })
            digits.Children.Add(new TextBlock { Text = d, FontSize = 6.5, LineHeight = 5.3, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, FontFamily = new FontFamily("Segoe UI") });
        numbering.Children.Add(digits);
        row.Children.Add(HawkToggle(numbering, "Numbering", NumberingBtn, Numbering_Click));
        row.Children.Add(HawkToggle(LineIcon("GeoAlignLeft"), "Align left (Ctrl+L)", AlignLeftBtn, Align_Click, "Left"));
        row.Children.Add(HawkToggle(LineIcon("GeoAlignCenter"), "Center (Ctrl+E)", AlignCenterBtn, Align_Click, "Center"));
        row.Children.Add(HawkToggle(LineIcon("GeoAlignRight"), "Align right (Ctrl+R)", AlignRightBtn, Align_Click, "Right"));
        var spacing = new Button { Style = (Style)FindResource("IconButton"), Content = LineIcon("GeoLineSpacing"), ToolTip = "Line and paragraph spacing" };
        AutomationName(spacing, "Line spacing");
        spacing.Click += LineSpacing_Click;
        row.Children.Add(spacing);
        row.Children.Add(Divider());

        row.Children.Add(ToolButton("", "Insert or edit a link (Ctrl+K)", EditLink));
        row.Children.Add(ToolButton("", "Insert picture", () => InsertPicture_Click(this, NoArgs)));
        row.Children.Add(ToolButton("", "Insert date and time", () => InsertDateTime_Click(this, NoArgs)));
        row.Children.Add(ToolButton("", "Insert object: table, symbol, line, page break or a file", () => InsertObject_Click(this, NoArgs)));
        return row;
    }

    /// <summary>"…": every command, as the classic menus (File, Edit, View, Insert, Format, Help).</summary>
    private void ShowHawkMoreMenu(UIElement anchor)
    {
        if (_hawkMoreMenu == null)
        {
            var temp = new Menu();
            BuildMenus(temp);
            _hawkMoreMenu = new ContextMenu();
            foreach (var top in temp.Items.Cast<MenuItem>().ToList())
            {
                temp.Items.Remove(top);
                top.Style = null;   // the classic menu bar's style is for a bar, not a drop-down
                top.Header = ((string)top.Header).Replace("_", "");
                _hawkMoreMenu.Items.Add(top);
            }
            _hawkMoreMenu.Closed += (_, _) => Editor.Focus();
        }
        UpdateFormattingUi();
        RefreshMenuStates();
        _hawkMoreMenu.PlacementTarget = anchor;
        _hawkMoreMenu.Placement = PlacementMode.Bottom;
        _hawkMoreMenu.IsOpen = true;
    }

    // ================================================================== keeping it current

    /// <summary>Title, badges, the open documents list and recent files.</summary>
    private void RefreshHawkline()
    {
        if (_hawkHeader == null || !IsHawkline || _tab == null) return;

        _hawkTitle.Text = System.IO.Path.GetFileNameWithoutExtension(DocNameOf(_tab)) is { Length: > 0 } n ? n : DocNameOf(_tab);
        _hawkFormatText.Text = _tab.Format switch
        {
            DocFormat.Txt => "Plain text",
            DocFormat.Md => _tab.MarkdownSource ? "Markdown source" : "Markdown",
            DocFormat.Docx => "Word (imported)",
            _ => "Rich Text",
        };
        _hawkDirtyPill.Visibility = _tab.Dirty ? Visibility.Visible : Visibility.Collapsed;
        _hawkThemeGlyph.Text = ThemeManager.IsDark ? "" : "";
        _hawkThemeLabel.Text = ThemeManager.IsDark ? "Light mode" : "Dark mode";

        _hawkDocs.Children.Clear();
        foreach (var t in _tabs) _hawkDocs.Children.Add(HawkDocItem(t));

        _hawkRecent.Children.Clear();
        var open = new HashSet<string>(_tabs.Where(t => t.Path != null).Select(t => t.Path), StringComparer.OrdinalIgnoreCase);
        foreach (var path in S.RecentFiles.Where(p => !open.Contains(p) && File.Exists(p)).Take(5))
        {
            var item = new Button { Style = (Style)FindResource("HawkNavButton"), Padding = new Thickness(12, 7, 12, 7), ToolTip = path };
            item.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Glyph("", 13, 26), new TextBlock { Text = System.IO.Path.GetFileName(path), FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), MaxWidth = 150 } } };
            AutomationName(item, "Open " + System.IO.Path.GetFileName(path));
            var p = path;
            item.Click += (_, _) => OpenFromUser(p);
            _hawkRecent.Children.Add(item);
        }
        _hawkRecentHeader.Visibility = _hawkRecent.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Button HawkDocItem(DocTab t)
    {
        var b = new Button { Style = (Style)FindResource("HawkNavButton"), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 2), Tag = t };
        bool active = t == _tab;
        if (active)
        {
            b.SetResourceReference(BackgroundProperty, "HawkSidebarSelected");
            b.SetResourceReference(ForegroundProperty, "HawkSidebarText");
        }
        var icon = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 10, 0) };
        icon.SetResourceReference(Border.BackgroundProperty, active ? "Accent" : "HawkSidebarCard");
        var g = Glyph(t.Format == DocFormat.Md ? "" : t.Format == DocFormat.Txt ? "" : "", 13);
        if (active) g.SetResourceReference(TextBlock.ForegroundProperty, "AccentText");
        g.HorizontalAlignment = HorizontalAlignment.Center;
        icon.Child = g;

        var dock = new DockPanel();
        var close = new Button { Style = (Style)FindResource("HawkNavButton"), Padding = new Thickness(5), Content = Glyph("", 9), ToolTip = "Close (Ctrl+W)", Visibility = active ? Visibility.Visible : Visibility.Hidden };
        AutomationName(close, "Close " + DocNameOf(t));
        close.Click += (_, e) => { e.Handled = true; CloseTab(t); };
        DockPanel.SetDock(close, Dock.Right);
        dock.Children.Add(close);
        if (t.Dirty)
        {
            var dot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Unsaved changes" };
            dot.SetResourceReference(Shape.FillProperty, "HawkAmber");
            DockPanel.SetDock(dot, Dock.Right);
            dock.Children.Add(dot);
        }
        dock.Children.Add(icon);
        dock.Children.Add(new TextBlock { Text = DocNameOf(t), FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        b.Content = dock;
        b.ToolTip = (t.Path ?? DocNameOf(t)) + (t.Dirty ? "\nUnsaved changes" : "");
        AutomationName(b, DocNameOf(t) + (t.Dirty ? ", unsaved changes" : ""));
        b.MouseEnter += (_, _) => close.Visibility = Visibility.Visible;
        b.MouseLeave += (_, _) => close.Visibility = t == _tab ? Visibility.Visible : Visibility.Hidden;
        b.Click += (_, _) => ActivateTab(t);
        b.MouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { CloseTab(t); e.Handled = true; } };
        return b;
    }

    /// <summary>Mirrors the formatting state (bold, alignment, font, style…) onto the Hawkline toolbar.</summary>
    private void UpdateHawkUi()
    {
        if (_hawkHeader == null || !IsHawkline) return;
        bool old = _updatingUi;
        _updatingUi = true;
        try
        {
            foreach (var (h, r) in _hawkToggles) h.IsChecked = r.IsChecked;
            if (!_hawkFont.IsKeyboardFocusWithin) { _hawkFont.SelectedItem = null; _hawkFont.Text = FontFamilyBox.Text; }
            if (!_hawkSize.IsKeyboardFocusWithin) { _hawkSize.SelectedItem = null; _hawkSize.Text = FontSizeBox.Text; }
            _hawkUndo.IsEnabled = Editor.CanUndo;
            _hawkRedo.IsEnabled = Editor.CanRedo;
            var style = StylesBtn.Content as string ?? "Normal";
            _hawkStyles.Content = new DockPanel
            {
                Children =
                {
                    new TextBlock { Text = style, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                    Glyph("", 10, 22),
                },
                LastChildFill = false,
            };
            _hawkTextSwatch.Fill = TextColorSwatch.Fill;
            _hawkHighlightSwatch.Fill = HighlightSwatch.Fill;
        }
        finally { _updatingUi = old; }
    }
}
