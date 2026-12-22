namespace Sniplake.ViewModels;

/// <summary>
/// Where Sniplake keeps its per-user files (settings.json, logs) on this platform. Windows: %AppData%\Sniplake,
/// Linux: $XDG_CONFIG_HOME or ~/.config/sniplake, macOS: ~/Library/Application Support/Sniplake.
/// </summary>
public sealed class AppDataLocation
{
    private AppDataLocation(string folder) => Folder = folder;

    public string Folder { get; }

    public string SettingsFilePath => Path.Combine(Folder, "settings.json");

    /// <summary>Where the workspace folder is created on first run: Documents/Sniplake.</summary>
    public static string DefaultWorkspaceFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sniplake");

    public static AppDataLocation ForCurrentPlatform() => For(
        OperatingSystem.IsWindows() ? Platform.Windows : OperatingSystem.IsMacOS() ? Platform.MacOs : Platform.Linux,
        home: Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        appData: Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        xdgConfigHome: Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"));

    public static AppDataLocation For(Platform platform, string home, string appData, string? xdgConfigHome = null) => platform switch
    {
        Platform.Windows => new(Path.Combine(appData, "Sniplake")),
        Platform.MacOs => new(Path.Combine(home, "Library", "Application Support", "Sniplake")),
        _ => new(Path.Combine(
            !string.IsNullOrWhiteSpace(xdgConfigHome) && Path.IsPathFullyQualified(xdgConfigHome)
                ? xdgConfigHome
                : Path.Combine(home, ".config"),
            "sniplake")),
    };
}

public enum Platform
{
    Windows,
    Linux,
    MacOs,
}
