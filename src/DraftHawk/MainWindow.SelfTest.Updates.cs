using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using DraftHawk.Controls;
using DraftHawk.Dialogs;
using DraftHawk.Services;

namespace DraftHawk;

/// <summary>Self-tests for the built-in updater and the print preview icon.</summary>
public partial class MainWindow
{
    internal async Task RunUpdateTestsAsync()
    {
        await Test("Updater reads GitHub releases", UpdaterParses);
        await Test("Updater checks downloads", UpdaterVerifies);
        await Test("Updater replaces a running DraftHawk.exe", UpdaterAppliesPortable);
        await Test("Update available bar and dialog", UpdaterUi);
        await Test("Update check against GitHub", UpdaterLiveCheck);
        await Test("Rename from Draftly: updates, settings and file types carry over", RenameFromDraftlyWorks);
        await Test("Print preview icon", PrintPreviewIconWorks);
    }

    private static string FakeRelease(string tag, bool draft = false, string sha = "abc123") => $$"""
        {
          "tag_name": "{{tag}}", "draft": {{(draft ? "true" : "false")}}, "prerelease": false,
          "html_url": "https://github.com/adamglassner/draftly/releases/tag/{{tag}}",
          "body": "## {{tag}}\n### Added\n- **Tabs** for documents\n- Line `numbers`\n",
          "assets": [
            { "name": "DraftHawk-9.9.9-Setup.exe", "size": 1000, "digest": "sha256:{{sha}}",
              "browser_download_url": "https://github.com/adamglassner/draftly/releases/download/{{tag}}/DraftHawk-9.9.9-Setup.exe" },
            { "name": "DraftHawk-9.9.9-win-x64.zip", "size": 2000,
              "browser_download_url": "https://github.com/adamglassner/draftly/releases/download/{{tag}}/DraftHawk-9.9.9-win-x64.zip" }
          ]
        }
        """;

    private Task UpdaterParses()
    {
        var info = UpdateService.Parse(FakeRelease("v99.1.2"));
        Assert(info != null && info.Version == new Version(99, 1, 2) && info.Display == "99.1.2", $"parsed {info?.Version}");
        Assert(info.Version > UpdateService.Current, "a newer version wasn't seen as newer");
        Assert(info.Setup?.Name == "DraftHawk-9.9.9-Setup.exe" && info.Setup.Sha256 == "abc123" && info.Setup.Size == 1000, "setup download not found");
        Assert(info.Zip?.Name == "DraftHawk-9.9.9-win-x64.zip" && info.Zip.Sha256 == null, "zip download not found");
        Assert(UpdateService.Parse(FakeRelease("v99.0.0", draft: true)) == null, "a draft release was offered");
        Assert(UpdateService.Parse(FakeRelease("v1.0.0")).Version < UpdateService.Current, "an older version was seen as newer");
        Assert(UpdateService.TryParseVersion("v1.2", out var v) && v == new Version(1, 2, 0), "v1.2 not understood");
        var notes = UpdateService.ShortNotes(info.Notes);
        Assert(notes.Contains("•  Tabs for documents") && !notes.Contains("**") && !notes.Contains("##"), $"notes: {notes}");
        Assert(UpdateService.Current >= new Version(1, 3, 0), $"running version is {UpdateService.Current}");
        return Task.CompletedTask;
    }

    private Task UpdaterVerifies()
    {
        var path = Path.Combine(_testDir, "download.bin");
        var bytes = Encoding.UTF8.GetBytes("pretend this is DraftHawk");
        File.WriteAllBytes(path, bytes);
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        UpdateService.Verify(path, new UpdateService.Asset("x", "https://github.com/x", bytes.Length, sha));   // must not throw
        bool threw = false;
        try { UpdateService.Verify(path, new UpdateService.Asset("x", "https://github.com/x", bytes.Length, new string('0', 64))); }
        catch (InvalidDataException) { threw = true; }
        Assert(threw && !File.Exists(path), "a download with the wrong SHA-256 was accepted");
        File.WriteAllBytes(path, bytes);
        threw = false;
        try { UpdateService.Verify(path, new UpdateService.Asset("x", "https://github.com/x", bytes.Length + 5, null)); }
        catch (InvalidDataException) { threw = true; }
        Assert(threw, "an incomplete download was accepted");

        // Only GitHub downloads.
        threw = false;
        try { UpdateService.DownloadAsync(new UpdateService.Asset("evil.exe", "https://example.com/evil.exe", 1, null), null).GetAwaiter().GetResult(); }
        catch (InvalidOperationException) { threw = true; }
        Assert(threw, "a download from outside GitHub was allowed");
        return Task.CompletedTask;
    }

