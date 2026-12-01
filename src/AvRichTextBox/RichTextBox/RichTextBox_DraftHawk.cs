using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AvRichTextBox;

/// <summary>
/// Added for DraftHawk: the commands its toolbars and menus call. Everything here uses the control's own
/// editing functions, so typing, undo and saving keep working as before.
/// </summary>
public partial class RichTextBox
{
    // ---------------------------------------------------------------- clipboard and history

    public void Copy() => CopyToClipboard();
    public void Cut() { if (!IsReadOnly) CutToClipboard(); }
    public void Paste(bool plainTextOnly = false) { if (!IsReadOnly) PasteFromClipboard(plainTextOnly); }
    public void Undo() { if (!IsReadOnly) { FlowDoc.Undo(); RefreshPageColors(); } }
    public void Redo() { if (!IsReadOnly) { FlowDoc.Redo(); RefreshPageColors(); } }
    public bool CanUndo => FlowDoc.Undos.Count > 0;
    public bool CanRedo => FlowDoc.Redos.Count > 0;
    public void SelectAll() => FlowDoc.SelectAll();

    /// <summary>Changes whenever the document is edited (and back when the edit is undone), for "unsaved changes".</summary>
    public int ChangeStamp => HashCode.Combine(FlowDoc.Undos.Count, FlowDoc.Undos.Count > 0 ? FlowDoc.Undos[^1] : null);

    /// <summary>Forgets the undo history (after opening a file).</summary>
    public void ClearHistory() { FlowDoc.Undos.Clear(); FlowDoc.Redos.Clear(); FlowDoc.ClearPendingTypingFormats(); }

    // ---------------------------------------------------------------- character formatting

    public void BoldCommand() => ToggleBold();
    public void ItalicCommand() => ToggleItalics();
    public void UnderlineCommand() => ToggleUnderlining();

    /// <summary>Strikethrough on or off for the selection (or for what's typed next).</summary>
    public void StrikethroughCommand() =>
        FlowDoc.ApplyFormattingOrTypingFormat(Inline.TextDecorationsProperty, TextDecorationLocation.Strikethrough);   // toggles

    public bool IsStrikethrough() => HasDecoration(TextDecorationLocation.Strikethrough);
    public bool IsUnderlined() => HasDecoration(TextDecorationLocation.Underline);

    private bool HasDecoration(TextDecorationLocation location) => FlowDoc.GetCaretFormat(Inline.TextDecorationsProperty) switch
    {
        TextDecorationCollection d => d.Any(x => x.Location == location),
        TextDecorationLocation pending => pending == location,
        _ => false,
    };

    /// <summary>Applies a run property (font, size, colour, highlight) to the selection, or to what's typed next.</summary>
    public void ApplyRunFormat(AvaloniaProperty property, object value) => FlowDoc.ApplyFormattingOrTypingFormat(property, value);

    /// <summary>The selection's (or caret's) value of a run property, or null when the selection is mixed.</summary>
    public object? GetRunFormat(AvaloniaProperty property) => FlowDoc.GetCaretFormat(property);

    // ---------------------------------------------------------------- paragraphs

    public IReadOnlyList<Paragraph> SelectedParagraphs => FlowDoc.GetSelectedParagraphs;

    /// <summary>The paragraph holding the caret (or the first selected one).</summary>
    private Paragraph? CaretParagraph => FlowDoc.GetSelectedParagraphs.FirstOrDefault() ?? FlowDoc.Selection.GetStartPar();

    public void SetAlignment(TextAlignment alignment)
    {
        foreach (var p in FlowDoc.GetSelectedParagraphs) p.TextAlignment = alignment;
        FlowDoc.InvokeSelectionChanged();
    }

    /// <summary>Line spacing as a multiple (1, 1.15, 1.5, 2); 0 means single.</summary>
    public void SetLineSpacing(double multiple)
    {
        foreach (var p in FlowDoc.GetSelectedParagraphs)
        {
            double size = p.Inlines.OfType<EditableRun>().FirstOrDefault() is { FontSize: > 0 } r ? r.FontSize : p.FontSize;
            p.LineHeight = multiple <= 1.01 ? 0 : Math.Round(size * 1.2 * multiple, 1);
        }
    }

    /// <summary>Sets the size and/or weight of every run in the selected paragraphs (paragraph styles such as headings).</summary>
    public void ApplyParagraphLook(double? sizePx, bool? bold)
    {
        foreach (var p in FlowDoc.GetSelectedParagraphs)
            foreach (var r in p.Inlines.OfType<EditableRun>())
            {
                if (sizePx is double size) r.FontSize = size;
                if (bold is bool b) r.FontWeight = b ? FontWeight.Bold : FontWeight.Normal;
            }
        FlowDoc.UpdateCaret();
        FlowDoc.InvokeSelectionChanged();
    }

