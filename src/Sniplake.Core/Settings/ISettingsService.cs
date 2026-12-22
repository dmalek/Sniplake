namespace Sniplake.Core.Settings;

public interface ISettingsService
{
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);

    /// <summary>Where settings.json is; the MCP request log lies next to it. Null when the service has no file.</summary>
    string? FilePath => null;
}
