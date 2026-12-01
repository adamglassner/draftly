using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using DraftHawk.Services;

namespace DraftHawk;

public partial class App : Application
{
    /// <summary>Set by "--self-test &lt;output.txt&gt; [screenshot folder]" (used by the build to test DraftHawk).</summary>
    public static string SelfTestOutput { get; private set; }
    public static string SelfTestShots { get; private set; }
    public static bool IsSelfTest => SelfTestOutput != null;
    /// <summary>Started by the updater after installing a new version.</summary>
    public static bool StartedAfterUpdate { get; private set; }
    internal static string MainWindowTestName = "(starting)";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnUnhandled;

        int st = Array.FindIndex(e.Args, a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase));
        if (st >= 0)
        {
            SelfTestOutput = st + 1 < e.Args.Length ? Path.GetFullPath(e.Args[st + 1]) : Path.Combine(Path.GetTempPath(), "drafthawk-selftest.txt");
            SelfTestShots = st + 2 < e.Args.Length ? Path.GetFullPath(e.Args[st + 2]) : null;
            // Never touch the real settings or recovery files while testing.
            var temp = Path.Combine(Path.GetTempPath(), "DraftHawkSelfTest-" + Guid.NewGuid().ToString("N")[..8]);
            SettingsService.Folder = Path.Combine(temp, "settings");
            RecoveryService.Folder = Path.Combine(temp, "recovery");
        }

        if (!IsSelfTest) MoveFromOldName();
        SettingsService.Load();
        // The self-test was written for the ribbon; Hawkline is the default for new users since 5.0.
        if (IsSelfTest) { SettingsService.Current.Interface = InterfaceStyle.Ribbon; SettingsService.Save(); }
        ThemeManager.Apply(SettingsService.Current);
        ApplyUiPreferences();
        SettingsService.Changed += () =>
        {
            ThemeManager.Apply(SettingsService.Current);
            ApplyUiPreferences();
        };

        // Windows file-association helpers (used by the installer and Settings).
        if (e.Args.Any(a => a.Equals("--register-file-types", StringComparison.OrdinalIgnoreCase)))
        {
            FileAssociations.Register();
            Shutdown(0);
            return;
        }
        if (e.Args.Any(a => a.Equals("--unregister-file-types", StringComparison.OrdinalIgnoreCase)))
        {
            FileAssociations.Unregister();
            Shutdown(0);
            return;
        }

        var files = new List<string>();
        foreach (var arg in e.Args)
        {
            if (arg.StartsWith("/") || arg.StartsWith("--")) continue;
            try { if (File.Exists(arg)) files.Add(Path.GetFullPath(arg)); } catch { }
        }
        bool newWindow = e.Args.Any(a => a.Equals("--new-window", StringComparison.OrdinalIgnoreCase));
        StartedAfterUpdate = e.Args.Any(a => a.Equals("--updated", StringComparison.OrdinalIgnoreCase));

        // A file double-clicked in File Explorer opens as a tab in the DraftHawk window that's already open.
        if (!IsSelfTest && !newWindow && files.Count > 0 && SettingsService.Current.OpenInExistingWindow && SettingsService.Current.UseTabs &&
            SingleInstance.TrySend(files))
        {
            Shutdown(0);
            return;
        }

        var win = new MainWindow(files.ToArray(), newWindow);
        MainWindow = win;
        win.Show();
    }

    public static void ApplyUiPreferences()
    {
        var s = SettingsService.Current;
        Current.Resources["RibbonLabelVisibility"] = s.ShowRibbonLabels ? Visibility.Visible : Visibility.Collapsed;
        Current.Resources["UiFontSize"] = 14.0 * s.UiScale;
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // WPF reports a missing style/brush lookup through this event even though it recovers by itself.
        // Never bother the user with that; just note it.
        if (e.Exception is ResourceReferenceKeyNotFoundException rk)
        {
            try
            {
                Directory.CreateDirectory(SettingsService.Folder);
                File.AppendAllText(Path.Combine(SettingsService.Folder, "resource-warnings.log"), $"[{DateTime.Now:u}] {rk.Key}\r\n{Environment.StackTrace}\r\n\r\n");
                if (IsSelfTest) File.AppendAllText(SelfTestOutput, $"FAIL missing resource '{rk.Key}' during \"{MainWindowTestName}\": {Environment.StackTrace.Replace("\r\n", " | ")}\r\n");
            }
            catch { }
            e.Handled = true;
            return;
        }
        if (IsSelfTest)
        {
            try { File.AppendAllText(SelfTestOutput, $"FAIL unhandled exception during \"{MainWindowTestName}\": {e.Exception}\r\n"); } catch { }
            e.Handled = true;
            Environment.Exit(99);
            return;
        }
        // Try to save the user's work before reporting the problem.
        try { (MainWindow as MainWindow)?.EmergencySave(); } catch { }
        try
        {
            Directory.CreateDirectory(SettingsService.Folder);
            File.AppendAllText(Path.Combine(SettingsService.Folder, "error.log"),
                $"[{DateTime.Now:u}] {e.Exception}\r\n\r\n");
        }
        catch { }
        Dialogs.MessageDialog.Show(MainWindow, "Something went wrong",
            "DraftHawk hit an unexpected error. Your document was saved to the recovery folder and will be offered next time you start DraftHawk.\n\n" +
            e.Exception.Message, Dialogs.MessageDialog.Kind.Error);
        e.Handled = true;
    }

    /// <summary>DraftHawk was called Draftly before 1.4: carry its settings, sessions and recovery files over.</summary>
    internal static void MoveFromOldName(string roaming = null, string local = null)
    {
        foreach (var baseDir in new[]
                 {
                     roaming ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                     local ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                 })
        {
            try
            {
                var oldDir = Path.Combine(baseDir, "Draftly");
                var newDir = Path.Combine(baseDir, "DraftHawk");
                if (!Directory.Exists(oldDir) || Directory.Exists(newDir)) continue;
                try { Directory.Move(oldDir, newDir); }
                catch
                {
                    // Something has a file open: copy instead, leaving the old folder in place.
                    foreach (var file in Directory.EnumerateFiles(oldDir, "*", SearchOption.AllDirectories))
                    {
                        var dest = Path.Combine(newDir, Path.GetRelativePath(oldDir, file));
                        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                        File.Copy(file, dest, overwrite: false);
                    }
                }
            }
            catch { /* best effort: the app still starts with default settings */ }
        }
    }
}
