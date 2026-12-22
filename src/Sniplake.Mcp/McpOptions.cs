using Sniplake.Core.Settings;

namespace Sniplake.Mcp;

/// <summary>
/// Command line options. They exist for tests and special setups: without them the server follows the active
/// workspace of the Sniplake settings in %AppData%.
/// </summary>
/// <param name="RootOverride">Root folder to use instead of the active workspace (<c>--root</c>).</param>
/// <param name="SettingsPath">The settings.json to read (<c>--settings</c>).</param>
/// <param name="LogPath">The file that records what the server wrote (<c>--log</c>); by default <c>mcp.log</c> next to the settings.</param>
/// <param name="BackupPath">The folder for copies of documents before their text is replaced (<c>--backups</c>); by default <c>mcp-backups</c> next to the settings.</param>
public sealed record McpOptions(string? RootOverride, string SettingsPath, string? LogPath = null, string? BackupPath = null)
{
    public static string DefaultSettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sniplake", "settings.json");

    public string EffectiveLogPath =>
        LogPath ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(SettingsPath))!, "mcp.log");

    /// <summary>Every request of the assistant (shown in Sniplake); next to the settings, or next to <c>--log</c> when that is given.</summary>
    public string EffectiveRequestLogPath =>
        LogPath is null ? McpRequestLog.PathFor(SettingsPath) : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(LogPath))!, McpRequestLog.FileName);

    public string EffectiveBackupPath =>
        BackupPath ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(SettingsPath))!, "mcp-backups");

    public static McpOptions Parse(IReadOnlyList<string> args)
    {
        string? root = null;
        string? log = null;
        string? backups = null;
        var settings = DefaultSettingsPath;

        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--root" when i + 1 < args.Count:
                    root = args[++i];
                    break;
                case "--settings" when i + 1 < args.Count:
                    settings = args[++i];
                    break;
                case "--backups" when i + 1 < args.Count:
                    backups = args[++i];
                    break;
                case "--log" when i + 1 < args.Count:
                    log = args[++i];
                    break;
            }
        }

        return new McpOptions(root, settings, log, backups);
    }
}
