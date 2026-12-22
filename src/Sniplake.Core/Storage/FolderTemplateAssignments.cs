using System.Text;
using System.Text.Json;

namespace Sniplake.Core.Storage;

/// <summary>
/// Default template per folder, stored in <c>templates/.folders.json</c> as
/// <c>{ "CRM/SQL": "sql-query.md" }</c> (paths relative to <c>projects/</c>). A folder without its own entry inherits from the nearest parent.
/// </summary>
public sealed class FolderTemplateAssignments
{
    public const string FileName = ".folders.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private readonly RootFolderPaths _paths;

    public FolderTemplateAssignments(RootFolderPaths paths)
    {
        _paths = paths;
    }

    /// <summary>Template file name that applies to the folder (own or inherited), or null if none is assigned.</summary>
    public async Task<string?> GetAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        var map = await LoadAsync(cancellationToken);

        var path = FolderPathResolver.Normalize(folderPath);
        while (true)
        {
            if (!HasNoTemplate(path) && map.TryGetValue(Key(path), out var template))
            {
                return template;
            }
            if (path.Length == 0)
            {
                return null;
            }
            var slash = path.LastIndexOf('/');
            path = slash < 0 ? string.Empty : path[..slash];
        }
    }

    /// <summary>The template assigned to this folder itself, without looking at parent folders; null if none.</summary>
    public async Task<string?> GetOwnAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        if (HasNoTemplate(FolderPathResolver.Normalize(folderPath)))
        {
            return null;
        }

        var map = await LoadAsync(cancellationToken);
        return map.GetValueOrDefault(Key(folderPath));
    }

    /// <summary>A project (first-level folder of <c>projects/</c>) is one.</summary>
    public static bool IsProject(string normalizedPath) =>
        normalizedPath.Length > 0 && !normalizedPath.Contains('/');

    /// <summary>
    /// The Projects root and the projects have no default template: only the folders inside a project can have one,
    /// and a folder without its own uses the global default.
    /// </summary>
    public static bool HasNoTemplate(string normalizedPath) =>
        !normalizedPath.Contains('/');

    /// <summary>Assigns a template to a folder; null removes the folder's own assignment. Projects cannot be given one.</summary>
    public async Task SetAsync(string folderPath, string? templateFileName, CancellationToken cancellationToken = default)
    {
        if (templateFileName is not null && HasNoTemplate(FolderPathResolver.Normalize(folderPath)))
        {
            throw new InvalidOperationException("The Projects root and projects have no default template.");
        }

        var map = await LoadAsync(cancellationToken);
        var key = Key(folderPath);

        if (templateFileName is null)
        {
            map.Remove(key);
        }
        else
        {
            map[key] = templateFileName;
        }
        await SaveAsync(map, cancellationToken);
    }

    /// <summary>Re-keys the assignments of a folder and its subfolders after the folder was renamed or moved.</summary>
    public async Task MoveAsync(string oldPath, string newPath, CancellationToken cancellationToken = default)
    {
        var map = await LoadAsync(cancellationToken);
        var oldKey = Key(oldPath);
        var newKey = Key(newPath);

        var affected = map.Keys.Where(k => IsSameOrDescendant(k, oldKey)).ToList();
        if (affected.Count == 0)
        {
            return;
        }

        var moved = affected.ToDictionary(k => newKey + k[oldKey.Length..], k => map[k]);
        foreach (var key in affected)
        {
            map.Remove(key);
        }
        foreach (var (key, value) in moved)
        {
            map[key] = value;
        }
        await SaveAsync(map, cancellationToken);
    }

    /// <summary>Removes the assignments of a deleted folder and its subfolders.</summary>
    public async Task RemoveAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        var map = await LoadAsync(cancellationToken);
        var rootKey = Key(folderPath);

        var affected = map.Keys.Where(k => IsSameOrDescendant(k, rootKey)).ToList();
        if (affected.Count == 0)
        {
            return;
        }

        foreach (var key in affected)
        {
            map.Remove(key);
        }
        await SaveAsync(map, cancellationToken);
    }

    private static string Key(string folderPath) => FolderPathResolver.Normalize(folderPath);

    private static bool IsSameOrDescendant(string key, string ancestorKey) =>
        key.Equals(ancestorKey, StringComparison.OrdinalIgnoreCase)
        || key.StartsWith(ancestorKey + "/", StringComparison.OrdinalIgnoreCase);

    private string FilePath => Path.Combine(_paths.Templates, FileName);

    private async Task<Dictionary<string, string>> LoadAsync(CancellationToken cancellationToken)
    {
        var empty = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(FilePath))
        {
            return empty;
        }

        try
        {
            var text = await File.ReadAllTextAsync(FilePath, Utf8NoBom, cancellationToken);
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(text);
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, template) in loaded ?? [])
            {
                // Keys written by older versions start with the folder name "projects/".
                map[key.StartsWith("projects/", StringComparison.OrdinalIgnoreCase) ? key["projects/".Length..] : key] = template;
            }

            return map;
        }
        catch (JsonException)
        {
            // Unreadable assignments are ignored (defaults apply); the file is replaced on the next change.
            return empty;
        }
    }

    private async Task SaveAsync(Dictionary<string, string> map, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_paths.Templates);

        var tempPath = FilePath + ".tmp";
        var sorted = map.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(p => p.Key, p => p.Value);
        await File.WriteAllTextAsync(tempPath, JsonSerializer.Serialize(sorted, JsonOptions), Utf8NoBom, cancellationToken);
        File.Move(tempPath, FilePath, overwrite: true);
    }

    /// <summary>Removes every assignment that uses the given template (e.g. after the template was deleted).</summary>
    public async Task RemoveTemplateAsync(string templateFileName, CancellationToken cancellationToken = default)
    {
        var map = await LoadAsync(cancellationToken);

        var affected = map
            .Where(p => p.Value.Equals(templateFileName, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Key)
            .ToList();
        if (affected.Count == 0)
        {
            return;
        }

        foreach (var key in affected)
        {
            map.Remove(key);
        }
        await SaveAsync(map, cancellationToken);
    }
}
