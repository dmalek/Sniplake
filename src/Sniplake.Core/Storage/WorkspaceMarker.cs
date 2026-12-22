using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sniplake.Core.Storage;

/// <summary>
/// One project in the <c>projects</c> list of <c>.sniplake-workspace.json</c>. <see cref="Path"/> is where its folder is (relative to the
/// root of the workspace, or absolute); empty means the folder of that name in <c>projects/</c>. A project that is not
/// <see cref="Enabled"/> stays in the list but is not loaded. <see cref="DataFolder"/> is, for a project from elsewhere, the name of the
/// folder in <c>projects/.external/</c> that keeps its <c>.sniplake-project.json</c>, history and recycle bin (so the project's own folder stays
/// clean); empty means those are still in the project's own folder.
/// </summary>
public sealed record WorkspaceProjectEntry(string Name, string Path = "", bool Enabled = true, string DataFolder = "");

/// <summary>What <c>.sniplake-workspace.json</c> says about the workspace it sits in. Empty strings = the field is missing.</summary>
public sealed record WorkspaceMarkerData(string Id, string Name);

/// <summary>
/// Reads and writes <c>.sniplake-workspace.json</c> at the root of a workspace: its stable <c>Id</c> and the name it was given.
/// Only what describes the workspace itself lives here, including the list of its projects and where they are; the path of the
/// workspace, the MCP permissions and the MCP focus belong to this computer and stay in <c>settings.json</c> (a permission must never
/// arrive together with a folder). Fields this class
/// does not know are kept when the file is rewritten.
/// </summary>
public static class WorkspaceMarker
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The id and name in the file, or null if the file is missing or cannot be read.</summary>
    public static async Task<WorkspaceMarkerData?> ReadAsync(string root, CancellationToken cancellationToken = default)
    {
        if (await LoadAsync(root, cancellationToken) is not { } json)
        {
            return null;
        }

        return new WorkspaceMarkerData(Text(json, "id"), Text(json, "name"));
    }

    /// <summary>
    /// Writes the id and name into the file. With <paramref name="replace"/> they overwrite what is there, otherwise only
    /// missing ones are filled in. Nothing is written when nothing changes. A file that is not valid JSON is left alone.
    /// Returns false if the file could not be read or written; the workspace works without it, so callers carry on.
    /// </summary>
    public static async Task<bool> WriteAsync(
        string root, string id, string name, bool replace, bool createIfMissing = true, CancellationToken cancellationToken = default)
    {
        try
        {
            var path = FilePath(root);
            JsonObject json;
            if (File.Exists(path))
            {
                if (await LoadAsync(root, cancellationToken) is not { } existing)
                {
                    return false;
                }

                json = existing;
            }
            else if (createIfMissing)
            {
                json = new JsonObject();
            }
            else
            {
                return false;
            }

            var before = json.ToJsonString();
            if (!json.ContainsKey("version"))
            {
                json["version"] = 1;
            }

            if (!json.ContainsKey("created"))
            {
                json["created"] = DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:ssK", CultureInfo.InvariantCulture);
            }

            Set(json, "id", id, replace);
            Set(json, "name", name, replace);

            if (File.Exists(path) && json.ToJsonString() == before)
            {
                return true;
            }

            await File.WriteAllTextAsync(path, json.ToJsonString(Indented) + "\n", new UTF8Encoding(false), cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    /// <summary>The projects listed in the file (none when it is missing, unreadable or has no list). Read only.</summary>
    public static async Task<IReadOnlyList<WorkspaceProjectEntry>> ReadProjectsAsync(string root, CancellationToken cancellationToken = default)
    {
        if (await LoadAsync(root, cancellationToken) is not { } json || json["projects"] is not JsonArray array)
        {
            return [];
        }

        var entries = new List<WorkspaceProjectEntry>();
        foreach (var item in array.OfType<JsonObject>())
        {
            var name = Text(item, "name");
            if (name.Length > 0)
            {
                entries.Add(new WorkspaceProjectEntry(
                    name, Text(item, "path"), item["enabled"] is not JsonValue v || !v.TryGetValue<bool>(out var on) || on, Text(item, "data")));
            }
        }

        return entries;
    }

    /// <summary>Writes the list of projects into the file (an empty list removes it); everything else in the file is kept.</summary>
    public static async Task<bool> WriteProjectsAsync(
        string root, IReadOnlyList<WorkspaceProjectEntry> projects, CancellationToken cancellationToken = default)
    {
        try
        {
            var json = await LoadAsync(root, cancellationToken) ?? new JsonObject();
            if (projects.Count == 0)
            {
                json.Remove("projects");
            }
            else
            {
                var array = new JsonArray();
                foreach (var project in projects)
                {
                    var item = new JsonObject { ["name"] = project.Name };
                    if (project.Path.Length > 0)
                    {
                        item["path"] = project.Path;
                    }

                    if (project.DataFolder.Length > 0)
                    {
                        item["data"] = project.DataFolder;
                    }

                    if (!project.Enabled)
                    {
                        item["enabled"] = false;
                    }

                    array.Add(item);
                }

                json["projects"] = array;
            }

            await File.WriteAllTextAsync(FilePath(root), json.ToJsonString(Indented) + "\n", new UTF8Encoding(false), cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    private static string FilePath(string root) => Path.Combine(root, RootFolderService.WorkspaceFileName);

    private static void Set(JsonObject json, string key, string value, bool replace)
    {
        if (value.Length > 0 && (replace || Text(json, key).Length == 0))
        {
            json[key] = value;
        }
    }

    private static string Text(JsonObject json, string key) =>
        json[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty;

    private static async Task<JsonObject?> LoadAsync(string root, CancellationToken cancellationToken)
    {
        try
        {
            var path = FilePath(root);
            if (!File.Exists(path))
            {
                return null;
            }

            return JsonNode.Parse(await File.ReadAllTextAsync(path, cancellationToken)) as JsonObject;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
