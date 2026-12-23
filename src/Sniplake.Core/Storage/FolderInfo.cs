using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sniplake.Core.Storage;

/// <summary>
/// The properties of a folder inside a project, kept in the project's <c>.sniplake-project.json</c> (<c>folders</c>, keyed by the path of the folder inside the project, so the folders themselves hold only documents): a description, the icon (a key of <see cref="FolderIcons"/>) and the colour
/// of the folder icon (<c>#RRGGBB</c>). The name is the folder name. Everything is optional: null is
/// the default (no description, the folder icon, the usual colour).
/// Unknown properties are kept when the file is rewritten.
/// </summary>
public sealed record FolderInfo(
    [property: JsonPropertyName("description"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null,
    [property: JsonPropertyName("color"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Color = null,
    [property: JsonPropertyName("icon"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Icon = null)
{
    public const int MaxDescriptionLength = 300;

    /// <summary>The icon of a folder that has none of its own.</summary>
    public const string DefaultIcon = FolderIcons.Default;

    /// <summary>The colour of a folder icon that has none of its own (the amber of the folder tree).</summary>
    public const string DefaultColor = "#E0A030";

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }

    /// <summary>True when nothing is set (the file is then not needed).</summary>
    [JsonIgnore]
    public bool IsEmpty => Description is null && Color is null && Icon is null;

    /// <summary>The same properties cleaned as they are kept: text trimmed and without control characters, a valid colour; what equals the default is dropped.</summary>
    public FolderInfo Cleaned() => this with
    {
        Description = CleanText(Description, MaxDescriptionLength),
        Color = KindColors.Normalize(Color) is { } color && !color.Equals(DefaultColor, StringComparison.Ordinal) ? color : null,
        Icon = FolderIcons.Normalize(Icon) is { } icon && !icon.Equals(DefaultIcon, StringComparison.Ordinal) ? icon : null,
    };

    private static string? CleanText(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var clean = new string(text.Where(c => !char.IsControl(c) || c is '\n' or '\r').ToArray()).Trim();
        if (clean.Length > maxLength)
        {
            clean = clean[..maxLength].TrimEnd();
        }

        return clean.Length == 0 ? null : clean;
    }
}

/// <summary>
/// The properties of the folders inside the projects of a workspace. They live in the <c>folders</c> of the project's
/// <c>.sniplake-project.json</c>, keyed by the folder's path inside the project (<c>ideas/old</c>); paths given to this service are
/// relative to <c>projects/</c> (<c>alpha/ideas/old</c>). A project itself has no folder properties (it has its own).
/// </summary>
public sealed class FolderInfoService
{
    private readonly ProjectInfoService _projects;

    public FolderInfoService(ProjectInfoService projects) => _projects = projects;

    /// <summary>The properties of a folder; an empty <see cref="FolderInfo"/> when it has none.</summary>
    public async Task<FolderInfo> GetAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        var (project, key) = Split(folderPath);
        if (key.Length == 0)
        {
            return new FolderInfo();
        }

        var info = await _projects.GetAsync(project, cancellationToken);
        return Copy(info.Folders).GetValueOrDefault(key)?.Cleaned() ?? new FolderInfo();
    }

    /// <summary>The properties of the folders that have any, by path relative to <c>projects/</c> (case-insensitive). Each project's file is read once.</summary>
    public async Task<IReadOnlyDictionary<string, FolderInfo>> GetAllAsync(IEnumerable<string> folderPaths, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, FolderInfo>(StringComparer.OrdinalIgnoreCase);
        var inProjects = folderPaths.Select(path => (Path: path, Parts: Split(path))).Where(x => x.Parts.Key.Length > 0);
        foreach (var group in inProjects.GroupBy(x => x.Parts.Project, StringComparer.OrdinalIgnoreCase))
        {
            var folders = Copy((await _projects.GetAsync(group.Key, cancellationToken)).Folders);
            foreach (var (path, parts) in group)
            {
                if (folders.TryGetValue(parts.Key, out var info) && info.Cleaned() is { IsEmpty: false } cleaned)
                {
                    result[path] = cleaned;
                }
            }
        }

        return result;
    }

    /// <summary>Saves the properties of a folder inside a project (cleaned; nothing left removes the entry). Other properties of the entry are kept.</summary>
    /// <exception cref="ArgumentException">The path is empty or is a project (a project's properties are its own).</exception>
    public async Task SetAsync(string folderPath, FolderInfo info, CancellationToken cancellationToken = default)
    {
        var (project, key) = Split(folderPath);
        if (key.Length == 0)
        {
            throw new ArgumentException("Only a folder inside a project has folder properties.", nameof(folderPath));
        }

        var file = await _projects.GetAsync(project, cancellationToken);
        var folders = Copy(file.Folders);
        var cleaned = info.Cleaned() with { Extra = folders.GetValueOrDefault(key)?.Extra };
        if (cleaned.IsEmpty && (cleaned.Extra is null || cleaned.Extra.Count == 0))
        {
            folders.Remove(key);
        }
        else
        {
            folders[key] = cleaned;
        }

        await WriteAsync(project, file, folders, cancellationToken);
    }

    /// <summary>
    /// A folder was renamed or moved (also into another project): its properties, and those of the folders below it, follow it.
    /// Called after the folder has moved. Nothing happens when it had none.
    /// </summary>
    public async Task MoveAsync(string source, string target, CancellationToken cancellationToken = default)
    {
        var (sourceProject, sourceKey) = Split(source);
        var (targetProject, targetKey) = Split(target);
        if (sourceKey.Length == 0 || targetKey.Length == 0)
        {
            return;
        }

        var sourceFile = await _projects.GetAsync(sourceProject, cancellationToken);
        var sourceFolders = Copy(sourceFile.Folders);
        var moving = sourceFolders.Where(e => IsAtOrBelow(e.Key, sourceKey)).ToList();
        if (moving.Count == 0)
        {
            return;
        }

        foreach (var (key, _) in moving)
        {
            sourceFolders.Remove(key);
        }

        var sameProject = sourceProject.Equals(targetProject, StringComparison.OrdinalIgnoreCase);
        var targetFile = sameProject ? sourceFile : await _projects.GetAsync(targetProject, cancellationToken);
        var targetFolders = sameProject ? sourceFolders : Copy(targetFile.Folders);
        foreach (var stale in targetFolders.Keys.Where(k => IsAtOrBelow(k, targetKey)).ToList())
        {
            targetFolders.Remove(stale); // left over from a folder of that name that was removed outside the app
        }

        foreach (var (key, info) in moving)
        {
            targetFolders[targetKey + key[sourceKey.Length..]] = info;
        }

        if (!sameProject)
        {
            await WriteAsync(sourceProject, sourceFile, sourceFolders, cancellationToken);
        }

        await WriteAsync(targetProject, targetFile, targetFolders, cancellationToken);
    }

    /// <summary>A folder was deleted: its properties and those of the folders below it are dropped.</summary>
    public async Task RemoveAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        var (project, key) = Split(folderPath);
        if (key.Length == 0)
        {
            return;
        }

        var file = await _projects.GetAsync(project, cancellationToken);
        var folders = Copy(file.Folders);
        var gone = folders.Keys.Where(k => IsAtOrBelow(k, key)).ToList();
        if (gone.Count == 0)
        {
            return;
        }

        foreach (var k in gone)
        {
            folders.Remove(k);
        }

        await WriteAsync(project, file, folders, cancellationToken);
    }

    private Task WriteAsync(string project, ProjectInfo file, Dictionary<string, FolderInfo> folders, CancellationToken cancellationToken) =>
        _projects.WriteAsync(project, file with { Folders = folders.Count == 0 ? null : folders }, cancellationToken);

    private static Dictionary<string, FolderInfo> Copy(Dictionary<string, FolderInfo>? folders) =>
        new(folders ?? [], StringComparer.OrdinalIgnoreCase);

    private static bool IsAtOrBelow(string key, string folder) =>
        key.Equals(folder, StringComparison.OrdinalIgnoreCase) || key.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

    // "alpha/ideas/old" -> ("alpha", "ideas/old"); a project alone (or no path) has an empty key.
    private static (string Project, string Key) Split(string path)
    {
        var normalized = FolderPathResolver.Normalize(path);

        var slash = normalized.IndexOf('/');
        return slash < 0 ? (normalized, string.Empty) : (normalized[..slash], normalized[(slash + 1)..]);
    }
}
