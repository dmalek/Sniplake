using System.Text.Json;
using System.Text.Json.Serialization;
using Sniplake.Core.Settings;

namespace Sniplake.Mcp;

public sealed record McpSettingsResult(AppSettings Settings, string? Error);

/// <summary>
/// Reads settings.json without ever changing it. <c>SettingsService.LoadAsync</c> is deliberately not used: on an
/// invalid file it renames it to <c>.bad</c>, which the MCP server must never do to the user's settings.
/// </summary>
public static class McpSettingsReader
{
    // Same options as SettingsService, so the file the app writes reads back identically.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static async Task<McpSettingsResult> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(path))
        {
            return new McpSettingsResult(new AppSettings(), null);
        }

        try
        {
            // ReadWrite sharing: the app may be saving the file at the same moment (it replaces it atomically).
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions, cancellationToken)
                           ?? new AppSettings();
            WorkspaceCatalog.Normalize(settings);
            return new McpSettingsResult(settings, null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Treated as "server off": a file that cannot be read must not switch anything on.
            return new McpSettingsResult(new AppSettings(), "settings.json could not be read.");
        }
    }
}
