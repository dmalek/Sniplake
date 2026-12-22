using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Sniplake.Core.Models;

namespace Sniplake.Core.Settings;

/// <summary>
/// The purposes and places the user typed when handing documents off, remembered to be suggested the next time without
/// reading any document. Purposes are kept per project, places per workspace; most recent first, at most
/// <see cref="MaxPerList"/> each. Lives in <see cref="FileName"/> in the <c>.sniplake</c> folder of the workspace root, so it goes with the
/// workspace (backup, restore, another computer). It only helps typing: a missing or unreadable file starts over, and
/// nothing else depends on it.
/// </summary>
public sealed class HandOffSuggestions
{
    public const int MaxPerList = 50;

    /// <summary>The file in the <see cref="Storage.RootFolderService.MetaFolder"/> of the root folder.</summary>
    public const string FileName = "out-suggestions.json";

    private string? _rootFolder;
    private Data? _data;

    /// <summary>Chooses the workspace whose root folder holds the file; called once the active workspace is known (changing it restarts the app).</summary>
    public void Use(string? rootFolder)
    {
        _rootFolder = string.IsNullOrWhiteSpace(rootFolder) ? null : rootFolder;
        _data = null;
    }

    private string? FilePath => _rootFolder is null ? null : Path.Combine(_rootFolder, Storage.RootFolderService.MetaFolder, FileName);

    /// <summary>The purposes used in a project, most recent first.</summary>
    public IReadOnlyList<string> Purposes(string project) =>
        Load().Purposes.FirstOrDefault(p => p.Key.Equals(project, StringComparison.OrdinalIgnoreCase)).Value?.ToList() ?? [];

    /// <summary>The places used in the workspace, most recent first.</summary>
    public IReadOnlyList<string> Places() => Load().Places.ToList();

    /// <summary>Remembers what the user entered in a confirmed hand-off; empty parts are not remembered.</summary>
    public void Record(string project, HandOff handOff)
    {
        var data = Load();
        var changed = false;

        if (!string.IsNullOrWhiteSpace(handOff.For) && project.Length > 0)
        {
            var key = data.Purposes.Keys.FirstOrDefault(k => k.Equals(project, StringComparison.OrdinalIgnoreCase)) ?? project;
            if (!data.Purposes.TryGetValue(key, out var purposes))
            {
                data.Purposes[key] = purposes = [];
            }
            changed |= MoveToFront(purposes, handOff.For);
        }

        if (!string.IsNullOrWhiteSpace(handOff.To) && !IsLinkOrPath(handOff.To))
        {
            changed |= MoveToFront(data.Places, handOff.To);
        }

        if (changed)
        {
            Save(data);
        }
    }

    private static readonly Regex LinkOrPathPattern = new(@"[a-z][a-z0-9+.\-]*://|^[a-z]:[\\/]|^\\\\|^~?/", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// A link ("https://jira.example.com/issues/ABC-12") or a path on disk ("C:\\Docs", "\\\\server\\share") typed as a place
    /// points at one document, so it would hardly ever be used twice and would only fill the suggestions; such places are
    /// not remembered.
    /// </summary>
    public static bool IsLinkOrPath(string place) => LinkOrPathPattern.IsMatch(place.Trim());

    /// <summary>Puts the text first (replacing an earlier one that differs only in letter case); true when the list changed.</summary>
    private static bool MoveToFront(List<string> list, string text)
    {
        var value = text.ReplaceLineEndings(" ").Trim();
        if (list.Count > 0 && list[0] == value)
        {
            return false;
        }

        list.RemoveAll(x => x.Equals(value, StringComparison.CurrentCultureIgnoreCase));
        list.Insert(0, value);
        if (list.Count > MaxPerList)
        {
            list.RemoveRange(MaxPerList, list.Count - MaxPerList);
        }
        return true;
    }

    private Data Load()
    {
        if (_data is not null)
        {
            return _data;
        }

        if (FilePath is { } path && File.Exists(path))
        {
            try
            {
                _data = JsonSerializer.Deserialize<Data>(File.ReadAllText(path));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // A convenience file: unreadable means start over.
            }
        }
        _data ??= new Data();

        // Links and paths remembered before they were left out: dropped now (the file is rewritten on the next save).
        var places = _data.Places.Where(p => !string.IsNullOrWhiteSpace(p) && !IsLinkOrPath(p)).ToList();
        _data.Places = places;
        return _data;
    }

    private void Save(Data data)
    {
        // The root folder is the user's; if it is gone it is not recreated for the sake of a convenience file.
        if (FilePath is not { } path || !Directory.Exists(_rootFolder))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!); // the meta folder is made when something is first saved
            var tempPath = path + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Suggestions are lost for next time only.
        }
    }

    private sealed class Data
    {
        [JsonPropertyName("purposes")]
        public Dictionary<string, List<string>> Purposes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        [JsonPropertyName("places")]
        public List<string> Places { get; set; } = [];
    }
}
