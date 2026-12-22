using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Actions;

/// <summary>
/// An action: a ready-made prompt. <see cref="PromptName"/> is how the prompt names it: the title, or folder and title when the
/// title is not unique. <see cref="Instructions"/> is the text of the action, which the prompt carries.
/// </summary>
public sealed record ActionItem(string Title, string FolderPath, string PromptName, string Instructions);

/// <summary>A folder of the Actions menu: its sub folders and the actions lying directly in it. The root has an empty name and path.</summary>
public sealed class ActionFolder
{
    public ActionFolder(string name, string path)
    {
        Name = name;
        Path = path;
    }

    public string Name { get; }

    public string Path { get; }

    public List<ActionFolder> Folders { get; } = [];

    public List<ActionItem> Actions { get; } = [];

    public bool IsEmpty => Folders.Count == 0 && Actions.Count == 0;
}

/// <summary>Builds the Actions menu from the files of <c>actions/</c>: every file is an action, and the menu follows the folders.</summary>
public static class ActionCatalog
{
    public static ActionFolder Build(IEnumerable<Document> actionFiles)
    {
        var root = new ActionFolder(string.Empty, string.Empty);
        var actions = actionFiles
            .Where(n => n.Location is null)
            .OrderBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var titleCounts = actions
            .GroupBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.CurrentCultureIgnoreCase);

        foreach (var document in actions)
        {
            var unique = titleCounts[document.Title] == 1 || document.FolderPath.Length == 0;
            var promptName = unique ? document.Title : document.FolderPath + "/" + document.Title;
            FolderFor(root, document.FolderPath).Actions.Add(new ActionItem(document.Title, document.FolderPath, promptName, document.Content.Trim()));
        }

        SortFolders(root);
        return root;
    }

    /// <summary>Reads <c>actions/</c> and builds the menu; files that cannot be read are left out.</summary>
    public static async Task<ActionFolder> LoadAsync(
        RootFolderPaths paths, DocumentSerializer serializer, CancellationToken cancellationToken = default)
    {
        var repository = new DocumentRepository(FolderPathResolver.ForActions(paths), serializer);
        var result = await repository.LoadAllAsync(cancellationToken);
        return Build(result.Documents);
    }

    private static ActionFolder FolderFor(ActionFolder root, string folderPath)
    {
        var current = root;
        var path = string.Empty;
        foreach (var part in folderPath.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            path = path.Length == 0 ? part : path + "/" + part;
            var next = current.Folders.FirstOrDefault(f => f.Name == part);
            if (next is null)
            {
                next = new ActionFolder(part, path);
                current.Folders.Add(next);
            }
            current = next;
        }
        return current;
    }

    private static void SortFolders(ActionFolder folder)
    {
        folder.Folders.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        foreach (var child in folder.Folders)
        {
            SortFolders(child);
        }
    }
}