    private Task UpdaterAppliesPortable()
    {
        var folder = Path.Combine(_testDir, "portable");
        Directory.CreateDirectory(folder);
        var exe = Path.Combine(folder, "DraftHawk.exe");
        File.WriteAllText(exe, "old version");
        File.WriteAllText(Path.Combine(folder, "notes.old"), "someone else's file");
        Assert(UpdateService.DetectKind(folder) == UpdateService.InstallKind.Portable, "an unzipped DraftHawk was seen as installed");
        Assert(UpdateService.CanWriteTo(folder), "can't write to a temp folder");

        var zip = Path.Combine(_testDir, "update.zip");
        if (File.Exists(zip)) File.Delete(zip);
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var w = new StreamWriter(z.CreateEntry("DraftHawk.exe").Open()))
            w.Write("new version");

        // Hold the old exe open the way Windows does for a running program (it can be renamed, not overwritten).
        using (var running = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            UpdateService.ApplyPortable(zip, folder, "DraftHawk.exe");
            Assert(File.ReadAllText(exe) == "new version", "DraftHawk.exe wasn't replaced");
            Assert(File.Exists(exe + ".old"), "the running exe wasn't moved aside");
        }
        UpdateService.CleanUp(folder);
        Assert(!File.Exists(exe + ".old"), "the old exe wasn't cleaned up");
        Assert(File.Exists(Path.Combine(folder, "notes.old")), "clean-up removed a file DraftHawk didn't make");