    /// <summary>Size (in pixels) and weight of the first run of the caret's paragraph.</summary>
    public (double Size, bool Bold) CurrentParagraphLook()
    {
        var r = CaretParagraph?.Inlines.OfType<EditableRun>().FirstOrDefault(x => x.Text?.Length > 0 && double.IsFinite(x.FontSize) && x.FontSize > 0)
                ?? CaretParagraph?.Inlines.OfType<EditableRun>().FirstOrDefault();
        return r == null ? (0, false) : (r.FontSize, r.FontWeight >= FontWeight.SemiBold);
    }

    public const string Bullet = "•";

    /// <summary>Bullets ("bullet"), numbering ("number") or no list (null) for the selected paragraphs.</summary>
    public void SetList(string? kind)
    {
        var pars = FlowDoc.GetSelectedParagraphs;
        int n = 1;
        foreach (var p in pars)
        {
            if (kind == null)
            {
                p.ListMarker = "";
                p.LeftIndent = 0;
                p.FirstLineIndent = 0;
            }
            else
            {
                p.LeftIndent = 24;
                p.FirstLineIndent = -18;
                p.ListMarker = kind == "number" ? $"{n++}." : Bullet;
            }
        }
        FlowDoc.InvokeSelectionChanged();
    }

    /// <summary>"bullet", "number" or null for the paragraph at the caret.</summary>
    public string? CurrentListKind()
    {
        var p = CaretParagraph;
        if (p is not { HasListMarker: true }) return null;
        return p.ListMarker == Bullet ? "bullet" : "number";
    }

    public TextAlignment CurrentAlignment() => CaretParagraph?.TextAlignment ?? TextAlignment.Left;

    // ---------------------------------------------------------------- inserting and finding

    public void InsertTextAtCaret(string text)
    {
        if (IsReadOnly) return;
        FlowDoc.InsertText(text);
        ClampCaret();
    }

    /// <summary>Keeps the caret inside the document (inserting at the very end could leave it one past it).</summary>
    private void ClampCaret()
    {
        int end = FlowDoc.DocEndPoint;
        if (FlowDoc.Selection.Length == 0 && FlowDoc.Selection.Start > end) FlowDoc.Select(end, 0);
    }

    /// <summary>Starts a new paragraph at the caret (as pressing Enter does).</summary>
    public void InsertParagraphBreak()
    {
        if (IsReadOnly) return;
        int at = FlowDoc.Selection.Start;
        InsertParagraph();
        // Put the caret at the start of the new paragraph and refresh which run it's in, so text inserted next
        // goes into the new paragraph (typing does this through the keyboard handler).
        int now = FlowDoc.Selection.Start;
        FlowDoc.Select(Math.Min(now == at ? at + 1 : now, FlowDoc.DocEndPoint), 0);
    }

    /// <summary>Sets the font and size of the whole document: used for a new, empty document.</summary>
    public void SetDocumentFont(FontFamily family, double sizePx)
    {
        foreach (var p in FlowDoc.AllParagraphs)
        {
            p.FontFamily = family;
            p.FontSize = sizePx;
            foreach (var r in p.Inlines.OfType<EditableRun>())
            {
                r.FontFamily = family;
                r.FontSize = sizePx;
            }
        }
        FlowDoc.UpdateCaret();
    }

    /// <summary>Puts the caret at the end of the document.</summary>
    public void MoveToEnd() => FlowDoc.MoveToDocEnd();

    /// <summary>The paragraph the caret is in.</summary>
    public Paragraph? CurrentParagraph => CaretParagraph;

    public bool InsertImage(Bitmap bitmap) => !IsReadOnly && FlowDoc.InsertImagesAt(FlowDoc.Selection.Start, [bitmap]);

    /// <summary>Selects text in the document and scrolls to it.</summary>
    public void SelectRange(int start, int length)
    {
        FlowDoc.Select(start, length);
        FlowDoc.ScrollFlowDocToCaret();
    }

    /// <summary>Replaces the selection's text, keeping the formatting where it starts.</summary>
    public void ReplaceSelection(string text)
    {
        if (IsReadOnly) return;
        FlowDoc.SetRangeToText(FlowDoc.Selection, text);
    }

    public string DocumentText => FlowDoc.Text;
    public int SelectionStart => FlowDoc.Selection.Start;
    public int SelectionLength => FlowDoc.Selection.Length;
    public string SelectedText => FlowDoc.Selection.Text;

    // ---------------------------------------------------------------- document-level hooks for the app

    /// <summary>The page margins inside the editor.</summary>
    public Thickness PagePadding { get => FlowDoc.PagePadding; set => FlowDoc.PagePadding = value; }

    private FlowDocument? hookedDoc;
    private Action? documentSelectionChanged;

