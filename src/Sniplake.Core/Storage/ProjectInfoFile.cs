using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sniplake.Core.Storage;

/// <summary>
/// The contents of a project's <c>.sniplake-project.json</c>: name, description, the document kinds the project uses
/// (<c>kinds</c>, keyed by <see cref="DocumentKinds.Key"/>) and the activity it started from (<c>profile</c>, for information: see <see cref="ProjectProfiles"/>) and the properties of its folders (<c>folders</c>, keyed by the folder path inside the project: see <see cref="FolderInfo"/>). Unknown properties are kept when the file is rewritten.
/// </summary>
public sealed record ProjectInfo(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string Description = "",
    [property: JsonPropertyName("version")] int Version = 1,
    [property: JsonPropertyName("kinds")] Dictionary<string, ProjectKindSetting>? Kinds = null,
    [property: JsonPropertyName("recycleBin"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? RecycleBin = null,
    [property: JsonPropertyName("history"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? History = null,
    [property: JsonPropertyName("statuses"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<string>? Statuses = null,
    [property: JsonPropertyName("profile"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Profile = null,
    [property: JsonPropertyName("folders"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, FolderInfo>? Folders = null)
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }

    /// <summary>Whether deleted documents go to the project's recycle bin; on unless the file says otherwise.</summary>
    [JsonIgnore]
    public bool RecycleBinEnabled => RecycleBin ?? true;

    /// <summary>Whether changes to the project's documents are kept as versions; on unless the file says otherwise.</summary>
    [JsonIgnore]
    public bool HistoryEnabled => History ?? true;
}

/// <summary>
/// One document kind of a project (a kind is not tied to a folder: a document carries it in its own <c>_kind</c> field).
/// <see cref="Label"/> is an optional name for the UI (null = the localized default). <see cref="Purpose"/> (what the kind is for; shown in the UI and told to the assistant), <see cref="Icon"/>
/// (a key from <see cref="KindIcons"/>) and <see cref="Color"/> (<c>#RRGGBB</c>) are optional: null = the default of the kind
/// (read them through <see cref="ProjectKinds"/>, which also checks them). A kind is in the project's list only while it is turned on (turning it off removes the entry), and its position in the list is its order.
/// </summary>
public sealed record ProjectKindSetting(
    [property: JsonPropertyName("label")] string? Label = null,
    [property: JsonPropertyName("purpose"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Purpose = null,
    [property: JsonPropertyName("icon"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Icon = null,
    [property: JsonPropertyName("color"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Color = null);

/// <summary>
/// The hidden <c>.sniplake-project.json</c> in the folder of a project (a first-level folder of <c>projects/</c>). It holds the
/// project's name, description and document kinds; unknown properties are preserved on rewrite.
/// </summary>
public static class ProjectInfoFile
{
    public const string FileName = ".sniplake-project.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    /// <summary>The project's info, or null when the file is missing or unreadable (the project then has no description).</summary>
    public static async Task<ProjectInfo?> ReadAsync(string projectFolder, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(projectFolder, FileName);
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var text = await File.ReadAllTextAsync(path, Utf8NoBom, cancellationToken);
            var info = JsonSerializer.Deserialize<ProjectInfo>(text);
            return info is null ? null : info with { Name = info.Name ?? string.Empty, Description = info.Description ?? string.Empty };
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Synchronous <see cref="ReadAsync"/> for the few places that must answer at once (a small file); null when missing or unreadable.</summary>
    public static ProjectInfo? Read(string projectFolder)
    {
        var path = Path.Combine(projectFolder, FileName);
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var info = JsonSerializer.Deserialize<ProjectInfo>(File.ReadAllText(path, Utf8NoBom));
            return info is null ? null : info with { Name = info.Name ?? string.Empty, Description = info.Description ?? string.Empty };
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Writes the file (atomically) and marks it hidden.</summary>
    public static async Task WriteAsync(string projectFolder, ProjectInfo info, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(projectFolder, FileName);
        var temp = path + ".tmp";
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(info, JsonOptions), Utf8NoBom, cancellationToken);
        // A sync client (OneDrive) or an antivirus scanner may hold the file for a moment: try again a few times before giving up.
        const int attempts = 5;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.SetAttributes(path, FileAttributes.Normal); // replacing a hidden file can be refused
                }

                File.Move(temp, path, overwrite: true);
                break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == attempts)
                {
                    try { File.Delete(temp); } catch (Exception) { /* leave it */ }
                    throw;
                }

                await Task.Delay(100 * attempt, cancellationToken);
            }
        }

        try
        {
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The leading dot already marks it as a system file; the hidden flag is a convenience.
        }
    }
}