        File.WriteAllText(Path.Combine(folder, "unins000.exe"), "");
        Assert(UpdateService.DetectKind(folder) == UpdateService.InstallKind.Setup, "an installed DraftHawk wasn't recognised");
        return Task.CompletedTask;
    }

    private async Task UpdaterUi()
    {
        var info = UpdateService.Parse(FakeRelease("v99.1.2"));
        HideInfo();
        ShowUpdateAvailable(info);
        await Settle();
        Assert(InfoBar.IsVisible && InfoText.Text.Contains("99.1.2") && InfoText.Text.Contains(UpdateService.CurrentDisplay), $"info bar says \"{InfoText.Text}\"");

        var oldSkip = S.SkippedUpdate;
        string dialogText = "";
        ClickWhenOpen<UpdateDialog>("Later", d =>
        {
            dialogText = string.Join(" ", FindVisuals<TextBlock>(d).Select(t => t.Text));
            if (_shotDir != null) SnapshotWindow(d, "dialog-update-light");
        });
        OfferUpdate(info);
        Assert(dialogText.Contains("DraftHawk 99.1.2 is available") && dialogText.Contains("Tabs for documents"), $"the dialog shows \"{dialogText}\"");
        Assert(InfoBar.IsVisible, "Later shouldn't dismiss the update bar");
        ClickWhenOpen<UpdateDialog>("Skip this version");
        OfferUpdate(info);
        Assert(S.SkippedUpdate == "v99.1.2" && !InfoBar.IsVisible, "Skip this version didn't skip it");
        S.SkippedUpdate = oldSkip;
        SettingsService.Save();
    }

    private async Task UpdaterLiveCheck()
    {
        // The real GitHub API: the latest release must not be newer than the build being tested.
        try
        {
            var info = await UpdateService.CheckAsync();
            Assert(info == null, $"GitHub reports {info?.Display}, newer than this build ({UpdateService.CurrentDisplay})");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // No network or rate-limited on the build machine: nothing to check.
        }
    }

    private async Task PrintPreviewIconWorks()
    {
        var icon = Icons.PrintPreview(32);
        var host = new Border { Child = icon, Width = 40, Height = 40 };
        host.SetResourceReference(TextElement.ForegroundProperty, "Text");
        host.Measure(new Size(40, 40));
        host.Arrange(new Rect(0, 0, 40, 40));
        host.UpdateLayout();
        var paths = FindVisuals<System.Windows.Shapes.Path>(host).ToList();
        Assert(paths.Count >= 8, $"icon has {paths.Count} shapes");
        Assert(paths.All(p => p.Stroke != null), "icon shapes don't follow the text colour");
        Assert(Math.Abs(icon.ActualWidth - 32) < 0.5, $"icon is {icon.ActualWidth} wide");
        await Settle();
    }

    private Task RenameFromDraftlyWorks()
    {
        // Releases carry DraftHawk-… files plus copies under the old name; the new ones win, the old ones still work alone.
        string Release(params string[] names) => "{\"tag_name\":\"v99.0.0\",\"assets\":[" + string.Join(",", names.Select(n =>
            $"{{\"name\":\"{n}\",\"size\":1,\"browser_download_url\":\"https://github.com/adamglassner/draftly/releases/download/v99.0.0/{n}\"}}")) + "]}";
        var both = UpdateService.Parse(Release("Draftly-99.0.0-Setup.exe", "DraftHawk-99.0.0-Setup.exe", "Draftly-99.0.0-win-x64.zip", "DraftHawk-99.0.0-win-x64.zip"));
        Assert(both.Setup.Name == "DraftHawk-99.0.0-Setup.exe" && both.Zip.Name == "DraftHawk-99.0.0-win-x64.zip", "the new-name downloads weren't preferred");
        var legacy = UpdateService.Parse(Release("Draftly-99.0.0-Setup.exe", "Draftly-99.0.0-win-x64.zip"));
        Assert(legacy.Setup != null && legacy.Zip != null, "old-name downloads weren't recognised");

        // An unzipped copy still called Draftly.exe keeps its name (so shortcuts and the launcher still work).
        var folder = Path.Combine(_testDir, "renamed");
        Directory.CreateDirectory(folder);
        var oldExe = Path.Combine(folder, "Draftly.exe");
        File.WriteAllText(oldExe, "draftly 1.3");
        var zip = Path.Combine(_testDir, "drafthawk.zip");
        if (File.Exists(zip)) File.Delete(zip);
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var w = new StreamWriter(z.CreateEntry("DraftHawk.exe").Open()))
            w.Write("drafthawk 1.4");
        UpdateService.ApplyPortable(zip, folder, "Draftly.exe");
        Assert(File.ReadAllText(oldExe) == "drafthawk 1.4", "Draftly.exe wasn't updated to DraftHawk");
        Assert(!File.Exists(Path.Combine(folder, "DraftHawk.exe")), "a second copy was left next to it");
        UpdateService.CleanUp(folder);
        Assert(!File.Exists(oldExe + ".old"), "the old Draftly.exe wasn't cleaned up");

        // Settings, sessions and recovery files move from the old folders.
        var roaming = Path.Combine(_testDir, "roaming");
        var local = Path.Combine(_testDir, "local");
        Directory.CreateDirectory(Path.Combine(roaming, "Draftly"));
        File.WriteAllText(Path.Combine(roaming, "Draftly", "settings.json"), "{\"Theme\":1}");
        Directory.CreateDirectory(Path.Combine(local, "Draftly", "Recovery"));
        File.WriteAllText(Path.Combine(local, "Draftly", "Recovery", "x.rtf"), "{\\rtf1}");
        App.MoveFromOldName(roaming, local);
        Assert(File.ReadAllText(Path.Combine(roaming, "DraftHawk", "settings.json")) == "{\"Theme\":1}", "settings didn't move");
        Assert(File.Exists(Path.Combine(local, "DraftHawk", "Recovery", "x.rtf")), "recovery files didn't move");
        Assert(!Directory.Exists(Path.Combine(roaming, "Draftly")), "the old settings folder is still there");
        // Never overwrite a DraftHawk folder that already exists.
        Directory.CreateDirectory(Path.Combine(roaming, "Draftly"));
        File.WriteAllText(Path.Combine(roaming, "Draftly", "settings.json"), "old");
        App.MoveFromOldName(roaming, local);
        Assert(File.ReadAllText(Path.Combine(roaming, "DraftHawk", "settings.json")) == "{\"Theme\":1}", "existing DraftHawk settings were overwritten");

        // File types keep their old IDs so an existing default still works.
        Assert(FileAssociations.Types.All(t => t.ProgId.StartsWith("Draftly.")), "file type IDs changed");
        Assert(FileAssociations.AppName == "DraftHawk", "registered under the wrong name");
        return Task.CompletedTask;
    }
}
