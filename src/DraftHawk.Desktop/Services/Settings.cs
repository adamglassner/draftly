using System.Text.Json;
using System.Text.Json.Serialization;

namespace DraftHawk.Desktop.Services;

public enum ThemeMode { System, Light, Dark }
public enum InterfaceStyle { Ribbon, Classic, Hawkline }

/// <summary>DraftHawk's settings, saved as JSON in the user's settings folder.</summary>
public sealed class AppSettings
{
    public ThemeMode Theme { get; set; } = ThemeMode.System;
    public InterfaceStyle Interface { get; set; } = InterfaceStyle.Hawkline;
    public bool ShowStatusBar { get; set; } = true;
    /// <summary>An accent name from Theme.Accents, or "Default" (Indigo for Ribbon and Classic, purple for Hawkline).</summary>
    public string Accent { get; set; } = "Default";
    /// <summary>In dark mode, show the page dark gray with light text (as the Windows app does). Files still save black on white.</summary>
    public bool DarkPageInDarkMode { get; set; } = true;
    public double Zoom { get; set; } = 1.0;
    public string DefaultFont { get; set; } = "";
    public double DefaultFontSize { get; set; } = 11;
    public bool RestoreTabs { get; set; } = true;
    public List<string> RecentFiles { get; set; } = new();
    public List<string> OpenFiles { get; set; } = new();
    public double WindowWidth { get; set; } = 1180;
    public double WindowHeight { get; set; } = 800;
    public bool WindowMaximized { get; set; }
    public bool CheckForUpdates { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; }
    public string SkippedUpdate { get; set; } = "";

    // Printing and page setup (the same choices as the Windows app's Page setup)
    /// <summary>"Letter" or "A4". Empty: A4 in metric countries, Letter elsewhere.</summary>
    public string PrintPaper { get; set; } = "";
    public bool PrintLandscape { get; set; }
    /// <summary>Margins in inches, all four sides.</summary>
    public double PrintMargin { get; set; } = 1.0;
    public bool PrintPageNumbers { get; set; }
    public string LastPrinter { get; set; } = "";
}

public static class SettingsService
{
    /// <summary>~/.config/DraftHawk on Linux, ~/Library/Application Support/DraftHawk on macOS. Overridden by the self-test.</summary>
    public static string Folder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "DraftHawk");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static AppSettings Current { get; private set; } = new();

    /// <summary>Raised after a setting changed (the window re-applies the theme, interface and so on).</summary>
    public static event Action? Changed;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
        }
        catch { Current = new AppSettings(); }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Options));
        }
        catch { /* settings are best effort */ }
    }

    /// <summary>Saves and tells the window to apply the change.</summary>
    public static void Commit()
    {
        Save();
        Changed?.Invoke();
    }

    public static void AddRecent(string path)
    {
        var list = Current.RecentFiles;
        list.RemoveAll(p => string.Equals(p, path, StringComparison.Ordinal));
        list.Insert(0, path);
        if (list.Count > 12) list.RemoveRange(12, list.Count - 12);
        Save();
    }
}
