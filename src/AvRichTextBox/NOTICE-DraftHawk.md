# AvRichTextBox in DraftHawk

This folder is **AvRichTextBox** (NuGet: Simplecto.Avalonia.RichTextBox) by Simplecto,
<https://github.com/cuikp/AvRichTextBox>, version 1.11.5 (commit c4e73b5, 15 October 2026), used under the
MIT licence in `LICENSE.txt`. Its RTF reader includes RtfDomParser code under the licence in `SaveAndLoadFormats/RtfConversions/RTFDomParserAv/_RTFDomParserAv_LICENSE.txt`.

DraftHawk for macOS and Linux uses it as its editing area. It's included as source, rather than the NuGet
package, so DraftHawk can call its editing functions and fix things it needs. Changes made for DraftHawk:

- `AvRichTextBox.csproj`: builds as part of DraftHawk (no NuGet packing), lets DraftHawk use its internal
  editing functions (`InternalsVisibleTo`).
- `RichTextBox/RichTextBox_DraftHawk.cs`: commands DraftHawk's toolbars and menus call (copy, paste, undo,
  lists, line spacing, find and so on).