    /// <summary>Raised when the caret or selection moves, including after a new document is loaded.</summary>
    public event Action? DocumentSelectionChanged
    {
        add { documentSelectionChanged += value; HookDocument(); }
        remove { documentSelectionChanged -= value; }
    }

    internal void HookDocument()
    {
        if (ReferenceEquals(hookedDoc, FlowDoc) || FlowDoc == null) return;
        if (hookedDoc != null) hookedDoc.SelectionChanged -= OnDocumentSelectionChanged;
        hookedDoc = FlowDoc;
        hookedDoc.SelectionChanged += OnDocumentSelectionChanged;
    }

    private void OnDocumentSelectionChanged(TextRange _) => documentSelectionChanged?.Invoke();

    /// <summary>For the self-test's failure messages: the selection and each paragraph's range.</summary>
    public string DescribeParagraphs() =>
        $"sel {FlowDoc.Selection.Start}+{FlowDoc.Selection.Length}; selected {FlowDoc.GetSelectedParagraphs.Count}; " +
        string.Join(" ", FlowDoc.AllParagraphs.Select(p => $"[{p.StartInDoc}-{p.EndInDoc} '{p.Text.Replace("\r", "")}' list='{p.ListMarker}' al={p.TextAlignment}]"));

    /// <summary>For the self-test's failure messages: what's at the caret.</summary>
    public string DescribeCaret()
    {
        var sel = FlowDoc.Selection;
        var si = sel.StartInline;
        string inl = si is EditableRun r ? $"run '{r.Text}' size {r.FontSize} local {r.IsSet(Avalonia.Controls.Documents.TextElement.FontSizeProperty)}" : si?.GetType().Name ?? "null";
        var par = sel.GetStartPar();
        string runs = par == null ? "no paragraph" : string.Join(" | ", par.Inlines.OfType<EditableRun>().Select(x => $"'{x.Text}' {x.FontSize}"));
        return $"sel {sel.Start}+{sel.Length}; start inline {inl}; paragraph size {par?.FontSize}: {runs}; caret format {FlowDoc.GetCaretFormat(Avalonia.Controls.Documents.TextElement.FontSizeProperty)}";
    }

    /// <summary>True when nothing is selected and the caret is after the last character of its paragraph.</summary>
    public bool CaretAtParagraphEnd =>
        FlowDoc.Selection.Length == 0 && FlowDoc.Selection.GetStartPar() is Paragraph p
        && FlowDoc.Selection.Start == p.StartInDoc + p.Inlines.Sum(i => i.InlineLength);

    // ================================================================== the dark page (see PaperSurface)

    internal Avalonia.Styling.Style? PaperStyle;

    /// <summary>True while the document is shown on the dark page.</summary>
    public bool DarkPage { get; private set; }

    /// <summary>Shows the document on a white page (black text) or the dark page (light text).</summary>
    public void SetPageColors(bool dark)
    {
        DarkPage = dark;
        PaperSurface.ApplySurface(this, dark);
        if (dark) ToScreenColors(); else ToPaperColors();
    }

    /// <summary>After loading, pasting, undoing or a colour change: show any new black text in the dark page's colour.</summary>
    public void RefreshPageColors() { if (DarkPage) ToScreenColors(); }

    /// <summary>Runs something (saving, copying) with the document's real colours, then goes back to the dark page.</summary>
    public void WithPaperColors(Action action)
    {
        if (!DarkPage) { action(); return; }
        ToPaperColors();
        try { action(); }
        finally { ToScreenColors(); }
    }

    private IEnumerable<EditableRun> AllRuns() =>
        FlowDoc.AllParagraphs.SelectMany(p => p.Inlines.OfType<EditableRun>()).ToList();

    private void ToScreenColors()
    {
        foreach (var r in AllRuns())
        {
            var fg = r.IsSet(Avalonia.Controls.Documents.TextElement.ForegroundProperty) ? r.Foreground : null;
            if (r is EditableHyperlink && PaperSurface.IsDefaultLinkBlue(fg)) r.Foreground = PaperSurface.DarkLink;
            else if (PaperSurface.IsLightHighlight(r.Background))
            {
                // Text on a light highlight stays dark, as on paper.
                if (PaperSurface.IsDarkPageText(fg)) r.Foreground = Brushes.Black;
            }
            else if (PaperSurface.IsAutomatic(fg)) r.Foreground = PaperSurface.DarkText;
        }
    }

    private void ToPaperColors()
    {
        foreach (var r in AllRuns())
        {
            if (!r.IsSet(Avalonia.Controls.Documents.TextElement.ForegroundProperty)) continue;
            if (PaperSurface.IsDarkPageText(r.Foreground) || PaperSurface.IsDarkPageLink(r.Foreground))
                r.Foreground = PaperSurface.ToPaper(r.Foreground);
        }
    }
}
