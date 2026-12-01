using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using DraftHawk.Desktop.Services;

namespace DraftHawk.Desktop;

public partial class App : Application
{
    /// <summary>Set by --self-test: where the results go.</summary>
    public static string? SelfTestOutput { get; private set; }
    public static string? SelfTestShots { get; private set; }
    public static bool IsSelfTest => SelfTestOutput != null;

    /// <summary>"5.0.0".</summary>
    public static string Version { get; } = typeof(App).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";
    public static string PlatformName => OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsLinux() ? "Linux" : "Windows";

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? Array.Empty<string>();
            int st = Array.IndexOf(args, "--self-test");
            if (st >= 0 && st + 1 < args.Length)
            {
                SelfTestOutput = Path.GetFullPath(args[st + 1]);
                if (st + 2 < args.Length && !args[st + 2].StartsWith("--")) SelfTestShots = Path.GetFullPath(args[st + 2]);
                // The self-test never touches the user's own settings.
                SettingsService.Folder = Path.Combine(Path.GetTempPath(), "DraftHawk-selftest-" + Environment.ProcessId);
                if (Directory.Exists(SettingsService.Folder)) Directory.Delete(SettingsService.Folder, true);
            }
            SettingsService.Load();
            Theme.Apply(SettingsService.Current);
            SettingsService.Changed += () => Theme.Apply(SettingsService.Current);
            if (PlatformSettings != null)
                PlatformSettings.ColorValuesChanged += (_, _) =>
                {
                    if (SettingsService.Current.Theme == ThemeMode.System) SettingsService.Commit();
                };

            var files = args.Where(a => !a.StartsWith("--") && File.Exists(a)).Select(Path.GetFullPath).ToList();
            if (IsSelfTest) files.Clear();
            var window = new MainWindow(files);
            desktop.MainWindow = window;

            // macOS: documents opened from Finder (double-click, Open With, dropped on the Dock icon).
            if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
                activatable.Activated += (_, e) =>
                {
                    if (e is FileActivatedEventArgs f && !IsSelfTest)
                        foreach (var item in f.Files)
                            if (item.TryGetLocalPath() is { } path) window.OpenFile(path);
                };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
