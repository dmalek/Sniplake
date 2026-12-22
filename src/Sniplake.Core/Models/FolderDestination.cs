namespace Sniplake.Core.Models;

/// <summary>A folder: where a document is created, saved or moved to. An empty path is the top level.</summary>
public sealed record FolderDestination(string FolderPath)
{
    public static FolderDestination Of(string folderPath) => new(DestinationRules.Normalize(folderPath));
}

/// <summary>Why a folder cannot be chosen as a destination.</summary>
public enum DestinationProblem
{
    None,

    /// <summary>Documents belong in a project, not directly in the Projects root.</summary>
    ProjectNeeded,

    /// <summary>A folder cannot be moved into itself or into one of its own subfolders.</summary>
    InsideItself,
}

/// <summary>Which folders can be chosen as the destination of a new or moved document or folder.</summary>
public static class DestinationRules
{
    /// <summary>Forward slashes, no leading or trailing separator ("" for the top level).</summary>
    public static string Normalize(string? folderPath) =>
        string.Join('/', (folderPath ?? string.Empty).Split(['/', '\\'],StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>Checks a destination for documents (a new document, a saved text, a moved document).</summary>
    public static DestinationProblem Check(FolderDestination destination)
    {
        var path = Normalize(destination.FolderPath);
        return path.Length == 0 ? DestinationProblem.ProjectNeeded : DestinationProblem.None; // the project itself or any folder in it
    }

    /// <summary>
    /// Checks a destination for a moved folder: it cannot go into itself or below it. The Projects root is allowed (a folder moved there becomes a project).
    /// </summary>
    public static DestinationProblem CheckFolderMove(FolderDestination moving, FolderDestination destination)
    {
        var from = Normalize(moving.FolderPath);
        var to = Normalize(destination.FolderPath);
        return from.Length > 0
               && (to.Equals(from, StringComparison.OrdinalIgnoreCase) || to.StartsWith(from + "/", StringComparison.OrdinalIgnoreCase))
            ? DestinationProblem.InsideItself
            : DestinationProblem.None;
    }
}
